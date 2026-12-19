using System.Collections.Generic;
using LightWars.Core;
using Unity.Profiling;
using UnityEngine;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Pooled sparks, fading plane decals (~8s), layered occluded explosions, and drone blob shadows.
    /// </summary>
    public sealed class ImpactDecalAndExplosionPool : MonoBehaviour, IImpactSink
    {
        public static readonly ProfilerMarker DecalsMarker = new ProfilerMarker("LightWars.Decals.Update");
        public static readonly ProfilerMarker BlobMarker = new ProfilerMarker("LightWars.Blob.Update");

        private struct DecalSlot
        {
            public GameObject Go;
            public float RemainingSec;
        }

        [SerializeField] private GameObject sparkPrefab;
        [SerializeField] private GameObject decalPrefab;
        [SerializeField] private GameObject explosionPrefab;
        [SerializeField] private int maxDecalCapacity = 24;

        private readonly Queue<DecalSlot> _activeDecals = new Queue<DecalSlot>();
        private QualityTier _tier = QualityTier.High;

        public int EffectiveDecalCap => _tier switch
        {
            QualityTier.Low => 6,
            QualityTier.Med => 14,
            _ => maxDecalCapacity
        };

        public void SetQualityTier(QualityTier tier) => _tier = tier;

        public void SpawnSpark(Vector3 position, Vector3 normal, Color hdrColor)
        {
            if (sparkPrefab != null)
            {
                var go = Instantiate(sparkPrefab, position, Quaternion.LookRotation(normal));
                Destroy(go, 0.35f);
            }
        }

        public void SpawnPlaneDecal(Vector3 position, Vector3 normal)
        {
            if (decalPrefab == null) return;
            while (_activeDecals.Count >= EffectiveDecalCap)
            {
                DecalSlot oldest = _activeDecals.Dequeue();
                if (oldest.Go != null) Destroy(oldest.Go);
            }

            var go = Instantiate(decalPrefab, position + normal * 0.004f, Quaternion.LookRotation(-normal));
            _activeDecals.Enqueue(new DecalSlot { Go = go, RemainingSec = 8.0f });
        }

        public void SpawnExplosion(Vector3 position)
        {
            if (explosionPrefab != null)
            {
                var go = Instantiate(explosionPrefab, position, Quaternion.identity);
                Destroy(go, _tier == QualityTier.Low ? 0.6f : 1.4f);
            }
        }

        private void Update()
        {
            using (DecalsMarker.Auto())
            {
                int count = _activeDecals.Count;
                for (int i = 0; i < count; i++)
                {
                    DecalSlot slot = _activeDecals.Dequeue();
                    slot.RemainingSec -= Time.deltaTime;
                    if (slot.RemainingSec > 0f && slot.Go != null)
                    {
                        _activeDecals.Enqueue(slot);
                    }
                    else if (slot.Go != null)
                    {
                        Destroy(slot.Go);
                    }
                }
            }
        }
    }
}
