using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CleverVsSmart.Containers.SecureServices.Audio;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// AAA Server-Authoritative 20-Emote Side Tray for MainGameesceeen.
    /// - Displays all 20 emotes in a smooth scrollable 5-column grid (5 Free Starter + 5 Challenger + 10 Legend Vault).
    /// - 100% Server-Authoritative Purchases: unlocking an emote calls Firebase Cloud Function 'unlockEmote'
    ///   (zero local coin tampering!), persists 'unlockedEmotes' on users/{uid}, and syncs across devices/reinstalls.
    /// - Syncs live emote reactions + Emote SFX over Unity Relay across Online, Random, and Offline modes.
    /// </summary>
    public class EmotePanelController : MonoBehaviour
    {
        public static EmotePanelController Instance { get; private set; }

        private const string FirebaseProjectId = "smartvsclever";
        private const string UnlockEmoteFunctionUrl = "https://us-central1-smartvsclever.cloudfunctions.net/unlockEmote";
        private const string UnlockPrefsPrefix = "CVS_EmotesOwned_v2_";

        // Canonical 20-emote pricing ladder (mirrors SERVER_EMOTE_PRICES in firebase_backend/functions/index.js)
        public static readonly int[] CanonicalEmotePrices =
        {
            0, 0, 0, 0, 0,
            1500, 2500, 3500, 5000, 7000,
            10000, 12000, 15000, 18000, 20000, 24000, 28000, 32000, 40000, 50000
        };

        [Header("Optional Manual Sprite Overrides (Auto-loads EmoteCatalog if empty)")]
        [SerializeField] private Sprite[] customEmoteSprites;

        private readonly List<EmoteItemData> _emotes = new List<EmoteItemData>();
        private readonly HashSet<int> _ownedEmotes = new HashSet<int>();
        private string _ownedCacheUid = "";
        private bool _isCloudSyncing = false;
        private bool _isPurchaseInFlight = false;

        private RectTransform _safeAreaRoot;
        private Rect _lastSafeArea = Rect.zero;

        private GameObject _trayPanelGo;
        private TextMeshProUGUI _coinsHeaderText;
        private TextMeshProUGUI _feedbackToastText;
        private Coroutine _toastRoutine;

        private readonly List<GameObject> _lockOverlays = new List<GameObject>();
        private readonly List<Image> _slotIcons = new List<Image>();

        private GameObject _smartBubbleGo;
        private Image _smartBubbleImg;
        private Coroutine _smartBubbleRoutine;
        private GameObject _cleverBubbleGo;
        private Image _cleverBubbleImg;
        private Coroutine _cleverBubbleRoutine;

        private bool _subscribedNetwork = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
            {
                if (FindFirstObjectByType<EmotePanelController>() == null)
                {
                    var go = new GameObject("[EmotePanelController]");
                    go.AddComponent<EmotePanelController>();
                }
            }
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else { Destroy(gameObject); return; }

            LoadEmoteCatalog();
            LoadLocalOwnedCache();
            BuildEmoteUI();
        }

        private async void Start()
        {
            await SyncOwnedEmotesFromFirebaseAsync();
        }

        private void Update()
        {
            ApplySafeAreaIfNeeded();
            EnsureSubscribedToNetwork();
        }

        private void OnDestroy()
        {
            if (_subscribedNetwork && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnQuickEmoteReceived -= HandleEmoteReceived;
            }
            if (Instance == this) Instance = null;
        }

        private void EnsureSubscribedToNetwork()
        {
            if (_subscribedNetwork) return;
            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnQuickEmoteReceived -= HandleEmoteReceived;
                NetworkMatchController.Instance.OnQuickEmoteReceived += HandleEmoteReceived;
                _subscribedNetwork = true;
            }
        }

        private void LoadEmoteCatalog()
        {
            _emotes.Clear();

            if (customEmoteSprites != null && customEmoteSprites.Length > 0)
            {
                for (int i = 0; i < customEmoteSprites.Length; i++)
                {
                    if (customEmoteSprites[i] == null) continue;
                    int cost = i < CanonicalEmotePrices.Length ? CanonicalEmotePrices[i] : 50000;
                    _emotes.Add(new EmoteItemData
                    {
                        emoteName = customEmoteSprites[i].name,
                        stickerSprite = customEmoteSprites[i],
                        coinCost = cost
                    });
                }
                return;
            }

            var catalog = Resources.Load<EmoteCatalog>("EmoteCatalog");
            if (catalog != null && catalog.emotes != null && catalog.emotes.Count > 0)
            {
                for (int i = 0; i < catalog.emotes.Count; i++)
                {
                    var item = catalog.emotes[i];
                    if (item == null) continue;
                    // Enforce canonical anti-inflation price ladder matching server
                    int canonicalCost = i < CanonicalEmotePrices.Length ? CanonicalEmotePrices[i] : item.coinCost;
                    _emotes.Add(new EmoteItemData
                    {
                        emoteName = item.emoteName,
                        stickerSprite = item.stickerSprite,
                        coinCost = canonicalCost
                    });
                }
            }
        }

        private string ResolveUid()
        {
            if (FirebaseEconomyService.Instance != null)
            {
                string uid = FirebaseEconomyService.Instance.ResolvePlayerUid();
                if (!string.IsNullOrEmpty(uid)) return uid;
            }
            return "local";
        }

        private void LoadLocalOwnedCache()
        {
            string uid = ResolveUid();
            _ownedCacheUid = uid;
            _ownedEmotes.Clear();

            string csv = PlayerPrefs.GetString(UnlockPrefsPrefix + uid, "");
            if (!string.IsNullOrEmpty(csv))
            {
                foreach (var part in csv.Split(','))
                {
                    if (int.TryParse(part.Trim(), out int idx)) _ownedEmotes.Add(idx);
                }
            }
        }

        private void SaveLocalOwnedCache()
        {
            if (string.IsNullOrEmpty(_ownedCacheUid)) _ownedCacheUid = ResolveUid();
            var list = new List<int>(_ownedEmotes);
            list.Sort();
            PlayerPrefs.SetString(UnlockPrefsPrefix + _ownedCacheUid, string.Join(",", list));
            PlayerPrefs.Save();
        }

        /// <summary>
        /// O(1) single-document fetch of users/{uid}.unlockedEmotes from Firebase so unlocked emotes
        /// are 100% authoritative across reinstalls and multiple devices.
        /// </summary>
        public async Task SyncOwnedEmotesFromFirebaseAsync()
        {
            if (_isCloudSyncing) return;
            if (Application.internetReachability == NetworkReachability.NotReachable) return;

            string uid = ResolveUid();
            if (string.IsNullOrEmpty(uid) || uid == "local") return;

            _isCloudSyncing = true;
            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/users/{UnityWebRequest.EscapeURL(uid)}";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
                    {
                        string body = req.downloadHandler.text;
                        var arrMatch = Regex.Match(body, "\"unlockedEmotes\"\\s*:\\s*\\{\\s*\"arrayValue\"\\s*:\\s*\\{([\\s\\S]*?)\\}\\s*\\}");
                        if (arrMatch.Success)
                        {
                            _ownedCacheUid = uid;
                            _ownedEmotes.Clear();
                            var nums = Regex.Matches(arrMatch.Groups[1].Value, "\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                            foreach (Match nm in nums)
                            {
                                if (int.TryParse(nm.Groups[1].Value, out int idx)) _ownedEmotes.Add(idx);
                            }
                            SaveLocalOwnedCache();
                            RefreshSlotLockStates();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[EmotePanelController] Cloud emote sync note: {ex.Message}");
            }
            finally
            {
                _isCloudSyncing = false;
            }
        }

        public bool IsEmoteUnlocked(int index)
        {
            if (index < 0 || index >= _emotes.Count) return false;
            if (_emotes[index].coinCost <= 0 || index < 5) return true;
            return _ownedEmotes.Contains(index);
        }

        private int GetPlayerCoins()
        {
            if (FirebaseEconomyService.Instance != null)
            {
                return FirebaseEconomyService.Instance.LiveCoins;
            }
            return FirebaseEconomyService.DefaultStarterCoins;
        }

        #region Scrollable 20-Emote Side Popup UI

        private void BuildEmoteUI()
        {
            var canvasGo = new GameObject("EmotesCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 55;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeGo.transform.SetParent(canvasGo.transform, false);
            _safeAreaRoot = safeGo.GetComponent<RectTransform>();
            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;
            ApplySafeAreaIfNeeded();

            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;

            // 1. Compact Bottom-Right EMOTES Toggle Pill
            var toggleGo = new GameObject("EmotesToggleBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            toggleGo.transform.SetParent(_safeAreaRoot, false);
            var tRect = toggleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(1f, 0f);
            tRect.anchorMax = new Vector2(1f, 0f);
            tRect.pivot = new Vector2(1f, 0f);
            tRect.sizeDelta = new Vector2(148, 52);
            tRect.anchoredPosition = new Vector2(-24, 20);
            toggleGo.GetComponent<Image>().color = new Color(0.24f, 0.13f, 0.06f, 0.94f);
            var tOutline = toggleGo.AddComponent<Outline>();
            tOutline.effectColor = new Color(1f, 0.80f, 0.22f, 0.95f);
            tOutline.effectDistance = new Vector2(2.5f, -2.5f);

            var tLbl = CreateLabel(toggleGo.transform, "EMOTES", 20, font, new Color(1f, 0.92f, 0.45f, 1f));
            tLbl.rectTransform.anchorMin = Vector2.zero;
            tLbl.rectTransform.anchorMax = Vector2.one;
            tLbl.rectTransform.sizeDelta = Vector2.zero;

            // 2. Scrollable 20-Emote Side Tray (5 Columns, smooth vertical scroll, never blocks board!)
            _trayPanelGo = new GameObject("EmoteSidePopup", typeof(RectTransform), typeof(Image));
            _trayPanelGo.transform.SetParent(_safeAreaRoot, false);
            var trayRect = _trayPanelGo.GetComponent<RectTransform>();
            trayRect.anchorMin = new Vector2(1f, 0f);
            trayRect.anchorMax = new Vector2(1f, 0f);
            trayRect.pivot = new Vector2(1f, 0f);
            trayRect.sizeDelta = new Vector2(624, 376);
            trayRect.anchoredPosition = new Vector2(-24, 82);
            _trayPanelGo.GetComponent<Image>().color = new Color(0.18f, 0.10f, 0.05f, 0.96f);
            var trayOutline = _trayPanelGo.AddComponent<Outline>();
            trayOutline.effectColor = new Color(1f, 0.78f, 0.22f, 0.95f);
            trayOutline.effectDistance = new Vector2(3f, -3f);

            var titleLbl = CreateLabel(_trayPanelGo.transform, $"EMOTES ({_emotes.Count})", 19, font, new Color(1f, 0.88f, 0.30f, 1f));
            titleLbl.alignment = TextAlignmentOptions.MidlineLeft;
            titleLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleLbl.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            titleLbl.rectTransform.pivot = new Vector2(0f, 1f);
            titleLbl.rectTransform.anchoredPosition = new Vector2(18, -8);
            titleLbl.rectTransform.sizeDelta = new Vector2(0, 34);

            _coinsHeaderText = CreateLabel(_trayPanelGo.transform, $"COINS: {GetPlayerCoins():N0}", 18, font, new Color(1f, 0.92f, 0.45f, 1f));
            _coinsHeaderText.alignment = TextAlignmentOptions.MidlineRight;
            _coinsHeaderText.rectTransform.anchorMin = new Vector2(0.45f, 1f);
            _coinsHeaderText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _coinsHeaderText.rectTransform.pivot = new Vector2(1f, 1f);
            _coinsHeaderText.rectTransform.anchoredPosition = new Vector2(-18, -8);
            _coinsHeaderText.rectTransform.sizeDelta = new Vector2(0, 34);

            // ScrollRect Viewport so all 20 emotes scroll buttery-smooth on mobile
            var scrollGo = new GameObject("EmoteScrollView", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(RectMask2D));
            scrollGo.transform.SetParent(_trayPanelGo.transform, false);
            var sRect = scrollGo.GetComponent<RectTransform>();
            sRect.anchorMin = Vector2.zero;
            sRect.anchorMax = Vector2.one;
            sRect.offsetMin = new Vector2(12, 12);
            sRect.offsetMax = new Vector2(-12, -46);
            scrollGo.GetComponent<Image>().color = new Color(0.12f, 0.06f, 0.02f, 0.55f);

            var contentGo = new GameObject("EmoteGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var gRect = contentGo.GetComponent<RectTransform>();
            gRect.anchorMin = new Vector2(0f, 1f);
            gRect.anchorMax = new Vector2(1f, 1f);
            gRect.pivot = new Vector2(0.5f, 1f);
            gRect.anchoredPosition = Vector2.zero;
            gRect.sizeDelta = new Vector2(0f, 0f);

            var glg = contentGo.GetComponent<GridLayoutGroup>();
            glg.padding = new RectOffset(8, 8, 8, 8);
            glg.cellSize = new Vector2(108, 122);
            glg.spacing = new Vector2(10, 10);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 5;
            glg.childAlignment = TextAnchor.UpperCenter;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.content = gRect;
            scroll.viewport = sRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 32f;
            scroll.decelerationRate = 0.05f;

            _lockOverlays.Clear();
            _slotIcons.Clear();

            for (int i = 0; i < _emotes.Count; i++)
            {
                int emoteIndex = i;
                var data = _emotes[i];
                bool isLegendTier = i >= 10;

                var slotGo = new GameObject($"EmoteSlot_{i}", typeof(RectTransform), typeof(Image), typeof(Button));
                slotGo.transform.SetParent(contentGo.transform, false);
                slotGo.GetComponent<Image>().color = isLegendTier
                    ? new Color(0.95f, 0.84f, 0.62f, 0.96f)
                    : new Color(0.96f, 0.87f, 0.68f, 0.96f);
                var sOut = slotGo.AddComponent<Outline>();
                sOut.effectColor = isLegendTier
                    ? new Color(0.64f, 0.22f, 0.86f, 0.95f) // Legend Vault purple trim
                    : new Color(0.50f, 0.28f, 0.10f, 0.90f);
                sOut.effectDistance = new Vector2(2f, -2f);

                var iconGo = new GameObject("Sticker", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotGo.transform, false);
                var iRect = iconGo.GetComponent<RectTransform>();
                iRect.anchorMin = new Vector2(0.06f, 0.10f);
                iRect.anchorMax = new Vector2(0.94f, 0.94f);
                iRect.offsetMin = Vector2.zero;
                iRect.offsetMax = Vector2.zero;
                var iImg = iconGo.GetComponent<Image>();
                iImg.sprite = data.stickerSprite;
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;
                _slotIcons.Add(iImg);

                // Lock / Price Tag Overlay (Gold for Challenger, Royal Purple-Gold for Legend Vault)
                var lockGo = new GameObject("LockOverlay", typeof(RectTransform), typeof(Image));
                lockGo.transform.SetParent(slotGo.transform, false);
                var lRect = lockGo.GetComponent<RectTransform>();
                lRect.anchorMin = new Vector2(0f, 0f);
                lRect.anchorMax = new Vector2(1f, 0.30f);
                lRect.offsetMin = Vector2.zero;
                lRect.offsetMax = Vector2.zero;
                lockGo.GetComponent<Image>().color = isLegendTier
                    ? new Color(0.24f, 0.06f, 0.34f, 0.94f)
                    : new Color(0.12f, 0.07f, 0.03f, 0.92f);
                lockGo.GetComponent<Image>().raycastTarget = false;

                var priceLbl = CreateLabel(lockGo.transform, FormatCoinPrice(data.coinCost), 15, font, new Color(1f, 0.86f, 0.24f, 1f));
                priceLbl.rectTransform.anchorMin = Vector2.zero;
                priceLbl.rectTransform.anchorMax = Vector2.one;
                priceLbl.rectTransform.sizeDelta = Vector2.zero;
                _lockOverlays.Add(lockGo);

                slotGo.GetComponent<Button>().onClick.AddListener(() => OnEmoteSlotClicked(emoteIndex));
            }

            _feedbackToastText = CreateLabel(_trayPanelGo.transform, "", 16, font, new Color(1f, 0.45f, 0.35f, 1f));
            _feedbackToastText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _feedbackToastText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _feedbackToastText.rectTransform.pivot = new Vector2(0.5f, 0f);
            _feedbackToastText.rectTransform.anchoredPosition = new Vector2(0, 6);
            _feedbackToastText.rectTransform.sizeDelta = new Vector2(0, 28);
            _feedbackToastText.gameObject.SetActive(false);

            RefreshSlotLockStates();
            _trayPanelGo.SetActive(false);

            toggleGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (_trayPanelGo != null)
                {
                    bool nextState = !_trayPanelGo.activeSelf;
                    _trayPanelGo.SetActive(nextState);
                    if (nextState)
                    {
                        RefreshSlotLockStates();
                        _ = SyncOwnedEmotesFromFirebaseAsync();
                    }
                }
            });

            _smartBubbleGo = CreateStickerDisplayBubble(_safeAreaRoot, isSmart: true, out _smartBubbleImg);
            _cleverBubbleGo = CreateStickerDisplayBubble(_safeAreaRoot, isSmart: false, out _cleverBubbleImg);
        }

        private static string FormatCoinPrice(int cost)
        {
            if (cost <= 0) return "FREE";
            if (cost >= 1000)
            {
                float k = cost / 1000f;
                return (cost % 1000 == 0) ? $"{cost / 1000}K C" : $"{k:0.#}K C";
            }
            return $"{cost} C";
        }

        private GameObject CreateStickerDisplayBubble(Transform parent, bool isSmart, out Image stickerImg)
        {
            var go = new GameObject(isSmart ? "SmartStickerBubble" : "CleverStickerBubble", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rect.anchorMax = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(168, 168);
            rect.anchoredPosition = isSmart ? new Vector2(215, -138) : new Vector2(-215, -138);

            stickerImg = go.GetComponent<Image>();
            stickerImg.preserveAspect = true;
            stickerImg.raycastTarget = false;
            go.SetActive(false);
            return go;
        }

        private void RefreshSlotLockStates()
        {
            if (_coinsHeaderText != null)
            {
                _coinsHeaderText.text = $"COINS: {GetPlayerCoins():N0}";
            }

            for (int i = 0; i < _emotes.Count && i < _lockOverlays.Count; i++)
            {
                bool unlocked = IsEmoteUnlocked(i);
                _lockOverlays[i].SetActive(!unlocked);
                if (i < _slotIcons.Count && _slotIcons[i] != null)
                {
                    _slotIcons[i].color = unlocked ? Color.white : new Color(0.52f, 0.52f, 0.52f, 0.85f);
                }
            }
        }

        private async void OnEmoteSlotClicked(int index)
        {
            if (index < 0 || index >= _emotes.Count) return;

            if (!IsEmoteUnlocked(index))
            {
                if (_isPurchaseInFlight) return;

                if (Application.internetReachability == NetworkReachability.NotReachable)
                {
                    ShowTrayToast("INTERNET REQUIRED TO UNLOCK EMOTES!", new Color(1f, 0.45f, 0.35f, 1f));
                    return;
                }

                int cost = _emotes[index].coinCost;
                if (GetPlayerCoins() < cost)
                {
                    ShowTrayToast($"NEED {cost:N0} COINS TO UNLOCK!", new Color(1f, 0.40f, 0.35f, 1f));
                    return;
                }

                _isPurchaseInFlight = true;
                ShowTrayToast("VERIFYING WITH SERVER...", new Color(1f, 0.90f, 0.40f, 1f));

                bool unlockedOnServer = await UnlockEmoteOnServerAsync(index);
                _isPurchaseInFlight = false;

                if (!unlockedOnServer) return;

                AudioManager.Instance?.PlayCoinSfx();
                RefreshSlotLockStates();
                ShowTrayToast($"UNLOCKED {_emotes[index].emoteName.ToUpper()}!", new Color(0.30f, 1f, 0.45f, 1f));
            }

            if (_trayPanelGo != null) _trayPanelGo.SetActive(false);

            byte emoteId = (byte)index;
            if (GameManager.IsOnlineMatch && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.SendQuickEmote(emoteId);
            }
            else
            {
                PlayerId sender = GameManager.Instance != null ? GameManager.Instance.LocalPlayerId : PlayerId.Smart;
                HandleEmoteReceived(sender, emoteId);
            }
        }

        /// <summary>
        /// 100% Server-Authoritative Emote Purchase via Firebase Cloud Function 'unlockEmote'.
        /// </summary>
        private async Task<bool> UnlockEmoteOnServerAsync(int emoteIndex)
        {
            string uid = ResolveUid();
            if (string.IsNullOrEmpty(uid) || uid == "local")
            {
                ShowTrayToast("SIGN IN TO UNLOCK EMOTES!", new Color(1f, 0.40f, 0.35f, 1f));
                return false;
            }

            try
            {
                string safeUid = uid.Replace("\\", "\\\\").Replace("\"", "\\\"");
                string payload = $"{{\"uid\":\"{safeUid}\",\"emoteIndex\":{emoteIndex}}}";

                using (var req = new UnityWebRequest(UnlockEmoteFunctionUrl, "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 10;

                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    string resp = req.downloadHandler != null ? req.downloadHandler.text : "";
                    if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(resp))
                    {
                        var coinsM = Regex.Match(resp, "\"coins\"\\s*:\\s*(-?\\d+)");
                        if (coinsM.Success && int.TryParse(coinsM.Groups[1].Value, out int serverCoins))
                        {
                            FirebaseEconomyService.Instance?.ApplyServerCoinsUpdate(serverCoins);
                        }

                        if (resp.Contains("\"ok\":true"))
                        {
                            _ownedEmotes.Add(emoteIndex);
                            SaveLocalOwnedCache();
                            return true;
                        }

                        if (resp.Contains("\"insufficientCoins\":true"))
                        {
                            ShowTrayToast($"NEED {_emotes[emoteIndex].coinCost:N0} COINS!", new Color(1f, 0.40f, 0.35f, 1f));
                            RefreshSlotLockStates();
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[EmotePanelController] Server unlock exception: {ex.Message}");
            }

            ShowTrayToast("CONNECTION ERROR — TRY AGAIN!", new Color(1f, 0.45f, 0.35f, 1f));
            return false;
        }

        private void HandleEmoteReceived(PlayerId sender, byte emoteId)
        {
            int idx = emoteId;
            if (idx < 0 || idx >= _emotes.Count || _emotes[idx].stickerSprite == null) return;

            AudioManager.Instance?.PlayEmoteSfx();

            if (sender == PlayerId.Smart)
            {
                if (_smartBubbleRoutine != null) StopCoroutine(_smartBubbleRoutine);
                _smartBubbleRoutine = StartCoroutine(ShowStickerBubbleRoutine(_smartBubbleGo, _smartBubbleImg, _emotes[idx].stickerSprite));
            }
            else
            {
                if (_cleverBubbleRoutine != null) StopCoroutine(_cleverBubbleRoutine);
                _cleverBubbleRoutine = StartCoroutine(ShowStickerBubbleRoutine(_cleverBubbleGo, _cleverBubbleImg, _emotes[idx].stickerSprite));
            }
        }

        private IEnumerator ShowStickerBubbleRoutine(GameObject bubbleGo, Image img, Sprite sticker)
        {
            if (bubbleGo == null || img == null) yield break;

            img.sprite = sticker;
            img.color = Color.white;
            bubbleGo.SetActive(true);
            var rt = bubbleGo.GetComponent<RectTransform>();

            float t = 0f;
            while (t < 0.24f)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / 0.24f);
                float scale = u < 0.65f
                    ? Mathf.Lerp(0.15f, 1.18f, u / 0.65f)
                    : Mathf.Lerp(1.18f, 1.0f, (u - 0.65f) / 0.35f);
                rt.localScale = Vector3.one * scale;
                yield return null;
            }
            rt.localScale = Vector3.one;

            float hold = 0f;
            while (hold < 2.2f)
            {
                hold += Time.deltaTime;
                float tilt = Mathf.Sin(hold * 6f) * 6f;
                rt.localRotation = Quaternion.Euler(0f, 0f, tilt);
                yield return null;
            }
            rt.localRotation = Quaternion.identity;

            float fade = 0f;
            while (fade < 0.30f)
            {
                fade += Time.deltaTime;
                float a = 1f - Mathf.Clamp01(fade / 0.30f);
                img.color = new Color(1f, 1f, 1f, a);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, 1f - a);
                yield return null;
            }

            bubbleGo.SetActive(false);
        }

        private void ShowTrayToast(string msg, Color color)
        {
            if (_feedbackToastText == null) return;
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(TrayToastRoutine(msg, color));
        }

        private IEnumerator TrayToastRoutine(string msg, Color color)
        {
            _feedbackToastText.text = msg;
            _feedbackToastText.color = color;
            _feedbackToastText.gameObject.SetActive(true);
            yield return new WaitForSecondsRealtime(2.2f);
            _feedbackToastText.gameObject.SetActive(false);
            _toastRoutine = null;
        }

        private void ApplySafeAreaIfNeeded()
        {
            if (_safeAreaRoot == null) return;
            Rect safe = Screen.safeArea;
            if (safe == _lastSafeArea) return;
            _lastSafeArea = safe;

            Vector2 anchorMin = safe.position;
            Vector2 anchorMax = safe.position + safe.size;
            anchorMin.x /= Screen.width;
            anchorMin.y /= Screen.height;
            anchorMax.x /= Screen.width;
            anchorMax.y /= Screen.height;

            _safeAreaRoot.anchorMin = anchorMin;
            _safeAreaRoot.anchorMax = anchorMax;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string text, float size, TMP_FontAsset font, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        #endregion
    }
}
