from collections.abc import Iterable
from dataclasses import dataclass


@dataclass(frozen=True)
class MvpCandidate:
    user_id: str
    kills: int
    deaths: int
    assists: int
    shots_fired: int
    shots_hit: int
    won: bool
    flagged: bool = False


def compute_mvp_score(c: MvpCandidate) -> int:
    if c.flagged:
        return -10_000_000
    acc = (c.shots_hit / c.shots_fired) if c.shots_fired > 0 else 0.0
    acc = max(0.0, min(1.0, acc))
    return (
        (max(0, c.kills) * 100)
        + (max(0, c.assists) * 40)
        + round(acc * 50)
        + (50 if c.won else 0)
        - (max(0, c.deaths) * 15)
    )


def select_mvp(candidates: Iterable[MvpCandidate]) -> str | None:
    """
    Deterministic MVP selection.
    Tie-breaker order:
      1. Highest MVP score
      2. Fewest deaths
      3. Highest accuracy
      4. Lexicographically smallest user_id
    """
    eligible = [c for c in candidates if not c.flagged]
    if not eligible:
        return None

    def sort_key(c: MvpCandidate) -> tuple[int, int, float, str]:
        acc = (c.shots_hit / c.shots_fired) if c.shots_fired > 0 else 0.0
        return (-compute_mvp_score(c), c.deaths, -acc, c.user_id)

    best = min(eligible, key=sort_key)
    return best.user_id
