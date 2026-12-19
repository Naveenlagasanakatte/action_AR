package weapons

import (
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
)

func TestWeaponsGenMatchesSeedJSON(t *testing.T) {
	raw, err := os.ReadFile(filepath.Join("..", "..", "..", "infra", "seed", "weapon_catalog.json"))
	if err != nil {
		t.Fatalf("read seed json: %v", err)
	}
	var parsed struct {
		Weapons []struct {
			WeaponID   string `json:"weaponId"`
			Damage     int    `json:"damage"`
			FireRateMs int    `json:"fireRateMs"`
			MagSize    int    `json:"magSize"`
			ReloadMs   int    `json:"reloadMs"`
		} `json:"weapons"`
	}
	if err := json.Unmarshal(raw, &parsed); err != nil {
		t.Fatalf("unmarshal: %v", err)
	}
	if len(Catalog) != len(parsed.Weapons) {
		t.Fatalf("catalog length mismatch: got %d, want %d", len(Catalog), len(parsed.Weapons))
	}
	for i, w := range parsed.Weapons {
		c := Catalog[i]
		if c.WeaponID != w.WeaponID || c.Damage != w.Damage || c.FireRateMs != w.FireRateMs || c.MagSize != w.MagSize || c.ReloadMs != w.ReloadMs {
			t.Fatalf("mismatch at %d: %+v vs %+v", i, c, w)
		}
	}
}
