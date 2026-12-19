using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>Used when no model asset is configured; reports Unavailable so the game still runs cleanly.</summary>
    public sealed class NullPersonDetector : IPersonDetector
    {
        public DetectorState State => DetectorState.Unavailable;
        public DetectorStats Stats => new DetectorStats { ActiveBackend = "Null" };
        public void Initialize() { }
        public bool TrySubmit(long frameIndex, long timestampNs, Pose cameraPose, CameraIntrinsicsData intrinsics,
            byte[] rgb24, int width, int height, int sourceWidth, int sourceHeight, RectInt cropRect,
            ScreenOrientation orientation, bool isMirrored) => false;
        public bool TryGetLatest(DetectionSet target) => false;
        public void Dispose() { }
    }

    /// <summary>Scripted detector for EditMode tests and the non-AR Vision Range sandbox.</summary>
    public sealed class FakePersonDetector : IPersonDetector
    {
        private readonly DetectionSet _latest = new DetectionSet();
        private bool _hasData;
        private DetectorStats _stats = new DetectorStats { ActiveBackend = "Fake" };

        public DetectorState State { get; set; } = DetectorState.Ready;
        public DetectorStats Stats => _stats;

        public void Initialize() => State = DetectorState.Ready;

        public void SetScriptedDetections(long frameIndex, long timestampNs, Pose cameraPose, params PersonDetection[] detections)
        {
            _latest.FrameIndex = frameIndex;
            _latest.TimestampNs = timestampNs;
            _latest.CameraPose = cameraPose;
            _latest.Intrinsics = new CameraIntrinsicsData(new Vector2(300f, 300f), new Vector2(160f, 160f), new Vector2Int(320, 320));
            _latest.SourceWidth = 320;
            _latest.SourceHeight = 320;
            _latest.CropRect = new RectInt(0, 0, 320, 320);
            _latest.Orientation = ScreenOrientation.LandscapeLeft;
            _latest.IsMirrored = false;

            int count = detections != null ? Mathf.Min(detections.Length, DetectionSet.MaxDetections) : 0;
            _latest.Count = count;
            for (int i = 0; i < count; i++)
            {
                _latest.Detections[i] = detections[i];
            }
            _hasData = true;
        }

        public bool TrySubmit(long frameIndex, long timestampNs, Pose cameraPose, CameraIntrinsicsData intrinsics,
            byte[] rgb24, int width, int height, int sourceWidth, int sourceHeight, RectInt cropRect,
            ScreenOrientation orientation, bool isMirrored)
        {
            _stats.FramesSubmitted++;
            return State == DetectorState.Ready;
        }

        public bool TryGetLatest(DetectionSet target)
        {
            if (!_hasData || target == null) return false;
            target.FrameIndex = _latest.FrameIndex;
            target.TimestampNs = _latest.TimestampNs;
            target.CameraPose = _latest.CameraPose;
            target.Intrinsics = _latest.Intrinsics;
            target.SourceWidth = _latest.SourceWidth;
            target.SourceHeight = _latest.SourceHeight;
            target.CropRect = _latest.CropRect;
            target.Orientation = _latest.Orientation;
            target.IsMirrored = _latest.IsMirrored;
            target.Count = _latest.Count;
            for (int i = 0; i < _latest.Count; i++) target.Detections[i] = _latest.Detections[i];
            return true;
        }

        public void Dispose() { }
    }
}
