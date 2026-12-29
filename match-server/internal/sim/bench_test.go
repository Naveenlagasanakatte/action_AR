package sim

import (
	"testing"

	"github.com/lightwars/lightwars/match-server/internal/config"
)

func BenchmarkStepTick(b *testing.B) {
	cfg, _ := config.Load()
	r := NewRoomStateAt("bench", "ffa", 6, cfg, 42, 1_000_000)
	r.Phase = PhasePlaying
	names := [6]string{"u0", "u1", "u2", "u3", "u4", "u5"}
	for i := 0; i < 6; i++ {
		r.AddOrReconnectPlayer(names[i], "none", []uint8{0}, 1_000_000)
	}
	events := make([]OutEvent, 0, 32)
	b.ReportAllocs()
	b.ResetTimer()
	for i := 0; i < b.N; i++ {
		events = r.StepTick(1_000_000+int64(i)*50, 50, events[:0])
	}
}
