package main

import (
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
)

type jsonCat struct {
	Weapons []struct {
		WeaponID   string `json:"weaponId"`
		Damage     int    `json:"damage"`
		FireRateMs int    `json:"fireRateMs"`
		MagSize    int    `json:"magSize"`
		ReloadMs   int    `json:"reloadMs"`
	} `json:"weapons"`
}

func main() {
	raw, err := os.ReadFile(filepath.Join("..", "..", "..", "infra", "seed", "weapon_catalog.json"))
	if err != nil {
		panic(err)
	}
	var cat jsonCat
	if err := json.Unmarshal(raw, &cat); err != nil {
		panic(err)
	}
	out := "// Code generated from /infra/seed/weapon_catalog.json; DO NOT EDIT.\n\npackage weapons\n\nvar Catalog = []WeaponSpec{\n"
	for i, w := range cat.Weapons {
		out += fmt.Sprintf("\t{Index: %d, WeaponID: %q, Damage: %d, FireRateMs: %d, MagSize: %d, ReloadMs: %d},\n",
			i, w.WeaponID, w.Damage, w.FireRateMs, w.MagSize, w.ReloadMs)
	}
	out += "}\n"
	if err := os.WriteFile("weapons_gen.go", []byte(out), 0644); err != nil {
		panic(err)
	}
}
