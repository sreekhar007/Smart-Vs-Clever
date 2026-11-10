using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using CleverVsSmart.Containers.SecureServices.Auth;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Containers.SecureServices.Billing;
using CleverVsSmart.Containers.SecureServices.Model;

namespace CleverVsSmart.Containers.SecureServices.Sandbox
{
    /// <summary>
    /// Interactive Dashboard and Controller for testing Google Play Games Auto-Login,
    /// Firebase Cloud Save with AES-256 encryption, and Server-Authoritative IAP.
    /// Includes on-screen mobile debug console and built-in tamper/cheat simulation tests.
    /// </summary>
    public class SecuritySandboxUI : MonoBehaviour
    {
        [Header("Optional Canvas UI References")]
        [SerializeField] private TMP_Text authStatusText;
        [SerializeField] private TMP_Text coinBalanceText;
        [SerializeField] private TMP_Text adsStatusText;
        [SerializeField] private TMP_Text consoleLogText;
        [SerializeField] private ScrollRect consoleScrollRect;

        [Header("Runtime Options")]
        [SerializeField] private bool showOnScreenGuiFallback = true;
        [SerializeField] private int maxConsoleLines = 45;

        private readonly List<string> logEntries = new List<string>();
        private Vector2 guiScrollPosition = Vector2.zero;
        private Vector2 logScrollPosition = Vector2.zero;

        private void OnEnable()
        {
            Application.logMessageReceived += HandleApplicationLog;
        }

        private void OnDisable()
        {
            Application.logMessageReceived -= HandleApplicationLog;
        }

        private void Start()
        {
            Debug.Log("<color=#00FFAA><b>[Sandbox] Security & Payments Sandbox Initialized.</b></color>");
            Debug.Log("[Sandbox] Ready to test Google Play Games, Firebase Firestore, and Secure Billing.");

            // Subscribe to Service Events
            if (GoogleFirebaseAuthManager.Instance != null)
            {
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged += OnAuthStateChanged;
                GoogleFirebaseAuthManager.Instance.OnAuthError += OnAuthError;
            }

            if (FirebaseCloudSaveManager.Instance != null)
            {
                FirebaseCloudSaveManager.Instance.OnDataLoaded += OnDataLoaded;
                FirebaseCloudSaveManager.Instance.OnDataSaved += OnDataSaved;
                FirebaseCloudSaveManager.Instance.OnTamperDetected += OnTamperDetected;
            }

            if (SecureBillingManager.Instance != null)
            {
                SecureBillingManager.Instance.OnPurchaseSuccess += OnPurchaseSuccess;
                SecureBillingManager.Instance.OnPurchaseFailed += OnPurchaseFailed;
                SecureBillingManager.Instance.OnReceiptVerificationFailed += OnReceiptVerificationFailed;
            }

            RefreshDisplay();
        }

        private void OnDestroy()
        {
            if (GoogleFirebaseAuthManager.Instance != null)
            {
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged -= OnAuthStateChanged;
                GoogleFirebaseAuthManager.Instance.OnAuthError -= OnAuthError;
            }

            if (FirebaseCloudSaveManager.Instance != null)
            {
                FirebaseCloudSaveManager.Instance.OnDataLoaded -= OnDataLoaded;
                FirebaseCloudSaveManager.Instance.OnDataSaved -= OnDataSaved;
                FirebaseCloudSaveManager.Instance.OnTamperDetected -= OnTamperDetected;
            }

            if (SecureBillingManager.Instance != null)
            {
                SecureBillingManager.Instance.OnPurchaseSuccess -= OnPurchaseSuccess;
                SecureBillingManager.Instance.OnPurchaseFailed -= OnPurchaseFailed;
                SecureBillingManager.Instance.OnReceiptVerificationFailed -= OnReceiptVerificationFailed;
            }
        }

        #region Event Callbacks

        private void OnAuthStateChanged(bool isSignedIn, UserProfile profile)
        {
            Debug.Log($"<color=#33FF33>[UI] Auth State Changed: {(isSignedIn ? "SIGNED IN" : "SIGNED OUT")}</color>");
            if (profile != null)
            {
                Debug.Log($"[UI] Active User: {profile.DisplayName} (UID: {profile.UserId})");
                // Auto-load player profile upon successful authentication
                if (FirebaseCloudSaveManager.Instance != null)
                {
                    _ = FirebaseCloudSaveManager.Instance.LoadPlayerDataAsync(profile.UserId);
                }
            }
            RefreshDisplay();
        }

        private void OnAuthError(string err)
        {
            Debug.LogError($"[UI] Auth Error Callback: {err}");
            RefreshDisplay();
        }

        private void OnDataLoaded(PlayerDataModel data)
        {
            Debug.Log($"<color=#33FFFF>[UI] Data Loaded: Coins={data.Coins}, AdsRemoved={data.HasRemovedAds}, ValidHash={data.ValidateChecksum()}</color>");
            RefreshDisplay();
        }

        private void OnDataSaved(bool success, string msg)
        {
            Debug.Log($"<color=#AAFF33>[UI] Data Saved Result: {success} ({msg})</color>");
            RefreshDisplay();
        }

        private void OnTamperDetected(string details)
        {
            Debug.LogError($"<color=#FF0044><b>[SECURITY ALERT] {details}</b></color>");
            RefreshDisplay();
        }

        private void OnPurchaseSuccess(string productId, string txnId)
        {
            Debug.Log($"<color=#FFFF00><b>[UI] Purchase Successful & Server Verified! Product: {productId}, Txn: {txnId}</b></color>");
            RefreshDisplay();
        }

        private void OnPurchaseFailed(string productId, string reason)
        {
            Debug.LogError($"[UI] Purchase Failed for {productId}: {reason}");
            RefreshDisplay();
        }

        private void OnReceiptVerificationFailed(string reason)
        {
            Debug.LogError($"<color=#FF3366><b>[UI] Server Rejected Receipt: {reason}</b></color>");
            RefreshDisplay();
        }

        #endregion

        #region Public Trigger Actions

        public async void ActionSignInGoogle()
        {
            if (GoogleFirebaseAuthManager.Instance != null)
            {
                await GoogleFirebaseAuthManager.Instance.SignInAsync();
            }
        }

        public async void ActionSignOut()
        {
            if (GoogleFirebaseAuthManager.Instance != null)
            {
                await GoogleFirebaseAuthManager.Instance.SignOutAsync();
            }
            RefreshDisplay();
        }

        public async void ActionSaveToCloud()
        {
            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
            }
            else
            {
                Debug.LogWarning("[UI] No cached player data to save.");
            }
        }

        public async void ActionLoadFromCloud()
        {
            string uid = GoogleFirebaseAuthManager.Instance?.CurrentUser?.UserId ?? "guest_device";
            if (FirebaseCloudSaveManager.Instance != null)
            {
                await FirebaseCloudSaveManager.Instance.LoadPlayerDataAsync(uid);
            }
        }

        public void ActionBuyCoins100()
        {
            SecureBillingManager.Instance?.PurchaseProduct(ProductCatalog.Coins100);
        }

        public void ActionBuyCoins500()
        {
            SecureBillingManager.Instance?.PurchaseProduct(ProductCatalog.Coins500);
        }

        public void ActionBuyRemoveAds()
        {
            SecureBillingManager.Instance?.PurchaseProduct(ProductCatalog.RemoveAds);
        }

        public void ActionRestorePurchases()
        {
            SecureBillingManager.Instance?.RestorePurchases();
        }

        public void ActionSimulateForgedReceiptAttack()
        {
            Debug.LogWarning("[UI] Triggering simulated LuckyPatcher forged receipt injection attack...");
            SecureBillingManager.Instance?.SimulateForgedReceiptTamperTest(ProductCatalog.Coins500);
        }

        public void ActionSimulateMemoryCoinHack()
        {
            if (FirebaseCloudSaveManager.Instance != null)
            {
                Debug.LogWarning("[UI] Triggering simulated memory cheat (injecting +99,999 coins)...");
                FirebaseCloudSaveManager.Instance.SimulateMemoryTampering(99999);
                RefreshDisplay();
            }
        }

        public void ActionClearLogs()
        {
            logEntries.Clear();
            if (consoleLogText != null) consoleLogText.text = "";
        }

        #endregion

        private void RefreshDisplay()
        {
            var auth = GoogleFirebaseAuthManager.Instance;
            var cloud = FirebaseCloudSaveManager.Instance;

            string authInfo = "Not Signed In";
            if (auth != null && auth.IsSignedIn && auth.CurrentUser != null)
            {
                authInfo = $"{auth.CurrentUser.DisplayName} ({auth.CurrentUser.UserId})";
            }
            if (authStatusText != null) authStatusText.text = $"Auth: {authInfo}";

            int coins = cloud?.CachedData?.Coins ?? 0;
            if (coinBalanceText != null) coinBalanceText.text = $"Coins: {coins:N0}";

            bool noAds = cloud?.CachedData?.HasRemovedAds ?? false;
            if (adsStatusText != null) adsStatusText.text = $"Ads Removed: {(noAds ? "YES" : "NO")}";
        }

        private void HandleApplicationLog(string logString, string stackTrace, LogType type)
        {
            string prefix = type switch
            {
                LogType.Error => "<color=#FF4444>[ERR]</color>",
                LogType.Assert => "<color=#FF4444>[ASSERT]</color>",
                LogType.Warning => "<color=#FFAA00>[WARN]</color>",
                LogType.Exception => "<color=#FF2222>[EXC]</color>",
                _ => "<color=#E0E0E0>[LOG]</color>"
            };

            string timestamp = DateTime.Now.ToString("HH:mm:ss");
            string entry = $"<color=#888888>[{timestamp}]</color> {prefix} {logString}";

            logEntries.Add(entry);
            if (logEntries.Count > maxConsoleLines)
            {
                logEntries.RemoveAt(0);
            }

            if (consoleLogText != null)
            {
                consoleLogText.text = string.Join("\n", logEntries);
                if (consoleScrollRect != null)
                {
                    consoleScrollRect.verticalNormalizedPosition = 0f;
                }
            }
        }

        #region Standalone OnGUI Immediate-Mode Fallback

        private void OnGUI()
        {
            if (!showOnScreenGuiFallback) return;

            // Responsive scale for mobile high-DPI screens
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            float screenW = Screen.width / scale;
            float screenH = Screen.height / scale;

            GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.yellow }
            };

            GUIStyle cardStyle = new GUIStyle(GUI.skin.box);
            GUIStyle buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 12 };

            // Left Panel: Control Dashboard
            float panelW = Mathf.Min(340, screenW * 0.45f);
            GUILayout.BeginArea(new Rect(10, 10, panelW, screenH - 20), cardStyle);
            guiScrollPosition = GUILayout.BeginScrollView(guiScrollPosition);

            GUILayout.Label("Smart vs Clever Security Sandbox", titleStyle);
            GUILayout.Space(6);

            // 1. Auth Status Card
            GUILayout.Label("<b>[Authentication - GPGS & Firebase]</b>");
            var auth = GoogleFirebaseAuthManager.Instance;
            if (auth != null && auth.IsSignedIn && auth.CurrentUser != null)
            {
                GUILayout.Label($"User: {auth.CurrentUser.DisplayName}", GUILayout.ExpandWidth(true));
                GUILayout.Label($"UID: {auth.CurrentUser.UserId}");
                GUILayout.Label($"Email: {auth.CurrentUser.Email}");
                if (GUILayout.Button("Sign Out", buttonStyle, GUILayout.Height(28)))
                {
                    ActionSignOut();
                }
            }
            else
            {
                GUILayout.Label("Status: <color=orange>Signed Out (Guest)</color>");
                if (GUILayout.Button("Sign In (Google Play Games)", buttonStyle, GUILayout.Height(30)))
                {
                    ActionSignInGoogle();
                }
            }

            GUILayout.Space(10);

            // 2. Cloud Save & Tamper Check Card
            GUILayout.Label("<b>[Cloud Save & AES Cache]</b>");
            var cloud = FirebaseCloudSaveManager.Instance;
            var data = cloud?.CachedData;
            if (data != null)
            {
                GUILayout.Label($"Coins: <color=yellow><b>{data.Coins:N0}</b></color>");
                GUILayout.Label($"Ads Removed: {(data.HasRemovedAds ? "<color=green>YES</color>" : "<color=red>NO</color>")}");
                bool isHashValid = data.ValidateChecksum();
                GUILayout.Label($"SHA-256 Integrity: {(isHashValid ? "<color=green>VERIFIED INTACT</color>" : "<color=red><b>TAMPER DETECTED!</b></color>")}");
            }
            else
            {
                GUILayout.Label("No player data loaded.");
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save to Cloud", buttonStyle, GUILayout.Height(28))) ActionSaveToCloud();
            if (GUILayout.Button("Load from Cloud", buttonStyle, GUILayout.Height(28))) ActionLoadFromCloud();
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // 3. Secure Billing / IAP Card
            GUILayout.Label("<b>[Google Play Billing & Server Auth]</b>");
            if (GUILayout.Button("Buy 100 Coins ($0.99 Consumable)", buttonStyle, GUILayout.Height(28))) ActionBuyCoins100();
            if (GUILayout.Button("Buy 500 Coins ($3.99 Consumable)", buttonStyle, GUILayout.Height(28))) ActionBuyCoins500();
            if (GUILayout.Button("Remove Ads ($1.99 Non-Consumable)", buttonStyle, GUILayout.Height(28))) ActionBuyRemoveAds();
            if (GUILayout.Button("Restore Purchases", buttonStyle, GUILayout.Height(26))) ActionRestorePurchases();

            GUILayout.Space(10);

            // 4. Security & Anti-Cheat Simulation Tests
            GUILayout.Label("<b>[Cheat & Tamper Defense Tests]</b>");
            GUI.color = new Color(1f, 0.4f, 0.4f);
            if (GUILayout.Button("Test 1: Inject Spoofed/Forged Receipt", buttonStyle, GUILayout.Height(28)))
            {
                ActionSimulateForgedReceiptAttack();
            }
            if (GUILayout.Button("Test 2: Memory Hack (+99,999 Coins)", buttonStyle, GUILayout.Height(28)))
            {
                ActionSimulateMemoryCoinHack();
            }
            GUI.color = Color.white;

            GUILayout.EndScrollView();
            GUILayout.EndArea();

            // Right Panel: Real-Time Mobile Log Console
            float consoleX = panelW + 20;
            float consoleW = screenW - consoleX - 10;
            GUILayout.BeginArea(new Rect(consoleX, 10, consoleW, screenH - 20), cardStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Live Mobile Debug Log Console</b>", titleStyle);
            if (GUILayout.Button("Clear", buttonStyle, GUILayout.Width(60), GUILayout.Height(24)))
            {
                ActionClearLogs();
            }
            GUILayout.EndHorizontal();

            logScrollPosition = GUILayout.BeginScrollView(logScrollPosition);
            GUIStyle logStyle = new GUIStyle(GUI.skin.label)
            {
                richText = true,
                fontSize = 11,
                wordWrap = true
            };

            for (int i = 0; i < logEntries.Count; i++)
            {
                GUILayout.Label(logEntries[i], logStyle);
            }
            GUILayout.EndScrollView();

            GUILayout.EndArea();
        }

        #endregion
    }
}
