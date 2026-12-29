import uuid
from datetime import datetime, timedelta
from typing import Any

from sqlalchemy import delete, select, update
from sqlalchemy.engine import CursorResult
from sqlalchemy.ext.asyncio import AsyncSession

from app.db.models import AuthIdentity, RefreshToken, User


class AuthRepository:
    def __init__(self, session: AsyncSession) -> None:
        self._db = session

    async def create_user(self, display_name: str, provider: str, now: datetime) -> User:
        user = User(
            display_name=display_name,
            auth_provider=provider,
            created_at=now,
            updated_at=now,
        )
        self._db.add(user)
        await self._db.flush()
        return user

    async def get_user(self, user_id: uuid.UUID) -> User | None:
        res = await self._db.execute(select(User).where(User.id == user_id))
        return res.scalar_one_or_none()

    async def create_refresh_token(
        self, user_id: uuid.UUID, family_id: uuid.UUID, token_hash: str,
        now: datetime, ttl_seconds: int, user_agent: str | None
    ) -> RefreshToken:
        rt = RefreshToken(
            user_id=user_id,
            family_id=family_id,
            token_hash=token_hash,
            issued_at=now,
            expires_at=now + timedelta(seconds=ttl_seconds),
            user_agent=(user_agent or "")[:128],
        )
        self._db.add(rt)
        await self._db.flush()
        return rt

    async def get_refresh_by_hash_for_update(self, token_hash: str) -> RefreshToken | None:
        res = await self._db.execute(
            select(RefreshToken).where(RefreshToken.token_hash == token_hash).with_for_update()
        )
        return res.scalar_one_or_none()

    async def revoke_family(self, family_id: uuid.UUID, now: datetime) -> None:
        await self._db.execute(
            update(RefreshToken)
            .where(RefreshToken.family_id == family_id, RefreshToken.revoked_at.is_(None))
            .values(revoked_at=now)
        )

    async def revoke_all_user_tokens(self, user_id: uuid.UUID, now: datetime) -> None:
        await self._db.execute(
            update(RefreshToken)
            .where(RefreshToken.user_id == user_id, RefreshToken.revoked_at.is_(None))
            .values(revoked_at=now)
        )

    async def get_identity(self, provider: str, subject: str) -> AuthIdentity | None:
        res = await self._db.execute(
            select(AuthIdentity).where(
                AuthIdentity.provider == provider,
                AuthIdentity.provider_subject == subject,
            )
        )
        return res.scalar_one_or_none()

    async def create_identity(
        self, user_id: uuid.UUID, provider: str, subject: str,
        email: str | None, email_verified: bool, now: datetime
    ) -> AuthIdentity:
        ident = AuthIdentity(
            user_id=user_id,
            provider=provider,
            provider_subject=subject,
            email=email,
            email_verified=email_verified,
            created_at=now,
        )
        self._db.add(ident)
        await self._db.flush()
        return ident

    async def anonymize_and_delete_user(self, user_id: uuid.UUID, now: datetime) -> None:
        await self.revoke_all_user_tokens(user_id, now)
        await self._db.execute(delete(AuthIdentity).where(AuthIdentity.user_id == user_id))
        await self._db.execute(
            update(User)
            .where(User.id == user_id)
            .values(
                display_name="Deleted player",
                deleted_at=now,
                updated_at=now,
                auth_provider="deleted",
            )
        )
        await self._db.flush()

    async def purge_expired_or_revoked_tokens(self, cutoff: datetime) -> int:
        res: CursorResult[Any] = await self._db.execute(  # type: ignore[assignment]
            delete(RefreshToken).where(
                (RefreshToken.expires_at < cutoff)
                | (RefreshToken.revoked_at.is_not(None) & (RefreshToken.revoked_at < cutoff))
            )
        )
        return int(res.rowcount or 0)
