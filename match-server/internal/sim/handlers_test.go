package sim

import (
	"testing"

	"github.com/lightwars/lightwars/match-server/internal/config"
	"github.com/lightwars/lightwars/match-server/internal/proto"
)

func TestSim_HandlePlayerStateValidation(t *testing.T) {
	cfg, _ := config.Load()
	r := NewRoomStateAt("m1", "ffa", 2, cfg, 1, 1000)
	r.Phase = PhasePlaying
	r.AddOrReconnectPlayer("u1", "none", []uint8{0}, 1000)

	ps := proto.PlayerState{PosX: 120, PosY: 50, PosZ: -300, Yaw: 100, Pitch: 20}
	if !r.HandlePlayerState(1, ps, 1100) {
		t.Fatal("expected valid PlayerState to be accepted")
	}
	if !r.Players[0].HasPose || r.Players[0].PosX != 120 || r.Players[0].PosZ != -300 {
		t.Fatalf("unexpected pose stored: %+v", r.Players[0])
	}
	if r.HandlePlayerState(9, ps, 1100) {
		t.Fatal("expected unknown slot PlayerState to be rejected")
	}
	r.Players[0].Alive = false
	if r.HandlePlayerState(1, ps, 1200) {
		t.Fatal("expected dead player PlayerState to be rejected")
	}
	r.Players[0].Alive = true
	r.Players[0].Connected = false
	if r.HandlePlayerState(1, ps, 1300) {
		t.Fatal("expected disconnected player PlayerState to be rejected")
	}
}

func TestSim_HandleEquipAndReloadValidation(t *testing.T) {
	cfg, _ := config.Load()
	r := NewRoomStateAt("m1", "ffa", 2, cfg, 1, 1000)
	r.AddOrReconnectPlayer("u1", "none", []uint8{0, 1}, 1000)

	// Out-of-phase rejected.
	if r.HandleEquip(1, 1, 1000) {
		t.Fatal("expected Equip during PhaseWaiting to be rejected")
	}
	if r.HandleReload(1, 1000) {
		t.Fatal("expected Reload during PhaseWaiting to be rejected")
	}

	r.Phase = PhasePlaying
	// Full mag reload rejected.
	if r.HandleReload(1, 1000) {
		t.Fatal("expected Reload on full mag to be rejected")
	}
	// Non-loadout weapon rejected.
	if r.HandleEquip(1, 2, 1000) {
		t.Fatal("expected Equip for non-loadout weapon to be rejected")
	}
	// Same weapon rejected.
	if r.HandleEquip(1, 0, 1000) {
		t.Fatal("expected Equip for already-equipped weapon to be rejected")
	}

	// Start reload after firing one shot, then switch weapon (cancels reload).
	r.Players[0].Ammo[0]--
	if !r.HandleReload(1, 1000) {
		t.Fatal("expected valid Reload to start")
	}
	if r.HandleReload(1, 1050) {
		t.Fatal("expected duplicate Reload while reloading to be rejected")
	}
	if !r.HandleEquip(1, 1, 1100) {
		t.Fatal("expected valid Equip to loadout slot 1")
	}
	if r.Players[0].EquippedWeapon != 1 || r.Players[0].ReloadingUntilMs != 0 || r.Players[0].SwitchUntilMs != 1350 {
		t.Fatalf("unexpected state after Equip: equipped=%d reloadUntil=%d switchUntil=%d",
			r.Players[0].EquippedWeapon, r.Players[0].ReloadingUntilMs, r.Players[0].SwitchUntilMs)
	}
}

func TestSim_HandleRespawnRequestAndLeave(t *testing.T) {
	cfg, _ := config.Load()
	r := NewRoomStateAt("m1", "ffa", 2, cfg, 1, 1000)
	r.Phase = PhasePlaying
	r.AddOrReconnectPlayer("u1", "none", []uint8{0}, 1000)
	r.Players[0].Kills = 3

	// Alive player cannot respawn.
	if _, ok := r.HandleRespawnRequest(1, 2000, nil); ok {
		t.Fatal("expected RespawnRequest for alive player to be rejected")
	}

	r.Players[0].Alive = false
	r.Players[0].HP = 0
	r.Players[0].RespawnAtMs = 6000

	// Too early rejected.
	if _, ok := r.HandleRespawnRequest(1, 5999, nil); ok {
		t.Fatal("expected early RespawnRequest to be rejected")
	}

	// Eligible at exact boundary emits MsgRespawn.
	evs, ok := r.HandleRespawnRequest(1, 6000, nil)
	if !ok || len(evs) != 1 || evs[0].Kind != proto.MsgRespawn || evs[0].Respawn.PlayerID != 1 {
		t.Fatalf("unexpected respawn result: ok=%v evs=%+v", ok, evs)
	}
	if !r.Players[0].Alive || r.Players[0].HP != 100 || r.Players[0].Shield != 50 {
		t.Fatalf("player vitals not restored on respawn: %+v", r.Players[0])
	}

	// Leave marks disconnected and retains roster/stats.
	if !r.HandleLeave(1, 7000) {
		t.Fatal("expected HandleLeave to succeed")
	}
	if r.PlayerCount != 1 || r.Players[0].Connected || r.Players[0].Kills != 3 {
		t.Fatalf("HandleLeave violated roster retention: count=%d conn=%v kills=%d",
			r.PlayerCount, r.Players[0].Connected, r.Players[0].Kills)
	}
}

func TestSim_BuildMatchStateAndShieldBoostOvercharge(t *testing.T) {
	cfg, _ := config.Load()
	r := NewRoomStateAt("m1", "ffa", 2, cfg, 1, 10_000)
	r.Phase = PhasePlaying
	r.PlayStartMs = 10_000
	r.playClockInit = true
	r.AddOrReconnectPlayer("u1", "none", []uint8{0}, 10_000)
	r.Players[0].TacticalItem = 2 // shield_boost
	r.Players[0].TacticalCharges = 1

	// Shield boost overcharges up to 100 (approved decision #2).
	evs := r.HandleTacticalUse(1, proto.TacticalUse{TacticalIdx: 2}, 15_000, nil)
	if len(evs) != 1 || evs[0].Kind != proto.MsgTacticalEvent || evs[0].TacticalEvent.Result != 0 {
		t.Fatalf("expected tactical activation event, got %+v", evs)
	}
	if r.Players[0].Shield != 100 {
		t.Fatalf("expected shield overcharge to 100, got %d", r.Players[0].Shield)
	}

	// No charge rejected.
	evs = r.HandleTacticalUse(1, proto.TacticalUse{TacticalIdx: 2}, 40_000, nil)
	if len(evs) != 1 || evs[0].TacticalEvent.Result != 2 {
		t.Fatalf("expected NoCharge(2), got %+v", evs)
	}

	// Wrong tactical index rejected.
	evs = r.HandleTacticalUse(1, proto.TacticalUse{TacticalIdx: 0}, 40_000, nil)
	if len(evs) != 1 || evs[0].TacticalEvent.Result != 3 {
		t.Fatalf("expected Invalid(3), got %+v", evs)
	}

	// BuildMatchState reflects authoritative snapshot.
	ms := r.BuildMatchState(20_000)
	if ms.Phase != uint8(PhasePlaying) || ms.PlayerCount != 1 || ms.RemainingSec != uint16(cfg.MatchDurationSec-10) {
		t.Fatalf("unexpected MatchState header: %+v", ms)
	}
	if ms.Players[0].Shield != 100 || ms.Players[0].HP != 100 || ms.Players[0].Alive != 1 {
		t.Fatalf("unexpected MatchState player snap: %+v", ms.Players[0])
	}
}
