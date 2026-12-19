# Light Wars AR — Economy & Combat Balance

> **Note**: All figures below are initial data-driven baseline targets and have **not** yet been playtested on live multi-device cohorts.

## 1. Weapon Catalog (`/infra/seed/weapon_catalog.json`)
| Weapon ID | Display Name | Damage | Fire Rate (ms) | Mag Size | Reload (ms) | Unlock Level | Coin Cost |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| `pistol` | Pulse Pistol | 20 | 250 | 12 | 1200 | 1 | 0 (Starter) |
| `smg` | Arc SMG | 12 | 80 | 30 | 1800 | 2 | 150 |
| `rocket` | Photon Launcher | 100 | 1500 | 1 | 2500 | 5 | 400 |

## 2. Tactical Items (`backend-api/app/domain/economy.py` & Go `internal/sim`)
| Item ID | Cooldown | Radius | Effect | Unlock Level | Coin Cost |
| :--- | ---: | ---: | :--- | ---: | ---: |
| `emp_grenade` | 12 s | 4.0 m | 35 EMP damage, 3s disrupt | 1 | 0 (Starter) |
| `shield_boost` | 18 s | Self | +50 Shield (capped at 100) | 2 | 150 |
| `rocket` | 15 s | 3.0 m | 75 splash damage | 3 | 250 |

## 3. XP Curve & Coin Payouts (`progression.py` & `economy.py`)
- **Level XP threshold**: $\text{XP}(L) = 50 \cdot L \cdot (L - 1)$ up to `MAX_LEVEL = 50` (Lv2 = 100 XP, Lv3 = 300 XP, Lv5 = 1000 XP).
- **PvP XP**: $50 + 10 \cdot \text{kills} + (100 \text{ if win}) + \text{round}(50 \cdot \text{acc})$, capped at `500` per match (`min_duration_s = 60`).
- **Solo XP**: $20 \cdot \text{wave} + 5 \cdot \text{kills}$, capped at `250` per session.
- **Match Coins**: $20 + (30 \text{ if win}) + \min(40, 3 \cdot \text{kills}) + (25 \text{ if MVP})$.
- **Level-Up Bonus**: $50 + 10 \cdot \text{new\_level}$ coins (claimable idempotently via `POST /v1/me/rewards/claim`).

## 4. Competitive Fairness & Monetization Rules
- Zero pay-to-win: all weapons and tactical items are unlockable via level progression or earned soft currency (`coins`).
- IAP products (`com.lightwars.skin.solar_flare`, `com.lightwars.bundle.prism_pack`) grant **cosmetic skins only** with zero stat modifiers.
