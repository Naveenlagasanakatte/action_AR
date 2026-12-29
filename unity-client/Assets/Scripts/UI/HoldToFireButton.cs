using LightWars.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LightWars.UI
{
    /// <summary>
    /// Pointer-event-driven hold-to-fire UI control.
    /// Tracks active pointer IDs with zero heap allocations so multi-touch never creates
    /// duplicate firing loops, and releases safely on up, exit, cancel, focus loss, pause,
    /// disable, destroy, or run end. Strictly routes through HudController -> EventBus.
    /// </summary>
    public sealed class HoldToFireButton : MonoBehaviour,
        IPointerDownHandler,
        IPointerUpHandler,
        IPointerExitHandler,
        ICancelHandler
    {
        private const int MaxTrackedPointers = 8;

        [SerializeField] private HudController hud;

        private readonly int[] _activePointerIds = new int[MaxTrackedPointers];
        private int _activeCount;
        private EventBus _bus;
        private bool _subscribed;

        public bool IsHeld => _activeCount > 0;
        public int ActivePointerCount => _activeCount;

        public void InitializeForTesting(HudController hudController, EventBus busOverride = null)
        {
            UnsubscribeRunEnd();
            hud = hudController;
            _bus = busOverride;
            SubscribeRunEnd();
            ReleaseAll();
        }

        private void OnEnable()
        {
            SubscribeRunEnd();
        }

        private void OnDisable()
        {
            ReleaseAll();
            UnsubscribeRunEnd();
        }

        private void OnDestroy()
        {
            ReleaseAll();
            UnsubscribeRunEnd();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseAll();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ReleaseAll();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            int id = eventData != null ? eventData.pointerId : -1;
            if (ContainsPointer(id)) return;
            if (_activeCount >= MaxTrackedPointers) return;

            bool wasHeld = _activeCount > 0;
            _activePointerIds[_activeCount++] = id;
            if (!wasHeld)
            {
                hud?.SetFireButtonHeld(true);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            RemovePointer(eventData != null ? eventData.pointerId : -1);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            RemovePointer(eventData != null ? eventData.pointerId : -1);
        }

        public void OnCancel(BaseEventData eventData)
        {
            ReleaseAll();
        }

        public void ReleaseAll()
        {
            bool wasHeld = _activeCount > 0;
            _activeCount = 0;
            if (wasHeld)
            {
                hud?.SetFireButtonHeld(false);
            }
        }

        private bool ContainsPointer(int id)
        {
            for (int i = 0; i < _activeCount; i++)
            {
                if (_activePointerIds[i] == id) return true;
            }
            return false;
        }

        private void RemovePointer(int id)
        {
            for (int i = 0; i < _activeCount; i++)
            {
                if (_activePointerIds[i] != id) continue;
                int last = _activeCount - 1;
                _activePointerIds[i] = _activePointerIds[last];
                _activeCount = last;
                if (_activeCount == 0)
                {
                    hud?.SetFireButtonHeld(false);
                }
                return;
            }
        }

        private void SubscribeRunEnd()
        {
            if (_subscribed) return;
            if (_bus == null && (Bootstrap.Services == null || !Bootstrap.Services.TryGet(out _bus))) return;
            _subscribed = true;
            _bus.Subscribe<RunEndedEvent>(HandleRunEnded);
        }

        private void UnsubscribeRunEnd()
        {
            if (!_subscribed) return;
            _subscribed = false;
            _bus?.Unsubscribe<RunEndedEvent>(HandleRunEnded);
        }

        private void HandleRunEnded(RunEndedEvent _)
        {
            ReleaseAll();
        }
    }
}
