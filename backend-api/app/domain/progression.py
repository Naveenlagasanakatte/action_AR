from dataclasses import dataclass
from typing import Iterable, List, Tuple

MAX_LEVEL = 50


def xp_for_level(level: int) -> int:
    if level <= 1:
        return 0
    clamped = min(level, MAX_LEVEL)
    return 50 * clamped * (clamped - 1)


def level_from_xp(xp: int) -> int:
    if xp <= 0:
        return 1
    lvl = 1
    while lvl < MAX_LEVEL and xp >= xp_for_level(lvl + 1):
        lvl += 1
    return lvl


@dataclass(frozen=True)
class ProgressionInfo:
    xp: int
    level: int
    xp_into_level: int
    xp_for_next: int


def compute_progression(xp: int) -> ProgressionInfo:
    safe_xp = max(0, xp)
    lvl = level_from_xp(safe_xp)
    cur_floor = xp_for_level(lvl)
    if lvl >= MAX_LEVEL:
        return ProgressionInfo(xp=safe_xp, level=MAX_LEVEL, xp_into_level=0, xp_for_next=0)
    next_total = xp_for_level(lvl + 1)
    return ProgressionInfo(
        xp=safe_xp,
        level=lvl,
        xp_into_level=safe_xp - cur_floor,
        xp_for_next=next_total - cur_floor,
    )


def derive_unlocked_weapons(level: int, catalog: Iterable[Tuple[str, int]]) -> List[str]:
    return [wid for wid, unlock_lvl in catalog if unlock_lvl <= level]
