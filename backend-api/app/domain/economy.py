from dataclasses import dataclass
from typing import Any


@dataclass(frozen=True)
class TacticalItemSpec:
    item_id: str
    display_name: str
    description: str
    cooldown_ms: int
    effect_radius_m: float
    duration_ms: int
    damage: int
    shield_amount: int
    projectile_speed_mps: float
    unlock_level: int
    unlock_cost_coins: int


@dataclass(frozen=True)
class CosmeticSkinSpec:
    skin_id: str
    display_name: str
    rarity: str
    unlock_type: str  # "default", "level", "coins", "iap"
    unlock_level: int
    unlock_cost_coins: int
    iap_product_id: str | None


@dataclass(frozen=True)
class IapProductSpec:
    product_id: str
    display_name: str
    description: str
    price_usd_cents: int
    granted_skin_ids: tuple[str, ...]
    is_cosmetic_only: bool = True


TACTICAL_CATALOG: dict[str, TacticalItemSpec] = {
    "emp_grenade": TacticalItemSpec(
        item_id="emp_grenade",
        display_name="EMP Grenade",
        description="Disrupts shields and electronics within 4m.",
        cooldown_ms=12000,
        effect_radius_m=4.0,
        duration_ms=3000,
        damage=35,
        shield_amount=0,
        projectile_speed_mps=14.0,
        unlock_level=1,
        unlock_cost_coins=0,
    ),
    "rocket": TacticalItemSpec(
        item_id="rocket",
        display_name="Micro-Rocket",
        description="High-velocity explosive projectile with 3m splash.",
        cooldown_ms=15000,
        effect_radius_m=3.0,
        duration_ms=0,
        damage=75,
        shield_amount=0,
        projectile_speed_mps=22.0,
        unlock_level=3,
        unlock_cost_coins=250,
    ),
    "shield_boost": TacticalItemSpec(
        item_id="shield_boost",
        display_name="Aegis Shield Boost",
        description="Restores +50 tactical shield over 0.5s.",
        cooldown_ms=18000,
        effect_radius_m=0.0,
        duration_ms=4000,
        damage=0,
        shield_amount=50,
        projectile_speed_mps=0.0,
        unlock_level=2,
        unlock_cost_coins=150,
    ),
}

SKIN_CATALOG: dict[str, CosmeticSkinSpec] = {
    "default": CosmeticSkinSpec(
        skin_id="default",
        display_name="Standard Issue Matte",
        rarity="common",
        unlock_type="default",
        unlock_level=1,
        unlock_cost_coins=0,
        iap_product_id=None,
    ),
    "cobalt_grid": CosmeticSkinSpec(
        skin_id="cobalt_grid",
        display_name="Cobalt Holo-Grid",
        rarity="rare",
        unlock_type="coins",
        unlock_level=2,
        unlock_cost_coins=200,
        iap_product_id=None,
    ),
    "solar_flare": CosmeticSkinSpec(
        skin_id="solar_flare",
        display_name="Solar Flare Carbon",
        rarity="epic",
        unlock_type="iap",
        unlock_level=1,
        unlock_cost_coins=0,
        iap_product_id="com.lightwars.skin.solar_flare",
    ),
    "obsidian_prism": CosmeticSkinSpec(
        skin_id="obsidian_prism",
        display_name="Obsidian Prism",
        rarity="legendary",
        unlock_type="iap",
        unlock_level=1,
        unlock_cost_coins=0,
        iap_product_id="com.lightwars.bundle.prism_pack",
    ),
}

IAP_PRODUCTS: dict[str, IapProductSpec] = {
    "com.lightwars.skin.solar_flare": IapProductSpec(
        product_id="com.lightwars.skin.solar_flare",
        display_name="Solar Flare Weapon Skin",
        description="Cosmetic holographic finish for all blasters. Zero gameplay advantage.",
        price_usd_cents=299,
        granted_skin_ids=("solar_flare",),
        is_cosmetic_only=True,
    ),
    "com.lightwars.bundle.prism_pack": IapProductSpec(
        product_id="com.lightwars.bundle.prism_pack",
        display_name="Prism Cosmetic Bundle",
        description="Includes Obsidian Prism & Cobalt Holo-Grid cosmetic skins.",
        price_usd_cents=499,
        granted_skin_ids=("obsidian_prism", "cobalt_grid"),
        is_cosmetic_only=True,
    ),
}

WEAPON_METADATA: dict[str, dict[str, Any]] = {
    "pistol": {
        "category": "sidearm",
        "description": "Balanced semi-auto energy pistol.",
        "unlock_type": "level",
        "unlock_cost_coins": 0,
        "rarity": "common",
    },
    "smg": {
        "category": "automatic",
        "description": "High fire-rate close-quarters arc submachine gun.",
        "unlock_type": "level",
        "unlock_cost_coins": 150,
        "rarity": "uncommon",
    },
    "rocket": {
        "category": "heavy",
        "description": "Single-shot high-damage photon launcher.",
        "unlock_type": "level",
        "unlock_cost_coins": 400,
        "rarity": "rare",
    },
}


def compute_match_coins(won: bool, kills: int, is_mvp: bool) -> int:
    """Authoritative soft-currency payout per completed match."""
    base = 20
    win_bonus = 30 if won else 0
    kill_bonus = min(40, max(0, kills) * 3)
    mvp_bonus = 25 if is_mvp else 0
    return base + win_bonus + kill_bonus + mvp_bonus


def level_up_coin_bonus(new_level: int) -> int:
    return 50 + (max(1, new_level) * 10)


def list_all_tacticals() -> list[TacticalItemSpec]:
    return list(TACTICAL_CATALOG.values())


def list_all_skins() -> list[CosmeticSkinSpec]:
    return list(SKIN_CATALOG.values())


def list_all_iap_products() -> list[IapProductSpec]:
    return list(IAP_PRODUCTS.values())
