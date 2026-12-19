using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Net
{
    /// <summary>
    /// Phase 9 multiplayer IShotSink implementation.
    /// Every trigger pull submits a ShotClaim to the authoritative Go server (including misses with targetId=0).
    /// Optimistic muzzle flash/audio/haptic remain purely cosmetic until ShotAck/DamageEvent returns.
    /// </summary>
    public sealed class MultiplayerShotSink : IShotSink
    {
        private readonly NetworkConnectionManager _connection;
        private readonly IHitResolver _hitResolver;
        private readonly ITargetAttributor _attributor;
        private readonly EventBus _bus;
        private readonly Dictionary<string, byte> _weaponIndexMap = new Dictionary<string, byte>
        {
            { "pistol", 0 },
            { "smg", 1 },
            { "rocket", 2 }
        };

        private uint _nextShotSeq;

        public MultiplayerShotSink(
            NetworkConnectionManager connection,
            IHitResolver hitResolver,
            ITargetAttributor attributor,
            EventBus bus)
        {
            _connection = connection;
            _hitResolver = hitResolver;
            _attributor = attributor ?? new DefaultUnknownTargetAttributor();
            _bus = bus;
        }

        public void SetWeaponCatalogMapping(IReadOnlyList<string> weaponIds)
        {
            _weaponIndexMap.Clear();
            if (weaponIds == null) return;
            for (int i = 0; i < weaponIds.Count && i <= byte.MaxValue; i++)
            {
                _weaponIndexMap[weaponIds[i]] = (byte)i;
            }
        }

        public void SubmitShot(in ShotFiredEvent shot)
        {
            _nextShotSeq++;
            byte weaponIdx = _weaponIndexMap.TryGetValue(shot.WeaponId ?? string.Empty, out byte idx) ? idx : (byte)0;

            byte targetSlot = 0;
            byte hitZone = 0;
            byte confidencePct = 0;
            ushort distanceCm = 0;
            ulong clientTsNs = (ulong)(shot.TimestampSec * 1_000_000_000.0);

            if (_hitResolver != null)
            {
                HitResult hit = _hitResolver.ResolveAtFire(shot);
                _bus?.Publish(new VisionHitResolvedEvent(hit));

                if (hit.Hit)
                {
                    string attributed = _attributor.ResolveTargetId(hit);
                    if (byte.TryParse(attributed, out byte parsedSlot) && parsedSlot > 0)
                    {
                        targetSlot = parsedSlot;
                        hitZone = (byte)hit.Zone;
                        confidencePct = (byte)Mathf.Clamp(Mathf.RoundToInt(hit.Confidence * 100f), 0, 100);
                        distanceCm = (ushort)Mathf.Clamp(Mathf.RoundToInt(hit.Distance * 100f), 0, ushort.MaxValue);
                    }
                    // If attributed == "Unknown", targetSlot remains 0 (submitted as miss/unattributed claim).
                }
                if (hit.TimestampNs > 0)
                {
                    clientTsNs = (ulong)hit.TimestampNs;
                }
            }

            var claim = new ProtoShotClaim
            {
                ShotSeq = _nextShotSeq,
                WeaponIdx = weaponIdx,
                TargetId = targetSlot,
                HitZone = hitZone,
                ConfidencePct = confidencePct,
                DistanceCm = distanceCm,
                ClientTimestampNs = clientTsNs
            };

            _connection?.SendShotClaim(claim);
        }
    }
}
