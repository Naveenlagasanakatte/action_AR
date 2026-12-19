//go:generate go run ./gen

package weapons

import "hash/fnv"

type WeaponSpec struct {
	Index      uint8
	WeaponID   string
	Damage     int
	FireRateMs int
	MagSize    int
	ReloadMs   int
}

func TableHash() uint32 {
	h := fnv.New32a()
	for _, w := range Catalog {
		_, _ = h.Write([]byte(w.WeaponID))
	}
	return h.Sum32()
}

func ByIndex(idx uint8) (WeaponSpec, bool) {
	if int(idx) >= len(Catalog) {
		return WeaponSpec{}, false
	}
	return Catalog[idx], true
}

func IndexOf(weaponID string) (uint8, bool) {
	for _, w := range Catalog {
		if w.WeaponID == weaponID {
			return w.Index, true
		}
	}
	return 0, false
}
