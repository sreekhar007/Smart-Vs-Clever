using System.Collections;
using CleverVsSmart.Containers.SecureServices.Audio;
using CleverVsSmart.Containers.SecureServices.Billing;
using CleverVsSmart.Containers.SecureServices.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    public enum PaymentActionType
    {
        None = 0,

        // Coin Packs (Google Play Billing)
        Coins_100,
        Coins_500,
        Coins_1000_Handful,
        Coins_3500_Pouch,
        Coins_7000_Chest,
        Coins_16000_Vault,
        Coins_40000_Treasury,

        // VIP & Ad Removal (Google Play Billing)
        RemoveAds_VIP,
        VipMonthlyPass,

        // Indie Support / Donations (Settings Popup)
        Support_010_USD,
        Support_020_USD,
        Support_050_USD,
        Support_100_USD,
        Support_299_USD,

        // Free Daily Rewarded Video Ads (LevelPlay 9.6.0 -> Firebase Server Credit)
        RewardedAd_Tier1_100Coins,
        RewardedAd_Tier2_150Coins,
        RewardedAd_Tier3_200Coins,
        RewardedAd_Tier4_250Coins,
        RewardedAd_Tier5_300Coins,

        // Restore Non-Consumables (No-Ads VIP)
        RestorePurchases,

        // Any custom Play Console Product ID
        CustomProductId
    }

    /// <summary>
    /// Universal Hacker-Proof Payment & Rewarded Ad Button Binder.
    /// Drop onto ANY UI Button or 2D Sprite button inside HomeSceen (cart_panel / settings)
    /// and select the desired product from the Payment Type dropdown.
    /// Routes directly through SecureBillingManager (Google Play Billing) -> Firebase verifyGooglePurchase -> Live Coin/VIP Delivery!
    /// </summary>
    public class PaymentButtonAction : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        [Header("Select Payment / Reward Product")]
        [SerializeField] private PaymentActionType paymentType = PaymentActionType.None;

        [Tooltip("Only used when Payment Type = CustomProductId. Enter the exact Google Play Console Product ID.")]
        [SerializeField] private string customProductId = "";

        [Header("Optional Price Label (Auto-fills localized ₹/$ price from Google Play)")]
        [SerializeField] private TMP_Text optionalPriceLabel;

        [Header("Audio")]
        [SerializeField] private bool playClickSound = true;

        private bool _wiredToUiButton = false;
        private float _lastTapTime = -1f;
        private bool _isBusy = false;

        private static GameObject _toastCanvas;
        private static TextMeshProUGUI _toastText;
        private static PaymentToastRunner _toastRunner;

        private void Start()
        {
            // Ensure 2D Sprite buttons can receive clicks
            if (GetComponent<SpriteRenderer>() != null)
            {
                if (GetComponent<Collider2D>() == null)
                    gameObject.AddComponent<BoxCollider2D>();

                var cam = Camera.main;
                if (cam != null && cam.GetComponent<Physics2DRaycaster>() == null)
                    cam.gameObject.AddComponent<Physics2DRaycaster>();
            }

            // Wire Unity UI Button if present
            var uiBtn = GetComponent<Button>();
            if (uiBtn != null)
            {
                uiBtn.onClick.AddListener(TriggerPaymentAction);
                _wiredToUiButton = true;
            }

            // Subscribe to live billing feedback
            SubscribeBillingEvents();
            RefreshLocalizedPriceLabel();
        }

        private void OnEnable()
        {
            SubscribeBillingEvents();
            RefreshLocalizedPriceLabel();
        }

        private void OnDestroy()
        {
            UnsubscribeBillingEvents();
        }

        private void SubscribeBillingEvents()
        {
            if (SecureBillingManager.Instance == null) return;
            SecureBillingManager.Instance.OnBillingInitialized -= HandleBillingInit;
            SecureBillingManager.Instance.OnBillingInitialized += HandleBillingInit;
            SecureBillingManager.Instance.OnPurchaseSuccess -= HandlePurchaseSuccess;
            SecureBillingManager.Instance.OnPurchaseSuccess += HandlePurchaseSuccess;
            SecureBillingManager.Instance.OnPurchaseFailed -= HandlePurchaseFailed;
            SecureBillingManager.Instance.OnPurchaseFailed += HandlePurchaseFailed;
        }

        private void UnsubscribeBillingEvents()
        {
            if (SecureBillingManager.Instance == null) return;
            SecureBillingManager.Instance.OnBillingInitialized -= HandleBillingInit;
            SecureBillingManager.Instance.OnPurchaseSuccess -= HandlePurchaseSuccess;
            SecureBillingManager.Instance.OnPurchaseFailed -= HandlePurchaseFailed;
        }

        private void HandleBillingInit(bool ok)
        {
            if (ok) RefreshLocalizedPriceLabel();
        }

        private void RefreshLocalizedPriceLabel()
        {
            if (optionalPriceLabel == null) return;
            string pid = ResolveProductId();
            if (string.IsNullOrEmpty(pid) || SecureBillingManager.Instance == null) return;

            string localized = SecureBillingManager.Instance.GetLocalizedPriceString(pid);
            if (!string.IsNullOrEmpty(localized))
            {
                optionalPriceLabel.text = localized;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (playClickSound)
            {
                AudioManager.Instance?.PlayButtonClick();
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!_wiredToUiButton)
            {
                TriggerPaymentAction();
            }
        }

        public void TriggerPaymentAction()
        {
            if (Time.unscaledTime - _lastTapTime < 0.45f) return;
            _lastTapTime = Time.unscaledTime;

            if (paymentType == PaymentActionType.None || _isBusy) return;

            // 1. Restore Purchases
            if (paymentType == PaymentActionType.RestorePurchases)
            {
                EnsureBillingExists();
                SecureBillingManager.Instance?.RestorePurchases();
                _ = AdManager.SyncEntitlementsFromFirebaseAsync();
                ShowToast("RESTORING PURCHASES FROM GOOGLE PLAY...", new Color(0.25f, 0.85f, 1f));
                return;
            }

            // 2. Rewarded Video Ad Tiers
            int rewardedTier = GetRewardedTierIndex();
            if (rewardedTier >= 0)
            {
                HandleRewardedVideoTier(rewardedTier);
                return;
            }

            // 3. Google Play Billing IAP / VIP / Support Donation
            string productId = ResolveProductId();
            if (string.IsNullOrEmpty(productId))
            {
                ShowToast("PRODUCT ID NOT SET!", new Color(1f, 0.35f, 0.35f));
                return;
            }

            EnsureBillingExists();
            SubscribeBillingEvents();

            _isBusy = true;
            ShowToast("OPENING GOOGLE PLAY CHECKOUT...", new Color(1f, 0.88f, 0.3f));
            SecureBillingManager.Instance?.PurchaseProduct(productId);
            StartCoroutine(ReleaseBusySafetyRoutine());
        }

        private void HandleRewardedVideoTier(int tierIndex)
        {
            if (FreeAdsManager.Instance == null)
            {
                new GameObject("[FreeAdsManager]").AddComponent<FreeAdsManager>();
            }

            var freeAds = FreeAdsManager.Instance;
            if (freeAds.IsTierClaimed(tierIndex))
            {
                ShowToast("ALREADY CLAIMED TODAY! COME BACK TOMORROW.", new Color(1f, 0.78f, 0.25f));
                return;
            }

            if (freeAds.CanClaim(tierIndex))
            {
                _ = ClaimRewardedTierAsync(tierIndex);
                return;
            }

            if (LevelPlayMediationService.Instance == null)
            {
                ShowToast("AD SERVICE LOADING... TRY AGAIN IN A SECOND.", new Color(1f, 0.7f, 0.25f));
                return;
            }

            _isBusy = true;
            LevelPlayMediationService.Instance.ShowRewardedAd($"shop_free_tier_{tierIndex + 1}", async (completed) =>
            {
                _isBusy = false;
                if (!completed)
                {
                    ShowToast("AD NOT READY OR SKIPPED. TRY AGAIN!", new Color(1f, 0.45f, 0.35f));
                    return;
                }

                freeAds.WatchAd(tierIndex);
                if (freeAds.CanClaim(tierIndex))
                {
                    await ClaimRewardedTierAsync(tierIndex);
                }
                else
                {
                    int watched = freeAds.GetAdsWatched(tierIndex);
                    int required = FreeAdsManager.Tiers[tierIndex].AdsRequired;
                    ShowToast($"PROGRESS: {watched}/{required} ADS WATCHED!", new Color(0.3f, 0.95f, 0.6f));
                }
            });
        }

        private async System.Threading.Tasks.Task ClaimRewardedTierAsync(int tierIndex)
        {
            _isBusy = true;
            bool ok = await FreeAdsManager.Instance.ClaimRewardAsync(tierIndex);
            _isBusy = false;
            if (ok)
            {
                int reward = FreeAdsManager.Tiers[tierIndex].CoinReward;
                ShowToast($"+{reward:N0} FREE COINS CREDITED!", new Color(0.25f, 1f, 0.45f));
            }
            else
            {
                ShowToast("COULD NOT SYNC REWARD. CHECK INTERNET!", new Color(1f, 0.4f, 0.35f));
            }
        }

        private void HandlePurchaseSuccess(string productId, string txId)
        {
            if (productId != ResolveProductId()) return;
            _isBusy = false;

            var def = ProductCatalog.Get(productId);
            if (def != null && def.GrantsNoAds)
            {
                ShowToast($"NO-ADS VIP ACTIVATED! +{def.CoinReward:N0} COINS!", new Color(0.25f, 1f, 0.45f));
            }
            else if (def != null && def.CoinReward > 0)
            {
                ShowToast($"PURCHASE VERIFIED! +{def.CoinReward:N0} COINS ADDED!", new Color(0.25f, 1f, 0.45f));
            }
            else
            {
                ShowToast("THANK YOU! YOUR NAME IS NOW IN THE HALL OF FAME!", new Color(1f, 0.88f, 0.25f));
                // Force-refresh global Hall of Fame so the contributor sees their name immediately
                if (CleverVsSmart.Containers.SecureServices.CloudData.CommunityPatronService.Instance != null)
                {
                    _ = CleverVsSmart.Containers.SecureServices.CloudData.CommunityPatronService.Instance.FetchPatronsFromCloudAsync(forceRefresh: true);
                }
            }
        }

        private void HandlePurchaseFailed(string productId, string reason)
        {
            if (productId != ResolveProductId()) return;
            _isBusy = false;
            ShowToast($"PURCHASE NOT COMPLETED: {reason}", new Color(1f, 0.42f, 0.35f));
        }

        private IEnumerator ReleaseBusySafetyRoutine()
        {
            yield return new WaitForSecondsRealtime(4f);
            _isBusy = false;
        }

        private string ResolveProductId()
        {
            switch (paymentType)
            {
                case PaymentActionType.Coins_100: return ProductCatalog.Coins100;
                case PaymentActionType.Coins_500: return ProductCatalog.Coins500;
                case PaymentActionType.Coins_1000_Handful: return ProductCatalog.Coins1000;
                case PaymentActionType.Coins_3500_Pouch: return ProductCatalog.Coins3500;
                case PaymentActionType.Coins_7000_Chest: return ProductCatalog.Coins7000;
                case PaymentActionType.Coins_16000_Vault: return ProductCatalog.Coins16000;
                case PaymentActionType.Coins_40000_Treasury: return ProductCatalog.Coins40000;
                case PaymentActionType.RemoveAds_VIP: return ProductCatalog.RemoveAds;
                case PaymentActionType.VipMonthlyPass: return ProductCatalog.VipPass;
                case PaymentActionType.Support_010_USD: return ProductCatalog.Support010;
                case PaymentActionType.Support_020_USD: return ProductCatalog.Support020;
                case PaymentActionType.Support_050_USD: return ProductCatalog.Support050;
                case PaymentActionType.Support_100_USD: return ProductCatalog.Support100;
                case PaymentActionType.Support_299_USD: return ProductCatalog.Support299;
                case PaymentActionType.CustomProductId: return customProductId?.Trim() ?? "";
                default: return "";
            }
        }

        private int GetRewardedTierIndex()
        {
            switch (paymentType)
            {
                case PaymentActionType.RewardedAd_Tier1_100Coins: return 0;
                case PaymentActionType.RewardedAd_Tier2_150Coins: return 1;
                case PaymentActionType.RewardedAd_Tier3_200Coins: return 2;
                case PaymentActionType.RewardedAd_Tier4_250Coins: return 3;
                case PaymentActionType.RewardedAd_Tier5_300Coins: return 4;
                default: return -1;
            }
        }

        private static void EnsureBillingExists()
        {
            if (SecureBillingManager.Instance == null && FindFirstObjectByType<SecureBillingManager>() == null)
            {
                new GameObject("[SecureBillingManager]").AddComponent<SecureBillingManager>();
            }
        }

        private void ShowToast(string message, Color textColor)
        {
            if (_toastCanvas == null)
            {
                _toastCanvas = new GameObject("[PaymentToastCanvas]", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                DontDestroyOnLoad(_toastCanvas);
                var c = _toastCanvas.GetComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 950;

                var sc = _toastCanvas.GetComponent<CanvasScaler>();
                sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                sc.referenceResolution = new Vector2(1920, 1080);
                sc.matchWidthOrHeight = 0.5f;

                var pill = new GameObject("ToastPill", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                pill.transform.SetParent(_toastCanvas.transform, false);
                var prt = pill.GetComponent<RectTransform>();
                prt.anchorMin = new Vector2(0.5f, 0f);
                prt.anchorMax = new Vector2(0.5f, 0f);
                prt.pivot = new Vector2(0.5f, 0f);
                prt.anchoredPosition = new Vector2(0f, 68f);
                prt.sizeDelta = new Vector2(820f, 64f);
                var pillImg = pill.GetComponent<Image>();
                pillImg.color = new Color(0.28f, 0.13f, 0.04f, 0.96f);
                pillImg.raycastTarget = false;
                var outline = pill.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 0.78f, 0.22f, 0.95f);
                outline.effectDistance = new Vector2(3f, -3f);

                var txtGo = new GameObject("ToastText", typeof(RectTransform), typeof(TextMeshProUGUI));
                txtGo.transform.SetParent(pill.transform, false);
                var trt = txtGo.GetComponent<RectTransform>();
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(18f, 4f);
                trt.offsetMax = new Vector2(-18f, -4f);

                _toastText = txtGo.GetComponent<TextMeshProUGUI>();
                _toastText.fontSize = 26f;
                _toastText.enableAutoSizing = true;
                _toastText.fontSizeMin = 16f;
                _toastText.fontSizeMax = 26f;
                _toastText.fontStyle = FontStyles.Bold;
                _toastText.alignment = TextAlignmentOptions.Center;
                _toastText.raycastTarget = false;

                _toastRunner = _toastCanvas.AddComponent<PaymentToastRunner>();
                _toastRunner.Init(pill.GetComponent<CanvasGroup>());
            }

            _toastCanvas.SetActive(true);
            _toastText.text = message;
            _toastText.color = textColor;

            // Run auto-hide on the persistent DontDestroyOnLoad canvas itself so closing the shop
            // popup or switching scenes NEVER kills the timer and leaves the toast stuck on screen!
            if (_toastRunner != null)
            {
                _toastRunner.ShowForSeconds(3.0f);
            }
        }
    }

    /// <summary>
    /// Persistent self-contained timer on [PaymentToastCanvas] using unscaledTime so
    /// payment reward toasts ALWAYS fade out and hide cleanly even if the shop popup closes.
    /// </summary>
    internal class PaymentToastRunner : MonoBehaviour
    {
        private CanvasGroup _group;
        private float _hideAtUnscaledTime = -1f;
        private const float FadeDuration = 0.25f;

        public void Init(CanvasGroup group)
        {
            _group = group;
        }

        public void ShowForSeconds(float seconds)
        {
            gameObject.SetActive(true);
            if (_group != null) _group.alpha = 1f;
            _hideAtUnscaledTime = Time.unscaledTime + Mathf.Max(0.5f, seconds);
        }

        private void Update()
        {
            if (_hideAtUnscaledTime < 0f) return;

            float remaining = _hideAtUnscaledTime - Time.unscaledTime;
            if (remaining <= 0f)
            {
                _hideAtUnscaledTime = -1f;
                if (_group != null) _group.alpha = 0f;
                gameObject.SetActive(false);
                return;
            }

            if (remaining < FadeDuration && _group != null)
            {
                _group.alpha = Mathf.Clamp01(remaining / FadeDuration);
            }
        }
    }
}
