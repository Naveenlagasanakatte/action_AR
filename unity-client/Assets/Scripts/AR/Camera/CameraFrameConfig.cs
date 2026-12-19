using UnityEngine;

namespace LightWars.AR.Camera
{
    public enum TargetFrameSize
    {
        Size320 = 320,
        Size416 = 416
    }

    [CreateAssetMenu(fileName = "CameraFrameConfig", menuName = "LightWars/AR/Camera Frame Config")]
    public sealed class CameraFrameConfig : ScriptableObject
    {
        [SerializeField] private TargetFrameSize targetSize = TargetFrameSize.Size320;
        [Range(1f, 30f)]
        [SerializeField] private float captureRateHz = 15f;
        [Range(2, 8)]
        [SerializeField] private int ringCapacity = 4;
        [SerializeField] private TextureFormat pixelFormat = TextureFormat.RGB24;

        public int TargetSizePx => (int)targetSize;
        public int RingCapacity => ringCapacity;
        public TextureFormat PixelFormat => pixelFormat;

        /// <summary>
        /// Runtime-mutable capture rate cap (driven by Phase 6 QualityGovernor).
        /// </summary>
        public float CaptureRateHz
        {
            get => captureRateHz;
            set => captureRateHz = Mathf.Clamp(value, 1f, 30f);
        }
    }
}
