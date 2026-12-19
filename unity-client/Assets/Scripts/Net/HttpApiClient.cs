using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LightWars.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace LightWars.Net
{
    public struct HttpResponseData
    {
        public int StatusCode;
        public string Body;
        public string RetryAfterHeader;
        public bool NetworkError;
        public string ErrorMessage;
    }

    public interface IHttpTransport
    {
        Task<HttpResponseData> SendAsync(
            string method,
            string url,
            string jsonBody,
            string bearerToken,
            int timeoutSeconds,
            CancellationToken ct);
    }

    public sealed class UnityWebRequestHttpTransport : IHttpTransport
    {
        public async Task<HttpResponseData> SendAsync(
            string method,
            string url,
            string jsonBody,
            string bearerToken,
            int timeoutSeconds,
            CancellationToken ct)
        {
            using var req = new UnityWebRequest(url, method);
            req.timeout = timeoutSeconds;
            req.downloadHandler = new DownloadHandlerBuffer();

            if (!string.IsNullOrEmpty(jsonBody))
            {
                byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);
                req.uploadHandler = new UploadHandlerRaw(bodyBytes);
                req.SetRequestHeader("Content-Type", "application/json");
            }
            req.SetRequestHeader("Accept", "application/json, application/problem+json");
            if (!string.IsNullOrEmpty(bearerToken))
            {
                req.SetRequestHeader("Authorization", "Bearer " + bearerToken);
            }

            UnityWebRequestAsyncOperation op = req.SendWebRequest();
            while (!op.isDone)
            {
                if (ct.IsCancellationRequested)
                {
                    req.Abort();
                    ct.ThrowIfCancellationRequested();
                }
                await Task.Yield();
            }

            bool netErr = req.result == UnityWebRequest.Result.ConnectionError;
            return new HttpResponseData
            {
                StatusCode = (int)req.responseCode,
                Body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty,
                RetryAfterHeader = req.GetResponseHeader("Retry-After"),
                NetworkError = netErr,
                ErrorMessage = req.error
            };
        }
    }

    [Serializable]
    public sealed class ApiProblemDetails
    {
        public string type;
        public string title;
        public int status;
        public string detail;
        public string code;
        public string request_id;
    }

    public readonly struct ApiResult<T>
    {
        public readonly bool Success;
        public readonly int StatusCode;
        public readonly T Data;
        public readonly string ErrorCode;
        public readonly string ErrorMessage;
        public readonly string RequestId;

        public ApiResult(bool success, int statusCode, T data, string errorCode, string errorMessage, string requestId)
        {
            Success = success;
            StatusCode = statusCode;
            Data = data;
            ErrorCode = errorCode;
            ErrorMessage = errorMessage;
            RequestId = requestId;
        }

        public static ApiResult<T> Ok(int status, T data) => new ApiResult<T>(true, status, data, null, null, null);
        public static ApiResult<T> Fail(int status, string code, string message, string reqId = null) =>
            new ApiResult<T>(false, status, default, code, message, reqId);
    }

    /// <summary>
    /// FastAPI (/v1) REST client implementing Phase 7 endpoints, RFC 7807 error parsing,
    /// automatic single-flight token refresh on 401, 409 refresh_in_flight backoff, and 429 Retry-After.
    /// Never logs access_token, refresh_token, or match tickets.
    /// </summary>
    public sealed class HttpApiClient
    {
        private readonly string _baseUrl;
        private readonly IHttpTransport _transport;
        private readonly ITokenStore _tokenStore;
        private readonly ITimeSource _time;
        private readonly int _timeoutSeconds;

        private string _accessToken;
        private double _accessTokenExpirySec;
        private Task<bool> _inflightRefresh;

        public string CurrentUserId { get; private set; }
        public string CurrentDisplayName { get; private set; }
        public bool HasAccessToken => !string.IsNullOrEmpty(_accessToken);

        public HttpApiClient(
            string baseUrl,
            ITokenStore tokenStore,
            IHttpTransport transport = null,
            ITimeSource time = null,
            int timeoutSeconds = 10)
        {
            _baseUrl = (baseUrl ?? "http://localhost:8000").TrimEnd('/');
            _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
            _transport = transport ?? new UnityWebRequestHttpTransport();
            _time = time ?? new UnityTimeSource();
            _timeoutSeconds = Math.Max(2, timeoutSeconds);
        }

        public async Task<ApiResult<ClientConfigInfo>> GetConfigAsync(string clientVersion, CancellationToken ct = default)
        {
            HttpResponseData res = await SendWithRetryAsync("GET", "/v1/config", null, false, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<ClientConfigInfo>(res);

            var dto = JsonUtility.FromJson<ConfigResponseDto>(res.Body);
            bool forceUpdate = !string.IsNullOrEmpty(dto.min_client_version) &&
                               CompareSemver(clientVersion, dto.min_client_version) < 0;
            return ApiResult<ClientConfigInfo>.Ok(res.StatusCode, new ClientConfigInfo
            {
                MinClientVersion = dto.min_client_version,
                ServerTimeIso = dto.server_time,
                RoomTtlSeconds = dto.room_ttl_seconds,
                ForceUpdateRequired = forceUpdate
            });
        }

        public async Task<ApiResult<AuthTokens>> AuthenticateGuestAsync(
            string platform,
            string appVersion,
            string displayName = null,
            CancellationToken ct = default)
        {
            var req = new GuestAuthRequestDto
            {
                platform = platform,
                app_version = appVersion,
                display_name = string.IsNullOrWhiteSpace(displayName) ? null : displayName
            };
            HttpResponseData res = await SendWithRetryAsync("POST", "/v1/auth/guest", JsonUtility.ToJson(req), false, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<AuthTokens>(res);

            var dto = JsonUtility.FromJson<AuthResponseDto>(res.Body);
            ApplyAuthTokens(dto);
            return ApiResult<AuthTokens>.Ok(res.StatusCode, new AuthTokens
            {
                AccessToken = dto.access_token,
                RefreshToken = dto.refresh_token,
                ExpiresInSeconds = dto.expires_in,
                UserId = CurrentUserId,
                DisplayName = CurrentDisplayName
            });
        }

        public async Task<bool> RefreshTokenAsync(CancellationToken ct = default)
        {
            if (_inflightRefresh != null)
                return await _inflightRefresh;

            _inflightRefresh = RefreshInternalAsync(ct);
            try
            {
                return await _inflightRefresh;
            }
            finally
            {
                _inflightRefresh = null;
            }
        }

        private async Task<bool> RefreshInternalAsync(CancellationToken ct)
        {
            string refresh = _tokenStore.LoadRefreshToken();
            if (string.IsNullOrEmpty(refresh)) return false;

            string body = JsonUtility.ToJson(new RefreshRequestDto { refresh_token = refresh });
            for (int attempt = 0; attempt < 3; attempt++)
            {
                HttpResponseData res = await _transport.SendAsync(
                    "POST", _baseUrl + "/v1/auth/refresh", body, null, _timeoutSeconds, ct);

                if (res.StatusCode >= 200 && res.StatusCode < 300)
                {
                    var dto = JsonUtility.FromJson<AuthResponseDto>(res.Body);
                    ApplyAuthTokens(dto);
                    return true;
                }

                if (res.StatusCode == 409)
                {
                    // Phase 7 10s grace window: another in-flight refresh succeeded or is completing.
                    await Task.Delay(350 * (attempt + 1), ct);
                    continue;
                }

                if (res.StatusCode == 401)
                {
                    ClearSession();
                    return false;
                }

                if (res.NetworkError || res.StatusCode >= 500)
                {
                    await Task.Delay(300 * (attempt + 1), ct);
                    continue;
                }
                return false;
            }
            return false;
        }

        public async Task<ApiResult<RoomInfo>> CreateRoomAsync(MultiplayerGameMode mode, CancellationToken ct = default)
        {
            var req = new CreateRoomRequestDto
            {
                mode = mode == MultiplayerGameMode.Teams ? "teams" : "ffa",
                network_mode = "cloud"
            };
            HttpResponseData res = await SendAuthenticatedAsync("POST", "/v1/rooms", JsonUtility.ToJson(req), ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<RoomInfo>(res);

            return ApiResult<RoomInfo>.Ok(res.StatusCode, MapRoom(JsonUtility.FromJson<RoomResponseDto>(res.Body)));
        }

        public async Task<ApiResult<RoomInfo>> JoinRoomAsync(string code, CancellationToken ct = default)
        {
            string norm = NormalizeRoomCode(code);
            HttpResponseData res = await SendAuthenticatedAsync("POST", $"/v1/rooms/{norm}/join", "{}", ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<RoomInfo>(res);

            return ApiResult<RoomInfo>.Ok(res.StatusCode, MapRoom(JsonUtility.FromJson<RoomResponseDto>(res.Body)));
        }

        public async Task<ApiResult<RoomInfo>> GetRoomAsync(string code, CancellationToken ct = default)
        {
            string norm = NormalizeRoomCode(code);
            HttpResponseData res = await SendAuthenticatedAsync("GET", $"/v1/rooms/{norm}", null, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<RoomInfo>(res);

            return ApiResult<RoomInfo>.Ok(res.StatusCode, MapRoom(JsonUtility.FromJson<RoomResponseDto>(res.Body)));
        }

        public async Task<ApiResult<RoomInfo>> SetReadyAsync(string code, bool ready, CancellationToken ct = default)
        {
            string norm = NormalizeRoomCode(code);
            string body = JsonUtility.ToJson(new ReadyRequestDto { ready = ready });
            HttpResponseData res = await SendAuthenticatedAsync("POST", $"/v1/rooms/{norm}/ready", body, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<RoomInfo>(res);

            return ApiResult<RoomInfo>.Ok(res.StatusCode, MapRoom(JsonUtility.FromJson<RoomResponseDto>(res.Body)));
        }

        public async Task<ApiResult<bool>> LeaveRoomAsync(string code, CancellationToken ct = default)
        {
            string norm = NormalizeRoomCode(code);
            HttpResponseData res = await SendAuthenticatedAsync("POST", $"/v1/rooms/{norm}/leave", "{}", ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<bool>(res);

            return ApiResult<bool>.Ok(res.StatusCode, true);
        }

        public async Task<ApiResult<RoomInfo>> StartRoomAsync(string code, CancellationToken ct = default)
        {
            string norm = NormalizeRoomCode(code);
            HttpResponseData res = await SendAuthenticatedAsync("POST", $"/v1/rooms/{norm}/start", "{}", ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<RoomInfo>(res);

            return ApiResult<RoomInfo>.Ok(res.StatusCode, MapRoom(JsonUtility.FromJson<RoomResponseDto>(res.Body)));
        }

        public async Task<ApiResult<string>> GetRoomQrSvgAsync(string code, CancellationToken ct = default)
        {
            string norm = NormalizeRoomCode(code);
            HttpResponseData res = await SendAuthenticatedAsync("GET", $"/v1/rooms/{norm}/qr", null, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<string>(res);

            return ApiResult<string>.Ok(res.StatusCode, res.Body);
        }

        public async Task<ApiResult<string>> GetMatchTicketAsync(string code, CancellationToken ct = default)
        {
            string norm = NormalizeRoomCode(code);
            HttpResponseData res = await SendAuthenticatedAsync("GET", $"/v1/rooms/{norm}/ticket", null, ct);
            if (res.NetworkError || res.StatusCode < 200 || res.StatusCode >= 300)
                return ParseFailure<string>(res);

            var dto = JsonUtility.FromJson<TicketResponseDto>(res.Body);
            return ApiResult<string>.Ok(res.StatusCode, dto.ticket);
        }

        public void ClearSession()
        {
            _accessToken = null;
            _accessTokenExpirySec = 0;
            CurrentUserId = null;
            CurrentDisplayName = null;
            _tokenStore.Clear();
        }

        public static string NormalizeRoomCode(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var sb = new StringBuilder(6);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = char.ToUpperInvariant(raw[i]);
                if (c == '-' || c == ' ') continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        private async Task<HttpResponseData> SendAuthenticatedAsync(
            string method,
            string path,
            string jsonBody,
            CancellationToken ct)
        {
            if (string.IsNullOrEmpty(_accessToken) || _time.NowSeconds >= _accessTokenExpirySec - 15.0)
            {
                await RefreshTokenAsync(ct);
            }

            HttpResponseData res = await SendWithRetryAsync(method, path, jsonBody, true, ct);
            if (res.StatusCode == 401)
            {
                bool refreshed = await RefreshTokenAsync(ct);
                if (refreshed)
                {
                    res = await SendWithRetryAsync(method, path, jsonBody, true, ct);
                }
            }
            return res;
        }

        private async Task<HttpResponseData> SendWithRetryAsync(
            string method,
            string path,
            string jsonBody,
            bool useAuth,
            CancellationToken ct)
        {
            string url = _baseUrl + path;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                string bearer = useAuth ? _accessToken : null;
                HttpResponseData res = await _transport.SendAsync(method, url, jsonBody, bearer, _timeoutSeconds, ct);

                if (res.StatusCode == 429)
                {
                    int waitMs = 1000;
                    if (int.TryParse(res.RetryAfterHeader, out int sec) && sec > 0 && sec <= 10)
                        waitMs = sec * 1000;
                    await Task.Delay(waitMs, ct);
                    continue;
                }

                if ((res.NetworkError || res.StatusCode >= 500) && attempt < 2)
                {
                    await Task.Delay(250 * (attempt + 1), ct);
                    continue;
                }

                return res;
            }
            return new HttpResponseData { NetworkError = true, ErrorMessage = "Retries exhausted" };
        }

        private void ApplyAuthTokens(AuthResponseDto dto)
        {
            _accessToken = dto.access_token;
            _accessTokenExpirySec = _time.NowSeconds + Math.Max(30, dto.expires_in);
            if (!string.IsNullOrEmpty(dto.refresh_token))
            {
                _tokenStore.SaveRefreshToken(dto.refresh_token);
            }
            if (dto.user != null)
            {
                CurrentUserId = dto.user.id;
                CurrentDisplayName = dto.user.display_name;
            }
        }

        private static ApiResult<T> ParseFailure<T>(in HttpResponseData res)
        {
            if (res.NetworkError)
                return ApiResult<T>.Fail(0, "network_error", res.ErrorMessage ?? "Connection failed");

            if (!string.IsNullOrEmpty(res.Body))
            {
                try
                {
                    var prob = JsonUtility.FromJson<ApiProblemDetails>(res.Body);
                    if (!string.IsNullOrEmpty(prob.code))
                    {
                        return ApiResult<T>.Fail(res.StatusCode, prob.code, prob.detail ?? prob.title, prob.request_id);
                    }
                }
                catch { /* fallback below */ }
            }
            return ApiResult<T>.Fail(res.StatusCode, "http_error", $"HTTP {res.StatusCode}");
        }

        private static RoomInfo MapRoom(RoomResponseDto dto)
        {
            var players = new RoomPlayerInfo[dto.players != null ? dto.players.Length : 0];
            for (int i = 0; i < players.Length; i++)
            {
                RoomPlayerDto p = dto.players[i];
                players[i] = new RoomPlayerInfo
                {
                    UserId = p.user_id,
                    DisplayName = p.display_name,
                    Team = (byte)p.team,
                    Ready = p.ready,
                    IsHost = p.user_id == dto.host_id,
                    JoinedAtIso = p.joined_at
                };
            }

            return new RoomInfo
            {
                Code = dto.code,
                Mode = string.Equals(dto.mode, "teams", StringComparison.OrdinalIgnoreCase)
                    ? MultiplayerGameMode.Teams
                    : MultiplayerGameMode.FreeForAll,
                State = dto.state,
                Capacity = dto.capacity,
                HostId = dto.host_id,
                MatchId = dto.match_id,
                MatchServerHost = dto.match_server != null ? dto.match_server.host : string.Empty,
                MatchServerPort = dto.match_server != null ? dto.match_server.port : 0,
                MatchServerRegion = dto.match_server != null ? dto.match_server.region : string.Empty,
                ExpiresAtIso = dto.expires_at,
                Players = players
            };
        }

        private static int CompareSemver(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0;
            string[] pa = a.Split('.');
            string[] pb = b.Split('.');
            int len = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < len; i++)
            {
                int va = i < pa.Length && int.TryParse(pa[i], out int x) ? x : 0;
                int vb = i < pb.Length && int.TryParse(pb[i], out int y) ? y : 0;
                if (va != vb) return va.CompareTo(vb);
            }
            return 0;
        }

        [Serializable] private sealed class ConfigResponseDto { public string min_client_version; public string server_time; public int room_ttl_seconds; }
        [Serializable] private sealed class GuestAuthRequestDto { public string platform; public string app_version; public string display_name; }
        [Serializable] private sealed class RefreshRequestDto { public string refresh_token; }
        [Serializable] private sealed class UserDto { public string id; public string display_name; }
        [Serializable] private sealed class AuthResponseDto { public string access_token; public string refresh_token; public int expires_in; public UserDto user; }
        [Serializable] private sealed class CreateRoomRequestDto { public string mode; public string network_mode; }
        [Serializable] private sealed class ReadyRequestDto { public bool ready; }
        [Serializable] private sealed class MatchServerDto { public string host; public int port; public string region; }
        [Serializable] private sealed class RoomPlayerDto { public string user_id; public string display_name; public int team; public bool ready; public string joined_at; }
        [Serializable] private sealed class RoomResponseDto
        {
            public string code;
            public string mode;
            public string state;
            public int capacity;
            public string host_id;
            public string match_id;
            public string expires_at;
            public MatchServerDto match_server;
            public RoomPlayerDto[] players;
        }
        [Serializable] private sealed class TicketResponseDto { public string ticket; }
    }
}
