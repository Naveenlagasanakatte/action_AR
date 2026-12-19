from enum import Enum
from typing import Any

from fastapi import Request
from fastapi.exceptions import RequestValidationError
from fastapi.responses import JSONResponse


class ErrorCode(str, Enum):
    VALIDATION_ERROR = "validation_error"
    UNAUTHORIZED = "unauthorized"
    TOKEN_EXPIRED = "token_expired"
    TOKEN_REUSE_DETECTED = "token_reuse_detected"
    REFRESH_IN_FLIGHT = "refresh_in_flight"
    FORBIDDEN = "forbidden"
    NOT_FOUND = "not_found"
    ROOM_NOT_FOUND = "room_not_found"
    ROOM_FULL = "room_full"
    ROOM_NOT_JOINABLE = "room_not_joinable"
    ALREADY_IN_ROOM = "already_in_room"
    IDENTITY_IN_USE = "identity_in_use"
    NOT_IMPLEMENTED = "not_implemented"
    NOT_CONFIGURED = "not_configured"
    RATE_LIMITED = "rate_limited"
    PAYLOAD_TOO_LARGE = "payload_too_large"
    CODE_SPACE_EXHAUSTED = "code_space_exhausted"
    CONFLICT = "conflict"
    INTERNAL_ERROR = "internal_error"


class ApiError(Exception):
    def __init__(
        self,
        status_code: int,
        code: ErrorCode,
        title: str,
        detail: str,
        headers: dict[str, str] | None = None,
        extra: dict[str, Any] | None = None,
    ) -> None:
        self.status_code = status_code
        self.code = code
        self.title = title
        self.detail = detail
        self.headers = headers or {}
        self.extra = extra or {}


def problem_response(
    request: Request,
    status_code: int,
    code: ErrorCode,
    title: str,
    detail: str,
    headers: dict[str, str] | None = None,
    extra: dict[str, Any] | None = None,
) -> JSONResponse:
    req_id = getattr(request.state, "request_id", "")
    body: dict[str, Any] = {
        "type": f"https://lightwars.example.com/errors/{code.value}",
        "title": title,
        "status": status_code,
        "detail": detail,
        "code": code.value,
        "request_id": req_id,
    }
    if extra:
        body.update(extra)
    return JSONResponse(
        status_code=status_code,
        content=body,
        media_type="application/problem+json",
        headers=headers,
    )


async def api_error_handler(request: Request, exc: ApiError) -> JSONResponse:
    return problem_response(
        request,
        exc.status_code,
        exc.code,
        exc.title,
        exc.detail,
        exc.headers,
        exc.extra,
    )


async def validation_error_handler(request: Request, exc: RequestValidationError) -> JSONResponse:
    return problem_response(
        request,
        422,
        ErrorCode.VALIDATION_ERROR,
        "Validation Error",
        "Request payload or parameters failed validation.",
        extra={
            "errors": [
                {"loc": e["loc"], "msg": e["msg"], "type": e["type"]}
                for e in exc.errors()
            ],
        },
    )
