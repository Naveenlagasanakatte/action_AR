using System;

namespace LightWars.Core
{
    /// <summary>
    /// Zero-allocation ring buffer computing p50/p95/p99 over 3s (~180 samples) and 30s (~1800 samples)
    /// plus bottleneck classification (CPU-main / render-thread / GPU / unknown).
    /// </summary>
    public sealed class FrameStatsWindow : IFrameStatsSource
    {
        private readonly float[] _ring30s;
        private readonly float[] _scratch3s;
        private readonly float[] _scratch30s;
        private int _head;
        private int _count;

        public float P95FrameMs3s { get; private set; }
        public float P95FrameMs30s { get; private set; }
        public float P50FrameMs3s { get; private set; }
        public float P99FrameMs3s { get; private set; }
        public BottleneckKind LastBottleneck { get; private set; }

        public FrameStatsWindow(int capacity30s = 1800, int window3s = 180)
        {
            int cap = Math.Max(16, capacity30s);
            int w3 = Math.Clamp(window3s, 8, cap);
            _ring30s = new float[cap];
            _scratch30s = new float[cap];
            _scratch3s = new float[w3];
        }

        [HotPath]
        public void RecordFrame(float frameMs, float mainMs = 0f, float renderMs = 0f, float gpuMs = 0f)
        {
            _ring30s[_head] = frameMs;
            _head = (_head + 1) % _ring30s.Length;
            if (_count < _ring30s.Length) _count++;

            LastBottleneck = ClassifyBottleneck(mainMs, renderMs, gpuMs);
        }

        public void ComputePercentiles()
        {
            if (_count == 0) return;

            int n3 = Math.Min(_count, _scratch3s.Length);
            for (int i = 0; i < n3; i++)
            {
                int idx = (_head - 1 - i + _ring30s.Length) % _ring30s.Length;
                _scratch3s[i] = _ring30s[idx];
            }
            Array.Sort(_scratch3s, 0, n3);
            P50FrameMs3s = _scratch3s[(int)(0.50f * (n3 - 1))];
            P95FrameMs3s = _scratch3s[(int)(0.95f * (n3 - 1))];
            P99FrameMs3s = _scratch3s[(int)(0.99f * (n3 - 1))];

            for (int i = 0; i < _count; i++) _scratch30s[i] = _ring30s[i];
            Array.Sort(_scratch30s, 0, _count);
            P95FrameMs30s = _scratch30s[(int)(0.95f * (_count - 1))];
        }

        public static BottleneckKind ClassifyBottleneck(float mainMs, float renderMs, float gpuMs)
        {
            if (mainMs <= 0f && renderMs <= 0f && gpuMs <= 0f) return BottleneckKind.Unknown;
            if (gpuMs >= mainMs && gpuMs >= renderMs) return BottleneckKind.Gpu;
            if (renderMs >= mainMs) return BottleneckKind.RenderThread;
            return BottleneckKind.CpuMain;
        }
    }
}
