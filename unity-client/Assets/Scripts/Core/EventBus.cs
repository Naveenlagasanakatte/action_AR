using System;
using System.Collections.Generic;

namespace LightWars.Core
{
    /// <summary>
    /// Typed struct EventBus with zero heap allocation on Publish and safe mid-dispatch Unsubscribe.
    /// </summary>
    public sealed class EventBus
    {
        private interface IChannel
        {
            void Clear();
        }

        private sealed class Channel<T> : IChannel where T : struct
        {
            private readonly List<Action<T>> _handlers = new List<Action<T>>(8);
            private int _dispatchDepth;
            private bool _hasTombstones;

            public void Subscribe(Action<T> handler)
            {
                if (handler == null) return;
                for (int i = 0; i < _handlers.Count; i++)
                {
                    if (_handlers[i] == handler) return;
                }
                _handlers.Add(handler);
            }

            public void Unsubscribe(Action<T> handler)
            {
                if (handler == null) return;
                for (int i = 0; i < _handlers.Count; i++)
                {
                    if (_handlers[i] == handler)
                    {
                        if (_dispatchDepth > 0)
                        {
                            _handlers[i] = null;
                            _hasTombstones = true;
                        }
                        else
                        {
                            _handlers.RemoveAt(i);
                        }
                        return;
                    }
                }
            }

            public void Publish(in T evt)
            {
                int count = _handlers.Count;
                if (count == 0) return;

                _dispatchDepth++;
                try
                {
                    for (int i = 0; i < count; i++)
                    {
                        Action<T> handler = _handlers[i];
                        handler?.Invoke(evt);
                    }
                }
                finally
                {
                    _dispatchDepth--;
                    if (_dispatchDepth == 0 && _hasTombstones)
                    {
                        Compact();
                    }
                }
            }

            public void Clear()
            {
                _handlers.Clear();
                _hasTombstones = false;
            }

            private void Compact()
            {
                for (int i = _handlers.Count - 1; i >= 0; i--)
                {
                    if (_handlers[i] == null)
                    {
                        _handlers.RemoveAt(i);
                    }
                }
                _hasTombstones = false;
            }
        }

        private readonly Dictionary<Type, IChannel> _channels = new Dictionary<Type, IChannel>();

        public void Subscribe<T>(Action<T> handler) where T : struct
        {
            GetOrCreateChannel<T>().Subscribe(handler);
        }

        public void Unsubscribe<T>(Action<T> handler) where T : struct
        {
            if (_channels.TryGetValue(typeof(T), out IChannel raw))
            {
                ((Channel<T>)raw).Unsubscribe(handler);
            }
        }

        public void Publish<T>(in T evt) where T : struct
        {
            if (_channels.TryGetValue(typeof(T), out IChannel raw))
            {
                ((Channel<T>)raw).Publish(in evt);
            }
        }

        public void Clear()
        {
            foreach (IChannel channel in _channels.Values)
            {
                channel.Clear();
            }
            _channels.Clear();
        }

        private Channel<T> GetOrCreateChannel<T>() where T : struct
        {
            Type key = typeof(T);
            if (!_channels.TryGetValue(key, out IChannel raw))
            {
                var created = new Channel<T>();
                _channels[key] = created;
                return created;
            }
            return (Channel<T>)raw;
        }
    }
}
