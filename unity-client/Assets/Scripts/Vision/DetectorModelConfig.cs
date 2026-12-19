using Unity.Sentis;
using UnityEngine;

namespace LightWars.Vision
{
    public enum ModelOutputLayout
    {
        ChannelFirstYolo = 0, // [1, 4+C, N] (cx, cy, w, h, classScores...)
        BoxesAndScores = 1,   // [1, N, 4+C] (x1, y1, x2, y2, classScores...)
        NmsIncluded = 2       // [1, K, 6]   (x1, y1, x2, y2, score, classId)
    }

    public enum KeypointLayout
    {
        None = 0,
        COCO17 = 1
    }

    [CreateAssetMenu(fileName = "DetectorModelConfig", menuName = "LightWars/Vision/Detector Model Config")]
    public sealed class DetectorModelConfig : ScriptableObject
    {
        [Header("Model Asset & Input")]
        public ModelAsset modelAsset;
        public int inputSize = 320;
        public Vector3 mean = Vector3.zero;
        public Vector3 std = Vector3.one * 255f;
        public bool bgrOrder;

        [Header("Output Decoding")]
        public ModelOutputLayout outputLayout = ModelOutputLayout.ChannelFirstYolo;
        public int personClassIndex = 0;
        public KeypointLayout keypointLayout = KeypointLayout.None;
        [Range(0.1f, 0.95f)] public float scoreThreshold = 0.45f;
        [Range(0.1f, 0.95f)] public float nmsIouThreshold = 0.45f;
        [Range(1, 10)] public int maxDetections = 10;

        [Header("MANDATORY License & Provenance Metadata")]
        public string sourceUrl = "";
        public string licenseSpdx = "";
        public string trainedOn = "";
        public string sha256 = "";
    }
}
