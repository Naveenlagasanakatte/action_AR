using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Pooled 3D AudioSource manager for drones (hover pitch/Doppler, windup, fire, non-repeating hit/death).
    /// </summary>
    public sealed class DroneAudioPool : MonoBehaviour
    {
        [SerializeField] private int poolSize = 16;
        [SerializeField] private AudioClip windupClip;
        [SerializeField] private AudioClip fireClip;
        [SerializeField] private AudioClip[] hitClips;
        [SerializeField] private AudioClip[] deathClips;

        private AudioSource[] _pool;
        private int _idx;
        private readonly NoRepeatSelector _hitSel = new NoRepeatSelector();
        private readonly NoRepeatSelector _deathSel = new NoRepeatSelector();

        private void Awake()
        {
            _pool = new AudioSource[Mathf.Max(4, poolSize)];
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject($"DroneAudio_{i}");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1.0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 1f;
                src.maxDistance = 25f;
                src.dopplerLevel = 0.35f;
                _pool[i] = src;
            }
        }

        public void PlayWindup(Vector3 pos) => PlayClip(windupClip, pos, 1.0f);
        public void PlayFire(Vector3 pos) => PlayClip(fireClip, pos, Random.Range(0.95f, 1.05f));
        public void PlayHit(Vector3 pos) => PlayRandom(hitClips, _hitSel, pos);
        public void PlayDeath(Vector3 pos) => PlayRandom(deathClips, _deathSel, pos);

        private void PlayRandom(AudioClip[] clips, NoRepeatSelector sel, Vector3 pos)
        {
            if (clips == null || clips.Length == 0) return;
            int pick = sel.Next(clips.Length);
            if (pick >= 0) PlayClip(clips[pick], pos, Random.Range(0.95f, 1.05f));
        }

        private void PlayClip(AudioClip clip, Vector3 pos, float pitch)
        {
            if (clip == null || _pool == null) return;
            AudioSource src = _pool[_idx];
            _idx = (_idx + 1) % _pool.Length;
            src.transform.position = pos;
            src.pitch = pitch;
            src.PlayOneShot(clip);
        }
    }
}
