using System;
using LightWars.Core;
using UnityEngine;

namespace LightWars.UI
{
    /// <summary>
    /// Presents one clear message and primary action per ARGateState (Open Settings, Install ARCore,
    /// Unsupported with Solo-mode-disabled note, Retry). Communicates strictly via EventBus.
    /// </summary>
    public sealed class DeviceSupportScreen : MonoBehaviour
    {
        public string ActiveTitle { get; private set; } = string.Empty;
        public string ActiveMessage { get; private set; } = string.Empty;
        public string PrimaryActionLabel { get; private set; } = string.Empty;
        public bool IsVisible { get; private set; }

        public event Action OnPrimaryActionRequested;

        private EventBus _eventBus;

        private void OnEnable()
        {
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _eventBus))
            {
                _eventBus.Subscribe<ARSessionGateStateChangedEvent>(OnGateStateChanged);
            }
        }

        private void OnDisable()
        {
            _eventBus?.Unsubscribe<ARSessionGateStateChangedEvent>(OnGateStateChanged);
        }

        public void OnGateStateChanged(ARSessionGateStateChangedEvent evt)
        {
            switch (evt.State)
            {
                case ARGateState.CheckingSupport:
                    SetView(true, "Checking AR Support", "Verifying device AR capabilities...", string.Empty);
                    break;
                case ARGateState.Unsupported:
                    SetView(true, "AR Not Supported",
                        "This device does not support ARKit/ARCore. Solo AR mode is disabled on this device.", "Retry");
                    break;
                case ARGateState.NeedsInstall:
                    SetView(true, "AR Services Required",
                        "Google Play Services for AR must be installed or updated to play.", "Install ARCore");
                    break;
                case ARGateState.Installing:
                    SetView(true, "Installing AR Services", "Please wait while AR services are installed...", string.Empty);
                    break;
                case ARGateState.PermissionRequired:
                    SetView(true, "Camera Access Needed",
                        "Light Wars AR needs camera access to ground virtual targets in your room.", "Grant Camera");
                    break;
                case ARGateState.PermissionDenied:
                    SetView(true, "Camera Permission Denied",
                        "Camera access was denied. Open Settings to enable Camera permission and return.", "Open Settings");
                    break;
                case ARGateState.Lost:
                    SetView(true, "Tracking Lost",
                        $"Move your phone slowly to re-acquire tracking. {evt.Reason}", "Retry");
                    break;
                case ARGateState.Ready:
                case ARGateState.Tracking:
                default:
                    SetView(false, string.Empty, string.Empty, string.Empty);
                    break;
            }
        }

        public void TriggerPrimaryAction() => OnPrimaryActionRequested?.Invoke();

        private void SetView(bool visible, string title, string message, string actionLabel)
        {
            IsVisible = visible;
            ActiveTitle = title;
            ActiveMessage = message;
            PrimaryActionLabel = actionLabel;
        }
    }
}
