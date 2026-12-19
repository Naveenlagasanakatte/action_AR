using LightWars.AR.Realism;
using LightWars.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;

namespace LightWars.AR
{
    public sealed class RenderRateApplier : IQualityApplier
    {
        public int LastAppliedTargetFps { get; private set; } = 60;

        public void Apply(in QualitySettingsSnapshot settings)
        {
            QualitySettings.vSyncCount = 0;
            LastAppliedTargetFps = settings.TargetFps > 0 ? settings.TargetFps : 60;
            Application.targetFrameRate = LastAppliedTargetFps;
        }
    }

    /// <summary>
    /// Uses ScalableBufferManager.ResizeBuffers (no URP RT reallocation) at discrete steps,
    /// falling back to discrete URP renderScale only when Dynamic Resolution is unsupported.
    /// Screen Space Overlay HUD always stays at native resolution.
    /// </summary>
    public sealed class ResolutionApplier : IQualityApplier
    {
        public float LastAppliedScale { get; private set; } = 1.0f;

        public void Apply(in QualitySettingsSnapshot settings)
        {
            float scale = Mathf.Clamp(settings.RenderScale, 0.5f, 1.0f);
            if (Mathf.Approximately(scale, LastAppliedScale)) return;
            LastAppliedScale = scale;

            ScalableBufferManager.ResizeBuffers(scale, scale);

            // Fallback if URP asset is active and ScalableBufferManager is a no-op on GLES3
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp &&
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLES3)
            {
                urp.renderScale = scale;
            }
        }
    }

    public sealed class ArOptionsApplier : IQualityApplier
    {
        private readonly ARPlaneManager _planeManager;
        private readonly AROcclusionController _occlusion;

        public bool ArenaEstablished { get; set; }

        public ArOptionsApplier(ARPlaneManager planeManager, AROcclusionController occlusion)
        {
            _planeManager = planeManager;
            _occlusion = occlusion;
        }

        public void Apply(in QualitySettingsSnapshot settings)
        {
            if (_planeManager != null && ArenaEstablished && settings.DisablePlaneDetectionAfterSetup)
            {
                _planeManager.enabled = false;
            }
            if (_occlusion != null)
            {
                _occlusion.SetQualityTier(settings.VfxTier);
            }
        }
    }

    public static class RenderStatsBudget
    {
        public const int MaxDrawCalls = 150;
        public const int MaxSetPassCalls = 60;
        public const int MaxTriangles = 150000;

        public static bool IsWithinBudget(int drawCalls, int setPass, int triangles) =>
            drawCalls <= MaxDrawCalls && setPass <= MaxSetPassCalls && triangles <= MaxTriangles;
    }
}
