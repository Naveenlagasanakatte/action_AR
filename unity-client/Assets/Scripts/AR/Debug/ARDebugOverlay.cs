using System.Text;
using LightWars.AR.Camera;
using LightWars.AR.Lighting;
using LightWars.AR.Realism;
using LightWars.AR.Session;
using LightWars.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace LightWars.AR.DebugTools
{
    /// <summary>
    /// Development-only AR diagnostics overlay (triple-tap or dev button).
    /// Uses a preallocated StringBuilder and cached Texture2D for zero per-frame managed allocations.
    /// </summary>
    public sealed class ARDebugOverlay : MonoBehaviour
    {
        [SerializeField] private CameraFrameProvider frameProvider;
        [SerializeField] private LightMonitor lightMonitor;
        [SerializeField] private AROcclusionController occlusionController;
        [SerializeField] private bool showThumbnail = true;

        public void ToggleDepthDebugView()
        {
            if (occlusionController != null) occlusionController.DepthDebugView = !occlusionController.DepthDebugView;
        }

        private bool _visible;
        private float _smoothedFps = 60f;
        private float _lastTapTime;
        private int _tapCount;

        private readonly StringBuilder _sb = new StringBuilder(512);
        private string _cachedText = string.Empty;
        private Texture2D _thumbnailTex;
        private DeviceCapabilities _capabilities;

        public bool IsVisible => _visible;

        public void Toggle() => _visible = !_visible;

        private void Awake()
        {
#if !(DEVELOPMENT_BUILD || UNITY_EDITOR)
            enabled = false;
#endif
            Bootstrap.Services?.TryGet(out _capabilities);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 1e-5f)
            {
                float instFps = 1f / dt;
                _smoothedFps = _smoothedFps + 0.1f * (instFps - _smoothedFps);
            }

            if (Input.touchCount == 1 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                RegisterTap();
            }

            if (!_visible) return;
            RefreshThumbnail();
        }

        private void RegisterTap()
        {
            float now = Time.unscaledTime;
            if (now - _lastTapTime > 0.45f) _tapCount = 0;
            _tapCount++;
            _lastTapTime = now;
            if (_tapCount >= 3)
            {
                _tapCount = 0;
                Toggle();
            }
        }

        private void RefreshThumbnail()
        {
            if (!showThumbnail || frameProvider == null || frameProvider.RingBuffer == null) return;
            if (!frameProvider.RingBuffer.TryGetLatest(out CapturedFrame frame, out NativeArray<byte> pixels)) return;

            if (_thumbnailTex == null || _thumbnailTex.width != frame.Width || _thumbnailTex.height != frame.Height)
            {
                _thumbnailTex = new Texture2D(frame.Width, frame.Height, TextureFormat.RGB24, false);
            }

            _thumbnailTex.LoadRawTextureData(pixels);
            _thumbnailTex.Apply(false, false);
        }

        private void OnGUI()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (!_visible) return;

            _sb.Clear();
            _sb.Append("FPS: ").Append(_smoothedFps.ToString("F1")).Append('\n');

            if (frameProvider != null)
            {
                _sb.Append("Acquire: ").Append(frameProvider.LastAcquireMs.ToString("F2")).Append(" ms | ");
                _sb.Append("Convert: ").Append(frameProvider.LastConvertMs.ToString("F2")).Append(" ms\n");
                if (frameProvider.RingBuffer != null)
                {
                    _sb.Append("Ring: ").Append(frameProvider.RingBuffer.Count).Append('/')
                       .Append(frameProvider.RingBuffer.Capacity)
                       .Append(" | Drops: ").Append(frameProvider.RingBuffer.TotalDrops).Append('\n');
                }
            }

            _sb.Append("AR: ").Append(ARSession.state).Append(" (").Append(ARSession.notTrackingReason).Append(")\n");

            if (lightMonitor != null)
            {
                _sb.Append("Light: ").Append(lightMonitor.CurrentNormalizedBrightness.ToString("F2"))
                   .Append(lightMonitor.IsLowLight ? " [LOW LIGHT]\n" : " [OK]\n");
            }

            if (_capabilities != null)
            {
                _sb.Append("Depth: ").Append(_capabilities.IsDepthSupported)
                   .Append(" | Planes: ").Append(_capabilities.IsPlaneDetectionSupported).Append('\n');
            }
            if (occlusionController != null)
            {
                _sb.Append("Occ: ").Append(occlusionController.UsingDepthOcclusion ? "EnvDepth" : "PlaneFallback")
                   .Append(occlusionController.DepthDebugView ? " [DEPTH DBG]" : "").Append('\n');
            }
            _sb.Append("Thermal: Nominal (placeholder)");

            _cachedText = _sb.ToString();
            GUI.Box(new Rect(12, 12, 360, 175), _cachedText);

            if (showThumbnail && _thumbnailTex != null)
            {
                GUI.DrawTexture(new Rect(12, 195, 112, 112), _thumbnailTex);
            }
#endif
        }

        private void OnDestroy()
        {
            if (_thumbnailTex != null)
            {
                Destroy(_thumbnailTex);
                _thumbnailTex = null;
            }
        }
    }
}
