"""CLI cleanup for expired or revoked refresh tokens."""
import asyncio
from datetime import datetime, timezone

from app.config import get_settings
from app.db.session import create_engine_and_sessionmaker
from app.repositories.auth_repo import AuthRepository


async def run() -> None:
    cfg = get_settings()
    engine, maker = create_engine_and_sessionmaker(cfg)
    async with maker() as db:
        deleted = await AuthRepository(db).purge_expired_or_revoked_tokens(datetime.now(timezone.utc))
        await db.commit()
    await engine.dispose()
    print(f"Purged {deleted} expired/revoked refresh token rows.")


if __name__ == "__main__":
    asyncio.run(run())
