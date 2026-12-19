using UnityEngine;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Procedural secondary motion + 3-LOD / shared state material switcher (GPU-instancing friendly)
    /// for Solo-mode drones.
    /// </summary>
    public sealed class DroneVisualRig : MonoBehaviour
    {
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform[] rotors;
        [SerializeField] private Renderer statusRenderer;
        [SerializeField] private ParticleSystem damagedSmokeTrail;
        [SerializeField] private Material patrolMat;
        [SerializeField] private Material strafeMat;
        [SerializeField] private Material telegraphMat;
        [SerializeField] private Material evadeMat;
        [SerializeField] private Material damagedMat;

        private float _recoilImpulse;
        private float _seed;

        private void Awake() => _seed = (GetInstanceID() & 0xFF) * 0.17f;

        public void TriggerHitRecoil() => _recoilImpulse = 1.0f;

        public void UpdateVisuals(DroneAIState state, float hpRatio, Vector3 localVel, float timeSec, float dt)
        {
            if (visualRoot != null)
            {
                float bob = Mathf.Sin((timeSec + _seed) * 10.5f) * 0.04f;
                _recoilImpulse = Mathf.Max(0f, _recoilImpulse - dt * 5f);
                visualRoot.localPosition = new Vector3(0f, bob, -_recoilImpulse * 0.07f);

                float roll = Mathf.Clamp(-localVel.x * 8f, -18f, 18f);
                float pitch = Mathf.Clamp(localVel.z * 6f, -18f, 18f) - _recoilImpulse * 14f;
                if (state == DroneAIState.Dying)
                {
                    visualRoot.Rotate(Vector3.up, 720f * dt, Space.Self);
                }
                else
                {
                    visualRoot.localRotation = Quaternion.Euler(pitch, 0f, roll);
                }
            }

            if (rotors != null)
            {
                float rpm = 1400f + localVel.magnitude * 200f;
                for (int i = 0; i < rotors.Length; i++)
                {
                    if (rotors[i] != null) rotors[i].Rotate(Vector3.up, (rpm / 60f) * 360f * dt, Space.Self);
                }
            }

            if (damagedSmokeTrail != null)
            {
                bool lowHp = hpRatio < 0.40f && state != DroneAIState.Dead;
                if (lowHp && !damagedSmokeTrail.isPlaying) damagedSmokeTrail.Play();
                else if (!lowHp && damagedSmokeTrail.isPlaying) damagedSmokeTrail.Stop();
            }

            if (statusRenderer != null)
            {
                Material mat = state switch
                {
                    DroneAIState.TelegraphLaser => telegraphMat,
                    DroneAIState.Evade => evadeMat,
                    DroneAIState.Strafe => strafeMat,
                    _ => hpRatio < 0.40f ? damagedMat : patrolMat
                };
                if (mat != null && statusRenderer.sharedMaterial != mat)
                {
                    statusRenderer.sharedMaterial = mat;
                }
            }
        }
    }
}
