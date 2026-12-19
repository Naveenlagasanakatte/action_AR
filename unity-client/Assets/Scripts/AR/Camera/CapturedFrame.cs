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
            ScreenOrientation orientation)
        {
            SlotIndex = slotIndex;
            Width = width;
            Height = height;
            CameraPose = cameraPose;
            Intrinsics = intrinsics;
            TimestampNs = timestampNs;
            FrameIndex = frameIndex;
            Orientation = orientation;
        }
    }
}
