from datetime import UTC, datetime


def compute_leaderboard_points(
    kills: int,
    won: bool,
    shots_fired: int,
    shots_hit: int,
    flagged: bool,
) -> int:
    if flagged:
        return 0
    acc = (shots_hit / shots_fired) if shots_fired > 0 else 0.0
    acc = max(0.0, min(1.0, acc))
    return (max(0, kills) * 100) + (500 if won else 0) + round(acc * 100)


def daily_period_key(now: datetime) -> str:
    utc = now.astimezone(UTC)
    return f"lb:daily:{utc.strftime('%Y%m%d')}"


def weekly_period_key(now: datetime) -> str:
    utc = now.astimezone(UTC)
    iso_year, iso_week, _ = utc.isocalendar()
    return f"lb:weekly:{iso_year}{iso_week:02d}"
