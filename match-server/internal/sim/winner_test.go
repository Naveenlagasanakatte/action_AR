package sim

import (
	"testing"

	"github.com/lightwars/lightwars/match-server/internal/config"
)

func TestWinner_TeamsAndFFAAndIdempotency(t *testing.T) {
	cfg, _ := config.Load()

	// Red wins
	red := NewRoomStateAt("m-red", "teams", 2, cfg, 1, 1000)
	red.Phase = PhasePlaying
	red.AddOrReconnectPlayer("u1", "red", []uint8{0}, 1000)
	red.AddOrReconnectPlayer("u2", "blue", []uint8{0}, 1000)
	red.Players[0].Kills = 5
	red.Players[1].Kills = 2
	red.finishMatch(5000)
	if red.WinnerTeam != "red" || red.EndedAtMs != 5000 {
		t.Fatalf("expected red win at 5000, got winner=%q end=%d", red.WinnerTeam, red.EndedAtMs)
	}
	// Repeated finishMatch must not alter winner or timestamps.
	red.Players[1].Kills = 99
	red.finishMatch(9999)
	if red.WinnerTeam != "red" || red.EndedAtMs != 5000 {
		t.Fatalf("finishMatch mutated finalized result: winner=%q end=%d", red.WinnerTeam, red.EndedAtMs)
	}

	// Blue wins
	blue := NewRoomStateAt("m-blue", "teams", 2, cfg, 1, 1000)
	blue.Phase = PhasePlaying
	blue.AddOrReconnectPlayer("u1", "red", []uint8{0}, 1000)
	blue.AddOrReconnectPlayer("u2", "blue", []uint8{0}, 1000)
	blue.Players[0].Kills = 1
	blue.Players[1].Kills = 4
	blue.finishMatch(6000)
	if blue.WinnerTeam != "blue" {
		t.Fatalf("expected blue win, got %q", blue.WinnerTeam)
	}

	// Team tie -> "" (JSON null)
	tie := NewRoomStateAt("m-tie", "teams", 2, cfg, 1, 1000)
	tie.Phase = PhasePlaying
	tie.AddOrReconnectPlayer("u1", "red", []uint8{0}, 1000)
	tie.AddOrReconnectPlayer("u2", "blue", []uint8{0}, 1000)
	tie.Players[0].Kills = 3
	tie.Players[1].Kills = 3
	tie.finishMatch(7000)
	if tie.WinnerTeam != "" {
		t.Fatalf("expected empty winner on team tie, got %q", tie.WinnerTeam)
	}

	// FFA -> always "" (JSON null)
	ffa := NewRoomStateAt("m-ffa", "ffa", 2, cfg, 1, 1000)
	ffa.Phase = PhasePlaying
	ffa.AddOrReconnectPlayer("u1", "none", []uint8{0}, 1000)
	ffa.AddOrReconnectPlayer("u2", "none", []uint8{0}, 1000)
	ffa.Players[0].Kills = 10
	ffa.Players[1].Kills = 1
	ffa.finishMatch(8000)
	if ffa.WinnerTeam != "" {
		t.Fatalf("expected empty winner_team for FFA, got %q", ffa.WinnerTeam)
	}

	// Team total kills wins even when losing team has highest individual killer (2+2=4 > 3).
	teamSum := NewRoomStateAt("m-sum", "teams", 4, cfg, 1, 1000)
	teamSum.Phase = PhasePlaying
	teamSum.AddOrReconnectPlayer("r1", "red", []uint8{0}, 1000)
	teamSum.AddOrReconnectPlayer("r2", "red", []uint8{0}, 1000)
	teamSum.AddOrReconnectPlayer("b1", "blue", []uint8{0}, 1000)
	teamSum.AddOrReconnectPlayer("b2", "blue", []uint8{0}, 1000)
	teamSum.Players[0].Kills = 2
	teamSum.Players[1].Kills = 2
	teamSum.Players[2].Kills = 3
	teamSum.Players[3].Kills = 0
	teamSum.finishMatch(9000)
	if teamSum.WinnerTeam != "red" {
		t.Fatalf("expected red team total (4 > 3) to win, got %q", teamSum.WinnerTeam)
	}
}
