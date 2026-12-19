using System;
using LightWars.Core;

namespace LightWars.AR.Safety
{
    /// <summary>
    /// Runtime AR safety guard monitoring tracking loss, low light, camera permission/interruption,
    /// thermal critical events, and app backgrounding. Publishes SafetyGuardStateChangedEvent
    /// and locks/unlocks local weapon input safely without claiming physical-environment perfection.
    /// </summary>
    public sealed class RuntimeSafetyGuard : IDisposable
    {
        private readonly EventBus _bus;
        private bool _trackingLost;
        private bool _lowLight;
        private bool _cameraDenied;
        private bool _cameraInterrupted;
        private bool _thermalCritical;
        private bool _appBackgrounded;

        public bool IsGameplayBlocked =>
            _trackingLost || _lowLight || _cameraDenied || _cameraInterrupted || _thermalCritical || _appBackgrounded;

        public SafetyBlockReason ActiveReason { get; private set; } = SafetyBlockReason.None;

        public RuntimeSafetyGuard(EventBus bus)
        {
            _bus = bus ?? throw new ArgumentNullException(nameof(bus));
            _bus.Subscribe<ARSessionGateStateChangedEvent>(OnArGateChanged);
            _bus.Subscribe<LowLightEvent>(OnLowLight);
            _bus.Subscribe<LightRestoredEvent>(OnLightRestored);
            _bus.Subscribe<HeatCriticalEvent>(OnHeatCritical);
        }

        public void Dispose()
        {
            _bus.Unsubscribe<ARSessionGateStateChangedEvent>(OnArGateChanged);
            _bus.Unsubscribe<LowLightEvent>(OnLowLight);
            _bus.Unsubscribe<LightRestoredEvent>(OnLightRestored);
            _bus.Unsubscribe<HeatCriticalEvent>(OnHeatCritical);
        }

        public void SetCameraInterrupted(bool interrupted)
        {
            _cameraInterrupted = interrupted;
            Reevaluate();
        }

        public void SetAppBackgrounded(bool backgrounded)
        {
            _appBackgrounded = backgrounded;
            Reevaluate();
        }

        public void ClearThermalBlock()
        {
            _thermalCritical = false;
            Reevaluate();
        }

        public void ConfirmResumeAfterInterruption()
        {
            _cameraInterrupted = false;
            _appBackgrounded = false;
            Reevaluate();
        }

        private void OnArGateChanged(ARSessionGateStateChangedEvent evt)
        {
            _cameraDenied = evt.Permission == PermissionState.Denied ||
                            evt.Permission == PermissionState.DeniedPermanently ||
                            evt.State == ARGateState.PermissionDenied;
            _trackingLost = evt.State == ARGateState.Lost;
            Reevaluate();
        }

        private void OnLowLight(LowLightEvent evt)
        {
            _lowLight = true;
            Reevaluate();
        }

        private void OnLightRestored(LightRestoredEvent evt)
        {
            _lowLight = false;
            Reevaluate();
        }

        private void OnHeatCritical(HeatCriticalEvent evt)
        {
            if (evt.ShouldPauseSolo)
            {
                _thermalCritical = true;
                Reevaluate();
            }
        }

        private void Reevaluate()
        {
            SafetyBlockReason reason = SafetyBlockReason.None;
            string key = string.Empty;

            if (_cameraDenied)
            {
                reason = SafetyBlockReason.CameraPermissionDenied;
                key = "guard.camera_denied";
            }
            else if (_cameraInterrupted)
            {
                reason = SafetyBlockReason.CameraInterrupted;
                key = "guard.camera_interrupted";
            }
            else if (_appBackgrounded)
            {
                reason = SafetyBlockReason.AppBackgrounded;
                key = "guard.app_backgrounded";
            }
            else if (_thermalCritical)
            {
                reason = SafetyBlockReason.ThermalCritical;
                key = "guard.thermal_critical";
            }
            else if (_trackingLost)
            {
                reason = SafetyBlockReason.TrackingLost;
                key = "guard.tracking_lost";
            }
            else if (_lowLight)
            {
                reason = SafetyBlockReason.LowLight;
                key = "guard.low_light";
            }

            ActiveReason = reason;
            bool blocked = reason != SafetyBlockReason.None;
            _bus.Publish(new SafetyGuardStateChangedEvent(blocked, reason, key));
            _bus.Publish(new MatchLockChangedEvent(blocked));
        }
    }
}
