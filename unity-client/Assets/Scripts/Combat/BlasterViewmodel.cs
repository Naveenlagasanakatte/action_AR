using LightWars.Core;
using UnityEngine;

namespace LightWars.Combat
{
    /// <summary>
    /// 3D blaster viewmodel anchored lower-right, parented to AR camera.
    /// Rendered via URP Overlay Camera on the Viewmodel layer so it never clips into real walls.
    /// Recoil & sway affect ONLY this transform (never the tracked AR camera).
    /// TODO: Replace 0.25m primitive placeholder mesh with final PBR blaster model.
    /// </summary>
    public sealed class BlasterViewmodel : MonoBehaviour
    {
        [Header("Placement & Mirror")]
        [SerializeField] private Vector3 baseLocalOffset = new Vector3(0.14f, -0.13f, 0.26f);
        [SerializeField] private bool leftHanded;
        [SerializeField] private Transform muzzlePoint;

        [Header("Gyro Lag & Spring Recoil")]
        [SerializeField] private float gyroLagSlerpSpeed = 16f;
        [SerializeField] private float recoilReturnSpeed = 14f;
        [SerializeField] private float swayAmplitude = 0.006f;

        private Quaternion _laggedWorldRot = Quaternion.identity;
        private Vector3 _recoilPosOffset;
        private Vector3 _recoilRotOffset;
        private float _swayPhase;
        private Vector3 _prevCamPos;

        public Transform MuzzlePoint => muzzlePoint != null ? muzzlePoint : transform;
        public bool LeftHanded { get => leftHanded; set => leftHanded = value; }

        public void ApplyRecoilKick(Vector3 posKick, Vector3 rotKick)
        {
            _recoilPosOffset += posKick;
            _recoilRotOffset += rotKick;
        }

        private void LateUpdate()
        {
            Transform parent = transform.parent;
            if (parent == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Gyroscopic lag (Slerp toward AR camera without ever rotating the AR camera)
            _laggedWorldRot = Quaternion.Slerp(_laggedWorldRot, parent.rotation, 1f - Mathf.Exp(-gyroLagSlerpSpeed * dt));
            Quaternion localLag = Quaternion.Inverse(parent.rotation) * _laggedWorldRot;

            // Walking sway from camera/device translation delta
            Vector3 camDelta = (parent.position - _prevCamPos) / dt;
            _prevCamPos = parent.position;
            float speedNorm = Mathf.Clamp01(camDelta.magnitude / 1.8f);
            _swayPhase += dt * (4.0f + speedNorm * 4.5f);

            float swayX = Mathf.Sin(_swayPhase) * swayAmplitude * speedNorm;
            float swayY = Mathf.Abs(Mathf.Cos(_swayPhase)) * swayAmplitude * 0.5f * speedNorm;

            // Spring-damped recoil return
            float decay = 1f - Mathf.Exp(-recoilReturnSpeed * dt);
            _recoilPosOffset = Vector3.Lerp(_recoilPosOffset, Vector3.zero, decay);
            _recoilRotOffset = Vector3.Lerp(_recoilRotOffset, Vector3.zero, decay);

            Vector3 mirroredBase = baseLocalOffset;
            if (leftHanded) mirroredBase.x = -Mathf.Abs(mirroredBase.x);

            transform.localPosition = mirroredBase + new Vector3(swayX, -swayY, 0f) + _recoilPosOffset;
            transform.localRotation = localLag * Quaternion.Euler(_recoilRotOffset);
        }
    }
}
