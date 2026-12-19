using System;
using LightWars.AR.Permissions;
using LightWars.Core;
using UnityEngine.XR.ARFoundation;

namespace LightWars.AR.Session
{
    public enum ARAvailability
    {
        Unknown = 0,
        Unsupported = 1,
        NeedsInstall = 2,
        Ready = 3
    }

    public interface IARSessionProvider
    {
        ARAvailability Availability { get; }
        ARSessionState SessionState { get; }
        string NotTrackingReasonText { get; }
        void CheckAvailability(Action<ARAvailability> onCompleted);
        void Install(Action<bool> onCompleted);
        void SetSessionEnabled(bool enabled);
    }

    /// <summary>
    /// Deterministic state machine gating ARSession startup behind device support,
    /// ARCore installation, and explicit CAMERA runtime permission.
    /// </summary>
    public sealed class ARSessionGate
    {
        private readonly IARSessionProvider _arProvider;
        private readonly ICameraPermissionProvider _permissionProvider;
        private readonly EventBus _eventBus;

        public ARGateState CurrentState { get; private set; } = ARGateState.CheckingSupport;
        public PermissionState CurrentPermission { get; private set; } = PermissionState.Unknown;

        public ARSessionGate(
            IARSessionProvider arProvider,
            ICameraPermissionProvider permissionProvider,
            EventBus eventBus)
        {
            _arProvider = arProvider ?? throw new ArgumentNullException(nameof(arProvider));
            _permissionProvider = permissionProvider ?? throw new ArgumentNullException(nameof(permissionProvider));
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        }

        public void Begin()
        {
            _arProvider.SetSessionEnabled(false);
            Transition(ARGateState.CheckingSupport, string.Empty);

            _arProvider.CheckAvailability(avail =>
            {
                switch (avail)
                {
                    case ARAvailability.Unsupported:
                        Transition(ARGateState.Unsupported, "AR is not supported on this device.");
                        break;
                    case ARAvailability.NeedsInstall:
                        Transition(ARGateState.NeedsInstall, "ARCore update/install required.");
                        break;
                    case ARAvailability.Ready:
                        EvaluatePermissionAndStart();
                        break;
                    default:
                        Transition(ARGateState.Unsupported, "Unable to determine AR availability.");
                        break;
                }
            });
        }

        public void RequestInstall()
        {
            if (CurrentState != ARGateState.NeedsInstall) return;
            Transition(ARGateState.Installing, "Installing AR services...");
            _arProvider.Install(success =>
            {
                if (success)
                {
                    EvaluatePermissionAndStart();
                }
                else
                {
                    Transition(ARGateState.NeedsInstall, "AR installation failed or was cancelled.");
                }
            });
        }

        public void RequestCameraPermission()
        {
            _permissionProvider.RequestCameraPermission(state =>
            {
                CurrentPermission = state;
                if (state == PermissionState.Granted)
                {
                    _arProvider.SetSessionEnabled(true);
                    Transition(ARGateState.Ready, string.Empty);
                }
                else
                {
                    _arProvider.SetSessionEnabled(false);
                    Transition(ARGateState.PermissionDenied, "Camera permission denied.");
                }
            });
        }

        public void OpenSettings() => _permissionProvider.OpenAppSettings();

        public void Retry() => Begin();

        public void OnAppResumed()
        {
            if (CurrentState == ARGateState.PermissionDenied || CurrentState == ARGateState.PermissionRequired)
            {
                EvaluatePermissionAndStart();
            }
        }

        public void UpdateTracking()
        {
            if (CurrentState != ARGateState.Ready && CurrentState != ARGateState.Tracking && CurrentState != ARGateState.Lost)
            {
                return;
            }

            ARSessionState s = _arProvider.SessionState;
            if (s == ARSessionState.SessionTracking)
            {
                Transition(ARGateState.Tracking, string.Empty);
            }
            else if (CurrentState == ARGateState.Tracking)
            {
                Transition(ARGateState.Lost, _arProvider.NotTrackingReasonText);
            }
        }

        private void EvaluatePermissionAndStart()
        {
            CurrentPermission = _permissionProvider.GetCameraPermissionState();
            if (CurrentPermission == PermissionState.Granted)
            {
                _arProvider.SetSessionEnabled(true);
                Transition(ARGateState.Ready, string.Empty);
            }
            else if (CurrentPermission == PermissionState.Denied || CurrentPermission == PermissionState.DeniedPermanently)
            {
                _arProvider.SetSessionEnabled(false);
                Transition(ARGateState.PermissionDenied, "Camera permission is required for AR.");
            }
            else
            {
                _arProvider.SetSessionEnabled(false);
                Transition(ARGateState.PermissionRequired, "Camera permission required.");
                RequestCameraPermission();
            }
        }

        private void Transition(ARGateState next, string reason)
        {
            if (CurrentState == next && string.IsNullOrEmpty(reason)) return;
            CurrentState = next;
            _eventBus.Publish(new ARSessionGateStateChangedEvent(next, CurrentPermission, reason));
        }
    }
}
