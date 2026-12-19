# Light Wars AR — Server Anti-Cheat & Claim Validation

## 1. Philosophy & Limitations (Honesty)
- **What this bounds**: The server owns ammo, fire rate, reload timing, equip switch delay, HP/shield/respawn, and trust scoring, bounding the maximum damage rate and range any client can claim.
- **What this does NOT stop**: A modified client sending perfectly plausible claims within all rate, range, and headshot thresholds, or two colluding players. Claim validation bounds damage; it does not prove a visual hit occurred on-device.

## 2. 12-Step Cheap-First Validation Pipeline
Shot-level failures (Steps 0–6) **drop** the shot without consuming ammo. Hit-level failures (Steps 7–11) **downgrade** the claim to a `Miss` while consuming ammo and counting `shots_fired`.

| Step | Check | Failure Class |
| :---: | :--- | :--- |
| 0 | Packet size/version/type, session, seq window, duplicate | Drop / Ban threshold |
| 1 | Session packet rate limit (60 pps, burst 30) | Drop (`RateLimited`) |
| 2 | Claim time window `[-50 ms .. clamp(350 ms, max 500 ms)]` | Drop (`StaleClaim` / `FutureClaim`) |
| 3 | Duplicate `shotSeq` (replay) | Drop (`DuplicateShot`) |
| 4 | Shooter state at claim time (`Playing`, alive, weapon in loadout, not switching) | Drop |
| 5 | Fire interval (`>= fireRateMs - 2 ms`) + arrival token bucket | Drop (`FireRateExceeded`) |
| 6 | Ammo > 0 and not reloading | Drop (`AmmoEmpty` / `Reloading`) |
| 7 | Target exists, `!= shooter`, alive & not spawn-protected at claim time, team rule | Downgrade to Miss |
| 8 | Distance `0.8 m <= d <= 15.0 m * 1.1` | Downgrade (`OutOfRange`) |
| 9 | Confidence `>= 50%` | Downgrade (`LowConfidence`) |
| 10 | Soft pose plausibility (`|poseDist - claimedDist| > 3.0 m` when fresh -> small trust penalty, never rejects) | Trust penalty only |
| 11 | Zone plausibility (`> 5` consecutive headshots -> downgrade to `Body`; `> 70%` head ratio over last 20 hits `> 8 m` -> flag) | Downgrade / Flag |
| 12 | Apply damage (shield first, overflow to health) | Accepted |

## 3. Reason Codes & Trust Penalties (Initial Configurable Values)
- Trust starts at `100` (`0..100`), `+1` per `30 s` clean play.
- `< 70`: `result.flagged = true` (no XP granted on backend).
- `< 40`: **Shadow Mode** (damage ignored; client receives coarse `Missed` without knowing why).
- `< 20`: **Kick**.
- Penalties: `StaleClaim 0` (flag if `> 20%`), `FutureClaim -2`, `DuplicateShot -3`, `FireRateExceeded -3` (`-10` if 3+ in 10 s), `AmmoEmpty -1`, `Reloading -2`, `WeaponNotEquipped -10`, `ShooterDead/TargetDead/TargetProtected/FriendlyFire 0`, `SelfHit -10`, `TargetNotInMatch -5`, `OutOfRange -3`, `LowConfidence -2`, `PoseMismatch -1`, `HeadshotStreak -2`, `AccuracyOutlier -5`, `RateLimited -1`.
