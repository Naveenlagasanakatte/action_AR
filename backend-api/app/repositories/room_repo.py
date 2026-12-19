import json
import time
from typing import Any

# Lua scripts registered once per Redis client via register_script()
LUA_CREATE_ROOM = """
local room_key = KEYS[1]
local players_key = KEYS[2]
local user_room_key = KEYS[3]
local code = ARGV[1]
local user_id = ARGV[2]
local mode = ARGV[3]
local capacity = ARGV[4]
local created_at = ARGV[5]
local match_server = ARGV[6]
local player_json = ARGV[7]
local ttl = tonumber(ARGV[8])

local existing_code = redis.call('GET', user_room_key)
if existing_code then
    if redis.call('EXISTS', 'room:' .. existing_code) == 1 then
        return {'ALREADY_IN_ROOM', existing_code}
    else
        redis.call('DEL', user_room_key)
    end
end

if redis.call('EXISTS', room_key) == 1 then
    return {'COLLISION', code}
end

redis.call('HSET', room_key,
    'code', code,
    'mode', mode,
    'state', 'lobby',
    'host_id', user_id,
    'capacity', capacity,
    'created_at', created_at,
    'match_server', match_server,
    'match_id', '')
redis.call('HSET', players_key, user_id, player_json)
redis.call('SET', user_room_key, code, 'EX', ttl)
redis.call('EXPIRE', room_key, ttl)
redis.call('EXPIRE', players_key, ttl)
return {'OK', code}
"""

LUA_JOIN_ROOM = """
local room_key = KEYS[1]
local players_key = KEYS[2]
local user_room_key = KEYS[3]
local code = ARGV[1]
local user_id = ARGV[2]
local display_name = ARGV[3]
local joined_at = ARGV[4]
local ttl = tonumber(ARGV[5])

if redis.call('EXISTS', room_key) == 0 then
    return {'NOT_FOUND'}
end

local existing_member = redis.call('HGET', players_key, user_id)
if existing_member then
    redis.call('EXPIRE', room_key, ttl)
    redis.call('EXPIRE', players_key, ttl)
    redis.call('EXPIRE', user_room_key, ttl)
    return {'OK', 'IDEMPOTENT'}
end

local cur_room = redis.call('GET', user_room_key)
if cur_room then
    if cur_room ~= code and redis.call('EXISTS', 'room:' .. cur_room) == 1 then
        return {'ALREADY_IN_ROOM', cur_room}
    else
        redis.call('DEL', user_room_key)
    end
end

local state = redis.call('HGET', room_key, 'state')
if state ~= 'lobby' then
    return {'NOT_JOINABLE'}
end

local cap = tonumber(redis.call('HGET', room_key, 'capacity'))
local count = redis.call('HLEN', players_key)
if count >= cap then
    return {'FULL'}
end

local mode = redis.call('HGET', room_key, 'mode')
local team = 'none'
if mode == 'teams' then
    local red = 0
    local blue = 0
    local all_p = redis.call('HVALS', players_key)
    for _, pj in ipairs(all_p) do
        local p = cjson.decode(pj)
        if p['team'] == 'red' then red = red + 1 else blue = blue + 1 end
    end
    if blue <= red then team = 'blue' else team = 'red' end
end

local player_obj = cjson.encode({
    display_name=display_name,
    team=team,
    ready=false,
    joined_at=joined_at,
})
redis.call('HSET', players_key, user_id, player_obj)
redis.call('SET', user_room_key, code, 'EX', ttl)
redis.call('EXPIRE', room_key, ttl)
redis.call('EXPIRE', players_key, ttl)
return {'OK', team}
"""

LUA_LEAVE_ROOM = """
local room_key = KEYS[1]
local players_key = KEYS[2]
local user_room_key = KEYS[3]
local user_id = ARGV[1]
local ttl = tonumber(ARGV[2])

if redis.call('EXISTS', room_key) == 0 then
    redis.call('DEL', user_room_key)
    return {'NOT_FOUND'}
end

redis.call('HDEL', players_key, user_id)
redis.call('DEL', user_room_key)

local remaining = redis.call('HKEYS', players_key)
if #remaining == 0 then
    redis.call('DEL', room_key)
    redis.call('DEL', players_key)
    return {'CLOSED'}
end

local host_id = redis.call('HGET', room_key, 'host_id')
if host_id == user_id then
    local best_id = remaining[1]
    local best_ts = nil
    for _, uid in ipairs(remaining) do
        local p = cjson.decode(redis.call('HGET', players_key, uid))
        if best_ts == nil or p['joined_at'] < best_ts then
            best_ts = p['joined_at']
            best_id = uid
        end
    end
    redis.call('HSET', room_key, 'host_id', best_id)
end

redis.call('EXPIRE', room_key, ttl)
redis.call('EXPIRE', players_key, ttl)
return {'OK'}
"""

LUA_SET_READY = """
local room_key = KEYS[1]
local players_key = KEYS[2]
local user_id = ARGV[1]
local ready = ARGV[2] == '1'
local ttl = tonumber(ARGV[3])

if redis.call('EXISTS', room_key) == 0 then return {'NOT_FOUND'} end
local pj = redis.call('HGET', players_key, user_id)
if not pj then return {'NOT_MEMBER'} end

local p = cjson.decode(pj)
p['ready'] = ready
redis.call('HSET', players_key, user_id, cjson.encode(p))
redis.call('EXPIRE', room_key, ttl)
redis.call('EXPIRE', players_key, ttl)
return {'OK'}
"""

LUA_START_ROOM = """
local room_key = KEYS[1]
local players_key = KEYS[2]
local user_id = ARGV[1]
local match_id = ARGV[2]
local match_ttl = tonumber(ARGV[3])

if redis.call('EXISTS', room_key) == 0 then return {'NOT_FOUND'} end
if redis.call('HGET', room_key, 'host_id') ~= user_id then return {'FORBIDDEN'} end
if redis.call('HGET', room_key, 'state') ~= 'lobby' then return {'NOT_JOINABLE'} end

local all_vals = redis.call('HVALS', players_key)
if #all_vals < 2 then return {'TOO_FEW'} end

local mode = redis.call('HGET', room_key, 'mode')
local red = 0
local blue = 0
for _, pj in ipairs(all_vals) do
    local p = cjson.decode(pj)
    if not p['ready'] then return {'NOT_READY'} end
    if p['team'] == 'red' then red = red + 1
    elseif p['team'] == 'blue' then blue = blue + 1 end
end

if mode == 'teams' and (red == 0 or blue == 0) then
    return {'TEAMS_UNBALANCED'}
end

redis.call('HSET', room_key, 'state', 'starting', 'match_id', match_id)
redis.call('EXPIRE', room_key, match_ttl)
redis.call('EXPIRE', players_key, match_ttl)
return {'OK'}
"""

LUA_CLOSE_ROOM = """
local room_key = KEYS[1]
local players_key = KEYS[2]
local uids = redis.call('HKEYS', players_key)
for _, uid in ipairs(uids) do
    redis.call('DEL', 'user_room:' .. uid)
end
redis.call('DEL', room_key)
redis.call('DEL', players_key)
return {'OK'}
"""


class RedisRoomRepository:
    def __init__(self, redis_client: Any, max_ttl_seconds: int = 14400) -> None:
        self._r = redis_client
        self._max_ttl = max_ttl_seconds
        self._s_create = redis_client.register_script(LUA_CREATE_ROOM)
        self._s_join = redis_client.register_script(LUA_JOIN_ROOM)
        self._s_leave = redis_client.register_script(LUA_LEAVE_ROOM)
        self._s_ready = redis_client.register_script(LUA_SET_READY)
        self._s_start = redis_client.register_script(LUA_START_ROOM)
        self._s_close = redis_client.register_script(LUA_CLOSE_ROOM)

    def _effective_ttl(self, created_at: float, requested_ttl: int) -> int:
        elapsed = max(0, int(time.time() - created_at))
        remaining_cap = max(1, self._max_ttl - elapsed)
        return min(requested_ttl, remaining_cap)

    async def create_room(
        self, code: str, user_id: str, display_name: str, mode: str, capacity: int,
        match_server: dict[str, Any], ttl: int
    ) -> tuple[str, str | None]:
        now = time.time()
        team = "blue" if mode == "teams" else "none"
        p_json = json.dumps({
            "display_name": display_name,
            "team": team,
            "ready": False,
            "joined_at": now,
        })
        res = await self._s_create(
            keys=[f"room:{code}", f"room:{code}:players", f"user_room:{user_id}"],
            args=[
                code, user_id, mode, str(capacity), str(now),
                json.dumps(match_server), p_json, str(ttl),
            ],
        )
        status = res[0].decode() if isinstance(res[0], bytes) else res[0]
        extra = (res[1].decode() if isinstance(res[1], bytes) else res[1]) if len(res) > 1 else None
        return status, extra

    async def join_room(
        self,
        code: str,
        user_id: str,
        display_name: str,
        ttl: int,
    ) -> tuple[str, str | None]:
        now = time.time()
        meta = await self._r.hgetall(f"room:{code}")
        created_at = float(meta.get(b"created_at", now)) if meta else now
        eff_ttl = self._effective_ttl(created_at, ttl)
        res = await self._s_join(
            keys=[f"room:{code}", f"room:{code}:players", f"user_room:{user_id}"],
            args=[code, user_id, display_name, str(now), str(eff_ttl)],
        )
        status = res[0].decode() if isinstance(res[0], bytes) else res[0]
        extra = (res[1].decode() if isinstance(res[1], bytes) else res[1]) if len(res) > 1 else None
        return status, extra

    async def leave_room(self, code: str, user_id: str, ttl: int) -> str:
        res = await self._s_leave(
            keys=[f"room:{code}", f"room:{code}:players", f"user_room:{user_id}"],
            args=[user_id, str(ttl)],
        )
        return res[0].decode() if isinstance(res[0], bytes) else res[0]

    async def set_ready(self, code: str, user_id: str, ready: bool, ttl: int) -> str:
        res = await self._s_ready(
            keys=[f"room:{code}", f"room:{code}:players"],
            args=[user_id, "1" if ready else "0", str(ttl)],
        )
        return res[0].decode() if isinstance(res[0], bytes) else res[0]

    async def start_room(self, code: str, user_id: str, match_id: str, match_ttl: int) -> str:
        res = await self._s_start(
            keys=[f"room:{code}", f"room:{code}:players"],
            args=[user_id, match_id, str(match_ttl)],
        )
        return res[0].decode() if isinstance(res[0], bytes) else res[0]

    async def close_room(self, code: str) -> None:
        await self._s_close(keys=[f"room:{code}", f"room:{code}:players"], args=[])

    async def get_room(self, code: str) -> dict[str, Any] | None:
        raw_meta = await self._r.hgetall(f"room:{code}")
        if not raw_meta:
            return None
        meta = {(k.decode() if isinstance(k, bytes) else k): (v.decode() if isinstance(
            v,
            bytes,
        ) else v) for k, v in raw_meta.items()}
        raw_players = await self._r.hgetall(f"room:{code}:players")
        players: dict[str, dict[str, Any]] = {}
        for uid, pj in raw_players.items():
            u = uid.decode() if isinstance(uid, bytes) else uid
            p = pj.decode() if isinstance(pj, bytes) else pj
            players[u] = json.loads(p)
        ttl_rem = await self._r.ttl(f"room:{code}")
        return {
            "code": meta["code"],
            "mode": meta["mode"],
            "state": meta["state"],
            "host_id": meta["host_id"],
            "capacity": int(meta["capacity"]),
            "created_at": float(meta["created_at"]),
            "match_server": json.loads(meta["match_server"]),
            "match_id": meta.get("match_id", ""),
            "players": players,
            "ttl_remaining": max(0, int(ttl_rem)),
        }
