using UnityEngine;

namespace LightWars.Core
{
    public interface ITimeSource
    {
        double NowSeconds { get; }
    }

    public sealed class UnityTimeSource : ITimeSource
    {
        public double NowSeconds => Time.unscaledTimeAsDouble;
    }

    public interface IShotSink
    {
        void SubmitShot(in ShotFiredEvent shot);
    }

    public sealed class NoOpShotSink : IShotSink
    {
        public void SubmitShot(in ShotFiredEvent shot)
        {
            Log.Debug("ShotSink", $"NoOpShotSink received shot weapon={shot.WeaponId} frame={shot.FrameIndex}");
        }
    }

    public interface IAimPointProvider
    {
        Vector3 GetAimPoint(Ray aimRay);
    }

    public sealed class FixedDistanceAimPointProvider : IAimPointProvider
    {
        public float ConvergenceDistanceMeters { get; set; }

        public FixedDistanceAimPointProvider(float convergenceDistanceMeters = 10f)
        {
            ConvergenceDistanceMeters = Mathf.Max(1f, convergenceDistanceMeters);
        }

        public Vector3 GetAimPoint(Ray aimRay) => aimRay.origin + aimRay.direction.normalized * ConvergenceDistanceMeters;
    }

    public interface IImpactSink
    {
        void SpawnSpark(Vector3 position, Vector3 normal, Color hdrColor);
    }

    public interface ICompassTarget
    {
        Vector3 WorldPosition { get; }
        bool IsActive { get; }
    }

    public interface IHapticsService
    {
        bool IsSupported { get; }
        bool Enabled { get; set; }
        float IntensityScale { get; set; }
        void Play(HapticProfile profile);
        void Stop();
    }
}
