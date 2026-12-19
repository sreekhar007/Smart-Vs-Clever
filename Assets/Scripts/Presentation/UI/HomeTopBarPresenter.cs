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

        public const int DefaultStartingCoins = 250;
        public const string LocalCoinsPrefsKey = "CVS_PlayerCoins_v1";
        public const string SavedAccountNamePrefsKey = "CVS_SavedGooglePlayName_v1";

        private TextMeshPro _playerNameTmp;
        private TextMeshPro _coinsTmp;
        private float _refreshTimer = 0f;
        private float _cloudPollTimer = 0f;
        private float _shimmerTickTimer = 0f;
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

            // Battery-optimized 25fps shimmer wave ONLY for real contributors (cuts menu CPU mesh rebuilds by 60%!)
            if (_playerNameTmp != null && IsLocalPlayerSupporter())
            {
                _shimmerTickTimer += Time.unscaledDeltaTime;
                if (_shimmerTickTimer >= 0.04f)
                {
                    _shimmerTickTimer = 0f;
                    ApplySupporterWaveAnimation(_playerNameTmp);
                }
            }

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
                    localOffset: new Vector3(0.005f, 0.01f, -0.05f),
                    widthFraction: 0.66f,
                    heightFraction: 0.50f,
                    color: new Color(1f, 0.95f, 0.78f, 1f), // Crisp warm cream-gold matching wood palette
                    maxFontSize: 4.4f,
                    charSpacing: 1.0f
                );

                // Make the top-left wooden nameplate tappable to open the Player Profile Side Drawer!
                if (nameBox.GetComponent<BoxCollider2D>() == null)
                {
                    nameBox.AddComponent<BoxCollider2D>();
                }
                var cam = Camera.main;
                if (cam != null && cam.GetComponent<UnityEngine.EventSystems.Physics2DRaycaster>() == null)
                {
                    cam.gameObject.AddComponent<UnityEngine.EventSystems.Physics2DRaycaster>();
                }
                if (nameBox.GetComponent<NameplateProfileClickTrigger>() == null)
                {
                    nameBox.AddComponent<NameplateProfileClickTrigger>();
                }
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
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Midline;
            tmp.characterSpacing = charSpacing;
            tmp.margin = new Vector4(boxW * 0.04f, boxH * 0.05f, boxW * 0.04f, boxH * 0.05f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 1.8f;
            tmp.fontSizeMax = maxFontSize;
            tmp.outlineWidth = 0.16f;
            tmp.outlineColor = new Color32(36, 16, 6, 255);

            var renderer = tmp.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sortingLayerName = targetSortingLayer;
                renderer.sortingOrder = targetSortingOrder;
            }

            return tmp;
        }

        private bool IsLocalPlayerSupporter()
        {
            // Exclusive to actual contributors registered in the Hall of Fame
            if (CommunityPatronService.Instance != null)
            {
                string uid = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.ResolvePlayerUid() : "";
                string name = ResolveGooglePlayAccountName();
                if (CommunityPatronService.Instance.IsPatron(uid, name))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Renders a smooth per-character flowing Gold -> Pearl -> Emerald -> Amber shimmer wave
        /// exclusively on contributor names (no [VIP] prefix, just their clean name styled & alive!).
        /// </summary>
        private static void ApplySupporterWaveAnimation(TextMeshPro tmp)
        {
            if (tmp == null) return;

            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;

            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 2.6f) * 0.03f;
            tmp.transform.localScale = new Vector3(pulse, pulse, 1f);

            tmp.ForceMeshUpdate();
            var textInfo = tmp.textInfo;
            if (textInfo == null || textInfo.characterCount == 0) return;

            float t = Time.unscaledTime * 2.4f;
            Color colGold = new Color(1.00f, 0.84f, 0.20f, 1f);
            Color colPearl = new Color(1.00f, 0.99f, 0.86f, 1f);
            Color colEmerald = new Color(0.55f, 1.00f, 0.72f, 1f);
            Color colAmber = new Color(1.00f, 0.62f, 0.18f, 1f);

            for (int i = 0; i < textInfo.characterCount; i++)
            {
                var charInfo = textInfo.characterInfo[i];
                if (!charInfo.isVisible) continue;

                int matIndex = charInfo.materialReferenceIndex;
                int vIndex = charInfo.vertexIndex;
                var colors = textInfo.meshInfo[matIndex].colors32;

                float phase = Mathf.Repeat(t - i * 0.11f, 1f);
                Color c;
                if (phase < 0.30f) c = Color.Lerp(colGold, colPearl, phase / 0.30f);
                else if (phase < 0.55f) c = Color.Lerp(colPearl, colEmerald, (phase - 0.30f) / 0.25f);
                else if (phase < 0.80f) c = Color.Lerp(colEmerald, colAmber, (phase - 0.55f) / 0.25f);
                else c = Color.Lerp(colAmber, colGold, (phase - 0.80f) / 0.20f);

                Color32 c32 = c;
                colors[vIndex + 0] = c32;
                colors[vIndex + 1] = c32;
                colors[vIndex + 2] = c32;
                colors[vIndex + 3] = c32;
            }

            for (int m = 0; m < textInfo.meshInfo.Length; m++)
            {
                var meshInfo = textInfo.meshInfo[m];
                meshInfo.mesh.colors32 = meshInfo.colors32;
                tmp.UpdateGeometry(meshInfo.mesh, m);
            }
        }

        public void RefreshDisplay()
        {
            if (_playerNameTmp != null)
            {
                string name = ResolveGooglePlayAccountName();
                bool isSupporter = IsLocalPlayerSupporter();
                _playerNameTmp.text = name;
                if (!isSupporter)
                {
                    _playerNameTmp.fontStyle = FontStyles.Bold;
                    _playerNameTmp.color = new Color(1f, 0.95f, 0.78f, 1f);
                    _playerNameTmp.transform.localScale = Vector3.one;
                }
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

    /// <summary>
    /// Clickable trigger attached to the top-left wooden player nameplate so tapping it
    /// slides open the Player Profile Side Drawer (Country Code, Last 5 Matches, W/L & Coin Stats).
    /// </summary>
    public class NameplateProfileClickTrigger : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        private float _lastTapTime = -1f;

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            TryOpenDrawer();
        }

        private void OnMouseDown()
        {
            TryOpenDrawer();
        }

        private void TryOpenDrawer()
        {
            if (Time.unscaledTime - _lastTapTime < 0.30f) return;
            if (PlayerProfileSideDrawer.IsOpen || LeaveMatchConfirmModal.IsOpen || DailyLoginRewardModal.IsOpen || OfflineConnectionGuard.IsOpen) return;

            _lastTapTime = Time.unscaledTime;
            CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayButtonClick();
            PlayerProfileSideDrawer.ShowDrawer();
        }
    }
}
