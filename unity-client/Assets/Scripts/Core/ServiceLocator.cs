using System;
using System.Collections.Generic;

namespace LightWars.Core
{
    /// <summary>
    /// Thread-safe service registry with explicit error messages for missing or duplicate registrations.
    /// </summary>
    public sealed class ServiceLocator
    {
        private readonly object _lock = new object();
        private readonly Dictionary<Type, object> _services = new Dictionary<Type, object>();

        public void Register<T>(T instance) where T : class
        {
            if (instance == null)
            {
                throw new ArgumentNullException(nameof(instance), $"Cannot register null instance for service {typeof(T).Name}.");
            }

            lock (_lock)
            {
                Type key = typeof(T);
                if (_services.ContainsKey(key))
                {
                    throw new InvalidOperationException($"Service '{key.FullName}' is already registered.");
                }
                _services[key] = instance;
            }
        }

        public T Get<T>() where T : class
        {
            lock (_lock)
            {
                Type key = typeof(T);
                if (!_services.TryGetValue(key, out object value))
                {
                    throw new KeyNotFoundException($"Service '{key.FullName}' is not registered in ServiceLocator.");
                }
                return (T)value;
            }
        }

        public bool TryGet<T>(out T service) where T : class
        {
            lock (_lock)
            {
                if (_services.TryGetValue(typeof(T), out object value))
                {
                    service = (T)value;
                    return true;
                }
                service = null;
                return false;
            }
        }

        public bool Unregister<T>() where T : class
        {
            lock (_lock)
            {
                return _services.Remove(typeof(T));
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _services.Clear();
            }
        }
    }
}
