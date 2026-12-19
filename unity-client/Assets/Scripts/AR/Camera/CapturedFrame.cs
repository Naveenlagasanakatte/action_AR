using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace LightWars.AR.Camera
{
    /// <summary>
    /// Metadata + slot reference for a single downscaled camera frame.
    /// Pose and TimestampNs are captured on the main thread at acquisition time
    /// so they belong to the exact same frame as the pixels.
    /// </summary>
    public readonly struct CapturedFrame
    {
        public readonly int SlotIndex;
        public readonly int Width;
        public readonly int Height;
        public readonly int SourceWidth;
        public readonly int SourceHeight;
        public readonly RectInt CropRect;
        public readonly bool IsMirrored;
        public readonly Pose CameraPose;
        public readonly XRCameraIntrinsics Intrinsics;
        public readonly long TimestampNs;
        public readonly long FrameIndex;
        public readonly ScreenOrientation Orientation;

        public CapturedFrame(
            int slotIndex,
            int width,
            int height,
            Pose cameraPose,
            XRCameraIntrinsics intrinsics,
            long timestampNs,
            long frameIndex,
            ScreenOrientation orientation,
            int sourceWidth = 0,
            int sourceHeight = 0,
            RectInt cropRect = default,
            bool isMirrored = false)
        {
            SlotIndex = slotIndex;
            Width = width;
            Height = height;
            SourceWidth = sourceWidth > 0 ? sourceWidth : width;
            SourceHeight = sourceHeight > 0 ? sourceHeight : height;
            CropRect = cropRect.width > 0 ? cropRect : new RectInt(0, 0, SourceWidth, SourceHeight);
            IsMirrored = isMirrored;
            CameraPose = cameraPose;
            Intrinsics = intrinsics;
            TimestampNs = timestampNs;
            FrameIndex = frameIndex;
            Orientation = orientation;
        }
    }
}
