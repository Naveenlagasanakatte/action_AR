import uuid
from datetime import datetime
from typing import Any

from sqlalchemy import func, select, update
from sqlalchemy.ext.asyncio import AsyncSession

from app.db.models import Match, MatchStat, User, UserLoadout, WeaponCatalog


class MatchRepository:
    def __init__(self, session: AsyncSession) -> None:
        self._db = session

    async def get_weapon_catalog(self) -> list[WeaponCatalog]:
        res = await self._db.execute(select(WeaponCatalog).order_by(
            WeaponCatalog.unlock_level,
            WeaponCatalog.weapon_id,
        ))
        return list(res.scalars().all())

    async def get_weapon(self, weapon_id: str) -> WeaponCatalog | None:
        res = await self._db.execute(select(WeaponCatalog)
            .where(WeaponCatalog.weapon_id == weapon_id))
        return res.scalar_one_or_none()

    async def get_user_stats_aggregate(self, user_id: uuid.UUID) -> dict[str, Any]:
        res = await self._db.execute(
            select(
                func.count(MatchStat.id),
                func.coalesce(func.sum(MatchStat.kills), 0),
                func.coalesce(func.sum(MatchStat.deaths), 0),
                func.coalesce(func.sum(MatchStat.shots_fired), 0),
                func.coalesce(func.sum(MatchStat.shots_hit), 0),
            ).where(MatchStat.user_id == user_id)
        )
        row = res.one()
        matches_count = int(row[0])
        kills, deaths, fired, hit = int(row[1]), int(row[2]), int(row[3]), int(row[4])
        kd = round(kills / deaths, 3) if deaths > 0 else float(kills)
        acc = round(hit / fired, 4) if fired > 0 else 0.0
        return {
            "matches": matches_count,
            "kills": kills,
            "deaths": deaths,
            "shots_fired": fired,
            "shots_hit": hit,
            "kd": kd,
            "accuracy": acc,
        }

    async def get_loadout(self, user_id: uuid.UUID, slot_index: int) -> UserLoadout | None:
        res = await self._db.execute(
            select(UserLoadout).where(
                UserLoadout.user_id == user_id,
                UserLoadout.slot_index == slot_index,
            )
        )
        return res.scalar_one_or_none()

    async def upsert_loadout(
        self, user_id: uuid.UUID, slot_index: int, weapon_id: str, tactical_item: str, skin_id: str
    ) -> UserLoadout:
        existing = await self.get_loadout(user_id, slot_index)
        if existing is not None:
            existing.weapon_id = weapon_id
            existing.tactical_item = tactical_item
            existing.skin_id = skin_id
            await self._db.flush()
            return existing
        row = UserLoadout(
            user_id=user_id,
            slot_index=slot_index,
            weapon_id=weapon_id,
            tactical_item=tactical_item,
            skin_id=skin_id,
        )
        self._db.add(row)
        await self._db.flush()
        return row

    async def create_match_with_roster(
        self, match_id: uuid.UUID, mode: str, room_code: str | None, started_at: datetime,
        roster: list[tuple[uuid.UUID, str]]
    ) -> Match:
        m = Match(id=match_id, mode=mode, room_code=room_code, started_at=started_at)
        self._db.add(m)
        await self._db.flush()
        for uid, team in roster:
            self._db.add(MatchStat(match_id=match_id, user_id=uid, team_id=team))
        await self._db.flush()
        return m

    async def get_match_for_update(self, match_id: uuid.UUID) -> Match | None:
        res = await self._db.execute(select(Match).where(Match.id == match_id).with_for_update())
        return res.scalar_one_or_none()

    async def get_match_stats(self, match_id: uuid.UUID) -> list[MatchStat]:
        res = await self._db.execute(select(MatchStat).where(MatchStat.match_id == match_id))
        return list(res.scalars().all())

    async def add_user_xp(self, user_id: uuid.UUID, delta_xp: int) -> None:
        if delta_xp <= 0:
            return
        await self._db.execute(update(User).where(User.id == user_id).values(xp=User.xp + delta_xp))
