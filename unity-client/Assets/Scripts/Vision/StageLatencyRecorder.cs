using System;
using System.IO;
using System.Text;
using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Vision
{
    public enum VisionStage
    {
        Preprocess = 0,
        Schedule = 1,
        InferenceWall = 2,
        Readback = 3,
        Postprocess = 4,
        FrameToResult = 5,
        AgeAtFire = 6,
        Resolve = 7
    }

    /// <summary>
    /// 600-sample ring buffer per stage computing p50/p95/p99 latencies and optional dev-only CSV export.
    /// </summary>
    public sealed class StageLatencyRecorder
    {
        public const int WindowSize = 600;
        public static readonly ProfilerMarker PreprocessMarker = new ProfilerMarker("LightWars.Vision.Preprocess");
        public static readonly ProfilerMarker ScheduleMarker = new ProfilerMarker("LightWars.Vision.Schedule");
        public static readonly ProfilerMarker PostprocessMarker = new ProfilerMarker("LightWars.Vision.Postprocess");

        private readonly float[,] _samples = new float[8, WindowSize];
        private readonly int[] _counts = new int[8];
        private readonly int[] _heads = new int[8];
        private readonly float[] _sortScratch = new float[WindowSize];

        public void Record(VisionStage stage, float ms)
        {
            int s = (int)stage;
            int idx = _heads[s];
            _samples[s, idx] = ms;
            _heads[s] = (idx + 1) % WindowSize;
            if (_counts[s] < WindowSize) _counts[s]++;
        }

        public void GetPercentiles(VisionStage stage, out float p50, out float p95, out float p99)
        {
            int s = (int)stage;
            int count = _counts[s];
            if (count == 0)
            {
                p50 = p95 = p99 = 0f;
                return;
            }

            for (int i = 0; i < count; i++) _sortScratch[i] = _samples[s, i];
            Array.Sort(_sortScratch, 0, count);

            p50 = _sortScratch[Mathf.Clamp((int)(0.50f * (count - 1)), 0, count - 1)];
            p95 = _sortScratch[Mathf.Clamp((int)(0.95f * (count - 1)), 0, count - 1)];
            p99 = _sortScratch[Mathf.Clamp((int)(0.99f * (count - 1)), 0, count - 1)];
        }

        public static void AppendShotCsvDevOnly(in HitResult res)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            string path = Path.Combine(Application.persistentDataPath, "lightwars_vision_shots.csv");
            bool writeHeader = !File.Exists(path);
            var sb = new StringBuilder(128);
            if (writeHeader) sb.AppendLine("hit,reason,zone,confidence,distance,ageMs,depthSource");
            sb.Append(res.Hit).Append(',')
              .Append(res.MissReason).Append(',')
              .Append(res.Zone).Append(',')
              .Append(res.Confidence.ToString("F3")).Append(',')
              .Append(res.Distance.ToString("F2")).Append(',')
              .Append(res.DetectionAgeMs.ToString("F1")).Append(',')
              .Append(res.DepthSource).AppendLine();
            File.AppendAllText(path, sb.ToString());
#endif
        }
    }
}
