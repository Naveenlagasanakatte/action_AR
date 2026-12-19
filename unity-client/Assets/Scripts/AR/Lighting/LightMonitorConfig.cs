using UnityEngine;

namespace LightWars.AR.Lighting
{
    [CreateAssetMenu(fileName = "LightMonitorConfig", menuName = "LightWars/AR/Light Monitor Config")]
    public sealed class LightMonitorConfig : ScriptableObject
    {
        [Range(0.05f, 0.5f)]
        [SerializeField] private float lowLightEnterThreshold = 0.22f;
        [Range(0.10f, 0.6f)]
        [SerializeField] private float lowLightExitThreshold = 0.32f;
        [SerializeField] private float minimumDwellSeconds = 1.5f;
        [SerializeField] private float iosMaxReferenceLumens = 2000f;

        public float LowLightEnterThreshold => lowLightEnterThreshold;
        public float LowLightExitThreshold => Mathf.Max(lowLightEnterThreshold + 0.02f, lowLightExitThreshold);
        public float MinimumDwellSeconds => Mathf.Max(0f, minimumDwellSeconds);
        public float IosMaxReferenceLumens => Mathf.Max(100f, iosMaxReferenceLumens);
    }
}
