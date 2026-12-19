using System;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>
    /// Associates a Phase 5 visual HitResult with a registered multiplayer slot
    /// using shared AR pose projection + distance plausibility + optional non-identifying team cue.
    ///
    /// Security & fairness invariants:
    /// - A detected person is NEVER automatically treated as a registered player.
    /// - Shirt color alone is NEVER used as proof of identity.
    /// - When two candidates are ambiguous or confidence is too low, returns "Unknown" (no arbitrary credit).
    /// </summary>
    public sealed class MultiplayerTargetAttributor : ITargetAttributor
    {
        private readonly IRemotePlayerPoseSource _poseSource;
        private readonly ISharedAnchorProvider _anchor;
        private readonly Func<Pose> _cameraPoseProvider;
        private readonly EventBus _bus;
        private readonly MatchPlayerState[] _scratchPlayers = new MatchPlayerState[8];

        public float MaxMatchAngleDeg { get; set; } = 14f;
        public float AmbiguityMarginDeg { get; set; } = 4f;
        public float MaxDistanceDeltaRatio { get; set; } = 0.45f;
        public float MinVisualConfidence { get; set; } = 0.45f;

        public MultiplayerTargetAttributor(
            IRemotePlayerPoseSource poseSource,
            ISharedAnchorProvider anchor,
            Func<Pose> cameraPoseProvider,
            EventBus bus = null)
        {
            _poseSource = poseSource;
            _anchor = anchor;
            _cameraPoseProvider = cameraPoseProvider;
            _bus = bus;
        }

        public string ResolveTargetId(in HitResult hitResult)
        {
            if (!hitResult.Hit || hitResult.Confidence < MinVisualConfidence || _poseSource == null)
            {
                _bus?.Publish(new TargetAttributionEvaluatedEvent(0, hitResult.Confidence, false));
                return DefaultUnknownTargetAttributor.UnknownPlayerId;
            }

            if (_anchor != null && _anchor.State != CalibrationState.Calibrated && !_anchor.IsFallbackMode)
            {
                _bus?.Publish(new TargetAttributionEvaluatedEvent(0, 0f, false));
                return DefaultUnknownTargetAttributor.UnknownPlayerId;
            }

            int count = _poseSource.GetActivePlayers(_scratchPlayers);
            if (count <= 0)
            {
                _bus?.Publish(new TargetAttributionEvaluatedEvent(0, 0f, false));
                return DefaultUnknownTargetAttributor.UnknownPlayerId;
            }

            Pose camPose = _cameraPoseProvider != null ? _cameraPoseProvider() : Pose.identity;
            Vector3 aimDir = (camPose.rotation * Vector3.forward).normalized;

            byte bestSlot = 0;
            float bestAngle = float.MaxValue;
            float secondBestAngle = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                MatchPlayerState p = _scratchPlayers[i];
                if (p.Slot == 0 || p.Slot == _poseSource.LocalPlayerSlot || !p.Alive) continue;

                // In Teams mode, skip teammates as primary targets unless friendly fire is explicitly enabled on server.
                if (_poseSource.CurrentMode == MultiplayerGameMode.Teams &&
                    p.Team == _poseSource.LocalPlayerTeam)
                {
                    continue;
                }

                Vector3 worldPos = _anchor != null ? _anchor.SharedToWorld(p.SharedPosition) : p.SharedPosition;
                Vector3 toTarget = worldPos - camPose.position;
                float dist = toTarget.magnitude;
                if (dist < 0.3f) continue;

                if (hitResult.Distance > 0.3f)
                {
                    float deltaRatio = Mathf.Abs(dist - hitResult.Distance) / Mathf.Max(1f, hitResult.Distance);
                    if (deltaRatio > MaxDistanceDeltaRatio) continue;
                }

                float angle = Vector3.Angle(aimDir, toTarget / dist);
                if (angle > MaxMatchAngleDeg) continue;

                if (angle < bestAngle)
                {
                    secondBestAngle = bestAngle;
                    bestAngle = angle;
                    bestSlot = p.Slot;
                }
                else if (angle < secondBestAngle)
                {
                    secondBestAngle = angle;
                }
            }

            if (bestSlot == 0)
            {
                _bus?.Publish(new TargetAttributionEvaluatedEvent(0, 0f, false));
                return DefaultUnknownTargetAttributor.UnknownPlayerId;
            }

            bool ambiguous = secondBestAngle < float.MaxValue && (secondBestAngle - bestAngle) < AmbiguityMarginDeg;
            if (ambiguous)
            {
                _bus?.Publish(new TargetAttributionEvaluatedEvent(0, hitResult.Confidence, true));
                return DefaultUnknownTargetAttributor.UnknownPlayerId;
            }

            float angleScore = 1f - Mathf.Clamp01(bestAngle / MaxMatchAngleDeg);
            float combinedConf = Mathf.Clamp01(hitResult.Confidence * (0.5f + 0.5f * angleScore));
            _bus?.Publish(new TargetAttributionEvaluatedEvent(bestSlot, combinedConf, false));
            return bestSlot.ToString();
        }
    }
}
