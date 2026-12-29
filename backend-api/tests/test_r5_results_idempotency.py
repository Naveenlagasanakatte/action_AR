"""R5 cross-language HMAC compatibility and PostgreSQL 16 idempotency tests."""
import asyncio
import json
import os
import uuid
from datetime import UTC, datetime, timedelta

import pytest
from sqlalchemy import select
from sqlalchemy.ext.asyncio import async_sessionmaker, create_async_engine

from app.config import Settings
from app.db.models import LeaderboardScore, Match, MatchStat, PlayerReward, User
from app.errors import ApiError
from app.repositories.match_repo import MatchRepository
from app.services.match_service import MatchService


def test_hmac_cross_language_vector_and_rejections():
    secret = "test-hmac-secret-key"
    ts = "1767000000"
    body = (
        b'{"started_at":"2026-12-29T00:00:00Z","ended_at":"2026-12-29T00:05:00Z",'
        b'"winner_team":null,"players":[{"user_id":"11111111-1111-1111-1111-111111111111",'
        b'"team_id":"none","kills":3,"deaths":1,"shots_fired":10,"shots_hit":5,"flagged":false}]}'
    )
    sig = "ce7f6977161ca5e6df87bbfe079d4e6e148e40f064c7dcdca369cd8919b67dd3"
    keys = {"match-server": secret}

    # Exact Go vector verifies cleanly.
    MatchService.verify_hmac_signature(keys, "match-server", ts, sig, body, 1767000000)

    # Modified body rejected.
    with pytest.raises(ApiError) as exc_info:
        MatchService.verify_hmac_signature(keys, "match-server", ts, sig, body + b" ", 1767000000)
    assert exc_info.value.status_code == 401

    # Expired timestamp (> 60s skew) rejected.
    with pytest.raises(ApiError) as exc_info:
        MatchService.verify_hmac_signature(keys, "match-server", ts, sig, body, 1767000061)
    assert exc_info.value.status_code == 401


@pytest.mark.integration
def test_postgres_match_result_idempotency_conflict_concurrency_and_rollback():
    if not os.getenv("RUN_PG_INTEGRATION"):
        pytest.skip("Set RUN_PG_INTEGRATION=1 with PostgreSQL 16 running.")

    async def run_all() -> None:
        dsn = os.getenv(
            "TEST_POSTGRES_ASYNC_DSN",
            "postgresql+asyncpg://lightwars:lightwars_dev_only@localhost:5432/lightwars",
        )
        engine = create_async_engine(dsn)
        maker = async_sessionmaker(engine, expire_on_commit=False)
        settings = Settings()

        u1 = uuid.uuid4()
        u2 = uuid.uuid4()
        m_id = uuid.uuid4()
        m_rb = uuid.uuid4()
        now = datetime.now(UTC)
        started = now - timedelta(minutes=2)
        players = [
            {
                "user_id": str(u1),
                "team_id": "none",
                "kills": 4,
                "deaths": 1,
                "shots_fired": 10,
                "shots_hit": 6,
                "flagged": False,
            },
            {
                "user_id": str(u2),
                "team_id": "none",
                "kills": 1,
                "deaths": 4,
                "shots_fired": 8,
                "shots_hit": 2,
                "flagged": False,
            },
        ]

        try:
            # Seed users and matches
            async with maker() as db:
                db.add_all(
                    [
                        User(id=u1, display_name="P1", auth_provider="guest", xp=0, coins=0),
                        User(id=u2, display_name="P2", auth_provider="guest", xp=0, coins=0),
                    ]
                )
                await db.flush()
                repo = MatchRepository(db)
                await repo.create_match_with_roster(
                    m_id, "ffa", "R5AA11", started, [(u1, "none"), (u2, "none")]
                )
                await repo.create_match_with_roster(
                    m_rb, "ffa", "R5RB22", started, [(u1, "none"), (u2, "none")]
                )
                await db.commit()

            # 1) Concurrent duplicate submissions: exactly one applies, the other replays.
            async def submit_once() -> dict:
                async with maker() as db:
                    svc = MatchService(MatchRepository(db), None, settings)
                    res = await svc.record_internal_match_result(m_id, started, now, None, players)
                    await db.commit()
                    return res

            r1, r2 = await asyncio.gather(submit_once(), submit_once())
            replays = sorted([r1["idempotent_replay"], r2["idempotent_replay"]])
            assert replays == [False, True], f"unexpected replays: {r1} {r2}"

            # 2) Verify XP, coins, rewards, leaderboard recorded ONCE and FFA gives no win bonus.
            async with maker() as db:
                user1 = await db.get(User, u1)
                assert user1 is not None
                # FFA winner_team=None -> won=False: XP = 50 + 10*4 + round(50*0.6) = 120
                assert user1.xp == 120, f"expected 120 XP without false FFA win, got {user1.xp}"
                rewards = (
                    (await db.execute(select(PlayerReward).where(PlayerReward.user_id == u1)))
                    .scalars()
                    .all()
                )
                match_rewards = [r for r in rewards if r.source_id == str(m_id)]
                assert len(match_rewards) == 1
                lb = await db.get(LeaderboardScore, u1)
                assert lb is not None and lb.matches_played == 1
                stats = (
                    (await db.execute(select(MatchStat).where(MatchStat.match_id == m_id)))
                    .scalars()
                    .all()
                )
                assert len(stats) == 2

            # 3) Conflicting duplicate submission returns 409 Conflict.
            conflicting = [dict(players[0], kills=99), players[1]]
            async with maker() as db:
                svc = MatchService(MatchRepository(db), None, settings)
                with pytest.raises(ApiError) as exc_info:
                    await svc.record_internal_match_result(m_id, started, now, None, conflicting)
                assert exc_info.value.status_code == 409

            # 4) Transaction rollback on mid-flight error leaves match unfinalized & XP unchanged.
            async with maker() as db:
                u1_before = (await db.get(User, u1)).xp
            bad_players = [players[0], dict(players[1], shots_fired=1, shots_hit=5)]
            async with maker() as db:
                svc = MatchService(MatchRepository(db), None, settings)
                with pytest.raises(ApiError) as exc_info:
                    await svc.record_internal_match_result(m_rb, started, now, None, bad_players)
                assert exc_info.value.status_code == 422
                await db.rollback()
            async with maker() as db:
                m_check = await db.get(Match, m_rb)
                assert m_check is not None and m_check.ended_at is None
                assert (await db.get(User, u1)).xp == u1_before

            # 5) Sanity-check serialized JSON compatibility with Go vector shape.
            json.dumps({"winner_team": None, "players": players})
        finally:
            # Clean up test rows so local DB stays tidy.
            async with maker() as db:
                for mid in (m_id, m_rb):
                    obj = await db.get(Match, mid)
                    if obj is not None:
                        await db.delete(obj)
                for uid in (u1, u2):
                    obj = await db.get(User, uid)
                    if obj is not None:
                        await db.delete(obj)
                await db.commit()
            await engine.dispose()

    asyncio.run(run_all())
