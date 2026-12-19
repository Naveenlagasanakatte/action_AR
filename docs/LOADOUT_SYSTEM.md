# Light Wars AR — Loadout System

- **Three-Slot Loadout**: `Primary Weapon` (`weapon_catalog`), `Tactical Item` (`emp_grenade`, `rocket`, `shield_boost`), and `Cosmetic Skin` (`default`, `cobalt_grid`, `solar_flare`, `obsidian_prism`).
- **Ownership Validation**: `EconomyService.validate_and_save_loadout` verifies `player_inventory` / level eligibility for all 3 slots before persisting to `user_loadouts`.
- **Endpoints**: `GET /v1/me/loadouts`, `GET /v1/me/loadouts/current`, `PUT /v1/me/loadouts/current`, `GET /v1/me/inventory`, `POST /v1/weapons/{weapon_id}/unlock`.
- **Go Server Sync**: Validated loadout weapon IDs are embedded in the EdDSA match ticket (`lo`), and `HandleTacticalUse` validates tactical ownership, charges, and cooldowns on the server.
