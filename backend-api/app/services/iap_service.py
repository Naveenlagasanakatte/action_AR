import hashlib
import uuid
from dataclasses import dataclass
from datetime import datetime
from typing import Any, Protocol

from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.db.models import PlayerEntitlement, PlayerInventory, PurchaseTransaction, User
from app.domain.economy import IAP_PRODUCTS
from app.errors import ApiError, ErrorCode


@dataclass(frozen=True)
class ReceiptVerificationResult:
    valid: bool
    status: str  # "granted", "rejected", "pending", "refunded", "revoked"
    reason: str = ""


class IReceiptVerifier(Protocol):
    async def verify(
        self,
        platform: str,
        product_id: str,
        transaction_id: str,
        receipt_or_token: str,
    ) -> ReceiptVerificationResult:
        ...


class AppleStoreVerifier:
    """
    Production App Store Server API v2 JWS verifier stub.
    Requires APPLE_ISSUER_ID, APPLE_KEY_ID, APPLE_PRIVATE_KEY, and bundle ID.
    """

    def __init__(self, configured: bool = False) -> None:
        self._configured = configured

    async def verify(
        self,
        platform: str,
        product_id: str,
        transaction_id: str,
        receipt_or_token: str,
    ) -> ReceiptVerificationResult:
        if not self._configured:
            raise ApiError(
                503,
                ErrorCode.NOT_CONFIGURED,
                "Apple IAP Not Configured",
                "App Store Server API credentials are missing.",
            )
        return ReceiptVerificationResult(
            valid=False,
            status="rejected",
            reason="Not implemented without live Apple JWKS",
        )


class GooglePlayVerifier:
    """
    Production Google Play Developer API purchases.products.get verifier stub.
    Requires GOOGLE_SERVICE_ACCOUNT_JSON and package name.
    """

    def __init__(self, configured: bool = False) -> None:
        self._configured = configured

    async def verify(
        self,
        platform: str,
        product_id: str,
        transaction_id: str,
        receipt_or_token: str,
    ) -> ReceiptVerificationResult:
        if not self._configured:
            raise ApiError(
                503,
                ErrorCode.NOT_CONFIGURED,
                "Google IAP Not Configured",
                "Google Play service account credentials are missing.",
            )
        return ReceiptVerificationResult(
            valid=False,
            status="rejected",
            reason="Not implemented without live Play API",
        )


class SandboxReceiptVerifier:
    """Development/test verifier enabled only when ENV != production."""

    async def verify(
        self,
        platform: str,
        product_id: str,
        transaction_id: str,
        receipt_or_token: str,
    ) -> ReceiptVerificationResult:
        if receipt_or_token.startswith("REJECT"):
            return ReceiptVerificationResult(
                valid=False,
                status="rejected",
                reason="Sandbox rejected token",
            )
        if receipt_or_token.startswith("REFUND"):
            return ReceiptVerificationResult(
                valid=False,
                status="refunded",
                reason="Sandbox refunded",
            )
        if receipt_or_token.startswith("PENDING"):
            return ReceiptVerificationResult(
                valid=False,
                status="pending",
                reason="Awaiting store settlement",
            )
        return ReceiptVerificationResult(valid=True, status="granted", reason="Sandbox verified")


class IapService:
    def __init__(self, db: AsyncSession, verifier: IReceiptVerifier) -> None:
        self._db = db
        self._verifier = verifier

    async def verify_and_grant(
        self,
        user: User,
        platform: str,
        product_id: str,
        store_transaction_id: str,
        receipt_or_token: str,
        now: datetime,
    ) -> dict[str, Any]:
        spec = IAP_PRODUCTS.get(product_id)
        if spec is None:
            raise ApiError(
                404,
                ErrorCode.NOT_FOUND,
                "Unknown Product",
                f"Unknown IAP product '{product_id}'.",
            )

        token_hash = hashlib.sha256(receipt_or_token.encode("utf-8")).hexdigest()

        existing_tx = (
            await self._db.execute(
                select(PurchaseTransaction).where(
                    PurchaseTransaction.platform == platform,
                    PurchaseTransaction.store_transaction_id == store_transaction_id,
                )
            )
        ).scalar_one_or_none()

        if existing_tx is not None:
            if existing_tx.user_id != user.id:
                raise ApiError(
                    409,
                    ErrorCode.CONFLICT,
                    "Transaction Belongs To Another User",
                    "Duplicate store transaction.",
                )
            if existing_tx.status == "granted":
                return {
                    "transaction_id": str(existing_tx.id),
                    "product_id": product_id,
                    "status": "granted",
                    "already_granted": True,
                    "granted_skins": list(spec.granted_skin_ids),
                }

        tx = existing_tx or PurchaseTransaction(
            id=uuid.uuid4(),
            user_id=user.id,
            platform=platform,
            product_id=product_id,
            store_transaction_id=store_transaction_id,
            purchase_token_hash=token_hash,
            status="verification",
            created_at=now,
            updated_at=now,
        )
        if existing_tx is None:
            self._db.add(tx)
        else:
            tx.status = "verification"
            tx.updated_at = now

        res = await self._verifier.verify(
            platform,
            product_id,
            store_transaction_id,
            receipt_or_token,
        )
        tx.status = res.status
        tx.raw_status_reason = res.reason
        tx.updated_at = now

        if res.status in ("refunded", "revoked"):
            await self._revoke_entitlement(user.id, product_id, now)
            return {
                "transaction_id": str(tx.id),
                "product_id": product_id,
                "status": res.status,
                "already_granted": False,
                "granted_skins": [],
            }

        if not res.valid or res.status != "granted":
            return {
                "transaction_id": str(tx.id),
                "product_id": product_id,
                "status": res.status,
                "already_granted": False,
                "granted_skins": [],
            }

        tx.verified_at = now
        await self._grant_entitlement_and_skins(
            user.id,
            tx.id,
            product_id,
            spec.granted_skin_ids,
            now,
        )
        return {
            "transaction_id": str(tx.id),
            "product_id": product_id,
            "status": "granted",
            "already_granted": False,
            "granted_skins": list(spec.granted_skin_ids),
        }

    async def _grant_entitlement_and_skins(
        self,
        user_id: uuid.UUID,
        tx_id: uuid.UUID,
        product_id: str,
        skin_ids: tuple[str, ...],
        now: datetime,
    ) -> None:
        ent = (
            await self._db.execute(
                select(PlayerEntitlement).where(
                    PlayerEntitlement.user_id == user_id,
                    PlayerEntitlement.product_id == product_id,
                )
            )
        ).scalar_one_or_none()
        if ent is None:
            self._db.add(
                PlayerEntitlement(
                    id=uuid.uuid4(),
                    user_id=user_id,
                    product_id=product_id,
                    transaction_id=tx_id,
                    active=True,
                    granted_at=now,
                )
            )
        else:
            ent.active = True
            ent.revoked_at = None

        existing_skins = set(
            (
                await self._db.execute(
                    select(PlayerInventory.item_id).where(
                        PlayerInventory.user_id == user_id,
                        PlayerInventory.item_type == "skin",
                    )
                )
            )
            .scalars()
            .all()
        )
        for skin_id in skin_ids:
            if skin_id not in existing_skins:
                self._db.add(
                    PlayerInventory(
                        id=uuid.uuid4(),
                        user_id=user_id,
                        item_type="skin",
                        item_id=skin_id,
                        source="iap",
                        acquired_at=now,
                    )
                )

    async def _revoke_entitlement(self, user_id: uuid.UUID, product_id: str, now: datetime) -> None:
        ent = (
            await self._db.execute(
                select(PlayerEntitlement).where(
                    PlayerEntitlement.user_id == user_id,
                    PlayerEntitlement.product_id == product_id,
                )
            )
        ).scalar_one_or_none()
        if ent is not None:
            ent.active = False
            ent.revoked_at = now
