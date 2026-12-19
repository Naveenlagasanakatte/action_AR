using LightWars.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Audio;

namespace LightWars.Combat
{
    /// <summary>
    /// Pooled 3D spatial weapon audio: layered shot (transient + body + tail) with NoRepeatSelector,
    /// per-layer pitch/volume randomization, distance-based LPF, dry-fire/reload layers, and AudioMixer ducking.
    /// </summary>
    public sealed class WeaponAudioPlayer : MonoBehaviour
    {
        public static readonly ProfilerMarker AudioPlayMarker = new ProfilerMarker("LightWars.Audio.Play");

        [SerializeField] private AudioMixer mainMixer;
        [SerializeField] private AudioMixerGroup weaponsGroup;
        [SerializeField] private string duckParamName = "WeaponsDuckDb";
        [SerializeField] private int poolSize = 12;

        [Header("Dry Fire & Reload Layers")]
        [SerializeField] private AudioClip dryFireClip;
        [SerializeField] private AudioClip reloadClipOut;
        [SerializeField] private AudioClip reloadClipIn;
        [SerializeField] private AudioClip reloadChamber;

        private AudioSource[] _pool;
        private int _nextSourceIdx;
        private readonly NoRepeatSelector _transientSel = new NoRepeatSelector();
        private readonly NoRepeatSelector _bodySel = new NoRepeatSelector();
        private readonly NoRepeatSelector _tailSel = new NoRepeatSelector();
        private QualityTier _tier = QualityTier.High;

        private void Awake()
        {
            _pool = new AudioSource[Mathf.Max(4, poolSize)];
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject($"AudioVoice_{i}");
                go.transform.SetParent(transform, false);
                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1.0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 1.0f;
                src.maxDistance = 30.0f;
                src.outputAudioMixerGroup = weaponsGroup;
                _pool[i] = src;
            }
        }

        public void SetQualityTier(QualityTier tier) => _tier = tier;

        public void SetDuckingDb(float attenuationDb)
        {
            if (mainMixer != null)
            {
                mainMixer.SetFloat(duckParamName, Mathf.Clamp(attenuationDb, -30f, 0f));
            }
        }

        public void PlayWeaponShot(WeaponDefinition weapon, Vector3 worldPos)
        {
            if (weapon == null) return;
            using (AudioPlayMarker.Auto())
            {
                PlayRandomLayer(weapon.TransientClips, _transientSel, worldPos, 0.96f, 1.04f, 0.92f, 1.0f);
                PlayRandomLayer(weapon.BodyClips, _bodySel, worldPos, 0.94f, 1.06f, 0.90f, 1.0f);

                if (_tier != QualityTier.Low)
                {
                    PlayRandomLayer(weapon.TailClips, _tailSel, worldPos, 0.95f, 1.05f, 0.75f, 0.9f);
                }
            }
        }

        public void PlayDryFire(Vector3 worldPos) => PlaySingleClip(dryFireClip, worldPos, 1.0f, 0.85f);
        public void PlayReloadClipOut(Vector3 worldPos) => PlaySingleClip(reloadClipOut, worldPos, 1.0f, 0.9f);
        public void PlayReloadClipIn(Vector3 worldPos) => PlaySingleClip(reloadClipIn, worldPos, 1.0f, 0.9f);
        public void PlayReloadChamber(Vector3 worldPos) => PlaySingleClip(reloadChamber, worldPos, 1.0f, 0.95f);

        private void PlayRandomLayer(AudioClip[] clips, NoRepeatSelector sel, Vector3 pos, float pMin, float pMax, float vMin, float vMax)
        {
            if (clips == null || clips.Length == 0) return;
            int idx = sel.Next(clips.Length);
            if (idx < 0 || clips[idx] == null) return;
            PlaySingleClip(clips[idx], pos, Random.Range(pMin, pMax), Random.Range(vMin, vMax));
        }

        private void PlaySingleClip(AudioClip clip, Vector3 pos, float pitch, float volume)
        {
            if (clip == null || _pool == null || _pool.Length == 0) return;
            AudioSource src = _pool[_nextSourceIdx];
            _nextSourceIdx = (_nextSourceIdx + 1) % _pool.Length;
            src.transform.position = pos;
            src.pitch = pitch;
            src.PlayOneShot(clip, volume);
        }
    }
}
