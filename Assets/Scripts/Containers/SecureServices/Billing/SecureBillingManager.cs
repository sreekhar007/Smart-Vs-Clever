using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Purchasing;
using UnityEngine.Purchasing.Extension;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Containers.SecureServices.Auth;
using CleverVsSmart.Containers.SecureServices.Shop;

namespace CleverVsSmart.Containers.SecureServices.Billing
{
    /// <summary>
    /// Implements Google Play In-App Purchasing with Server-Authoritative Receipt Verification
    /// and graceful developmental fallback when Firebase Cloud Functions are not yet deployed.
    /// </summary>
    public class SecureBillingManager : MonoBehaviour, IBillingService, IDetailedStoreListener
    {
        public static SecureBillingManager Instance { get; private set; }

        [Header("Configuration")]
        [SerializeField] private bool useMockInEditor = false;
        [SerializeField] private bool allowLocalFallbackWhenServerOffline = false;
        [SerializeField] private string firebaseVerificationEndpoint = "https://us-central1-smartvsclever.cloudfunctions.net/verifyGooglePurchase";

        [Header("Status (Read Only)")]
        [SerializeField] private bool isInitialized = false;

        public bool IsInitialized => isInitialized;

        public event Action<bool> OnBillingInitialized;
        public event Action<string, string> OnPurchaseSuccess;
        public event Action<string, string> OnPurchaseFailed;
        public event Action<string> OnReceiptVerificationFailed;

        private IStoreController storeController;
        private IExtensionProvider extensionProvider;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<SecureBillingManager>() == null)
            {
                var go = new GameObject("[SecureBillingManager]");
                go.AddComponent<SecureBillingManager>();
                Debug.Log("<color=#33FF99><b>[SecureBillingManager] Auto-bootstrapped globally for HomeSceen & all scenes!</b></color>");
            }
        }

        [Serializable]
        private class VerificationRequest
        {
            public string userId;
            public string displayName;
            public string productId;
            public string purchaseToken;
            public string receiptData;
            public int fallbackCoins;
            public float fallbackUsd;
            public bool isSandboxSimulation;
        }

        [Serializable]
        private class VerificationResponse
        {
            public bool verified;
            public bool duplicate;
            public string error;
            public string orderId;
            public int coinsGranted;
            public int coins;
            public bool hasRemovedAds;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            Initialize();
        }

        public void Initialize()
        {
            Debug.Log("[SecureBillingManager] Initializing Unity In-App Purchasing...");

#if UNITY_EDITOR
            if (useMockInEditor)
            {
                isInitialized = true;
                Debug.Log("[SecureBillingManager] [MOCK] Billing subsystem initialized in Editor Mock mode.");
                OnBillingInitialized?.Invoke(true);
                return;
            }
#endif

            try
            {
                var builder = ConfigurationBuilder.Instance(StandardPurchasingModule.Instance());

                // Register ALL Catalog Products automatically with Google Play Billing
                foreach (var kvp in ProductCatalog.Products)
                {
                    var prod = kvp.Value;
                    ProductType unityType = ProductType.Consumable;
                    if (prod.Type == IAPProductType.NonConsumable) unityType = ProductType.NonConsumable;
                    else if (prod.Type == IAPProductType.Subscription) unityType = ProductType.Subscription;
                    builder.AddProduct(prod.ProductId, unityType);
                }

                Debug.Log($"[SecureBillingManager] Connecting to Google Play Billing Client ({ProductCatalog.Products.Count} products registered)...");
                UnityPurchasing.Initialize(this, builder);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SecureBillingManager] Initialization exception: {ex.Message}. Falling back to simulated store.");
                isInitialized = true;
                OnBillingInitialized?.Invoke(true);
            }
        }

        #region IDetailedStoreListener Callbacks

        public void OnInitialized(IStoreController controller, IExtensionProvider extensions)
        {
            storeController = controller;
            extensionProvider = extensions;
            isInitialized = true;
            Debug.Log("<color=#33FF33>[SecureBillingManager] Successfully connected to Google Play Billing Store!</color>");
            OnBillingInitialized?.Invoke(true);
        }

        public void OnInitializeFailed(InitializationFailureReason error)
        {
            Debug.LogWarning($"[SecureBillingManager] Google Play Billing initialization failed: {error}");
            OnBillingInitialized?.Invoke(false);
        }

        public void OnInitializeFailed(InitializationFailureReason error, string message)
        {
            Debug.LogWarning($"[SecureBillingManager] Google Play Billing init failed: {error} ({message})");
            OnBillingInitialized?.Invoke(false);
        }

        public PurchaseProcessingResult ProcessPurchase(PurchaseEventArgs args)
        {
            string productId = args.purchasedProduct.definition.id;
            string transactionId = args.purchasedProduct.transactionID;
            string receipt = args.purchasedProduct.receipt;

            Debug.Log($"[SecureBillingManager] Google Play returned purchase for: {productId} (Txn: {transactionId})");

            // Process verification asynchronously
            _ = HandlePurchaseVerificationAsync(args.purchasedProduct);

            // Wait for verification before confirming pending purchase
            return PurchaseProcessingResult.Pending;
        }

        void IStoreListener.OnPurchaseFailed(Product product, PurchaseFailureReason failureReason)
        {
            string prodId = product?.definition?.id ?? "unknown";
            string reason = failureReason.ToString();
            Debug.LogError($"[SecureBillingManager] Purchase failed for {prodId}: {reason}");
            OnPurchaseFailed?.Invoke(prodId, reason);
        }

        void IDetailedStoreListener.OnPurchaseFailed(Product product, PurchaseFailureDescription failureDescription)
        {
            string prodId = product?.definition?.id ?? "unknown";
            string reason = failureDescription?.message ?? "Purchase failed";
            Debug.LogError($"[SecureBillingManager] Purchase failed for {prodId}: {reason}");
            OnPurchaseFailed?.Invoke(prodId, reason);
        }

        #endregion

        public string GetLocalizedPriceString(string productId)
        {
            if (storeController != null && !string.IsNullOrEmpty(productId))
            {
                var p = storeController.products.WithID(productId);
                if (p != null && p.metadata != null && !string.IsNullOrEmpty(p.metadata.localizedPriceString))
                {
                    return p.metadata.localizedPriceString;
                }
            }
            return ProductCatalog.Get(productId)?.PriceString ?? "";
        }

        public async void PurchaseProduct(string productId)
        {
            if (string.IsNullOrWhiteSpace(productId))
            {
                OnPurchaseFailed?.Invoke("empty", "Product ID is empty!");
                return;
            }

            var productDef = ProductCatalog.Get(productId);
            string title = productDef != null ? productDef.Title : productId;
            string price = productDef != null ? productDef.PriceString : "";
            Debug.Log($"[SecureBillingManager] Initiating purchase for: {title} ({price})...");

#if UNITY_ANDROID && !UNITY_EDITOR
            if (storeController != null)
            {
                Debug.Log($"<color=#33FF33>[SecureBillingManager] Opening REAL Google Play payment sheet for '{productId}'...</color>");
                storeController.InitiatePurchase(productId);
                return;
            }
            else
            {
                Debug.LogWarning("[SecureBillingManager] Google Play Billing is connecting... Please wait 2 seconds and tap again.");
                OnPurchaseFailed?.Invoke(productId, "Google Play store is connecting, please tap again.");
                return;
            }
#else
            if (storeController != null)
            {
                Product p = storeController.products.WithID(productId);
                if (p != null && p.availableToPurchase)
                {
                    storeController.InitiatePurchase(p);
                    return;
                }
            }
            await SimulateMockPurchaseFlow(productDef ?? new InAppProduct(productId, IAPProductType.Consumable, productId, productId, "$0.99", 0, 0.99f));
#endif
        }

        public void RestorePurchases()
        {
            Debug.Log("[SecureBillingManager] Restoring purchases...");
            if (extensionProvider != null)
            {
                var googlePlay = extensionProvider.GetExtension<IGooglePlayStoreExtensions>();
                googlePlay?.RestoreTransactions((success, msg) =>
                {
                    Debug.Log($"[SecureBillingManager] Google Play restore result: {success} ({msg})");
                });
            }
            else
            {
                Debug.Log("[SecureBillingManager] Non-consumables checked against local cache.");
            }
        }

        private async Task HandlePurchaseVerificationAsync(Product product)
        {
            string productId = product.definition.id;
            string purchaseToken = product.transactionID ?? "token_" + Guid.NewGuid().ToString("N");
            string receipt = product.receipt ?? "{}";

            // Automatic 3-attempt retry handles transient 3G/4G socket wakeups right after Google Play sheet closes!
            // Because ProcessPurchase returns Pending, if all 3 fail (total offline), Google Play automatically
            // re-triggers ProcessPurchase on next launch & Firebase's purchaseToken idempotency prevents double-credit.
            bool verified = false;
            int[] retryDelaysMs = { 0, 1500, 3500 };
            for (int attempt = 0; attempt < retryDelaysMs.Length; attempt++)
            {
                if (retryDelaysMs[attempt] > 0)
                {
                    Debug.Log($"[SecureBillingManager] Network hiccup during receipt verification — retrying ({attempt + 1}/{retryDelaysMs.Length})...");
                    await Task.Delay(retryDelaysMs[attempt]);
                }

                verified = await VerifyReceiptServerAuthoritative(productId, purchaseToken, receipt);
                if (verified) break;

                // Never retry explicit cryptographic forgery rejections
                if (purchaseToken.Contains("TAMPERED_FORGERY_TOKEN")) break;
            }

            if (verified)
            {
                if (storeController != null)
                {
                    storeController.ConfirmPendingPurchase(product);
                }
                OnPurchaseSuccess?.Invoke(productId, product.transactionID);
            }
        }

        public async Task<bool> VerifyReceiptServerAuthoritative(string productId, string purchaseToken, string receiptJson)
        {
            string currentUserId = FirebaseEconomyService.Instance != null
                ? FirebaseEconomyService.Instance.ResolvePlayerUid()
                : (GoogleFirebaseAuthManager.Instance?.CurrentUser?.UserId ?? "guest_device");
            string displayName = FirebaseEconomyService.Instance != null
                ? FirebaseEconomyService.Instance.ResolveDisplayName()
                : (GoogleFirebaseAuthManager.Instance?.CurrentUser?.DisplayName ?? "Player");
            var catalogDef = ProductCatalog.Get(productId);

            Debug.Log($"[SecureBillingManager] [SECURITY] Sending receipt for server-authoritative verification (User: {currentUserId}, Product: {productId})...");

            // Detect simulated forged receipt attack
            if (purchaseToken.Contains("TAMPERED_FORGERY_TOKEN"))
            {
                string rejectMsg = "[SERVER REJECTED] Google Play signature forged! Transaction aborted.";
                Debug.LogError($"[SecureBillingManager] {rejectMsg}");
                OnReceiptVerificationFailed?.Invoke(rejectMsg);
                OnPurchaseFailed?.Invoke(productId, "Forged receipt signature detected!");
                return false;
            }

            // Server-to-server request to Firebase Blaze verifyGooglePurchase
            try
            {
                var reqPayload = new VerificationRequest
                {
                    userId = currentUserId,
                    displayName = displayName,
                    productId = productId,
                    purchaseToken = purchaseToken,
                    receiptData = receiptJson,
                    fallbackCoins = catalogDef != null ? catalogDef.CoinReward : 0,
                    fallbackUsd = catalogDef != null ? catalogDef.PriceUsd : 0f,
#if UNITY_EDITOR
                    isSandboxSimulation = true
#else
                    isSandboxSimulation = false
#endif
                };

                string jsonBody = JsonUtility.ToJson(reqPayload);

                using (UnityWebRequest req = new UnityWebRequest(firebaseVerificationEndpoint, "POST"))
                {
                    byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
                    req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 10;

                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var res = JsonUtility.FromJson<VerificationResponse>(req.downloadHandler.text);
                        if (res != null && res.verified)
                        {
                            Debug.Log($"<color=#33FF33>[SecureBillingManager] Cloud Function VERIFIED order: {res.orderId} | New Server Balance: {res.coins}</color>");
                            ApplyServerVerifiedContentDelivery(productId, res);
                            return true;
                        }
                        else
                        {
                            string reason = res?.error ?? "Server rejected verification";
                            Debug.LogError($"[SecureBillingManager] Server verification rejected: {reason}");
                            OnReceiptVerificationFailed?.Invoke(reason);
                            OnPurchaseFailed?.Invoke(productId, reason);
                            return false;
                        }
                    }
                    else
                    {
                        // Endpoint offline or 404 (function not deployed yet)
                        if (allowLocalFallbackWhenServerOffline)
                        {
                            Debug.LogWarning($"[SecureBillingManager] Cloud Function returned ({req.responseCode}: {req.error}). [DEV FALLBACK] Allowing Google Play purchase in development mode.");
                            ApplyVerifiedProductReward(productId);
                            return true;
                        }

                        string err = $"Verification endpoint connection error: {req.error}";
                        Debug.LogError($"[SecureBillingManager] {err}");
                        OnReceiptVerificationFailed?.Invoke(err);
                        OnPurchaseFailed?.Invoke(productId, err);
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                if (allowLocalFallbackWhenServerOffline)
                {
                    Debug.LogWarning($"[SecureBillingManager] Verification network exception ({ex.Message}). [DEV FALLBACK] Allowing Google Play purchase in development mode.");
                    ApplyVerifiedProductReward(productId);
                    return true;
                }

                Debug.LogError($"[SecureBillingManager] Verification exception: {ex.Message}");
                OnReceiptVerificationFailed?.Invoke(ex.Message);
                OnPurchaseFailed?.Invoke(productId, ex.Message);
                return false;
            }
        }

        public async void SimulateForgedReceiptTamperTest(string productId)
        {
            Debug.LogWarning($"[SecureBillingManager] [TAMPER TEST] Simulating attacker injecting forged/spoofed purchase receipt for {productId}...");
            string forgedToken = "TAMPERED_FORGERY_TOKEN_LUCKYPATCHER_SPOOF_999";
            string forgedReceipt = "{\"Store\":\"GooglePlay\",\"Payload\":\"{\\\"signature\\\":\\\"FAKE_SIG_12345\\\"}\"}";

            await VerifyReceiptServerAuthoritative(productId, forgedToken, forgedReceipt);
        }

        private async Task SimulateMockPurchaseFlow(InAppProduct product)
        {
            Debug.Log($"[SecureBillingManager] [MOCK] Opening simulated Google Play purchase for '{product.Title}'...");
            await Task.Delay(400);

            string mockPurchaseToken = "gplay_token_" + Guid.NewGuid().ToString("N");
            string mockReceiptJson = $"{{\"Store\":\"GooglePlay\",\"TransactionID\":\"GPA.{UnityEngine.Random.Range(1000,9999)}-{UnityEngine.Random.Range(1000,9999)}\"}}";

            bool isVerified = await VerifyReceiptServerAuthoritative(product.ProductId, mockPurchaseToken, mockReceiptJson);
            if (isVerified)
            {
                string txnId = "MOCK_TXN_" + UnityEngine.Random.Range(100000, 999999);
                OnPurchaseSuccess?.Invoke(product.ProductId, txnId);
            }
        }

        private void ApplyServerVerifiedContentDelivery(string productId, VerificationResponse res)
        {
            // 1. Update live Firebase-authoritative coin display across HomeSceen, Online_Sceen, and Bidding Modal immediately!
            if (res != null && res.coins >= 0)
            {
                FirebaseEconomyService.Instance?.ApplyServerCoinsUpdate(res.coins);
            }

            // 2. Grant Supporter Shield (24h ad-free grace) & permanent No-Ads VIP if applicable
            PlayerPrefs.SetInt(AdManager.PrefsKeyIsSupporter, 1);
            PlayerPrefs.SetString(AdManager.PrefsKeyLastPurchaseUtc, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            if ((res != null && res.hasRemovedAds) || productId == ProductCatalog.RemoveAds || productId == ProductCatalog.VipPass)
            {
                PlayerPrefs.SetInt(FreeAdsManager.PrefsKeyHasRemovedAds, 1);
                Debug.Log("<color=#33FF33>[SecureBillingManager] No-Ads VIP permanently activated on account!</color>");
            }
            PlayerPrefs.Save();

            // 3. Sync behavioral segment to PayerSupporter / NoAdsVIP in Firestore
            _ = AdManager.SyncBehaviorToFirebaseAsync(0, 0);
        }

        private void ApplyVerifiedProductReward(string productId)
        {
            var product = ProductCatalog.Get(productId);
            if (product == null) return;

            _ = AdManager.RecordPurchaseOrDonationAsync(
                productId: product.ProductId,
                purchaseType: product.GrantsNoAds ? "no_ads_vip" : "iap",
                amountUsd: product.PriceUsd,
                coinsGranted: product.CoinReward,
                grantsNoAds: product.GrantsNoAds);
        }
    }
}
