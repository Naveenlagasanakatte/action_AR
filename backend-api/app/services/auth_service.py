import secrets
import uuid
from dataclasses import dataclass
from datetime import datetime, timedelta
from typing import Any, Protocol

from app.config import Settings
from app.domain.display_name import validate_display_name
from app.domain.tokens import AccessTokenService, generate_refresh_token, hash_refresh_token
from app.errors import ApiError, ErrorCode
from app.repositories.auth_repo import AuthRepository


class IAttestationVerifier(Protocol):
    async def verify(self, platform: str, token: str | None) -> bool: ...


class NoOpAttestationVerifier:
    """Default no-op attestation hook; Phase 10/12 wires Play Integrity & Apple App Attest."""

    async def verify(self, platform: str, token: str | None) -> bool:
        return True


@dataclass(frozen=True)
class VerifiedIdentity:
    provider: str
    subject: str
    email: str | None = None
    email_verified: bool = False


class IIdentityVerifier(Protocol):
    provider: str

    async def verify(self, credential: str) -> VerifiedIdentity: ...


class AppleIdentityVerifier:
    """Stub for Sign in with Apple.
    Real implementation must fetch Apple JWKS (https://appleid.apple.com/auth/keys),
    verify RS256 signature, iss == 'https://appleid.apple.com', aud == iOS bundle ID,
    exp, and nonce hash.
    """

    provider = "apple"

    async def verify(self, credential: str) -> VerifiedIdentity:
        raise ApiError(
            501,
            ErrorCode.NOT_CONFIGURED,
            "Not Configured",
            "Apple identity verification is not configured.",
        )


class GooglePlayGamesIdentityVerifier:
    """Stub for Google Play Games Services v2.
    Real implementation must exchange serverAuthCode via Google OAuth2 token endpoint,
    verify player_id / sub via Games API, and validate client_id audience.
    """

    provider = "google_play_games"

    async def verify(self, credential: str) -> VerifiedIdentity:
        raise ApiError(
            501,
            ErrorCode.NOT_CONFIGURED,
            "Not Configured",
            "Google Play Games verification is not configured.",
        )


class FakeIdentityVerifier:
    """Test-only verifier enabled ONLY when APP_ENV != production."""

    def __init__(self, provider: str = "fake") -> None:
        self.provider = provider

    async def verify(self, credential: str) -> VerifiedIdentity:
        if not credential or not credential.startswith("fake:"):
            raise ApiError(
                401,
                ErrorCode.UNAUTHORIZED,
                "Invalid Credential",
                "Invalid fake credential.",
            )
        sub = credential.split(":", 1)[1]
        return VerifiedIdentity(
            provider=self.provider,
            subject=sub,
            email=f"{sub}@example.com",
            email_verified=True,
        )


class AuthService:
    def __init__(
        self,
        repo: AuthRepository,
        token_svc: AccessTokenService,
        settings: Settings,
        verifiers: dict[str, IIdentityVerifier],
        attestation: IAttestationVerifier | None = None,
    ) -> None:
        self._repo = repo
        self._tokens = token_svc
        self._settings = settings
        self._verifiers = verifiers
        self._attestation = attestation or NoOpAttestationVerifier()

    async def guest_login(
        self, platform: str, display_name: str | None, user_agent: str | None, now: datetime
    ) -> dict[str, Any]:
        await self._attestation.verify(platform, None)
        name = (
            validate_display_name(display_name)
            if display_name
            else f"Player-{secrets.randbelow(9000) + 1000}"
        )
        user = await self._repo.create_user(name, "guest", now)
        return await self._issue_token_pair(
            user.id,
            user.display_name,
            user.auth_provider,
            uuid.uuid4(),
            user_agent,
            now,
        )

    async def refresh(
        self,
        raw_refresh: str,
        user_agent: str | None,
        now: datetime,
    ) -> dict[str, Any]:
        r_hash = hash_refresh_token(raw_refresh)
        row = await self._repo.get_refresh_by_hash_for_update(r_hash)
        if row is None or row.expires_at <= now:
            raise ApiError(
                401,
                ErrorCode.UNAUTHORIZED,
                "Invalid Refresh Token",
                "Refresh token is invalid or expired.",
            )

        user = await self._repo.get_user(row.user_id)
        if user is None or user.deleted_at is not None:
            raise ApiError(
                401,
                ErrorCode.UNAUTHORIZED,
                "Account Unavailable",
                "User account no longer active.",
            )

        if row.revoked_at is not None:
            # 10s mobile network grace window for just-rotated token
            grace = timedelta(seconds=self._settings.refresh_grace_seconds)
            if row.replaced_by is not None and (now - row.revoked_at) <= grace:
                raise ApiError(
                    409,
                    ErrorCode.REFRESH_IN_FLIGHT,
                    "Refresh In Flight",
                    "Token was just rotated; retry with the newest refresh token.",
                )
            # Reuse of already-rotated token -> revoke whole family!
            await self._repo.revoke_family(row.family_id, now)
            raise ApiError(
                401,
                ErrorCode.TOKEN_REUSE_DETECTED,
                "Token Reuse Detected",
                "Refresh token reuse detected; session family revoked.",
            )

        new_raw = generate_refresh_token()
        new_hash = hash_refresh_token(new_raw)
        new_row = await self._repo.create_refresh_token(
            row.user_id,
            row.family_id,
            new_hash,
            now,
            self._settings.refresh_ttl_seconds,
            user_agent,
        )
        row.revoked_at = now
        row.replaced_by = new_row.id

        access = self._tokens.issue(str(user.id), now)
        return {
            "access_token": access,
            "refresh_token": new_raw,
            "expires_in": self._settings.access_ttl_seconds,
            "user": {
                "id": str(user.id),
                "display_name": user.display_name,
                "auth_provider": user.auth_provider,
            },
        }

    async def logout(self, raw_refresh: str, now: datetime) -> None:
        row = await self._repo.get_refresh_by_hash_for_update(hash_refresh_token(raw_refresh))
        if row is not None:
            await self._repo.revoke_family(row.family_id, now)

    async def link_identity(
        self,
        user_id: uuid.UUID,
        provider: str,
        credential: str,
        now: datetime,
    ) -> dict[str, Any]:
        verified = await self._verify_provider(provider, credential)
        existing = await self._repo.get_identity(verified.provider, verified.subject)
        if existing is not None:
            if existing.user_id == user_id:
                return {"linked": True, "provider": verified.provider}
            raise ApiError(
                409,
                ErrorCode.IDENTITY_IN_USE,
                "Identity In Use",
                "This identity is already linked to another account.",
            )

        await self._repo.create_identity(
            user_id,
            verified.provider,
            verified.subject,
            verified.email,
            verified.email_verified,
            now,
        )
        user = await self._repo.get_user(user_id)
        if user is not None:
            user.auth_provider = verified.provider
            user.updated_at = now
        return {"linked": True, "provider": verified.provider}

    async def login_identity(
        self,
        provider: str,
        credential: str,
        user_agent: str | None,
        now: datetime,
    ) -> dict[str, Any]:
        verified = await self._verify_provider(provider, credential)
        existing = await self._repo.get_identity(verified.provider, verified.subject)
        if existing is None:
            raise ApiError(
                404,
                ErrorCode.NOT_FOUND,
                "Identity Not Found",
                "No account linked to this identity.",
            )
        user = await self._repo.get_user(existing.user_id)
        if user is None or user.deleted_at is not None:
            raise ApiError(
                401,
                ErrorCode.UNAUTHORIZED,
                "Account Deleted",
                "Account has been deleted.",
            )
        return await self._issue_token_pair(
            user.id,
            user.display_name,
            user.auth_provider,
            uuid.uuid4(),
            user_agent,
            now,
        )

    async def delete_me(self, user_id: uuid.UUID, now: datetime) -> None:
        await self._repo.anonymize_and_delete_user(user_id, now)

    async def _verify_provider(self, provider: str, credential: str) -> VerifiedIdentity:
        if provider == "fake" and self._settings.is_production:
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Disabled",
                "Fake verifier is disabled in production.",
            )
        verifier = self._verifiers.get(provider)
        if verifier is None:
            raise ApiError(
                400,
                ErrorCode.VALIDATION_ERROR,
                "Unknown Provider",
                f"Unsupported provider '{provider}'.",
            )
        return await verifier.verify(credential)

    async def _issue_token_pair(
        self, user_id: uuid.UUID, display_name: str, provider: str,
        family_id: uuid.UUID, user_agent: str | None, now: datetime
    ) -> dict[str, Any]:
        raw_refresh = generate_refresh_token()
        await self._repo.create_refresh_token(
            user_id,
            family_id,
            hash_refresh_token(raw_refresh),
            now,
            self._settings.refresh_ttl_seconds,
            user_agent,
        )
        access = self._tokens.issue(str(user_id), now)
        return {
            "access_token": access,
            "refresh_token": raw_refresh,
            "expires_in": self._settings.access_ttl_seconds,
            "user": {"id": str(user_id), "display_name": display_name, "auth_provider": provider},
        }
