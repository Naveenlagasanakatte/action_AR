def compute_pvp_xp(
    kills: int,
    won: bool,
    shots_fired: int,
    shots_hit: int,
    duration_s: int,
    flagged: bool,
    cap: int = 500,
    min_duration_s: int = 60,
) -> int:
    if flagged or duration_s < min_duration_s:
        return 0
    acc = (shots_hit / shots_fired) if shots_fired > 0 else 0.0
    acc = max(0.0, min(1.0, acc))
    raw = 50 + (10 * max(0, kills)) + (100 if won else 0) + round(50 * acc)
    return min(cap, max(0, raw))


def compute_solo_xp(
    wave_reached: int,
    kills: int,
    shots_fired: int,
    shots_hit: int,
    duration_s: int,
    match_cap: int = 250,
) -> int:
    if wave_reached < 1 or duration_s < 5 or shots_hit > shots_fired:
        raise ValueError("Implausible solo match metrics")
    if kills > max(5, wave_reached * 15):
        raise ValueError("Implausible solo kill count for wave reached")
    raw = 20 * wave_reached + 5 * kills
    return min(match_cap, max(0, raw))
