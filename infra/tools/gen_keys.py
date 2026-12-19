"""Generate an Ed25519 keypair for match tickets and optional Phase 8 Go test vectors."""
from __future__ import annotations

import argparse
import base64
import json
import pathlib
from datetime import datetime, timedelta, timezone

import jwt
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import ed25519


def generate_keys_and_vector(out_dir: pathlib.Path, vector_path: pathlib.Path | None = None) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    priv = ed25519.Ed25519PrivateKey.generate()
    pub = priv.public_key()

    priv_pem = priv.private_bytes(
        encoding=serialization.Encoding.PEM,
        format=serialization.PrivateFormat.PKCS8,
        encryption_algorithm=serialization.NoEncryption(),
    )
    pub_pem = pub.public_bytes(
        encoding=serialization.Encoding.PEM,
        format=serialization.PublicFormat.SubjectPublicKeyInfo,
    )
    (out_dir / "ticket_ed25519_private.pem").write_bytes(priv_pem)
    (out_dir / "ticket_ed25519_public.pem").write_bytes(pub_pem)

    if vector_path is not None:
        vector_path.parent.mkdir(parents=True, exist_ok=True)
        now = datetime(2026, 12, 19, 12, 0, 0, tzinfo=timezone.utc)
        claims = {
            "iss": "lightwars-api",
            "aud": "lightwars-match",
            "sub": "11111111-1111-4111-8111-111111111111",
            "mid": "22222222-2222-4222-8222-222222222222",
            "room": "K9X4P2",
            "team": "blue",
            "name": "Player-1234",
            "mode": "teams",
            "cap": 6,
            "players": 4,
            "lo": ["pistol", "smg"],
            "jti": "33333333-3333-4333-8333-333333333333",
            "iat": int(now.timestamp()),
            "exp": int((now + timedelta(minutes=5)).timestamp()),
        }
        token = jwt.encode(claims, priv, algorithm="EdDSA", headers={"kid": "ticket-k1"})
        raw_pub = pub.public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)
        vector = {
            "kid": "ticket-k1",
            "alg": "EdDSA",
            "public_key_pem": pub_pem.decode("ascii"),
            "public_key_raw_b64url": base64.urlsafe_b64encode(raw_pub).rstrip(b"=").decode("ascii"),
            "sample_token": token,
            "expected_claims": claims,
        }
        vector_path.write_text(json.dumps(vector, indent=2), encoding="utf-8")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out-dir", type=pathlib.Path, default=pathlib.Path("keys"))
    parser.add_argument("--vector", type=pathlib.Path, default=None)
    args = parser.parse_args()
    generate_keys_and_vector(args.out_dir, args.vector)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
