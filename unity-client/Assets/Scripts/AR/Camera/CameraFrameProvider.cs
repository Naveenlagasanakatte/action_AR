using System;
using System.Diagnostics;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LightWars.AR.Camera
{
    /// <summary>
    /// Acquires downscaled XRCpuImage asynchronously (320x320 or 416x416, default 15 Hz),
    /// pairs pixels with same-frame Pose + Intrinsics + TimestampNs, and writes into FrameRingBuffer
    /// with zero per-frame managed allocations.
    /// </summary>
    public sealed class CameraFrameProvider : MonoBehaviour
    {
        public static readonly ProfilerMarker AcquireMarker = new ProfilerMarker("LightWars.Camera.Acquire");
        public static readonly ProfilerMarker ConvertMarker = new ProfilerMarker("LightWars.Camera.Convert");
        public static readonly ProfilerMarker DownscaleMarker = new ProfilerMarker("LightWars.Camera.Downscale");
        public static readonly ProfilerMarker RingWriteMarker = new ProfilerMarker("LightWars.Camera.RingWrite");

        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private CameraFrameConfig config;

        private FrameRingBuffer _ringBuffer;
        private XRCpuImage.AsyncConversion? _activeConversion;
        private CapturedFrame _pendingMeta;
        private double _lastCaptureTimeSec = -10.0;
        private long _frameCounter;
        private bool _isPaused;

        public FrameRingBuffer RingBuffer => _ringBuffer;
        public float LastAcquireMs { get; private set; }
        public float LastConvertMs { get; private set; }

        private void Awake()
        {
            int size = config != null ? config.TargetSizePx : 320;
            int capacity = config != null ? config.RingCapacity : 4;
            int bytes = size * size * 3; // RGB24
            _ringBuffer = new FrameRingBuffer(capacity, bytes);
        }

        private void OnEnable()
        {
            if (cameraManager != null)
            {
                cameraManager.frameReceived += OnCameraFrameReceived;
            }
        }

        private void OnDisable()
        {
            if (cameraManager != null)
            {
                cameraManager.frameReceived -= OnCameraFrameReceived;
            }
            DisposeActiveConversion();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            _isPaused = pauseStatus;
            if (pauseStatus)
            {
                DisposeActiveConversion();
            }
        }

        private void OnDestroy()
        {
            DisposeActiveConversion();
            _ringBuffer?.Dispose();
            _ringBuffer = null;
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs args)
        {
            if (_isPaused || _ringBuffer == null || cameraManager == null) return;

            PollActiveConversion();

            // Do not overlap async conversions
            if (_activeConversion.HasValue) return;

            float rate = config != null ? config.CaptureRateHz : 15f;
            double now = Time.realtimeSinceStartupAsDouble;
            if ((now - _lastCaptureTimeSec) < (1.0 / rate)) return;

            long acqStart = Stopwatch.GetTimestamp();
            XRCpuImage cpuImage = default;
            bool acquired = false;

            using (AcquireMarker.Auto())
            {
                acquired = cameraManager.TryAcquireLatestCpuImage(out cpuImage);
            }

            LastAcquireMs = (float)((Stopwatch.GetTimestamp() - acqStart) * 1000.0 / Stopwatch.Frequency);
            if (!acquired) return;

            try
            {
                _lastCaptureTimeSec = now;
                int targetSize = config != null ? config.TargetSizePx : 320;
                TextureFormat format = config != null ? config.PixelFormat : TextureFormat.RGB24;

                Transform camTf = cameraManager.transform;
                Pose pose = new Pose(camTf.position, camTf.rotation);
                cameraManager.TryGetIntrinsics(out XRCameraIntrinsics intrinsics);
                long timestampNs = args.timestampNs ?? (long)(now * 1_000_000_000.0);

                RectInt cropRect = ComputeSquareCenterCrop(cpuImage.width, cpuImage.height);
                _pendingMeta = new CapturedFrame(
                    -1,
                    targetSize,
                    targetSize,
                    pose,
                    intrinsics,
                    timestampNs,
                    ++_frameCounter,
                    Screen.orientation,
                    cpuImage.width,
                    cpuImage.height,
                    cropRect,
                    isMirrored: true);

                var convParams = new XRCpuImage.ConversionParams
                {
                    inputRect = cropRect,
                    outputDimensions = new Vector2Int(targetSize, targetSize),
                    outputFormat = format,
                    transformation = XRCpuImage.Transformation.MirrorY
                };

                using (ConvertMarker.Auto())
                {
                    _activeConversion = cpuImage.ConvertAsync(convParams);
                }
            }
            catch
            {
                DisposeActiveConversion();
            }
            finally
            {
                cpuImage.Dispose();
            }
        }

        private void PollActiveConversion()
        {
            if (!_activeConversion.HasValue) return;

            XRCpuImage.AsyncConversion conv = _activeConversion.Value;
            if (!conv.status.IsDone()) return;

            long convStart = Stopwatch.GetTimestamp();
            try
            {
                if (conv.status == XRCpuImage.AsyncConversionStatus.Ready)
                {
                    NativeArray<byte> data = conv.GetData<byte>();
                    using (RingWriteMarker.Auto())
                    {
                        _ringBuffer.Write(data, in _pendingMeta);
                    }
                }
            }
            finally
            {
                conv.Dispose();
                _activeConversion = null;
                LastConvertMs = (float)((Stopwatch.GetTimestamp() - convStart) * 1000.0 / Stopwatch.Frequency);
            }
        }

        private void DisposeActiveConversion()
        {
            if (_activeConversion.HasValue)
            {
                _activeConversion.Value.Dispose();
                _activeConversion = null;
            }
        }

        private static RectInt ComputeSquareCenterCrop(int width, int height)
        {
            int size = Mathf.Min(width, height);
            return new RectInt((width - size) / 2, (height - size) / 2, size, size);
        }
    }
}
