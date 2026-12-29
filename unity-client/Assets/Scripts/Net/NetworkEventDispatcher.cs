using LightWars.Core;

namespace LightWars.Net
{
    /// <summary>
    /// Translates decoded server messages into typed Core EventBus structs
    /// so UI/Meta/Combat remain decoupled from LightWars.Net.
    /// </summary>
    public sealed class NetworkEventDispatcher
    {
        private readonly EventBus _bus;

        public NetworkEventDispatcher(EventBus bus)
        {
            _bus = bus;
        }

        public void DispatchConnectionChanged(NetworkConnectionState state, DisconnectReason reason, int rttMs)
        {
            _bus.Publish(new NetworkConnectionChangedEvent(state, reason, rttMs));
        }

        public void DispatchShotAck(in ProtoShotAck ack)
        {
            _bus.Publish(new ServerShotAckEvent(ack.ShotSeq, (ShotAckResult)ack.Result, ack.RemainingAmmo));
            if ((ShotAckResult)ack.Result == ShotAckResult.Accepted)
            {
                _bus.Publish(new HitConfirmedEvent(false));
            }
        }

        public void DispatchDamage(in ProtoDamageEvent dmg, byte localSlot)
        {
            // Protocol v1 wire HitZone: 0=None, 1=Body, 2=Head (distinct from Unity HitZone enum ordinals).
            HitZone zone = dmg.HitZone == 2 ? HitZone.HeadCore : HitZone.Body;
            var evt = new ServerDamageEvent(
                dmg.ShooterId,
                dmg.TargetId,
                zone,
                dmg.Damage,
                dmg.RemainingHp,
                dmg.RemainingShield,
                dmg.Killed != 0);
            _bus.Publish(evt);

            if (dmg.ShooterId == localSlot && dmg.TargetId != localSlot)
            {
                _bus.Publish(new HitConfirmedEvent(zone == HitZone.HeadCore));
            }
            if (dmg.TargetId == localSlot && dmg.Killed != 0)
            {
                _bus.Publish(new MatchLockChangedEvent(true));
            }
        }

        public void DispatchRespawn(in ProtoRespawn respawn, byte localSlot)
        {
            _bus.Publish(new ServerRespawnEvent(respawn.PlayerId, respawn.SpawnProtectionMs));
            if (respawn.PlayerId == localSlot)
            {
                _bus.Publish(new MatchLockChangedEvent(false));
            }
        }

        public void DispatchMatchState(
            MatchPhase phase,
            ushort remainingSec,
            byte playerCount,
            int localKills,
            int localDeaths,
            int winnerTeamOrSlot)
        {
            _bus.Publish(new MatchStateUpdatedEvent(
                phase, remainingSec, playerCount, localKills, localDeaths, winnerTeamOrSlot));
        }

        public void DispatchTacticalEvent(in ProtoTacticalEvent evt)
        {
            _bus.Publish(new TacticalActivatedEvent(
                evt.CasterSlot,
                (TacticalItemType)evt.TacticalIdx,
                (TacticalUseResult)evt.Result,
                evt.CooldownMs * 0.001f,
                evt.Magnitude));
        }
    }
}
