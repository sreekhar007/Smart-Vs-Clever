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
        private RectTransform _trayRect;
        private CanvasGroup _trayCanvasGroup;
        private RectTransform _toggleBtnRect;
        private Coroutine _trayAnimRoutine;
        private Coroutine _togglePulseRoutine;
        private TextMeshProUGUI _coinsHeaderText;
        private TextMeshProUGUI _feedbackToastText;
        private Coroutine _toastRoutine;

        private readonly List<GameObject> _lockOverlays = new List<GameObject>();
        private readonly List<Image> _slotIcons = new List<Image>();
        private readonly List<RectTransform> _slotRects = new List<RectTransform>();

        private class StickerBubbleRig
        {
            public GameObject RootGo;
            public RectTransform RootRt;
            public Vector2 BasePos;
            public RectTransform StickerRt;
            public Image StickerImg;
            public RectTransform GlowRt;
            public Image GlowImg;
            public RectTransform RingRt;
            public Image RingImg;
            public readonly List<RectTransform> SparkleRts = new List<RectTransform>();
            public readonly List<Image> SparkleImgs = new List<Image>();
            public bool IsSmart;
        }

        private StickerBubbleRig _smartBubble;
        private Coroutine _smartBubbleRoutine;
        private StickerBubbleRig _cleverBubble;
        private Coroutine _cleverBubbleRoutine;

        private static Sprite _softGlowSprite;
        private static Sprite _ringSprite;
        private static Sprite _sparkleSprite;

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
            _toggleBtnRect = tRect;
            tRect.anchorMin = new Vector2(1f, 0f);
            tRect.anchorMax = new Vector2(1f, 0f);
            tRect.pivot = new Vector2(0.5f, 0.5f);
            tRect.sizeDelta = new Vector2(148, 52);
            tRect.anchoredPosition = new Vector2(-98, 46);
            toggleGo.GetComponent<Image>().color = new Color(0.24f, 0.13f, 0.06f, 0.94f);
            var tOutline = toggleGo.AddComponent<Outline>();
            tOutline.effectColor = new Color(1f, 0.80f, 0.22f, 0.95f);
            tOutline.effectDistance = new Vector2(2.5f, -2.5f);

            var tLbl = CreateLabel(toggleGo.transform, "EMOTES", 20, font, new Color(1f, 0.92f, 0.45f, 1f));
            tLbl.rectTransform.anchorMin = Vector2.zero;
            tLbl.rectTransform.anchorMax = Vector2.one;
            tLbl.rectTransform.sizeDelta = Vector2.zero;

            // 2. Scrollable 20-Emote Side Tray (5 Columns, smooth vertical scroll, never blocks board!)
            _trayPanelGo = new GameObject("EmoteSidePopup", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            _trayPanelGo.transform.SetParent(_safeAreaRoot, false);
            var trayRect = _trayPanelGo.GetComponent<RectTransform>();
            _trayRect = trayRect;
            _trayCanvasGroup = _trayPanelGo.GetComponent<CanvasGroup>();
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
            _slotRects.Clear();

            for (int i = 0; i < _emotes.Count; i++)
            {
                int emoteIndex = i;
                var data = _emotes[i];
                bool isLegendTier = i >= 10;

                var slotGo = new GameObject($"EmoteSlot_{i}", typeof(RectTransform), typeof(Image), typeof(Button));
                slotGo.transform.SetParent(contentGo.transform, false);
                _slotRects.Add(slotGo.GetComponent<RectTransform>());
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
                if (_togglePulseRoutine != null) StopCoroutine(_togglePulseRoutine);
                _togglePulseRoutine = StartCoroutine(SquashPunchRoutine(_toggleBtnRect, 0.24f));

                if (_trayPanelGo != null)
                {
                    bool nextState = !_trayPanelGo.activeSelf;
                    SetTrayVisibleAnimated(nextState);
                    if (nextState)
                    {
                        RefreshSlotLockStates();
                        _ = SyncOwnedEmotesFromFirebaseAsync();
                    }
                }
            });

            _smartBubble = CreateStickerDisplayBubble(_safeAreaRoot, isSmart: true);
            _cleverBubble = CreateStickerDisplayBubble(_safeAreaRoot, isSmart: false);
        }

        private void SetTrayVisibleAnimated(bool show)
        {
            if (_trayPanelGo == null || _trayRect == null) return;
            if (_trayAnimRoutine != null) StopCoroutine(_trayAnimRoutine);
            _trayAnimRoutine = StartCoroutine(AnimateTrayRoutine(show));
        }

        private IEnumerator AnimateTrayRoutine(bool show)
        {
            if (show)
            {
                _trayPanelGo.SetActive(true);
                if (_trayCanvasGroup != null) _trayCanvasGroup.alpha = 0f;
                float dur = 0.24f;
                float t = 0f;
                while (t < dur)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    // Elastic back-out curve for juicy spring pop-open
                    const float c1 = 1.75f;
                    const float c3 = c1 + 1f;
                    float ease = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);
                    float sx = Mathf.LerpUnclamped(0.32f, 1f, ease);
                    float sy = Mathf.LerpUnclamped(0.24f, 1f, ease);
                    _trayRect.localScale = new Vector3(sx, sy, 1f);
                    if (_trayCanvasGroup != null) _trayCanvasGroup.alpha = Mathf.Clamp01(u * 2.2f);
                    yield return null;
                }
                _trayRect.localScale = Vector3.one;
                if (_trayCanvasGroup != null) _trayCanvasGroup.alpha = 1f;

                // Subtle lively ripple across the first 10 visible slots
                int rippleCount = Mathf.Min(10, _slotRects.Count);
                for (int i = 0; i < rippleCount; i++)
                {
                    if (_slotRects[i] != null) StartCoroutine(SlotMicroPopRoutine(_slotRects[i], i * 0.018f));
                }
            }
            else
            {
                float dur = 0.14f;
                float t = 0f;
                Vector3 startScale = _trayRect.localScale;
                while (t < dur)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    float ease = u * u;
                    _trayRect.localScale = Vector3.Lerp(startScale, new Vector3(0.30f, 0.22f, 1f), ease);
                    if (_trayCanvasGroup != null) _trayCanvasGroup.alpha = 1f - u;
                    yield return null;
                }
                _trayRect.localScale = Vector3.one;
                if (_trayCanvasGroup != null) _trayCanvasGroup.alpha = 1f;
                _trayPanelGo.SetActive(false);
            }
            _trayAnimRoutine = null;
        }

        private IEnumerator SlotMicroPopRoutine(RectTransform rt, float delay)
        {
            if (rt == null) yield break;
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            float dur = 0.16f;
            float t = 0f;
            while (t < dur)
            {
                if (rt == null) yield break;
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = u < 0.5f
                    ? Mathf.Lerp(0.86f, 1.07f, u / 0.5f)
                    : Mathf.Lerp(1.07f, 1.0f, (u - 0.5f) / 0.5f);
                rt.localScale = Vector3.one * s;
                yield return null;
            }
            if (rt != null) rt.localScale = Vector3.one;
        }

        private IEnumerator SquashPunchRoutine(RectTransform rt, float duration)
        {
            if (rt == null) yield break;
            float t = 0f;
            while (t < duration)
            {
                if (rt == null) yield break;
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / duration);
                float sx, sy;
                if (u < 0.30f)
                {
                    float p = u / 0.30f;
                    sx = Mathf.Lerp(1f, 1.16f, p);
                    sy = Mathf.Lerp(1f, 0.84f, p);
                }
                else if (u < 0.68f)
                {
                    float p = (u - 0.30f) / 0.38f;
                    sx = Mathf.Lerp(1.16f, 0.94f, p);
                    sy = Mathf.Lerp(0.84f, 1.08f, p);
                }
                else
                {
                    float p = (u - 0.68f) / 0.32f;
                    sx = Mathf.Lerp(0.94f, 1f, p);
                    sy = Mathf.Lerp(1.08f, 1f, p);
                }
                rt.localScale = new Vector3(sx, sy, 1f);
                yield return null;
            }
            if (rt != null) rt.localScale = Vector3.one;
        }

        private IEnumerator SlotErrorShakeRoutine(RectTransform rt)
        {
            if (rt == null) yield break;
            float dur = 0.28f;
            float t = 0f;
            while (t < dur)
            {
                if (rt == null) yield break;
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float damp = 1f - u;
                float rot = Mathf.Sin(u * Mathf.PI * 5f) * 9f * damp;
                float s = 1f - 0.06f * Mathf.Sin(u * Mathf.PI);
                rt.localRotation = Quaternion.Euler(0f, 0f, rot);
                rt.localScale = Vector3.one * s;
                yield return null;
            }
            if (rt != null)
            {
                rt.localRotation = Quaternion.identity;
                rt.localScale = Vector3.one;
            }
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

        private StickerBubbleRig CreateStickerDisplayBubble(Transform parent, bool isSmart)
        {
            var rig = new StickerBubbleRig { IsSmart = isSmart };

            var rootGo = new GameObject(isSmart ? "SmartStickerBubble" : "CleverStickerBubble", typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            var rootRt = rootGo.GetComponent<RectTransform>();
            rootRt.anchorMin = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rootRt.anchorMax = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.sizeDelta = new Vector2(196, 196);
            Vector2 basePos = isSmart ? new Vector2(215, -138) : new Vector2(-215, -138);
            rootRt.anchoredPosition = basePos;

            rig.RootGo = rootGo;
            rig.RootRt = rootRt;
            rig.BasePos = basePos;

            // 1. Soft Radial Glow Halo behind sticker
            var glowGo = new GameObject("GlowHalo", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(rootGo.transform, false);
            var glowRt = glowGo.GetComponent<RectTransform>();
            glowRt.anchorMin = new Vector2(0.5f, 0.5f);
            glowRt.anchorMax = new Vector2(0.5f, 0.5f);
            glowRt.sizeDelta = new Vector2(248, 248);
            var glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = GetSoftGlowSprite();
            glowImg.raycastTarget = false;
            rig.GlowRt = glowRt;
            rig.GlowImg = glowImg;

            // 2. Expanding Shockwave Ring
            var ringGo = new GameObject("ShockwaveRing", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(rootGo.transform, false);
            var ringRt = ringGo.GetComponent<RectTransform>();
            ringRt.anchorMin = new Vector2(0.5f, 0.5f);
            ringRt.anchorMax = new Vector2(0.5f, 0.5f);
            ringRt.sizeDelta = new Vector2(180, 180);
            var ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = GetRingSprite();
            ringImg.raycastTarget = false;
            rig.RingRt = ringRt;
            rig.RingImg = ringImg;

            // 3. 8 Procedural Burst Sparkle Stars
            for (int i = 0; i < 8; i++)
            {
                var spGo = new GameObject($"Sparkle_{i}", typeof(RectTransform), typeof(Image));
                spGo.transform.SetParent(rootGo.transform, false);
                var spRt = spGo.GetComponent<RectTransform>();
                spRt.anchorMin = new Vector2(0.5f, 0.5f);
                spRt.anchorMax = new Vector2(0.5f, 0.5f);
                spRt.sizeDelta = new Vector2(28, 28);
                var spImg = spGo.GetComponent<Image>();
                spImg.sprite = GetSparkleSprite();
                spImg.raycastTarget = false;
                rig.SparkleRts.Add(spRt);
                rig.SparkleImgs.Add(spImg);
            }

            // 4. Main Sticker Image on top
            var stickerGo = new GameObject("StickerSprite", typeof(RectTransform), typeof(Image));
            stickerGo.transform.SetParent(rootGo.transform, false);
            var stickerRt = stickerGo.GetComponent<RectTransform>();
            stickerRt.anchorMin = new Vector2(0.5f, 0.5f);
            stickerRt.anchorMax = new Vector2(0.5f, 0.5f);
            stickerRt.sizeDelta = new Vector2(174, 174);
            var stickerImg = stickerGo.GetComponent<Image>();
            stickerImg.preserveAspect = true;
            stickerImg.raycastTarget = false;
            rig.StickerRt = stickerRt;
            rig.StickerImg = stickerImg;

            rootGo.SetActive(false);
            return rig;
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

            RectTransform clickedSlotRt = index < _slotRects.Count ? _slotRects[index] : null;

            if (!IsEmoteUnlocked(index))
            {
                if (_isPurchaseInFlight) return;

                if (Application.internetReachability == NetworkReachability.NotReachable)
                {
                    if (clickedSlotRt != null) StartCoroutine(SlotErrorShakeRoutine(clickedSlotRt));
                    ShowTrayToast("INTERNET REQUIRED TO UNLOCK EMOTES!", new Color(1f, 0.45f, 0.35f, 1f));
                    return;
                }

                int cost = _emotes[index].coinCost;
                if (GetPlayerCoins() < cost)
                {
                    if (clickedSlotRt != null) StartCoroutine(SlotErrorShakeRoutine(clickedSlotRt));
                    ShowTrayToast($"NEED {cost:N0} COINS TO UNLOCK!", new Color(1f, 0.40f, 0.35f, 1f));
                    return;
                }

                if (clickedSlotRt != null) StartCoroutine(SquashPunchRoutine(clickedSlotRt, 0.22f));
                _isPurchaseInFlight = true;
                ShowTrayToast("VERIFYING WITH SERVER...", new Color(1f, 0.90f, 0.40f, 1f));

                bool unlockedOnServer = await UnlockEmoteOnServerAsync(index);
                _isPurchaseInFlight = false;

                if (!unlockedOnServer)
                {
                    if (clickedSlotRt != null) StartCoroutine(SlotErrorShakeRoutine(clickedSlotRt));
                    return;
                }

                AudioManager.Instance?.PlayCoinSfx();
                RefreshSlotLockStates();
                ShowTrayToast($"UNLOCKED {_emotes[index].emoteName.ToUpper()}!", new Color(0.30f, 1f, 0.45f, 1f));
            }
            else if (clickedSlotRt != null)
            {
                // Juicy tactile squash-punch when tapping an emote slot!
                StartCoroutine(SquashPunchRoutine(clickedSlotRt, 0.18f));
            }

            SetTrayVisibleAnimated(false);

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
            bool isLegendTier = idx >= 10;

            if (sender == PlayerId.Smart)
            {
                if (_smartBubbleRoutine != null) StopCoroutine(_smartBubbleRoutine);
                _smartBubbleRoutine = StartCoroutine(ShowStickerBubbleRoutine(_smartBubble, _emotes[idx].stickerSprite, isLegendTier));
            }
            else
            {
                if (_cleverBubbleRoutine != null) StopCoroutine(_cleverBubbleRoutine);
                _cleverBubbleRoutine = StartCoroutine(ShowStickerBubbleRoutine(_cleverBubble, _emotes[idx].stickerSprite, isLegendTier));
            }
        }

        private IEnumerator ShowStickerBubbleRoutine(StickerBubbleRig rig, Sprite sticker, bool isLegendTier)
        {
            if (rig == null || rig.RootGo == null || rig.StickerImg == null) yield break;

            rig.StickerImg.sprite = sticker;
            rig.StickerImg.color = Color.white;
            rig.RootGo.SetActive(true);
            rig.RootRt.anchoredPosition = rig.BasePos;

            Color accentColor = isLegendTier
                ? new Color(0.78f, 0.34f, 1.00f, 1f) // Royal Legend purple-gold aura
                : (rig.IsSmart ? new Color(0.24f, 0.78f, 1.00f, 1f) : new Color(1.00f, 0.42f, 0.24f, 1f));
            Color goldColor = new Color(1.00f, 0.88f, 0.30f, 1f);

            // Configure random-angle outward burst vectors for 8 sparkle stars
            int spCount = rig.SparkleRts.Count;
            float[] spAngles = new float[spCount];
            float[] spDist = new float[spCount];
            for (int i = 0; i < spCount; i++)
            {
                spAngles[i] = (i * (360f / spCount) + UnityEngine.Random.Range(-14f, 14f)) * Mathf.Deg2Rad;
                spDist[i] = UnityEngine.Random.Range(96f, 134f);
                rig.SparkleRts[i].anchoredPosition = Vector2.zero;
                rig.SparkleRts[i].localScale = Vector3.zero;
                rig.SparkleImgs[i].color = (i % 2 == 0) ? goldColor : accentColor;
            }

            // PHASE 1: Juicy Cartoon Squash-and-Stretch Pop-In + Shockwave Ring + Sparkle Burst (0.38s)
            float enterDur = 0.38f;
            float t = 0f;
            while (t < enterDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / enterDur);

                // Rise from -34px up into resting position with smooth ease-out
                float riseEase = 1f - Mathf.Pow(1f - u, 3f);
                rig.RootRt.anchoredPosition = rig.BasePos + new Vector2(0f, Mathf.Lerp(-34f, 0f, riseEase));

                // Cartoon squash-and-stretch scale curve
                float sx, sy, rotZ;
                if (u < 0.42f)
                {
                    float p = u / 0.42f;
                    float e = 1f - Mathf.Pow(1f - p, 2f);
                    sx = Mathf.Lerp(0.18f, 1.28f, e);
                    sy = Mathf.Lerp(0.18f, 0.84f, e);
                    rotZ = Mathf.Lerp(rig.IsSmart ? -18f : 18f, rig.IsSmart ? 9f : -9f, e);
                }
                else if (u < 0.74f)
                {
                    float p = (u - 0.42f) / 0.32f;
                    sx = Mathf.Lerp(1.28f, 0.90f, p);
                    sy = Mathf.Lerp(0.84f, 1.15f, p);
                    rotZ = Mathf.Lerp(rig.IsSmart ? 9f : -9f, rig.IsSmart ? -5f : 5f, p);
                }
                else
                {
                    float p = (u - 0.74f) / 0.26f;
                    sx = Mathf.Lerp(0.90f, 1.0f, p);
                    sy = Mathf.Lerp(1.15f, 1.0f, p);
                    rotZ = Mathf.Lerp(rig.IsSmart ? -5f : 5f, 0f, p);
                }
                rig.StickerRt.localScale = new Vector3(sx, sy, 1f);
                rig.StickerRt.localRotation = Quaternion.Euler(0f, 0f, rotZ);

                // Expanding shockwave ring
                if (rig.RingRt != null && rig.RingImg != null)
                {
                    float rScale = Mathf.Lerp(0.25f, 1.72f, riseEase);
                    rig.RingRt.localScale = Vector3.one * rScale;
                    rig.RingImg.color = new Color(goldColor.r, goldColor.g, goldColor.b, (1f - u) * 0.90f);
                }

                // Glowing halo bloom
                if (rig.GlowRt != null && rig.GlowImg != null)
                {
                    float gScale = Mathf.Lerp(0.3f, 1.12f, riseEase);
                    rig.GlowRt.localScale = Vector3.one * gScale;
                    rig.GlowImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.58f * Mathf.Clamp01(u * 2f));
                }

                // 8 Sparkles bursting outward
                for (int i = 0; i < spCount; i++)
                {
                    float d = Mathf.Lerp(10f, spDist[i], riseEase);
                    rig.SparkleRts[i].anchoredPosition = new Vector2(Mathf.Cos(spAngles[i]) * d, Mathf.Sin(spAngles[i]) * d);
                    float spScale = u < 0.35f ? Mathf.Lerp(0.2f, 1.15f, u / 0.35f) : Mathf.Lerp(1.15f, 0.45f, (u - 0.35f) / 0.65f);
                    rig.SparkleRts[i].localScale = Vector3.one * spScale;
                    rig.SparkleRts[i].localRotation = Quaternion.Euler(0f, 0f, u * 160f * (i % 2 == 0 ? 1f : -1f));
                    Color c = (i % 2 == 0) ? goldColor : accentColor;
                    rig.SparkleImgs[i].color = new Color(c.r, c.g, c.b, 1f - Mathf.Clamp01((u - 0.35f) / 0.65f));
                }

                yield return null;
            }

            if (rig.RingImg != null) rig.RingImg.color = Color.clear;
            for (int i = 0; i < spCount; i++) rig.SparkleImgs[i].color = Color.clear;

            // PHASE 2: Expressive Alive Dance (Bouncy Hop + Rubber Breathing + Playful Sway for 2.1s)
            float holdDur = 2.1f;
            float hold = 0f;
            while (hold < holdDur)
            {
                hold += Time.deltaTime;
                float hop = Mathf.Abs(Mathf.Sin(hold * 5.2f));
                float tilt = Mathf.Sin(hold * 5.2f) * 8.5f;
                float breath = Mathf.Sin(hold * 10.4f) * 0.045f;

                rig.RootRt.anchoredPosition = rig.BasePos + new Vector2(0f, hop * 12f);
                rig.StickerRt.localScale = new Vector3(1f - breath, 1f + breath, 1f);
                rig.StickerRt.localRotation = Quaternion.Euler(0f, 0f, tilt);

                if (rig.GlowRt != null && rig.GlowImg != null)
                {
                    float pulse = 1.0f + Mathf.Sin(hold * 7f) * 0.09f;
                    rig.GlowRt.localScale = Vector3.one * pulse;
                    rig.GlowImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.42f + hop * 0.22f);
                }

                yield return null;
            }

            // PHASE 3: Anticipation Swell + Snappy Pop-Out Exit (0.28s)
            float exitDur = 0.28f;
            float fade = 0f;
            Vector2 exitStartPos = rig.RootRt.anchoredPosition;
            while (fade < exitDur)
            {
                fade += Time.deltaTime;
                float u = Mathf.Clamp01(fade / exitDur);

                float scale = u < 0.28f
                    ? Mathf.Lerp(1.0f, 1.14f, u / 0.28f)
                    : Mathf.Lerp(1.14f, 0.15f, Mathf.Pow((u - 0.28f) / 0.72f, 2f));
                float alpha = u < 0.28f ? 1f : 1f - ((u - 0.28f) / 0.72f);

                rig.RootRt.anchoredPosition = exitStartPos + new Vector2(0f, u * 24f);
                rig.StickerRt.localScale = Vector3.one * scale;
                rig.StickerRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, rig.IsSmart ? 16f : -16f, u));
                rig.StickerImg.color = new Color(1f, 1f, 1f, alpha);

                if (rig.GlowImg != null)
                {
                    rig.GlowImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, alpha * 0.45f);
                }

                yield return null;
            }

            rig.StickerRt.localRotation = Quaternion.identity;
            rig.StickerRt.localScale = Vector3.one;
            rig.RootRt.anchoredPosition = rig.BasePos;
            rig.RootGo.SetActive(false);
        }

        private static Sprite GetSoftGlowSprite()
        {
            if (_softGlowSprite != null) return _softGlowSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a * a;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _softGlowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _softGlowSprite;
        }

        private static Sprite GetRingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = 1f - Mathf.Clamp01(Mathf.Abs(dist - 0.84f) / 0.14f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, ring * ring));
                }
            }
            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _ringSprite;
        }

        private static Sprite GetSparkleSprite()
        {
            if (_sparkleSprite != null) return _sparkleSprite;
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float ax = Mathf.Abs((x - half) / half);
                    float ay = Mathf.Abs((y - half) / half);
                    // Crisp 4-point star sparkle shape
                    float star = Mathf.Clamp01(1f - (Mathf.Pow(ax, 0.55f) + Mathf.Pow(ay, 0.55f)));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, star));
                }
            }
            tex.Apply();
            _sparkleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _sparkleSprite;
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
