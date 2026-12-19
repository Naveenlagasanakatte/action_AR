using Unity.Profiling;

namespace LightWars.Core
{
    /// <summary>
    /// Canonical named ProfilerMarkers for every pipeline stage.
    /// Phase 9 Netcode MUST use NetSend, NetReceive, and NetApply.
    /// </summary>
    public static class PerfMarkers
    {
        public static readonly ProfilerMarker ARFrameAcquire = new ProfilerMarker("AR.FrameAcquire");
        public static readonly ProfilerMarker ARConvert = new ProfilerMarker("AR.Convert");
        public static readonly ProfilerMarker VisionPreprocess = new ProfilerMarker("Vision.Preprocess");
        public static readonly ProfilerMarker VisionInference = new ProfilerMarker("Vision.Inference");
        public static readonly ProfilerMarker VisionPostprocess = new ProfilerMarker("Vision.Postprocess");
        public static readonly ProfilerMarker HitResolve = new ProfilerMarker("Hit.Resolve");
        public static readonly ProfilerMarker CombatDroneAI = new ProfilerMarker("Combat.DroneAI");
        public static readonly ProfilerMarker CombatBolts = new ProfilerMarker("Combat.Bolts");
        public static readonly ProfilerMarker NetSend = new ProfilerMarker("Net.Send");
        public static readonly ProfilerMarker NetReceive = new ProfilerMarker("Net.Receive");
        public static readonly ProfilerMarker NetApply = new ProfilerMarker("Net.Apply");
        public static readonly ProfilerMarker HudUpdate = new ProfilerMarker("Hud.Update");
        public static readonly ProfilerMarker AudioPlay = new ProfilerMarker("Audio.Play");
        public static readonly ProfilerMarker HapticsPlay = new ProfilerMarker("Haptics.Play");
        public static readonly ProfilerMarker GovernorUpdate = new ProfilerMarker("Governor.Update");
        public static readonly ProfilerMarker VfxUpdate = new ProfilerMarker("Vfx.Update");

        public static readonly string[] AllStageNames =
        {
            "AR.FrameAcquire", "AR.Convert",
            "Vision.Preprocess", "Vision.Inference", "Vision.Postprocess",
            "Hit.Resolve",
            "Combat.DroneAI", "Combat.Bolts",
            "Net.Send", "Net.Receive", "Net.Apply",
            "Hud.Update", "Audio.Play", "Haptics.Play",
            "Governor.Update", "Vfx.Update"
        };
    }
}
