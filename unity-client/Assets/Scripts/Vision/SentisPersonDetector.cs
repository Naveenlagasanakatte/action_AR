using System;
using System.Collections;
using System.Diagnostics;
using LightWars.Core;
using Unity.Sentis;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>
    /// Unity Sentis 2.1.2 person detector: GPUCompute (if compute shaders supported) or CPU backend,
    /// ScheduleIterable with per-frame ms budget, reused input tensor, async ReadbackRequest,
    /// loading-screen warm-up, and Faulted retry (max 3) -> Unavailable.
    /// </summary>
    public sealed class SentisPersonDetector : IPersonDetector, IVisionRateControl
    {
        private readonly DetectorModelConfig _config;
        private readonly VisionSettings _settings;
        private readonly object _lock = new object();

        private Model _model;
        private Worker _worker;
        private Tensor<float> _inputTensor;
        private float[] _inputBuffer;
        private float[] _outputReadbackBuffer;
        private IEnumerator _scheduleIter;
        private Tensor<float> _pendingOutput;
        private bool _inFlight;
        private double _lastSubmitSec = -10.0;
        private float _rateHz = 15f;
        private float _budgetMs = 3.0f;
        private int _retryCount;

        private readonly DetectionSet _latest = new DetectionSet();
        private readonly DetectionSet _staging = new DetectionSet();
        private readonly VisionPostprocessor.RawBox[] _scratch = new VisionPostprocessor.RawBox[256];
        private bool _hasResult;
        private DetectorStats _stats;

        public DetectorState State { get; private set; } = DetectorState.Uninitialized;
        public DetectorStats Stats => _stats;

        public SentisPersonDetector(DetectorModelConfig config, VisionSettings settings)
        {
            _config = config;
            _settings = settings;
            _rateHz = settings != null ? settings.highTierHz : 15f;
            _budgetMs = settings != null ? settings.inferenceBudgetMsPerFrame : 3.0f;
        }

        public void SetRateHz(float hz) => _rateHz = Mathf.Clamp(hz, 1f, 30f);
        public void SetBudgetMsPerFrame(float budgetMs) => _budgetMs = Mathf.Clamp(budgetMs, 0.5f, 10f);

        public void Initialize()
        {
            if (_config == null || _config.modelAsset == null)
            {
                State = DetectorState.Unavailable;
                _stats.ActiveBackend = "None";
                return;
            }

            try
            {
                State = DetectorState.WarmingUp;
                _model = ModelLoader.Load(_config.modelAsset);
                BackendType backend = SystemInfo.supportsComputeShaders ? BackendType.GPUCompute : BackendType.CPU;
                _stats.ActiveBackend = backend.ToString();
                _worker = new Worker(_model, backend);

                int s = _config.inputSize;
                _inputBuffer = new float[3 * s * s];
                _inputTensor = new Tensor<float>(new TensorShape(1, 3, s, s));

                // Warm-up dummy inferences during loading screen
                int runs = _settings != null ? _settings.warmupRuns : 5;
                float[] warmupMs = new float[runs];
                for (int i = 0; i < runs; i++)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    _worker.Schedule(_inputTensor);
                    using Tensor<float> outT = _worker.PeekOutput() as Tensor<float>;
                    outT?.ReadbackAndClone()?.Dispose();
                    warmupMs[i] = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
                }
                Array.Sort(warmupMs);
                _stats.MedianWarmupMs = runs > 0 ? warmupMs[runs / 2] : 0f;
                State = DetectorState.Ready;
            }
            catch (Exception ex)
            {
                Log.Warning("Sentis", $"Init failed: {ex.Message}");
                HandleFault();
            }
        }

        public bool TrySubmit(
            long frameIndex, long timestampNs, Pose cameraPose, CameraIntrinsicsData intrinsics,
            byte[] rgb24, int width, int height, int sourceWidth, int sourceHeight,
            RectInt cropRect, ScreenOrientation orientation, bool isMirrored)
        {
            _stats.FramesSubmitted++;
            if (State != DetectorState.Ready || _inFlight || rgb24 == null)
            {
                if (_inFlight) _stats.FramesDroppedBusy++;
                return false;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            if ((now - _lastSubmitSec) < (1.0 / _rateHz)) return false;
            _lastSubmitSec = now;

            // Fill reused input tensor (NCHW)
            int s = _config.inputSize;
            int plane = s * s;
            for (int i = 0; i < plane; i++)
            {
                int src = i * 3;
                float r = (rgb24[src] - _config.mean.x) / _config.std.x;
                float g = (rgb24[src + 1] - _config.mean.y) / _config.std.y;
                float b = (rgb24[src + 2] - _config.mean.z) / _config.std.z;
                _inputBuffer[i] = _config.bgrOrder ? b : r;
                _inputBuffer[plane + i] = g;
                _inputBuffer[2 * plane + i] = _config.bgrOrder ? r : b;
            }
            _inputTensor.Upload(_inputBuffer);

            _staging.FrameIndex = frameIndex;
            _staging.TimestampNs = timestampNs;
            _staging.CameraPose = cameraPose;
            _staging.Intrinsics = intrinsics;
            _staging.SourceWidth = sourceWidth;
            _staging.SourceHeight = sourceHeight;
            _staging.CropRect = cropRect;
            _staging.Orientation = orientation;
            _staging.IsMirrored = isMirrored;

            _scheduleIter = _worker.ScheduleIterable(_inputTensor);
            _inFlight = true;
            return true;
        }

        public void StepFrame()
        {
            if (!_inFlight || State != DetectorState.Ready) return;
            try
            {
                if (_scheduleIter != null)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    while (_scheduleIter.MoveNext())
                    {
                        double elapsed = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                        if (elapsed >= _budgetMs) return;
                    }
                    _scheduleIter = null;
                    _pendingOutput = _worker.PeekOutput() as Tensor<float>;
                    _pendingOutput?.ReadbackRequest();
                    return;
                }

                if (_pendingOutput != null && _pendingOutput.IsReadbackRequestDone())
                {
                    _outputReadbackBuffer = _pendingOutput.DownloadToArray();
                    int n = _pendingOutput.shape.length > 1 ? _pendingOutput.shape[1] : 0;
                    int stride = _pendingOutput.shape.length > 2 ? _pendingOutput.shape[2] : 6;
                    int count = VisionPostprocessor.DecodeAndFilter(
                        _outputReadbackBuffer, n, stride, _config.outputLayout, _config.personClassIndex,
                        _config.inputSize, _config.scoreThreshold, _config.nmsIouThreshold, _scratch, _staging.Detections);

                    lock (_lock)
                    {
                        _staging.Count = count;
                        CopyDetectionSet(_staging, _latest);
                        _hasResult = true;
                    }
                    _stats.InferenceCount++;
                    _pendingOutput = null;
                    _inFlight = false;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("Sentis", $"Inference fault: {ex.Message}");
                _inFlight = false;
                HandleFault();
            }
        }

        public bool TryGetLatest(DetectionSet target)
        {
            lock (_lock)
            {
                if (!_hasResult || target == null) return false;
                CopyDetectionSet(_latest, target);
                return true;
            }
        }

        private void HandleFault()
        {
            _retryCount++;
            State = _retryCount >= 3 ? DetectorState.Unavailable : DetectorState.Faulted;
        }

        private static void CopyDetectionSet(DetectionSet src, DetectionSet dst)
        {
            dst.FrameIndex = src.FrameIndex;
            dst.TimestampNs = src.TimestampNs;
            dst.CameraPose = src.CameraPose;
            dst.Intrinsics = src.Intrinsics;
            dst.SourceWidth = src.SourceWidth;
            dst.SourceHeight = src.SourceHeight;
            dst.CropRect = src.CropRect;
            dst.Orientation = src.Orientation;
            dst.IsMirrored = src.IsMirrored;
            dst.Count = src.Count;
            for (int i = 0; i < src.Count; i++) dst.Detections[i] = src.Detections[i];
        }

        public void Dispose()
        {
            _inFlight = false;
            _scheduleIter = null;
            _inputTensor?.Dispose();
            _worker?.Dispose();
        }
    }
}
