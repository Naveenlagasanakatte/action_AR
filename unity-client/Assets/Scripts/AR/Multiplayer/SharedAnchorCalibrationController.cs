using LightWars.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace LightWars.AR
{
    public interface ICloudAnchorBackend
    {
        string Name { get; }
        bool IsSupported { get; }
        bool TryAcquireSharedOrigin(string roomCode, out Pose originPose, out string statusMessage);
    }

    /// <summary>
    /// Explicitly labelled development fallback.
    /// Uses the local device's initial AR origin pose as the shared frame.
    /// Independent AR devices do NOT share this coordinate frame automatically;
    /// real cross-device play requires ARCore Cloud Anchors / ARKit WorldMap / QR marker alignment.
    /// </summary>
    public sealed class HostOriginFallbackProvider : ICloudAnchorBackend
    {
        public string Name => "HostOriginFallback (Dev Only — Not Cross-Device Aligned)";
        public bool IsSupported => true;

        public bool TryAcquireSharedOrigin(string roomCode, out Pose originPose, out string statusMessage)
        {
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            Vector3 pos = cam != null ? new Vector3(cam.transform.position.x, 0f, cam.transform.position.z) : Vector3.zero;
            float yaw = cam != null ? cam.transform.eulerAngles.y : 0f;
            originPose = new Pose(pos, Quaternion.Euler(0f, yaw, 0f));
            statusMessage = "Development fallback active: local origin set. Cross-device alignment requires Cloud Anchor / QR calibration.";
            return true;
        }
    }

    /// <summary>
    /// Manages multiplayer AR readiness, camera permission, tracking quality, shared-anchor acquisition,
    /// drift monitoring, and recalibration.
    /// </summary>
    public sealed class SharedAnchorCalibrationController : MonoBehaviour, ISharedAnchorProvider
    {
        [SerializeField] private float driftWarningThresholdMeters = 0.35f;

        private EventBus _bus;
        private ICloudAnchorBackend _backend;
        private Pose _sharedOrigin = Pose.identity;
        private Vector3 _lastAnchorPos;
        private bool _hasAnchor;
        private string _activeRoomCode;

        public CalibrationState State { get; private set; } = CalibrationState.NotStarted;
        public bool IsFallbackMode { get; private set; } = true;
        public string ProviderName => _backend != null ? _backend.Name : "Unconfigured";
        public Pose SharedOriginPose => _sharedOrigin;
        public float EstimatedDriftMeters { get; private set; }

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            _backend = new HostOriginFallbackProvider();
            Bootstrap.Services?.Register<ISharedAnchorProvider>(this);
        }

        private void OnDestroy()
        {
            Bootstrap.Services?.Unregister<ISharedAnchorProvider>();
        }

        public void SetBackend(ICloudAnchorBackend backend, bool isFallback)
        {
            _backend = backend ?? new HostOriginFallbackProvider();
            IsFallbackMode = isFallback;
        }

        public void BeginCalibration(string roomCode)
        {
            _activeRoomCode = roomCode;
            SetState(CalibrationState.CheckingAR, 0f, "Checking AR session and camera permission...");

            if (ARSession.state == ARSessionState.Unsupported || ARSession.state == ARSessionState.NeedsInstall)
            {
                SetState(CalibrationState.Failed, 0f, $"AR unavailable ({ARSession.state}).");
                return;
            }

            SetState(CalibrationState.AcquiringAnchor, 0f, "Establishing shared spatial origin...");
            if (_backend.TryAcquireSharedOrigin(roomCode, out Pose origin, out string msg))
            {
                _sharedOrigin = origin;
                _lastAnchorPos = origin.position;
                _hasAnchor = true;
                SetState(CalibrationState.Calibrated, 0f, msg);
            }
            else
            {
                SetState(CalibrationState.Failed, 0f, msg);
            }
        }

        public void ResetCalibration()
        {
            _hasAnchor = false;
            _sharedOrigin = Pose.identity;
            EstimatedDriftMeters = 0f;
            SetState(CalibrationState.NotStarted, 0f, "Calibration reset.");
        }

        public void ReportAnchorDrift(float driftMeters)
        {
            EstimatedDriftMeters = Mathf.Max(0f, driftMeters);
            if (_hasAnchor && EstimatedDriftMeters >= driftWarningThresholdMeters && State == CalibrationState.Calibrated)
            {
                SetState(CalibrationState.DriftDetected, EstimatedDriftMeters,
                    $"Anchor drift {EstimatedDriftMeters:F2}m detected. Recalibration recommended.");
            }
        }

        public Vector3 WorldToShared(Vector3 arWorldPosition)
        {
            return Quaternion.Inverse(_sharedOrigin.rotation) * (arWorldPosition - _sharedOrigin.position);
        }

        public Vector3 SharedToWorld(Vector3 sharedPosition)
        {
            return _sharedOrigin.position + (_sharedOrigin.rotation * sharedPosition);
        }

        private void SetState(CalibrationState next, float drift, string message)
        {
            State = next;
            EstimatedDriftMeters = drift;
            _bus?.Publish(new CalibrationStateChangedEvent(next, IsFallbackMode, drift, message));
        }
    }
}
