using System.Collections.Generic;
using LightWars.Core;

namespace LightWars.Meta
{
    /// <summary>
    /// Central screen navigation stack. Prevents duplicate pushes and enforces
    /// the mandatory Safety Gate acknowledgement before entering InGameHud.
    /// </summary>
    public sealed class NavigationService : INavigationService
    {
        private readonly Stack<ScreenId> _stack = new Stack<ScreenId>();
        private readonly EventBus _bus;

        public ScreenId CurrentScreen => _stack.Count > 0 ? _stack.Peek() : ScreenId.Splash;
        public int StackDepth => _stack.Count;
        public bool IsSafetyAcknowledged { get; private set; }

        public NavigationService(EventBus bus, ScreenId initialScreen = ScreenId.Splash)
        {
            _bus = bus;
            _stack.Push(initialScreen);
        }

        public void AcknowledgeSafetyGate() => IsSafetyAcknowledged = true;
        public void ResetSafetyGate() => IsSafetyAcknowledged = false;

        public bool NavigateTo(ScreenId target)
        {
            ScreenId current = CurrentScreen;
            if (current == target) return false;

            if (target == ScreenId.InGameHud && !IsSafetyAcknowledged)
            {
                // Enforce mandatory pre-match safety gate
                _bus?.Publish(new ToastMessageEvent("Complete the Safety Check before starting a match.", isError: true));
                return false;
            }

            _stack.Push(target);
            _bus?.Publish(new NavigationChangedEvent(current, target));
            return true;
        }

        public bool GoBack()
        {
            if (_stack.Count <= 1) return false;
            ScreenId prev = _stack.Pop();
            ScreenId next = _stack.Peek();
            _bus?.Publish(new NavigationChangedEvent(prev, next));
            return true;
        }

        public void ClearTo(ScreenId root)
        {
            ScreenId prev = CurrentScreen;
            _stack.Clear();
            _stack.Push(root);
            if (root == ScreenId.HomeHub)
            {
                IsSafetyAcknowledged = false;
            }
            _bus?.Publish(new NavigationChangedEvent(prev, root));
        }
    }
}
