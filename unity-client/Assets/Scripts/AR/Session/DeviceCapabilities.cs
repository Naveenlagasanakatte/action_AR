using UnityEngine.XR.ARFoundation;

namespace LightWars.AR.Session
{
    /// <summary>
    /// Registered in ServiceLocator so later phases can query hardware AR capabilities
    /// (e.g., falling back to plane-mesh occlusion when environment depth is unsupported).
    /// </summary>
    public sealed class DeviceCapabilities
    {
        public bool IsDepthSupported { get; private set; }
        public bool IsLightEstimationSupported { get; private set; }
        public bool IsPlaneDetectionSupported { get; private set; }

        public void RefreshFromManagers(
            AROcclusionManager occlusionManager,
            ARCameraManager cameraManager,
            ARPlaneManager planeManager)
        {
            IsDepthSupported = occlusionManager != null &&
                               occlusionManager.descriptor != null &&
                               occlusionManager.descriptor.environmentDepthImageSupported == UnityEngine.XR.ARSubsystems.Supported.Supported;

            IsLightEstimationSupported = cameraManager != null &&
                                         cameraManager.descriptor != null &&
                                         (cameraManager.descriptor.supportsAverageBrightness ||
                                          cameraManager.descriptor.supportsAverageIntensityInLumens);

            IsPlaneDetectionSupported = planeManager != null &&
                                        planeManager.descriptor != null &&
                                        planeManager.descriptor.supportsHorizontalPlaneDetection;
        }

        public void SetForTesting(bool depth, bool lightEstimation, bool planeDetection)
        {
            IsDepthSupported = depth;
            IsLightEstimationSupported = lightEstimation;
            IsPlaneDetectionSupported = planeDetection;
        }
    }
}
