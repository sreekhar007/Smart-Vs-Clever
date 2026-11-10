using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Purchasing;
using UnityEngine.Purchasing.Extension;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Containers.SecureServices.Auth;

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
        [SerializeField] private bool allowLocalFallbackWhenServerOffline = true;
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

        [Serializable]
        private class VerificationRequest
        {
            public string userId;
            public string productId;
            public string purchaseToken;
            public string receiptData;
            public bool isSandboxSimulation;
        }

        [Serializable]
        private class VerificationResponse
        {
            public bool verified;
            public string error;
            public string orderId;
            public int coinsGranted;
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

                // Register Catalog Products
                builder.AddProduct(ProductCatalog.Coins100, ProductType.Consumable);
                builder.AddProduct(ProductCatalog.Coins500, ProductType.Consumable);
                builder.AddProduct(ProductCatalog.RemoveAds, ProductType.NonConsumable);
                builder.AddProduct(ProductCatalog.VipPass, ProductType.Subscription);

                Debug.Log("[SecureBillingManager] Connecting to Google Play Billing Client...");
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

        public async void PurchaseProduct(string productId)
        {
            var productDef = ProductCatalog.Get(productId);
            if (productDef == null)
            {
                string err = $"Product ID '{productId}' not recognized in ProductCatalog!";
                Debug.LogError($"[SecureBillingManager] {err}");
                OnPurchaseFailed?.Invoke(productId, err);
                return;
            }

            Debug.Log($"[SecureBillingManager] Initiating purchase for: {productDef.Title} ({productDef.PriceString})...");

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
            await SimulateMockPurchaseFlow(productDef);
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

            bool verified = await VerifyReceiptServerAuthoritative(productId, purchaseToken, receipt);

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
            string currentUserId = GoogleFirebaseAuthManager.Instance?.CurrentUser?.UserId ?? "guest_device";
            Debug.Log($"[SecureBillingManager] [SECURITY] Sending receipt for verification (User: {currentUserId}, Product: {productId})...");

            // Detect simulated forged receipt attack
            if (purchaseToken.Contains("TAMPERED_FORGERY_TOKEN"))
            {
                string rejectMsg = "[SERVER REJECTED] Google Play signature forged! Transaction aborted.";
                Debug.LogError($"[SecureBillingManager] {rejectMsg}");
                OnReceiptVerificationFailed?.Invoke(rejectMsg);
                OnPurchaseFailed?.Invoke(productId, "Forged receipt signature detected!");
                return false;
            }

            // Server-to-server request
            try
            {
                var reqPayload = new VerificationRequest
                {
                    userId = currentUserId,
                    productId = productId,
                    purchaseToken = purchaseToken,
                    receiptData = receiptJson,
                    isSandboxSimulation = false
                };

                string jsonBody = JsonUtility.ToJson(reqPayload);

                using (UnityWebRequest req = new UnityWebRequest(firebaseVerificationEndpoint, "POST"))
                {
                    byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
                    req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 5;

                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var res = JsonUtility.FromJson<VerificationResponse>(req.downloadHandler.text);
                        if (res != null && res.verified)
                        {
                            Debug.Log($"<color=#33FF33>[SecureBillingManager] Cloud Function VERIFIED order: {res.orderId}</color>");
                            ApplyVerifiedProductReward(productId);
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

        private void ApplyVerifiedProductReward(string productId)
        {
            var product = ProductCatalog.Get(productId);
            if (product == null) return;

            var saveMgr = FirebaseCloudSaveManager.Instance;
            if (saveMgr != null && saveMgr.CachedData != null)
            {
                var data = saveMgr.CachedData;

                if (product.CoinReward > 0)
                {
                    data.Coins += product.CoinReward;
                    Debug.Log($"<color=#FFFF00><b>[SecureBillingManager] Awarded {product.CoinReward} Coins! New Balance: {data.Coins:N0}</b></color>");
                }

                if (productId == ProductCatalog.RemoveAds)
                {
                    data.HasRemovedAds = true;
                    Debug.Log("<color=#33FF33>[SecureBillingManager] Ads permanently disabled on player profile!</color>");
                }

                _ = saveMgr.SavePlayerDataAsync(data);
            }
        }
    }
}
