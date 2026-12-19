using System.IO;
using System.Text;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat
{
    public sealed class VfxTierApplier : IQualityApplier
    {
        private readonly QualityTierService _tierService;
        public VfxTierApplier(QualityTierService tierService) { _tierService = tierService; }

        public void Apply(in QualitySettingsSnapshot settings)
        {
            _tierService?.SetTier(settings.VfxTier);
        }
    }

    public sealed class ShaderWarmupService : MonoBehaviour
    {
        [SerializeField] private ShaderVariantCollection variantCollection;
        public bool IsWarmedUp { get; private set; }

        public void WarmUpOnLoadingScreen()
        {
            if (variantCollection != null && !variantCollection.isWarmedUp)
            {
                variantCollection.WarmUp();
            }
            IsWarmedUp = true;
        }
    }

    /// <summary>
    /// TEST ONLY load generators (off by default) to force thermal/GPU/CPU pressure during soak tests.
    /// </summary>
    public sealed class SoakLoadBurners : MonoBehaviour
    {
        [Header("TEST ONLY — Off by default")]
        public bool enableCpuBurner;
        [Range(0f, 10f)] public float cpuBurnMsPerFrame = 0f;
        public bool enableGpuBurner;
        [Range(1, 16)] public int gpuOverdrawPasses = 1;

        private void Update()
        {
            if (!enableCpuBurner || cpuBurnMsPerFrame <= 0f) return;
            long targetTicks = (long)(cpuBurnMsPerFrame * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (System.Diagnostics.Stopwatch.GetTimestamp() - start < targetTicks) { }
        }
    }

    /// <summary>
    /// Scripted camera sweep + auto-fire soak bot for 20-minute thermal/GC soak runs.
    /// </summary>
    public sealed class SoakBot : MonoBehaviour
    {
        [SerializeField] private float yawSweepSpeedDeg = 25f;
        public bool AutoFireEnabled { get; set; } = true;

        private void Update()
        {
            float yaw = Mathf.Sin(Time.time * 0.4f) * yawSweepSpeedDeg * Time.deltaTime;
            transform.Rotate(Vector3.up, yaw, Space.World);
        }
    }

    /// <summary>
    /// Writes 1 Hz soak telemetry CSV to Application.persistentDataPath with device/build header.
    /// </summary>
    public sealed class SoakTelemetryCsv
    {
        private readonly string _path;
        private readonly StringBuilder _sb = new StringBuilder(256);

        public SoakTelemetryCsv(string filename = "lightwars_soak.csv")
        {
            _path = Path.Combine(Application.persistentDataPath, filename);
            File.WriteAllText(_path,
                $"# device={SystemInfo.deviceModel};os={SystemInfo.operatingSystem};unity={Application.unityVersion}\n" +
                "time_s,fps,p50_ms,p95_ms,p99_ms,main_ms,render_ms,gpu_ms,gc_bytes,heap_mb,total_mb,thermal,headroom,batt_pct,batt_temp_c,gov_level,gov_reason,ml_hz,render_cap,scale,pool_misses\n");
        }

        public void AppendRow(
            float timeSec, float fps, float p50, float p95, float p99,
            float mainMs, float renderMs, float gpuMs, long gcBytes, float heapMb, float totalMb,
            ThermalLevel thermal, float headroom, float battPct, float battTempC,
            in QualitySettingsSnapshot snap, string reason, int poolMisses)
        {
            _sb.Clear();
            _sb.Append(timeSec.ToString("F1")).Append(',')
               .Append(fps.ToString("F1")).Append(',')
               .Append(p50.ToString("F2")).Append(',')
               .Append(p95.ToString("F2")).Append(',')
               .Append(p99.ToString("F2")).Append(',')
               .Append(mainMs.ToString("F2")).Append(',')
               .Append(renderMs.ToString("F2")).Append(',')
               .Append(gpuMs.ToString("F2")).Append(',')
               .Append(gcBytes).Append(',')
               .Append(heapMb.ToString("F1")).Append(',')
               .Append(totalMb.ToString("F1")).Append(',')
               .Append(thermal).Append(',')
               .Append(float.IsNaN(headroom) ? "NaN" : headroom.ToString("F2")).Append(',')
               .Append(battPct.ToString("F0")).Append(',')
               .Append(float.IsNaN(battTempC) ? "NaN" : battTempC.ToString("F1")).Append(',')
               .Append(snap.LevelIndex).Append(',')
               .Append(reason).Append(',')
               .Append(snap.MlRateHz.ToString("F0")).Append(',')
               .Append(snap.TargetFps).Append(',')
               .Append(snap.RenderScale.ToString("F2")).Append(',')
               .Append(poolMisses).AppendLine();
            File.AppendAllText(_path, _sb.ToString());
        }
    }
}
