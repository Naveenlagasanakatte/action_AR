import uuid
from datetime import datetime
from typing import Any

from sqlalchemy import desc, select
from sqlalchemy.ext.asyncio import AsyncSession

from app.db.models import LeaderboardScore, User
from app.domain.leaderboard import daily_period_key, weekly_period_key


class LeaderboardService:
    GLOBAL_KEY = "lb:global"
    DAILY_TTL_S = 48 * 3600
    WEEKLY_TTL_S = 14 * 24 * 3600

    def __init__(self, db: AsyncSession, redis_client: Any = None) -> None:
        self._db = db
        self._redis = redis_client

    async def record_match_score(
        self,
        match_id: uuid.UUID,
        user_id: uuid.UUID,
        points: int,
        now: datetime,
    ) -> None:
        if points <= 0:
            return

        # Durable Postgres source of truth
        row = (
            await self._db.execute(select(LeaderboardScore)
                .where(LeaderboardScore.user_id == user_id))
        ).scalar_one_or_none()
        if row is None:
            row = LeaderboardScore(
                user_id=user_id,
                global_score=points,
                matches_played=1,
                updated_at=now,
            )
            self._db.add(row)
        else:
            row.global_score += points
            row.matches_played += 1
            row.updated_at = now

        if self._redis is None:
            return

        try:
            dedup_key = f"lb:applied:{match_id}:{user_id}"
            was_new = await self._redis.set(dedup_key, "1", ex=86400, nx=True)
            if not was_new:
                return

            uid_str = str(user_id)
            d_key = daily_period_key(now)
            w_key = weekly_period_key(now)

            await self._redis.zincrby(self.GLOBAL_KEY, points, uid_str)
            await self._redis.zincrby(d_key, points, uid_str)
            await self._redis.expire(d_key, self.DAILY_TTL_S)
            await self._redis.zincrby(w_key, points, uid_str)
            await self._redis.expire(w_key, self.WEEKLY_TTL_S)
        except Exception:
            # Redis failure must never break match result persistence; PG remains durable.
            pass

    async def get_board(
        self,
        board_type: str,
        now: datetime,
        limit: int = 20,
        offset: int = 0,
    ) -> dict[str, Any]:
        limit = max(1, min(100, limit))
        offset = max(0, offset)
        key = self._key_for_board(board_type, now)

        entries: list[dict[str, Any]] = []
        source = "redis"

        if self._redis is not None:
            try:
                raw = await self._redis.zrevrange(key, offset, offset + limit - 1, withscores=True)
                entries = await self._hydrate_entries(raw, offset)
            except Exception:
                source = "postgres_fallback"
                entries = await self._fallback_pg_global(limit, offset)
        else:
            source = "postgres_fallback"
            entries = await self._fallback_pg_global(limit, offset)

        return {"board": board_type, "period_key": key, "source": source, "entries": entries}

    async def get_player_ranks(self, user_id: uuid.UUID, now: datetime) -> dict[str, Any]:
        uid_str = str(user_id)
        result: dict[str, Any] = {"user_id": uid_str, "global": None, "daily": None, "weekly": None}

        if self._redis is not None:
            try:
                for b_name, key in (
                    ("global", self.GLOBAL_KEY),
                    ("daily", daily_period_key(now)),
                    ("weekly", weekly_period_key(now)),
                ):
                    rank = await self._redis.zrevrank(key, uid_str)
                    score = await self._redis.zscore(key, uid_str)
                    if rank is not None and score is not None:
                        result[b_name] = {"rank": int(rank) + 1, "score": int(score)}
                return result
            except Exception:
                pass

        row = (
            await self._db.execute(select(LeaderboardScore)
                .where(LeaderboardScore.user_id == user_id))
        ).scalar_one_or_none()
        if row is not None:
            result["global"] = {"rank": 1, "score": int(row.global_score)}
        return result

    async def reconcile_global_from_postgres(self) -> int:
        if self._redis is None:
            return 0
        rows = (await self._db.execute(select(LeaderboardScore))).scalars().all()
        if not rows:
            return 0
        mapping = {str(r.user_id): float(r.global_score) for r in rows}
        await self._redis.delete(self.GLOBAL_KEY)
        await self._redis.zadd(self.GLOBAL_KEY, mapping)
        return len(mapping)

    def _key_for_board(self, board_type: str, now: datetime) -> str:
        if board_type == "daily":
            return daily_period_key(now)
        if board_type == "weekly":
            return weekly_period_key(now)
        return self.GLOBAL_KEY

    async def _hydrate_entries(
        self, raw_pairs: list[tuple[Any, Any]], offset: int
    ) -> list[dict[str, Any]]:
        if not raw_pairs:
            return []
        uuids = []
        for member, _ in raw_pairs:
            m_str = member.decode() if isinstance(member, bytes) else str(member)
            try:
                uuids.append(uuid.UUID(m_str))
            except ValueError:
                continue
        users = {}
        if uuids:
            u_rows = (await self._db.execute(select(User)
                .where(User.id.in_(uuids)))).scalars().all()
            users = {str(u.id): u.display_name for u in u_rows}

        out: list[dict[str, Any]] = []
        for idx, (member, score) in enumerate(raw_pairs):
            m_str = member.decode() if isinstance(member, bytes) else str(member)
            out.append(
                {
                    "rank": offset + idx + 1,
                    "user_id": m_str,
                    "display_name": users.get(m_str, "Player"),
                    "score": int(score),
                }
            )
        return out

    async def _fallback_pg_global(self, limit: int, offset: int) -> list[dict[str, Any]]:
        rows = (
            await self._db.execute(
                select(LeaderboardScore, User.display_name)
                .join(User, User.id == LeaderboardScore.user_id)
                .order_by(desc(LeaderboardScore.global_score), LeaderboardScore.user_id)
                .offset(offset)
                .limit(limit)
            )
        ).all()
        return [
            {
                "rank": offset + idx + 1,
                "user_id": str(lb.user_id),
                "display_name": name,
                "score": int(lb.global_score),
            }
            for idx, (lb, name) in enumerate(rows)
        ]
