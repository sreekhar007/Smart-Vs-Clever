using CleverVsSmart.Containers.SecureServices.Auth;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Containers.SecureServices.Model;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Displays the live Google Play Games Account Name inside the top-left wooden pill ('playernamefield')
    /// and the player's Coin Balance (default 500) inside the top-right coin bar ('coins_bg' / 'coins_panel').
    /// Uses World-Space TextMeshPro parented directly to each wooden sprite so it stays 100% locked
    /// inside the boxes on every phone screen ratio (16:9, 20:9, iPads) with zero drift!
    /// </summary>
    public class HomeTopBarPresenter : MonoBehaviour
    {
        public static HomeTopBarPresenter Instance { get; private set; }

        public const int DefaultStartingCoins = 500;
        public const string LocalCoinsPrefsKey = "CVS_PlayerCoins_v1";
        public const string SavedAccountNamePrefsKey = "CVS_SavedGooglePlayName_v1";

        private TextMeshPro _playerNameTmp;
        private TextMeshPro _coinsTmp;
        private float _refreshTimer = 0f;
        private float _cloudPollTimer = 0f;
        private bool _subscribedAuth = false;
        private bool _subscribedCloud = false;
        private bool _subscribedEconomy = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (scene.name == "HomeSceen" || scene.name == "HomeScreen" || scene.name == "Home" ||
                scene.name == "Online_Sceen" || scene.name == "OnlineScene")
            {
                if (FindFirstObjectByType<HomeTopBarPresenter>() == null)
                {
                    var go = new GameObject("[HomeTopBarPresenter]");
                    go.AddComponent<HomeTopBarPresenter>();
                }
            }
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else { Destroy(gameObject); return; }

            // Ensure FirebaseEconomyService is running (zero local coin authority; 500 free coins granted via Firebase)
            if (FirebaseEconomyService.Instance == null && FindFirstObjectByType<FirebaseEconomyService>() == null)
            {
                var econGo = new GameObject("[FirebaseEconomyService]");
                econGo.AddComponent<FirebaseEconomyService>();
            }

            // Ensure Google Play Games Auth Manager is running to fetch player account name
            if (GoogleFirebaseAuthManager.Instance == null && FindFirstObjectByType<GoogleFirebaseAuthManager>() == null)
            {
                var authGo = new GameObject("[GoogleFirebaseAuthManager]");
                authGo.AddComponent<GoogleFirebaseAuthManager>();
            }
        }

        private void Start()
        {
            AttachLabelsToTopBarSprites();
            SubscribeToServices();
            RefreshDisplay();
        }

        private void Update()
        {
            SubscribeToServices();

            _refreshTimer += Time.unscaledDeltaTime;
            if (_refreshTimer >= 0.5f)
            {
                _refreshTimer = 0f;
                if (_playerNameTmp == null || _coinsTmp == null)
                {
                    AttachLabelsToTopBarSprites();
                }
                RefreshDisplay();
            }

            // Budget-optimized background sync every 45s on menu scenes (instant updates still fire on login, scene load, match end, rewards & IAP)
            _cloudPollTimer += Time.unscaledDeltaTime;
            if (_cloudPollTimer >= 45.0f)
            {
                _cloudPollTimer = 0f;
                if (FirebaseEconomyService.Instance != null)
                {
                    _ = FirebaseEconomyService.Instance.RefreshWalletFromFirebaseAsync(force: false);
                }
            }
        }

        private void OnDestroy()
        {
            if (_subscribedAuth && GoogleFirebaseAuthManager.Instance != null)
            {
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged -= HandleAuthStateChanged;
            }
            if (_subscribedCloud && FirebaseCloudSaveManager.Instance != null)
            {
                FirebaseCloudSaveManager.Instance.OnDataLoaded -= HandleCloudDataLoaded;
            }
            if (_subscribedEconomy && FirebaseEconomyService.Instance != null)
            {
                FirebaseEconomyService.Instance.OnCoinsUpdated -= HandleEconomyCoinsUpdated;
            }
            if (Instance == this) Instance = null;
        }

        private void SubscribeToServices()
        {
            if (!_subscribedAuth && GoogleFirebaseAuthManager.Instance != null)
            {
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged -= HandleAuthStateChanged;
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged += HandleAuthStateChanged;
                _subscribedAuth = true;
            }

            if (!_subscribedCloud && FirebaseCloudSaveManager.Instance != null)
            {
                FirebaseCloudSaveManager.Instance.OnDataLoaded -= HandleCloudDataLoaded;
                FirebaseCloudSaveManager.Instance.OnDataLoaded += HandleCloudDataLoaded;
                _subscribedCloud = true;
            }

            if (!_subscribedEconomy && FirebaseEconomyService.Instance != null)
            {
                FirebaseEconomyService.Instance.OnCoinsUpdated -= HandleEconomyCoinsUpdated;
                FirebaseEconomyService.Instance.OnCoinsUpdated += HandleEconomyCoinsUpdated;
                _subscribedEconomy = true;
                _ = FirebaseEconomyService.Instance.RefreshWalletFromFirebaseAsync(force: true);
            }
        }

        private void HandleEconomyCoinsUpdated(int liveCoins)
        {
            RefreshDisplay();
        }

        private void HandleAuthStateChanged(bool signedIn, UserProfile profile)
        {
            if (signedIn && profile != null && !string.IsNullOrEmpty(profile.DisplayName))
            {
                PlayerPrefs.SetString(SavedAccountNamePrefsKey, profile.DisplayName);
                PlayerPrefs.Save();
            }
            RefreshDisplay();
        }

        private void HandleCloudDataLoaded(PlayerDataModel data)
        {
            if (data != null && data.Coins > 0)
            {
                PlayerPrefs.SetInt(LocalCoinsPrefsKey, data.Coins);
                PlayerPrefs.Save();
            }
            RefreshDisplay();
        }

        private void AttachLabelsToTopBarSprites()
        {
            // 1. Top-Left Wooden Pill: Google Play Account Name ('playernamefield' in HomeSceen, 'Name_filed' in Online_Sceen)
            GameObject nameBox = GameObject.Find("playernamefield") ??
                                 GameObject.Find("PlayerNameField") ??
                                 GameObject.Find("Name_filed") ??
                                 GameObject.Find("Name_field") ??
                                 FindTopLeftNameBarByPosition();
            if (nameBox != null)
            {
                _playerNameTmp = CreateOrGetFittedWorldLabel(
                    nameBox,
                    "AccountNameLabel",
                    localOffset: new Vector3(0.02f, 0.005f, -0.05f),
                    widthFraction: 0.54f,
                    heightFraction: 0.38f,
                    color: new Color(1f, 0.94f, 0.74f, 1f), // Warm cream-gold matching wood palette
                    maxFontSize: 3.0f,
                    charSpacing: 3.5f
                );
            }
            else
            {
                Debug.LogWarning("[HomeTopBarPresenter] Could not find player name box in current scene.");
            }

            // 2. Top-Right Coin Bar: Coins Count ('coins_bg' / 'coins_panel' / top-right bar in Online_Sceen)
            GameObject coinBox = GameObject.Find("coins_bg") ??
                                 GameObject.Find("coins_panel") ??
                                 GameObject.Find("CoinsBar") ??
                                 FindTopRightCoinBarByPosition();
            if (coinBox != null)
            {
                // HomeSceen coin bar has a green '+' button on the right; Online_Sceen only has a small rivet.
                string sceneName = SceneManager.GetActiveScene().name;
                bool isOnlineScene = (sceneName == "Online_Sceen" || sceneName == "OnlineScene");
                Vector3 coinOffset = isOnlineScene
                    ? new Vector3(0.085f, 0.015f, -0.05f)
                    : new Vector3(0.005f, 0.005f, -0.05f);

                _coinsTmp = CreateOrGetFittedWorldLabel(
                    coinBox,
                    "CoinsCountLabel",
                    localOffset: coinOffset,
                    widthFraction: isOnlineScene ? 0.44f : 0.40f,
                    heightFraction: 0.44f,
                    color: new Color(1f, 0.90f, 0.28f, 1f), // Vibrant Gold
                    maxFontSize: 4.6f,
                    charSpacing: 2.0f
                );
            }
        }

        private GameObject FindTopLeftNameBarByPosition()
        {
            GameObject best = null;
            float bestScore = float.MinValue;
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (sr == null || sr.sprite == null) continue;
                var b = sr.bounds;
                // Wide mobile screens (19.5:9 / 20:9) push edge sprites past x = -8.5, so never cap min X!
                if (b.center.x <= -2.5f && b.center.y >= 3.2f && b.size.x >= 1.5f && b.size.x <= 6.5f && b.size.y <= 2.2f)
                {
                    float score = b.center.y - Mathf.Abs(b.size.x - 3.2f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = sr.gameObject;
                    }
                }
            }
            return best;
        }

        private GameObject FindTopRightCoinBarByPosition()
        {
            GameObject best = null;
            float bestWidth = 0f;
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (sr == null || sr.sprite == null) continue;
                var pos = sr.transform.position;
                // Top-right coin pill sits at x >= 4.8 (can extend past 7.3 on wide 20:9 phones!) and y = 3.6..4.8.
                // Pick the widest pill bar (size.x >= 1.5f, skipping the smaller settings gear & leaves).
                if (pos.x >= 4.8f && pos.y >= 3.6f && pos.y <= 4.9f && sr.bounds.size.x >= 1.5f && sr.bounds.size.x <= 5.0f)
                {
                    if (sr.bounds.size.x > bestWidth)
                    {
                        bestWidth = sr.bounds.size.x;
                        best = sr.gameObject;
                    }
                }
            }
            return best;
        }

        private TextMeshPro CreateOrGetFittedWorldLabel(
            GameObject parentObj,
            string childName,
            Vector3 localOffset,
            float widthFraction,
            float heightFraction,
            Color color,
            float maxFontSize,
            float charSpacing = 2.0f)
        {
            var parentSr = parentObj.GetComponent<SpriteRenderer>();
            int targetSortingOrder = (parentSr != null ? parentSr.sortingOrder : 5) + 20;
            string targetSortingLayer = parentSr != null ? parentSr.sortingLayerName : "Default";

            // Compute unscaled local sprite bounds so text fits snugly inside the wooden frame
            float boxW = 3.2f;
            float boxH = 0.85f;
            if (parentSr != null && parentSr.sprite != null)
            {
                boxW = parentSr.sprite.bounds.size.x;
                boxH = parentSr.sprite.bounds.size.y;
            }

            Transform existing = parentObj.transform.Find(childName);
            GameObject lblGo;
            TextMeshPro tmp;

            if (existing != null)
            {
                lblGo = existing.gameObject;
                tmp = lblGo.GetComponent<TextMeshPro>() ?? lblGo.AddComponent<TextMeshPro>();
            }
            else
            {
                lblGo = new GameObject(childName);
                lblGo.transform.SetParent(parentObj.transform, false);
                tmp = lblGo.AddComponent<TextMeshPro>();
            }

            lblGo.transform.localPosition = new Vector3(localOffset.x * boxW, localOffset.y * boxH, localOffset.z);
            lblGo.transform.localRotation = Quaternion.identity;
            lblGo.transform.localScale = Vector3.one;

            var rt = tmp.rectTransform;
            rt.sizeDelta = new Vector2(boxW * widthFraction, boxH * heightFraction);

            var defaultFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;
            if (defaultFont != null) tmp.font = defaultFont;

            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Midline;
            tmp.characterSpacing = charSpacing;
            tmp.margin = new Vector4(boxW * 0.06f, boxH * 0.08f, boxW * 0.06f, boxH * 0.08f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 1.5f;
            tmp.fontSizeMax = maxFontSize;

            var renderer = tmp.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sortingLayerName = targetSortingLayer;
                renderer.sortingOrder = targetSortingOrder;
            }

            return tmp;
        }

        public void RefreshDisplay()
        {
            if (_playerNameTmp != null)
            {
                _playerNameTmp.text = ResolveGooglePlayAccountName();
            }

            if (_coinsTmp != null)
            {
                int coins = ResolveCurrentCoins();
                _coinsTmp.text = coins.ToString("N0");
            }
        }

        private string ResolveGooglePlayAccountName()
        {
            if (GoogleFirebaseAuthManager.Instance != null &&
                GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName))
            {
                return GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName;
            }

            if (FirebaseCloudSaveManager.Instance != null &&
                FirebaseCloudSaveManager.Instance.CachedData != null &&
                !string.IsNullOrEmpty(FirebaseCloudSaveManager.Instance.CachedData.DisplayName))
            {
                return FirebaseCloudSaveManager.Instance.CachedData.DisplayName;
            }

            string cachedName = PlayerPrefs.GetString(SavedAccountNamePrefsKey, "");
            if (!string.IsNullOrEmpty(cachedName))
            {
                return cachedName;
            }

            return "Player";
        }

        private int ResolveCurrentCoins()
        {
            // Strictly read from Firebase-authoritative economy service (zero local PlayerPrefs coin authority)
            if (FirebaseEconomyService.Instance != null)
            {
                return FirebaseEconomyService.Instance.LiveCoins;
            }

            return DefaultStartingCoins;
        }
    }
}
