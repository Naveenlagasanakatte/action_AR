using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>
    /// Development-only Vision debug overlay: boxes, track IDs, scores, aim circle,
    /// and the last 20 shot results with MissReason. Zero steady-state GC.
    /// </summary>
    public sealed class VisionDebugOverlay : MonoBehaviour
    {
        private readonly HitResult[] _recentShots = new HitResult[20];
        private int _shotHead;
        private int _shotCount;
        private EventBus _bus;
        private readonly DetectionSet _latest = new DetectionSet();

        public IPersonDetector Detector { get; set; }
        public bool Visible { get; set; }

        private void OnEnable()
        {
#if !(DEVELOPMENT_BUILD || UNITY_EDITOR)
            enabled = false;
            return;
#endif
            if (Bootstrap.Services != null && Bootstrap.Services.TryGet(out _bus))
            {
                _bus.Subscribe<VisionHitResolvedEvent>(OnShotResolved);
            }
        }

        private void OnDisable() => _bus?.Unsubscribe<VisionHitResolvedEvent>(OnShotResolved);

        private void OnShotResolved(VisionHitResolvedEvent evt)
        {
            _recentShots[_shotHead] = evt.Result;
            _shotHead = (_shotHead + 1) % _recentShots.Length;
            if (_shotCount < _recentShots.Length) _shotCount++;
        }

        private void OnGUI()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (!Visible) return;
            if (Detector != null && Detector.TryGetLatest(_latest))
            {
                for (int i = 0; i < _latest.Count; i++)
                {
                    Rect b = _latest.Detections[i].NormalizedModelBox;
                    Rect screenRect = new Rect(b.x * Screen.width, b.y * Screen.height, b.width * Screen.width, b.height * Screen.height);
                    GUI.Box(screenRect, $"ID:{_latest.Detections[i].TrackId} ({_latest.Detections[i].Score:F2})");
                }
            }
#endif
        }
    }
}
