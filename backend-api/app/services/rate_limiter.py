import logging
import time
from dataclasses import dataclass
from typing import Any

from app.errors import ApiError, ErrorCode

logger = logging.getLogger("lightwars.ratelimit")

LUA_SLIDING_WINDOW = """
local key = KEYS[1]
local now_ms = tonumber(ARGV[1])
local window_ms = tonumber(ARGV[2])
local limit = tonumber(ARGV[3])
local member = ARGV[4]

redis.call('ZREMRANGEBYSCORE', key, 0, now_ms - window_ms)
local count = redis.call('ZCARD', key)
if count >= limit then
    local oldest = redis.call('ZRANGE', key, 0, 0, 'WITHSCORES')
    local retry_ms = window_ms
    if oldest[2] then
        retry_ms = math.max(1000, window_ms - (now_ms - tonumber(oldest[2])))
    end
    return {0, math.ceil(retry_ms / 1000), 0}
end
redis.call('ZADD', key, now_ms, member)
redis.call('PEXPIRE', key, window_ms)
return {1, 0, limit - count - 1}
"""


@dataclass(frozen=True)
class RateLimitResult:
    allowed: bool
    retry_after_s: int
    remaining: int
    limit: int


class RateLimiter:
    def __init__(self, redis_client: Any) -> None:
        self._r = redis_client
        self._script = (
            redis_client.register_script(LUA_SLIDING_WINDOW)
            if redis_client is not None
            else None
        )

    async def check(
        self,
        key: str,
        limit: int,
        window_seconds: int,
        fail_closed: bool = False,
    ) -> RateLimitResult:
        if self._r is None or self._script is None:
            if fail_closed:
                raise ApiError(
                    503,
                    ErrorCode.RATE_LIMITED,
                    "Service Unavailable",
                    "Rate limiter unavailable.",
                )
            return RateLimitResult(True, 0, limit, limit)

        now_ms = int(time.time() * 1000)
        try:
            res = await self._script(
                keys=[f"rl:{key}"],
                args=[str(now_ms), str(window_seconds * 1000), str(limit), f"{now_ms}:{id(self)}"],
            )
            allowed = int(res[0]) == 1
            return RateLimitResult(allowed, int(res[1]), int(res[2]), limit)
        except Exception as exc:
            logger.error("Redis rate limiter error on key=%s: %s", key, exc)
            if fail_closed:
                raise ApiError(
                    503,
                    ErrorCode.RATE_LIMITED,
                    "Service Unavailable",
                    "Rate limiter unavailable.",
                ) from exc
            return RateLimitResult(True, 0, limit, limit)
