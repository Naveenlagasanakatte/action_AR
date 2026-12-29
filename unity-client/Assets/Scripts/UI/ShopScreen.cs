using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class ShopScreen : MonoBehaviour
    {
        [SerializeField] private Text statusText;

        private EventBus _bus;
        private IIapService _iap;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<IIapService>(out _iap);
        }

        private void OnEnable()
        {
            _bus.Subscribe<PurchaseStateChangedEvent>(OnPurchaseStateChanged);
            _iap?.LoadProducts();
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<PurchaseStateChangedEvent>(OnPurchaseStateChanged);
        }

        public void OnClickBuy(string productId) => _iap?.InitiatePurchase(productId);
        public void OnClickRestore() => _iap?.RestorePurchases();

        private void OnPurchaseStateChanged(PurchaseStateChangedEvent evt)
        {
            if (statusText != null)
            {
                statusText.text = $"{evt.ProductId}: {evt.State} — {evt.Message}";
            }
        }
    }
}
