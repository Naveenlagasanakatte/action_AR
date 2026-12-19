using System;
using System.Threading.Tasks;
using LightWars.Core;

namespace LightWars.Meta
{
    public interface IStoreBridge
    {
        string PlatformName { get; }
        Task<(bool ok, bool cancelled, string transactionId, string receiptOrToken, string error)> PurchaseAsync(string productId);
        Task<(bool ok, string[] transactionIds, string[] productIds, string[] receipts)> RestoreAsync();
    }

    public sealed class SandboxStoreBridge : IStoreBridge
    {
        public string PlatformName => "sandbox";

        public Task<(bool ok, bool cancelled, string transactionId, string receiptOrToken, string error)> PurchaseAsync(string productId)
        {
            string txId = "sbx_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            return Task.FromResult((true, false, txId, "SANDBOX_VALID_" + productId, (string)null));
        }

        public Task<(bool ok, string[] transactionIds, string[] productIds, string[] receipts)> RestoreAsync()
        {
            return Task.FromResult((true, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>()));
        }
    }

    /// <summary>
    /// Platform-neutral In-App Purchase state machine:
    /// Created -> Pending -> Verification -> Granted (+ Cancelled/Failed/Rejected/Refunded/Revoked).
    /// Never grants entitlements until server verification succeeds.
    /// </summary>
    public sealed class IapService : IIapService
    {
        private readonly IStoreBridge _bridge;
        private readonly Func<string, string, string, string, Task<(bool ok, string status, string error)>> _serverVerifier;
        private readonly EventBus _bus;

        public PurchaseLifecycleState CurrentState { get; private set; } = PurchaseLifecycleState.Created;

        public IapService(
            IStoreBridge bridge,
            Func<string, string, string, string, Task<(bool ok, string status, string error)>> serverVerifier,
            EventBus bus)
        {
            _bridge = bridge ?? new SandboxStoreBridge();
            _serverVerifier = serverVerifier ?? throw new ArgumentNullException(nameof(serverVerifier));
            _bus = bus;
        }

        public void LoadProducts()
        {
            // Catalog fetched via EconomyApiClient /v1/iap/products
        }

        public async void InitiatePurchase(string productId)
        {
            await InitiatePurchaseAsync(productId);
        }

        public async Task<PurchaseLifecycleState> InitiatePurchaseAsync(string productId)
        {
            if (string.IsNullOrEmpty(productId))
            {
                Transition(productId, PurchaseLifecycleState.Failed, "Invalid product ID.");
                return CurrentState;
            }

            Transition(productId, PurchaseLifecycleState.Pending, "Awaiting store confirmation...");
            var storeRes = await _bridge.PurchaseAsync(productId);
            if (storeRes.cancelled)
            {
                Transition(productId, PurchaseLifecycleState.Cancelled, "Purchase cancelled.");
                return CurrentState;
            }
            if (!storeRes.ok)
            {
                Transition(productId, PurchaseLifecycleState.Failed, storeRes.error ?? "Store purchase failed.");
                return CurrentState;
            }

            Transition(productId, PurchaseLifecycleState.Verification, "Verifying receipt with server...");
            var verifyRes = await _serverVerifier(_bridge.PlatformName, productId, storeRes.transactionId, storeRes.receiptOrToken);
            if (!verifyRes.ok)
            {
                Transition(productId, PurchaseLifecycleState.Rejected, verifyRes.error ?? "Server verification failed.");
                return CurrentState;
            }

            PurchaseLifecycleState finalState = verifyRes.status switch
            {
                "granted" => PurchaseLifecycleState.Granted,
                "refunded" => PurchaseLifecycleState.Refunded,
                "revoked" => PurchaseLifecycleState.Revoked,
                "pending" => PurchaseLifecycleState.Pending,
                _ => PurchaseLifecycleState.Rejected
            };
            Transition(productId, finalState, finalState == PurchaseLifecycleState.Granted ? "Unlocked!" : $"Status: {verifyRes.status}");
            return CurrentState;
        }

        public async void RestorePurchases()
        {
            var restored = await _bridge.RestoreAsync();
            if (!restored.ok || restored.productIds == null) return;

            for (int i = 0; i < restored.productIds.Length; i++)
            {
                await _serverVerifier(
                    _bridge.PlatformName,
                    restored.productIds[i],
                    restored.transactionIds[i],
                    restored.receipts[i]);
            }
        }

        private void Transition(string productId, PurchaseLifecycleState next, string msg)
        {
            CurrentState = next;
            _bus?.Publish(new PurchaseStateChangedEvent(productId, next, msg));
        }
    }
}
