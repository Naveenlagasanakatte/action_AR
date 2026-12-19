# Light Wars AR — Game Economy

- **Soft Currency (`coins`)**: Earned from completed matches (`compute_match_coins`) and level-up rewards (`level_up_coin_bonus`).
- **Unlock Paths**: Weapons and tacticals unlock automatically by player level or early via earned `coins` (`POST /v1/weapons/{weapon_id}/unlock`).
- **Cosmetics**: Unlocked via progression/coins (`cobalt_grid`) or cosmetic-only IAP (`solar_flare`, `obsidian_prism`).
- **Source of Truth**: `/infra/seed/weapon_catalog.json` drives PostgreSQL (`weapon_catalog`) and Go (`weapons_gen.go`).
