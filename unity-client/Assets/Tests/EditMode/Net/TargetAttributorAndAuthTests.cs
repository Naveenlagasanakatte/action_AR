using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LightWars.Core;
using LightWars.Meta;
using LightWars.Vision;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Net.Tests
{
    public sealed class TargetAttributorAndAuthTests
    {
        private sealed class FakePoseSource : IRemotePlayerPoseSource
        {
            public readonly List<MatchPlayerState> Players = new List<MatchPlayerState>();
            public byte LocalPlayerSlot { get; set; } = 1;
            public byte LocalPlayerTeam { get; set; } = 0;
            public MultiplayerGameMode CurrentMode { get; set; } = MultiplayerGameMode.FreeForAll;

            public int GetActivePlayers(MatchPlayerState[] buffer)
            {
                int count = Mathf.Min(Players.Count, buffer.Length);
                for (int i = 0; i < count; i++) buffer[i] = Players[i];
                return count;
            }
        }

        private sealed class FakeHttpTransport : IHttpTransport
        {
            public readonly Queue<HttpResponseData> Responses = new Queue<HttpResponseData>();
            public readonly List<string> PathsRequested = new List<string>();

            public Task<HttpResponseData> SendAsync(string method, string url, string jsonBody, string bearerToken, int timeoutSeconds, CancellationToken ct)
            {
                PathsRequested.Add($"{method} {url}");
                return Task.FromResult(Responses.Count > 0
                    ? Responses.Dequeue()
                    : new HttpResponseData { StatusCode = 500, Body = "{}" });
            }
        }

        [Test]
        public void TargetAttributor_RejectsAmbiguousOverlappingPlayers()
        {
            var src = new FakePoseSource();
            src.Players.Add(new MatchPlayerState { Slot = 2, Alive = true, SharedPosition = new Vector3(0.05f, 0f, 5f) });
            src.Players.Add(new MatchPlayerState { Slot = 3, Alive = true, SharedPosition = new Vector3(-0.05f, 0f, 5f) });

            var attr = new MultiplayerTargetAttributor(src, null, () => new Pose(Vector3.zero, Quaternion.identity));
            var hit = new HitResult { Hit = true, Zone = HitZone.Body, Distance = 5f, Confidence = 0.9f };

            Assert.AreEqual(DefaultUnknownTargetAttributor.UnknownPlayerId, attr.ResolveTargetId(hit));
        }

        [Test]
        public void TargetAttributor_AssignsClearEnemySlot()
        {
            var src = new FakePoseSource { CurrentMode = MultiplayerGameMode.Teams, LocalPlayerTeam = 0 };
            src.Players.Add(new MatchPlayerState { Slot = 2, Team = 0, Alive = true, SharedPosition = new Vector3(0f, 0f, 5f) }); // Teammate
            src.Players.Add(new MatchPlayerState { Slot = 3, Team = 1, Alive = true, SharedPosition = new Vector3(0.1f, 0f, 5f) }); // Enemy

            var attr = new MultiplayerTargetAttributor(src, null, () => new Pose(Vector3.zero, Quaternion.identity));
            var hit = new HitResult { Hit = true, Zone = HitZone.HeadCore, Distance = 5f, Confidence = 0.9f };

            Assert.AreEqual("3", attr.ResolveTargetId(hit));
        }

        [Test]
        public void LobbyController_ValidatesRoomCodeAndHostStart()
        {
            Assert.IsTrue(LobbyController.IsValidRoomCode("k9x-4p2", out string norm));
            Assert.AreEqual("K9X4P2", norm);
            Assert.IsFalse(LobbyController.IsValidRoomCode("O0I1L2", out _)); // Disallowed ambiguous chars

            var room = new RoomInfo
            {
                Code = "K9X4P2",
                HostId = "u1",
                Players = new[]
                {
                    new RoomPlayerInfo { UserId = "u1", DisplayName = "Host", Ready = true, IsHost = true },
                    new RoomPlayerInfo { UserId = "u2", DisplayName = "Guest", Ready = false }
                }
            };
            Assert.IsFalse(LobbyController.CanStartMatch(room, "u1", out _));
            Assert.IsFalse(LobbyController.CanStartMatch(room, "u2", out _));
            room.Players[1].Ready = true;
            Assert.IsTrue(LobbyController.CanStartMatch(room, "u1", out _));
        }

        [Test]
        public void HttpApiClient_RefreshesOnceOn401()
        {
            var http = new FakeHttpTransport();
            var store = new InMemoryTokenStore();
            store.SaveRefreshToken("old-refresh");

            // 1. Pre-refresh because no access token yet
            http.Responses.Enqueue(new HttpResponseData
            {
                StatusCode = 200,
                Body = "{\"access_token\":\"jwt1\",\"refresh_token\":\"ref1\",\"expires_in\":900,\"user\":{\"id\":\"u1\",\"display_name\":\"P1\"}}"
            });
            // 2. Create room returns 401
            http.Responses.Enqueue(new HttpResponseData { StatusCode = 401, Body = "{\"code\":\"token_expired\"}" });
            // 3. Auto-refresh returns new tokens
            http.Responses.Enqueue(new HttpResponseData
            {
                StatusCode = 200,
                Body = "{\"access_token\":\"jwt2\",\"refresh_token\":\"ref2\",\"expires_in\":900,\"user\":{\"id\":\"u1\",\"display_name\":\"P1\"}}"
            });
            // 4. Retried CreateRoom succeeds
            http.Responses.Enqueue(new HttpResponseData
            {
                StatusCode = 201,
                Body = "{\"code\":\"K9X4P2\",\"mode\":\"ffa\",\"state\":\"lobby\",\"capacity\":4,\"host_id\":\"u1\",\"players\":[]}"
            });

            var client = new HttpApiClient("http://localhost:8000", store, http);
            ApiResult<RoomInfo> res = client.CreateRoomAsync(MultiplayerGameMode.FreeForAll).GetAwaiter().GetResult();
            Assert.IsTrue(res.Success);
            Assert.AreEqual("K9X4P2", res.Data.Code);
            Assert.AreEqual("ref2", store.LoadRefreshToken());
        }
    }
}
