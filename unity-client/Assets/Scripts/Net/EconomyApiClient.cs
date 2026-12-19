using System;
using System.Threading;
using System.Threading.Tasks;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Net
{
    /// <summary>
    /// FastAPI client extension for Phase 10 Progression, Loadouts, Leaderboards, and IAP verification.
    /// </summary>
    public sealed class EconomyApiClient
    {
        private readonly string _baseUrl;
        private readonly IHttpTransport _transport;
        private readonly Func<string> _accessTokenProvider;
        private readonly int _timeoutSeconds;

        public EconomyApiClient(
            string baseUrl,
            IHttpTransport transport,
            Func<string> accessTokenProvider,
            int timeoutSeconds = 10)
        {
            _baseUrl = (baseUrl ?? "http://localhost:8000").TrimEnd('/');
            _transport = transport ?? new UnityWebRequestHttpTransport();
            _accessTokenProvider = accessTokenProvider;
            _timeoutSeconds = Math.Max(2, timeoutSeconds);
        }

        public async Task<ApiResult<PlayerProfileData>> GetProfileAsync(CancellationToken ct = default)
        {
            HttpResponseData res = await SendAsync("GET", "/v1/me/profile", null, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ApiResult<PlayerProfileData>.Fail(res.StatusCode, "profile_error", res.ErrorMessage ?? res.Body);

            var dto = JsonUtility.FromJson<ProfileDto>(res.Body);
            return ApiResult<PlayerProfileData>.Ok(res.StatusCode, new PlayerProfileData
            {
                UserId = dto.id,
                Username = dto.username,
                Level = dto.level,
                Xp = dto.xp,
                XpIntoLevel = dto.xp_into_level,
                XpForNext = dto.xp_for_next,
                Coins = dto.coins,
                ActiveLoadoutSlot = dto.active_loadout_slot,
                PendingRewardsCount = dto.pending_rewards_count,
                UnlockedWeapons = dto.unlocked_weapons ?? Array.Empty<string>(),
                UnlockedTacticals = dto.unlocked_tacticals ?? Array.Empty<string>(),
                UnlockedSkins = dto.unlocked_skins ?? Array.Empty<string>(),
                CreatedAtIso = dto.created_at
            });
        }

        public async Task<ApiResult<LoadoutSlotData>> SaveCurrentLoadoutAsync(
            string weaponId,
            string tacticalItem,
            string skinId,
            CancellationToken ct = default)
        {
            string body = JsonUtility.ToJson(new PutLoadoutDto
            {
                weapon_id = weaponId,
                tactical_item = tacticalItem,
                skin_id = skinId
            });
            HttpResponseData res = await SendAsync("PUT", "/v1/me/loadouts/current", body, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ApiResult<LoadoutSlotData>.Fail(res.StatusCode, "loadout_error", res.Body);

            var dto = JsonUtility.FromJson<LoadoutDto>(res.Body);
            return ApiResult<LoadoutSlotData>.Ok(res.StatusCode, new LoadoutSlotData
            {
                SlotIndex = dto.slot,
                WeaponId = dto.weapon_id,
                TacticalItem = dto.tactical_item,
                SkinId = dto.skin_id
            });
        }

        public async Task<ApiResult<bool>> UnlockWeaponAsync(string weaponId, CancellationToken ct = default)
        {
            HttpResponseData res = await SendAsync("POST", $"/v1/weapons/{weaponId}/unlock", "{}", ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ApiResult<bool>.Fail(res.StatusCode, "unlock_error", res.Body);
            return ApiResult<bool>.Ok(res.StatusCode, true);
        }

        public async Task<ApiResult<LeaderboardEntryData[]>> GetLeaderboardAsync(
            string boardType,
            int limit = 20,
            int offset = 0,
            CancellationToken ct = default)
        {
            HttpResponseData res = await SendAsync("GET", $"/v1/leaderboards/{boardType}?limit={limit}&offset={offset}", null, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ApiResult<LeaderboardEntryData[]>.Fail(res.StatusCode, "leaderboard_error", res.Body);

            var dto = JsonUtility.FromJson<LeaderboardResponseDto>(res.Body);
            int len = dto.entries != null ? dto.entries.Length : 0;
            var arr = new LeaderboardEntryData[len];
            for (int i = 0; i < len; i++)
            {
                arr[i] = new LeaderboardEntryData
                {
                    Rank = dto.entries[i].rank,
                    UserId = dto.entries[i].user_id,
                    DisplayName = dto.entries[i].display_name,
                    Score = dto.entries[i].score
                };
            }
            return ApiResult<LeaderboardEntryData[]>.Ok(res.StatusCode, arr);
        }

        public async Task<ApiResult<string>> VerifyPurchaseAsync(
            string platform,
            string productId,
            string storeTransactionId,
            string receiptOrToken,
            CancellationToken ct = default)
        {
            string body = JsonUtility.ToJson(new VerifyIapDto
            {
                platform = platform,
                product_id = productId,
                store_transaction_id = storeTransactionId,
                receipt_or_token = receiptOrToken
            });
            HttpResponseData res = await SendAsync("POST", "/v1/iap/verify", body, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ApiResult<string>.Fail(res.StatusCode, "iap_verify_error", res.Body);

            var dto = JsonUtility.FromJson<VerifyIapResponseDto>(res.Body);
            return ApiResult<string>.Ok(res.StatusCode, dto.status);
        }

        private Task<HttpResponseData> SendAsync(string method, string path, string body, CancellationToken ct)
        {
            string token = _accessTokenProvider != null ? _accessTokenProvider() : null;
            return _transport.SendAsync(method, _baseUrl + path, body, token, _timeoutSeconds, ct);
        }

        [Serializable] private sealed class ProfileDto
        {
            public string id;
            public string username;
            public int level;
            public int xp;
            public int xp_into_level;
            public int xp_for_next;
            public int coins;
            public int active_loadout_slot;
            public int pending_rewards_count;
            public string[] unlocked_weapons;
            public string[] unlocked_tacticals;
            public string[] unlocked_skins;
            public string created_at;
        }
        [Serializable] private sealed class PutLoadoutDto { public string weapon_id; public string tactical_item; public string skin_id; }
        [Serializable] private sealed class LoadoutDto { public int slot; public string weapon_id; public string tactical_item; public string skin_id; }
        [Serializable] private sealed class LbEntryDto { public int rank; public string user_id; public string display_name; public int score; }
        [Serializable] private sealed class LeaderboardResponseDto { public LbEntryDto[] entries; }
        [Serializable] private sealed class VerifyIapDto { public string platform; public string product_id; public string store_transaction_id; public string receipt_or_token; }
        [Serializable] private sealed class VerifyIapResponseDto { public string status; }
    }
}
