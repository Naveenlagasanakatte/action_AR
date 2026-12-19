using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Combat
{
    /// <summary>
    /// COSMETIC laser bolt pool rendered via Graphics.RenderMeshInstanced (zero TrailRenderer,
    /// zero real-time lights). Damage is NEVER resolved by bolt collision; the hit pipeline
    /// decides hits at trigger time.
    /// </summary>
    public sealed class BoltSystem : MonoBehaviour
    {
        public static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("LightWars.BoltSystem.Update");
        public static readonly ProfilerMarker RenderMarker = new ProfilerMarker("LightWars.BoltSystem.Render");

        public struct BoltData
        {
            public bool Active;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float MaxLifetime;
            public Color Color;
        }

        [SerializeField] private Mesh boltMesh;
        [SerializeField] private Material boltMaterial;
        [SerializeField] private int maxPoolCapacity = 64;

        private BoltData[] _bolts;
        private Matrix4x4[] _matrices;
        private Vector4[] _colors;
        private MaterialPropertyBlock _mpb;
        private IImpactSink _impactSink;
        private QualityTier _tier = QualityTier.High;
        private static readonly int ColorPropId = Shader.PropertyToID("_BoltColor");

        public int ActiveCount { get; private set; }
        public int EffectiveMaxBolts => _tier == QualityTier.Low ? Mathf.Min(16, maxPoolCapacity) :
                                        _tier == QualityTier.Med ? Mathf.Min(32, maxPoolCapacity) : maxPoolCapacity;

        public void InitializeForTesting(int capacity, IImpactSink impactSink = null)
        {
            maxPoolCapacity = Mathf.Max(4, capacity);
            _bolts = new BoltData[maxPoolCapacity];
            _matrices = new Matrix4x4[maxPoolCapacity];
            _colors = new Vector4[maxPoolCapacity];
            _mpb = new MaterialPropertyBlock();
            _impactSink = impactSink;
        }

        private void Awake()
        {
            if (_bolts == null) InitializeForTesting(maxPoolCapacity);
        }

        public void SetQualityTier(QualityTier tier) => _tier = tier;

        public bool SpawnBolt(Vector3 muzzlePos, Vector3 aimPoint, float speedMps, float maxRangeM, Color hdrColor)
        {
            if (_bolts == null) InitializeForTesting(maxPoolCapacity);
            if (ActiveCount >= EffectiveMaxBolts) return false;

            Vector3 toTarget = aimPoint - muzzlePos;
            float dist = Mathf.Min(toTarget.magnitude, maxRangeM);
            if (dist < 0.05f) return false;

            Vector3 dir = toTarget.normalized;
            float speed = Mathf.Max(5f, speedMps);
            float lifetime = dist / speed;

            for (int i = 0; i < _bolts.Length; i++)
            {
                if (!_bolts[i].Active)
                {
                    _bolts[i] = new BoltData
                    {
                        Active = true,
                        Position = muzzlePos,
                        Velocity = dir * speed,
                        Age = 0f,
                        MaxLifetime = lifetime,
                        Color = hdrColor
                    };
                    ActiveCount++;
                    return true;
                }
            }

            return false;
        }

        public void StepSimulation(float dt)
        {
            if (_bolts == null || dt <= 0f) return;

            using (UpdateMarker.Auto())
            {
                for (int i = 0; i < _bolts.Length; i++)
                {
                    if (!_bolts[i].Active) continue;

                    _bolts[i].Position += _bolts[i].Velocity * dt;
                    _bolts[i].Age += dt;

                    if (_bolts[i].Age >= _bolts[i].MaxLifetime)
                    {
                        _impactSink?.SpawnSpark(_bolts[i].Position, -_bolts[i].Velocity.normalized, _bolts[i].Color);
                        _bolts[i].Active = false;
                        ActiveCount--;
                    }
                }
            }
        }

        private void Update()
        {
            StepSimulation(Time.deltaTime);
            RenderBolts();
        }

        private void RenderBolts()
        {
            if (boltMesh == null || boltMaterial == null || ActiveCount == 0) return;

            using (RenderMarker.Auto())
            {
                float trailScale = _tier == QualityTier.Low ? 0.5f : (_tier == QualityTier.Med ? 0.75f : 1.0f);
                int count = 0;
                for (int i = 0; i < _bolts.Length; i++)
                {
                    if (!_bolts[i].Active) continue;
                    Quaternion rot = Quaternion.LookRotation(_bolts[i].Velocity.normalized, Vector3.up);
                    Vector3 scale = new Vector3(0.025f, 0.025f, 0.45f * trailScale);
                    _matrices[count] = Matrix4x4.TRS(_bolts[i].Position, rot, scale);
                    _colors[count] = _bolts[i].Color;
                    count++;
                }

                if (count > 0)
                {
                    _mpb.SetVectorArray(ColorPropId, _colors);
                    var rparams = new RenderParams(boltMaterial) { matProps = _mpb };
                    Graphics.RenderMeshInstanced(rparams, boltMesh, 0, _matrices, count);
                }
            }
        }
    }
}
