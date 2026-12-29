from typing import Annotated, Any, Literal, cast

from fastapi import APIRouter, Depends, Request
from pydantic import BaseModel, ConfigDict, Field
from sqlalchemy.ext.asyncio import AsyncSession

from app.deps import Clock, get_clock, get_current_user, get_db_session, get_settings_dep
from app.domain.economy import list_all_iap_products
from app.errors import ApiError, ErrorCode
from app.services.iap_service import (
    AppleStoreVerifier,
    GooglePlayVerifier,
    IapService,
    IReceiptVerifier,
    SandboxReceiptVerifier,
)

router = APIRouter(prefix="/v1/iap", tags=["In-App Purchases"])


class VerifyPurchaseRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    platform: Literal["apple", "google", "sandbox"]
    product_id: str = Field(min_length=1, max_length=128)
    store_transaction_id: str = Field(min_length=1, max_length=128)
    receipt_or_token: str = Field(min_length=1, max_length=8192)


class RestorePurchaseItem(BaseModel):
    model_config = ConfigDict(extra="forbid")
    product_id: str = Field(min_length=1, max_length=128)
    store_transaction_id: str = Field(min_length=1, max_length=128)
    receipt_or_token: str = Field(min_length=1, max_length=8192)


class RestorePurchasesRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    platform: Literal["apple", "google", "sandbox"]
    receipts: list[RestorePurchaseItem] = Field(min_length=1, max_length=32)


def _resolve_verifier(request: Request, platform: str, is_production: bool) -> IReceiptVerifier:
    override = getattr(request.app.state, "iap_verifier", None)
    if override is not None:
        return cast(IReceiptVerifier, override)
    if platform == "sandbox":
        if is_production:
            raise ApiError(
                403,
                ErrorCode.FORBIDDEN,
                "Sandbox Disabled",
                "Sandbox IAP is disabled in production.",
            )
        return SandboxReceiptVerifier()
    if platform == "apple":
        return AppleStoreVerifier(configured=False)
    return GooglePlayVerifier(configured=False)


@router.get("/products", summary="List cosmetic-only IAP products")
async def list_products() -> dict[str, Any]:
    return {
        "products": [
            {
                "product_id": p.product_id,
                "display_name": p.display_name,
                "description": p.description,
                "price_usd_cents": p.price_usd_cents,
                "granted_skin_ids": list(p.granted_skin_ids),
                "is_cosmetic_only": p.is_cosmetic_only,
            }
            for p in list_all_iap_products()
        ]
    }


@router.post("/verify", summary="Verify store receipt and grant entitlement idempotently")
async def verify_purchase(
    body: VerifyPurchaseRequest,
    request: Request,
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
    settings: Annotated[Any, Depends(get_settings_dep)],
) -> dict[str, Any]:
    verifier = _resolve_verifier(request, body.platform, settings.is_production)
    svc = IapService(db, verifier)
    return await svc.verify_and_grant(
        user,
        body.platform,
        body.product_id,
        body.store_transaction_id,
        body.receipt_or_token,
        clock.now(),
    )


@router.post("/restore", summary="Restore previous store purchases")
async def restore_purchases(
    body: RestorePurchasesRequest,
    request: Request,
    user: Annotated[Any, Depends(get_current_user)],
    db: Annotated[AsyncSession, Depends(get_db_session)],
    clock: Annotated[Clock, Depends(get_clock)],
    settings: Annotated[Any, Depends(get_settings_dep)],
) -> dict[str, Any]:
    verifier = _resolve_verifier(request, body.platform, settings.is_production)
    svc = IapService(db, verifier)
    results = []
    for item in body.receipts:
        results.append(
            await svc.verify_and_grant(
                user,
                body.platform,
                item.product_id,
                item.store_transaction_id,
                item.receipt_or_token,
                clock.now(),
            )
        )
    return {"restored": results}
