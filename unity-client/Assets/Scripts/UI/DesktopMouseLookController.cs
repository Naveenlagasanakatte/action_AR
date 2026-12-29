using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace LightWars.UI
{
    /// <summary>
    /// Isolated desktop mouse-look controller for Solo Sandbox testing in Editor/Desktop builds.
    /// No-ops on mobile platforms so touch aiming and AR tracking remain untouched.
    /// Stores canonical yaw/pitch angles to prevent rotation drift or double rotation.
    /// </summary>
    public sealed class DesktopMouseLookController : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float horizontalSensitivity = 0.15f;
        [SerializeField] private float verticalSensitivity = 0.15f;
        [SerializeField] private float minPitchDeg = -75f;
        [SerializeField] private float maxPitchDeg = 75f;
        [SerializeField] private bool lockCursorOnStart;

        private float _yawDeg;
        private float _pitchDeg;
        private bool _anglesInitialized;
        private bool _cursorLocked;

        public float YawDeg => _yawDeg;
        public float PitchDeg => _pitchDeg;
        public float HorizontalSensitivity
        {
            get => horizontalSensitivity;
            set => horizontalSensitivity = Mathf.Max(0f, value);
        }
        public float VerticalSensitivity
        {
            get => verticalSensitivity;
            set => verticalSensitivity = Mathf.Max(0f, value);
        }
        public float MinPitchDeg => minPitchDeg;
        public float MaxPitchDeg => maxPitchDeg;
        public bool IsCursorLocked => _cursorLocked;

        public void InitializeForTesting(Camera cam, float hSens = 0.15f, float vSens = 0.15f,
            float minPitch = -75f, float maxPitch = 75f)
        {
            targetCamera = cam;
            horizontalSensitivity = Mathf.Max(0f, hSens);
            verticalSensitivity = Mathf.Max(0f, vSens);
            minPitchDeg = Mathf.Min(minPitch, maxPitch);
            maxPitchDeg = Mathf.Max(minPitch, maxPitch);
            _anglesInitialized = false;
            SyncAnglesFromCamera();
        }

        private void Awake()
        {
            if (targetCamera == null) targetCamera = GetComponent<Camera>();
            if (targetCamera == null) targetCamera = Camera.main;
            SyncAnglesFromCamera();
        }

        private void Start()
        {
            if (!Application.isMobilePlatform && lockCursorOnStart)
            {
                LockCursor();
            }
        }

        private void OnDisable()
        {
            UnlockCursor();
        }

        private void OnDestroy()
        {
            UnlockCursor();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) UnlockCursor();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) UnlockCursor();
        }

        private void Update()
        {
            if (Application.isMobilePlatform || targetCamera == null) return;

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                UnlockCursor();
                return;
            }

            if (Mouse.current == null) return;

            if (!_cursorLocked)
            {
                if (Mouse.current.leftButton.wasPressedThisFrame && !IsPointerOverUi())
                {
                    LockCursor();
                }
                return;
            }

            Vector2 delta = Mouse.current.delta.ReadValue();
            if (delta.sqrMagnitude > 1e-6f)
            {
                ApplyLookDelta(delta);
            }
        }

        public void ApplyLookDelta(Vector2 mouseDelta)
        {
            if (targetCamera == null) return;
            if (!_anglesInitialized) SyncAnglesFromCamera();

            _yawDeg = Mathf.Repeat(_yawDeg + mouseDelta.x * horizontalSensitivity, 360f);
            _pitchDeg = Mathf.Clamp(_pitchDeg - mouseDelta.y * verticalSensitivity, minPitchDeg, maxPitchDeg);
            targetCamera.transform.rotation = Quaternion.Euler(_pitchDeg, _yawDeg, 0f);
        }

        public void LockCursor()
        {
            if (Application.isMobilePlatform) return;
            _cursorLocked = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void UnlockCursor()
        {
            _cursorLocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void SyncAnglesFromCamera()
        {
            if (targetCamera == null) return;
            Vector3 euler = targetCamera.transform.eulerAngles;
            _yawDeg = Mathf.Repeat(euler.y, 360f);
            float pitch = euler.x > 180f ? euler.x - 360f : euler.x;
            _pitchDeg = Mathf.Clamp(pitch, minPitchDeg, maxPitchDeg);
            _anglesInitialized = true;
        }

        private static bool IsPointerOverUi()
        {
            EventSystem es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }
    }
}
