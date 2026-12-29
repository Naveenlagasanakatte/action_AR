import base64
import hashlib
import secrets
import uuid
from datetime import datetime, timedelta
from typing import Any

import jwt
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import ed25519


def generate_refresh_token() -> str:
    return secrets.token_urlsafe(32)  # >= 256 bits


def hash_refresh_token(raw_token: str) -> str:
    return hashlib.sha256(raw_token.encode("utf-8")).hexdigest()


class AccessTokenService:
    def __init__(
        self,
        keys: list[str],
        active_kid: str,
        issuer: str,
        audience: str,
        ttl_seconds: int = 900,
    ) -> None:
        if not keys:
            raise ValueError("At least one JWT signing key is required")
        self._keys = keys
        self._active_kid = active_kid
        self._issuer = issuer
        self._audience = audience
        self._ttl_seconds = ttl_seconds

    def issue(self, user_id: str, now: datetime) -> str:
        exp = now + timedelta(seconds=self._ttl_seconds)
        payload = {
            "iss": self._issuer,
            "aud": self._audience,
            "sub": user_id,
            "iat": int(now.timestamp()),
            "exp": int(exp.timestamp()),
            "jti": str(uuid.uuid4()),
            "typ": "access",
        }
        return jwt.encode(
            payload,
            self._keys[0],
            algorithm="HS256",
            headers={"kid": self._active_kid},
        )

    def decode(self, token: str, now: datetime | None = None) -> dict[str, Any]:
        last_err: Exception | None = None
        options: Any = {"require": ["iss", "aud", "sub", "iat", "exp", "jti", "typ"]}
        for key in self._keys:
            try:
                claims: dict[str, Any] = jwt.decode(
                    token,
                    key,
                    algorithms=["HS256"],
                    issuer=self._issuer,
                    audience=self._audience,
                    leeway=30,
                    options=options,
                )
                if claims.get("typ") != "access":
                    raise jwt.InvalidTokenError("Invalid token typ")
                if now is not None and int(claims["exp"]) < int(now.timestamp()) - 30:
                    raise jwt.ExpiredSignatureError("Token expired")
                return claims
            except jwt.InvalidTokenError as exc:
                last_err = exc
        raise last_err or jwt.InvalidTokenError("Invalid token")


class MatchTicketService:
    def __init__(
        self,
        private_key: ed25519.Ed25519PrivateKey | None = None,
        kid: str = "ticket-k1",
        issuer: str = "lightwars-api",
        audience: str = "lightwars-match",
        ttl_seconds: int = 300,
    ) -> None:
        self._private_key = private_key or ed25519.Ed25519PrivateKey.generate()
        self._public_key = self._private_key.public_key()
        self._kid = kid
        self._issuer = issuer
        self._audience = audience
        self._ttl_seconds = min(300, ttl_seconds)

    @property
    def public_key(self) -> ed25519.Ed25519PublicKey:
        return self._public_key

    def issue(
        self,
        user_id: str,
        match_id: str,
        room_code: str,
        team: str,
        display_name: str,
        now: datetime,
        mode: str = "ffa",
        cap: int = 4,
        players: int = 2,
        lo: list[str] | None = None,
    ) -> str:
        exp = now + timedelta(seconds=self._ttl_seconds)
        payload = {
            "iss": self._issuer,
            "aud": self._audience,
            "sub": user_id,
            "mid": match_id,
            "room": room_code,
            "team": team,
            "name": display_name,
            "mode": mode,
            "cap": cap,
            "players": players,
            "lo": (lo or ["pistol"])[:3],
            "jti": str(uuid.uuid4()),
            "iat": int(now.timestamp()),
            "exp": int(exp.timestamp()),
        }
        return jwt.encode(payload, self._private_key, algorithm="EdDSA", headers={"kid": self._kid})

    def verify(self, token: str) -> dict[str, Any]:
        return jwt.decode(
            token,
            self._public_key,
            algorithms=["EdDSA"],
            issuer=self._issuer,
            audience=self._audience,
            leeway=15,
            options={
                "require": [
                    "iss", "aud", "sub", "mid", "room", "team", "name", "jti", "iat", "exp",
                ],
            },
        )

    def jwks(self) -> dict[str, Any]:
        raw_pub = self._public_key.public_bytes(
            encoding=serialization.Encoding.Raw,
            format=serialization.PublicFormat.Raw,
        )
        x_b64 = base64.urlsafe_b64encode(raw_pub).rstrip(b"=").decode("ascii")
        return {
            "keys": [
                {
                    "kty": "OKP",
                    "crv": "Ed25519",
                    "kid": self._kid,
                    "use": "sig",
                    "alg": "EdDSA",
                    "x": x_b64,
                }
            ]
        }
