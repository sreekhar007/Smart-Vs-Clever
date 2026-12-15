using System;
using System.Collections;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CleverVsSmart.Containers.SecureServices.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Firebase-Controlled App Update & Announcement Popup (O(1) single-doc read on app_config/app_update).
    /// Trigger updates live from Firebase Console without rebuilding the app:
    ///   Collection: app_config
    ///   Document:   app_update
    ///   Fields:
    ///     - isEnabled      (boolean) : true to activate, false to turn off
    ///     - latestVersion  (string)  : e.g. "1.1.0" (auto-compared against Application.version)
    ///     - forceUpdate    (boolean) : true = mandatory (no Later/X), false = optional (shows Later)
    ///     - title          (string)  : e.g. "NEW UPDATE AVAILABLE!"
    ///     - message        (string)  : Release notes / what's new text
    ///     - playStoreUrl   (string)  : Google Play Store URL
    /// </summary>
    public class AppUpdateNoticeModal : MonoBehaviour
    {
        public static AppUpdateNoticeModal Instance { get; private set; }
        public static bool IsOpen { get; private set; } = false;

        private const string FirebaseProjectId = "smartvsclever";
        private const string DefaultPlayStoreUrl = "https://play.google.com/store/apps/details?id=com.sreek.clevervssmart";

        // Jungle Carved-Wood & Golden Parchment Palette
        private static readonly Color ColBackdrop = new Color(0.05f, 0.02f, 0.005f, 0.78f);
        private static readonly Color ColWoodOuter = new Color(0.84f, 0.42f, 0.07f, 1f);
        private static readonly Color ColWoodInnerRim = new Color(0.46f, 0.20f, 0.04f, 1f);
        private static readonly Color ColDarkMahogany = new Color(0.28f, 0.12f, 0.04f, 1f);
        private static readonly Color ColParchment = new Color(0.97f, 0.88f, 0.68f, 1f);
        private static readonly Color ColCardWarm = new Color(0.91f, 0.78f, 0.54f, 1f);
        private static readonly Color ColGold = new Color(1.00f, 0.84f, 0.24f, 1f);
        private static readonly Color ColInk = new Color(0.22f, 0.10f, 0.03f, 1f);
        private static readonly Color ColEmerald = new Color(0.14f, 0.72f, 0.26f, 1f);
        private static readonly Color ColCoralRed = new Color(0.88f, 0.20f, 0.14f, 1f);

        private static bool _checkedThisSession = false;
        private static bool _dismissedThisSession = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticStateForPlayMode()
        {
            _checkedThisSession = false;
            _dismissedThisSession = false;
            IsOpen = false;
            Instance = null;
        }

        private GameObject _modalRoot;
        private RectTransform _windowRt;
        private Button _backdropBtn;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _versionBadgeText;
        private GameObject _versionBadgeGo;
        private TextMeshProUGUI _messageText;
        private RectTransform _updateBtnRt;
        private GameObject _laterBtnGo;
        private GameObject _closeBtnGo;

        private string _activePlayStoreUrl = DefaultPlayStoreUrl;
        private bool _isForceUpdate = false;
        private Coroutine _popCoroutine;

        private static Sprite _roundedRectSprite;
        private static Sprite _circleSprite;
        private static Sprite _rivetSprite;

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
            if (scene.name != "HomeSceen" && scene.name != "HomeScene") return;
            if (_checkedThisSession || _dismissedThisSession) return;

            if (Instance == null && FindFirstObjectByType<AppUpdateNoticeModal>() == null)
            {
                var go = new GameObject("[AppUpdateNoticeModal]");
                go.AddComponent<AppUpdateNoticeModal>();
            }
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/CleverVsSmart/Preview App Update Popup")]
        private static async void EditorPreviewUpdatePopup()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[AppUpdateNoticeModal] Enter Play Mode first to preview the App Update Popup!");
                return;
            }
            if (Instance == null)
            {
                var go = new GameObject("[AppUpdateNoticeModal]");
                go.AddComponent<AppUpdateNoticeModal>();
            }
            _checkedThisSession = false;
            _dismissedThisSession = false;
            await Instance.CheckFirebaseForUpdateAsync();
            if (!IsOpen)
            {
                Debug.LogWarning("[AppUpdateNoticeModal] Live Firebase doc did not trigger (check isEnabled/latestVersion). Showing sample preview.");
                Instance.Show(
                    title: "NEW UPDATE AVAILABLE!",
                    message: "A brand-new update of Smart Vs Clever is live on Google Play with faster matchmaking, new animations, and smoother gameplay!",
                    latestVersion: "1.1.0",
                    playStoreUrl: DefaultPlayStoreUrl,
                    forceUpdate: false
                );
            }
        }
#endif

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
            if (!_checkedThisSession)
            {
                StartCoroutine(DelayedCheckRoutine());
            }
        }

        private void OnDestroy()
        {
            IsOpen = false;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsOpen || _updateBtnRt == null) return;
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 3.8f) * 0.025f;
            _updateBtnRt.localScale = new Vector3(pulse, pulse, 1f);
        }

        private IEnumerator DelayedCheckRoutine()
        {
            // Give HomeSceen ~0.9s to render smoothly before checking Firebase app_config/app_update
            yield return new WaitForSecondsRealtime(0.9f);
            _checkedThisSession = true;
            _ = CheckFirebaseForUpdateAsync();
        }

        /// <summary>
        /// O(1) single-document fetch from Firestore app_config/app_update.
        /// </summary>
        public async Task CheckFirebaseForUpdateAsync()
        {
            if (Application.internetReachability == NetworkReachability.NotReachable) return;

            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/app_config/app_update";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result != UnityWebRequest.Result.Success || string.IsNullOrEmpty(req.downloadHandler.text))
                    {
                        return;
                    }

                    string body = req.downloadHandler.text;
                    bool isEnabled = ExtractBoolField(body, "isEnabled", false);
                    if (!isEnabled) return;

                    string latestVersion = ExtractStringField(body, "latestVersion");
                    bool forceUpdate = ExtractBoolField(body, "forceUpdate", false);
                    string title = ExtractStringField(body, "title");
                    string message = ExtractStringField(body, "message");
                    string storeUrl = ExtractStringField(body, "playStoreUrl");

                    // If latestVersion is specified, only show to players running an older build!
                    if (!string.IsNullOrWhiteSpace(latestVersion))
                    {
                        string currentVersion = Application.version;
                        if (!IsCurrentVersionOlder(currentVersion, latestVersion))
                        {
                            Debug.Log($"[AppUpdateNoticeModal] App is up to date ({currentVersion} >= {latestVersion}).");
                            return;
                        }
                    }

                    Show(
                        string.IsNullOrWhiteSpace(title) ? "NEW UPDATE AVAILABLE!" : title,
                        string.IsNullOrWhiteSpace(message) ? "A fresh update is live on Google Play with new features, improvements, and bug fixes!" : message,
                        latestVersion,
                        string.IsNullOrWhiteSpace(storeUrl) ? DefaultPlayStoreUrl : storeUrl,
                        forceUpdate
                    );
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AppUpdateNoticeModal] Update check note: {ex.Message}");
            }
        }

        public void Show(string title, string message, string latestVersion, string playStoreUrl, bool forceUpdate)
        {
            if (_modalRoot == null) BuildUI();

            _activePlayStoreUrl = string.IsNullOrWhiteSpace(playStoreUrl) ? DefaultPlayStoreUrl : playStoreUrl.Trim();
            _isForceUpdate = forceUpdate;

            if (_titleText != null) _titleText.text = title.ToUpperInvariant();
            if (_messageText != null) _messageText.text = message;

            bool showVer = !string.IsNullOrWhiteSpace(latestVersion);
            if (_versionBadgeGo != null) _versionBadgeGo.SetActive(showVer);
            if (showVer && _versionBadgeText != null)
            {
                _versionBadgeText.text = $"CURRENT: v{Application.version}   ->   NEW: v{latestVersion.Trim()}";
            }

            // Force Update locks out Later / X / Backdrop dismiss so old APKs must update
            if (_laterBtnGo != null) _laterBtnGo.SetActive(!forceUpdate);
            if (_closeBtnGo != null) _closeBtnGo.SetActive(!forceUpdate);
            if (_backdropBtn != null) _backdropBtn.interactable = !forceUpdate;

            _modalRoot.SetActive(true);
            IsOpen = true;

            if (_popCoroutine != null) StopCoroutine(_popCoroutine);
            _popCoroutine = StartCoroutine(PopInRoutine());
        }

        public void Hide()
        {
            if (_isForceUpdate) return; // Never dismiss a mandatory update
            _dismissedThisSession = true;
            IsOpen = false;
            if (_popCoroutine != null)
            {
                StopCoroutine(_popCoroutine);
                _popCoroutine = null;
            }
            if (_modalRoot != null) _modalRoot.SetActive(false);
        }

        private void OnUpdateNowClicked()
        {
            AudioManager.Instance?.PlayButtonClick();
            Debug.Log($"[AppUpdateNoticeModal] Opening Google Play Store: {_activePlayStoreUrl}");
            Application.OpenURL(_activePlayStoreUrl);
        }

        private IEnumerator PopInRoutine()
        {
            if (_windowRt == null) yield break;
            float dur = 0.30f;
            float el = 0f;
            while (el < dur)
            {
                el += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(el / dur);
                const float c1 = 1.6f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);
                _windowRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.65f, 1.0f, eased);
                yield return null;
            }
            _windowRt.localScale = Vector3.one;
            _popCoroutine = null;
        }

        /// <summary>
        /// Compares semantic version strings like "1.0.2" vs "1.1.0".
        /// Returns true if currentVer is strictly older than latestVer.
        /// </summary>
        public static bool IsCurrentVersionOlder(string currentVer, string latestVer)
        {
            int[] cur = ParseVersionParts(currentVer);
            int[] lat = ParseVersionParts(latestVer);
            int len = Math.Max(cur.Length, lat.Length);
            for (int i = 0; i < len; i++)
            {
                int c = i < cur.Length ? cur[i] : 0;
                int l = i < lat.Length ? lat[i] : 0;
                if (c < l) return true;
                if (c > l) return false;
            }
            return false;
        }

        private static int[] ParseVersionParts(string ver)
        {
            if (string.IsNullOrWhiteSpace(ver)) return new[] { 0 };
            string clean = ver.Trim().TrimStart('v', 'V');
            string[] parts = clean.Split('.');
            int[] nums = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                var m = Regex.Match(parts[i], @"\d+");
                nums[i] = m.Success && int.TryParse(m.Value, out int n) ? n : 0;
            }
            return nums;
        }

        private static string ExtractStringField(string json, string field)
        {
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"stringValue\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            return m.Groups[1].Value.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        private static bool ExtractBoolField(string json, string field, bool fallback)
        {
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"booleanValue\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
            return fallback;
        }

        #region Jungle UI Construction

        private void BuildUI()
        {
            if (_modalRoot != null) return;

            var canvasGo = new GameObject("AppUpdateNoticeCanvas");
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 260;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            _modalRoot = canvasGo;

            // 1. Backdrop Dim
            var dimGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            dimGo.transform.SetParent(canvasGo.transform, false);
            StretchFill(dimGo.GetComponent<RectTransform>(), 0f, 0f);
            dimGo.GetComponent<Image>().color = ColBackdrop;
            _backdropBtn = dimGo.GetComponent<Button>();
            _backdropBtn.onClick.AddListener(Hide);

            // 2. Carved Jungle Orange-Wood Window
            var winGo = new GameObject("JungleUpdateWindow", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(canvasGo.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(760f, 470f);
            _windowRt.anchoredPosition = new Vector2(0f, -8f);

            var winImg = winGo.GetComponent<Image>();
            winImg.sprite = GetRoundedRectSprite();
            winImg.type = Image.Type.Sliced;
            winImg.color = ColWoodOuter;

            var winOut = winGo.AddComponent<Outline>();
            winOut.effectColor = new Color(0.18f, 0.07f, 0.01f, 1f);
            winOut.effectDistance = new Vector2(5f, -5f);

            // Dark-wood inner bevel
            var rimGo = new GameObject("BevelRim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(winGo.transform, false);
            StretchFill(rimGo.GetComponent<RectTransform>(), 14f, 14f);
            var rimImg = rimGo.GetComponent<Image>();
            rimImg.sprite = GetRoundedRectSprite();
            rimImg.type = Image.Type.Sliced;
            rimImg.color = ColWoodInnerRim;

            // Warm Golden Parchment Interior
            var innerGo = new GameObject("ParchmentInterior", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(rimGo.transform, false);
            StretchFill(innerGo.GetComponent<RectTransform>(), 6f, 6f);
            var inImg = innerGo.GetComponent<Image>();
            inImg.sprite = GetRoundedRectSprite();
            inImg.type = Image.Type.Sliced;
            inImg.color = ColParchment;

            var vLayout = innerGo.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(30, 30, 56, 24);
            vLayout.spacing = 18f;
            vLayout.childAlignment = TextAnchor.MiddleCenter;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;

            // 3. Version Pill Badge ("CURRENT: v1.0.0 -> NEW: v1.1.0")
            _versionBadgeGo = new GameObject("VersionBadge", typeof(RectTransform), typeof(Image));
            _versionBadgeGo.transform.SetParent(innerGo.transform, false);
            _versionBadgeGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 44f);
            var vbImg = _versionBadgeGo.GetComponent<Image>();
            vbImg.sprite = GetRoundedRectSprite();
            vbImg.type = Image.Type.Sliced;
            vbImg.color = ColDarkMahogany;

            _versionBadgeText = CreateLabel(_versionBadgeGo.transform, "VerText", "NEW UPDATE READY", 18f, ColGold, FontStyles.Bold, TextAlignmentOptions.Center);
            StretchFill(_versionBadgeText.rectTransform, 14f, 4f);

            // 4. Release Notes Card
            var msgCard = new GameObject("MessageCard", typeof(RectTransform), typeof(Image));
            msgCard.transform.SetParent(innerGo.transform, false);
            msgCard.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 174f);
            var mcImg = msgCard.GetComponent<Image>();
            mcImg.sprite = GetRoundedRectSprite();
            mcImg.type = Image.Type.Sliced;
            mcImg.color = ColCardWarm;
            var mcOut = msgCard.AddComponent<Outline>();
            mcOut.effectColor = new Color(0.56f, 0.30f, 0.08f, 0.75f);
            mcOut.effectDistance = new Vector2(2f, -2f);

            _messageText = CreateLabel(msgCard.transform, "MsgText", "", 22f, ColInk, FontStyles.Bold, TextAlignmentOptions.Center);
            _messageText.enableAutoSizing = true;
            _messageText.fontSizeMin = 15f;
            _messageText.fontSizeMax = 24f;
            _messageText.textWrappingMode = TextWrappingModes.Normal;
            StretchFill(_messageText.rectTransform, 22f, 14f);

            // 5. Action Buttons Row (UPDATE NOW + optional LATER)
            var btnRow = new GameObject("ButtonsRow", typeof(RectTransform));
            btnRow.transform.SetParent(innerGo.transform, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 74f);
            var hlg = btnRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 18f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            // LATER button (hidden on forceUpdate)
            _laterBtnGo = new GameObject("LaterBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            _laterBtnGo.transform.SetParent(btnRow.transform, false);
            _laterBtnGo.GetComponent<RectTransform>().sizeDelta = new Vector2(210f, 66f);
            var lImg = _laterBtnGo.GetComponent<Image>();
            lImg.sprite = GetRoundedRectSprite();
            lImg.type = Image.Type.Sliced;
            lImg.color = new Color(0.52f, 0.28f, 0.10f, 1f);
            var lOut = _laterBtnGo.AddComponent<Outline>();
            lOut.effectColor = ColDarkMahogany;
            lOut.effectDistance = new Vector2(2.5f, -2.5f);
            _laterBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide();
            });
            var lTxt = CreateLabel(_laterBtnGo.transform, "Lbl", "LATER", 23f, new Color(1f, 0.94f, 0.78f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);
            StretchFill(lTxt.rectTransform, 8f, 4f);

            // UPDATE NOW emerald button (opens Google Play Store)
            var updGo = new GameObject("UpdateNowBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            updGo.transform.SetParent(btnRow.transform, false);
            _updateBtnRt = updGo.GetComponent<RectTransform>();
            _updateBtnRt.sizeDelta = new Vector2(310f, 68f);
            var uImg = updGo.GetComponent<Image>();
            uImg.sprite = GetRoundedRectSprite();
            uImg.type = Image.Type.Sliced;
            uImg.color = ColEmerald;
            var uOut = updGo.AddComponent<Outline>();
            uOut.effectColor = new Color(0.04f, 0.30f, 0.08f, 1f);
            uOut.effectDistance = new Vector2(3f, -3f);
            updGo.GetComponent<Button>().onClick.AddListener(OnUpdateNowClicked);

            var uTxt = CreateLabel(updGo.transform, "Lbl", "UPDATE NOW", 26f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            uTxt.outlineWidth = 0.20f;
            uTxt.outlineColor = new Color32(12, 46, 12, 255);
            StretchFill(uTxt.rectTransform, 10f, 4f);

            // 6. Overlapping Top Carved-Wood Header Ribbon
            var ribbonGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            ribbonGo.transform.SetParent(winGo.transform, false);
            var ribRt = ribbonGo.GetComponent<RectTransform>();
            ribRt.anchorMin = new Vector2(0.5f, 1f);
            ribRt.anchorMax = new Vector2(0.5f, 1f);
            ribRt.pivot = new Vector2(0.5f, 0.5f);
            ribRt.anchoredPosition = new Vector2(0f, -6f);
            ribRt.sizeDelta = new Vector2(520f, 70f);
            var ribImg = ribbonGo.GetComponent<Image>();
            ribImg.sprite = GetRoundedRectSprite();
            ribImg.type = Image.Type.Sliced;
            ribImg.color = new Color(0.80f, 0.34f, 0.05f, 1f);
            var ribOut = ribbonGo.AddComponent<Outline>();
            ribOut.effectColor = ColDarkMahogany;
            ribOut.effectDistance = new Vector2(3.5f, -3.5f);

            _titleText = CreateLabel(ribbonGo.transform, "Title", "NEW UPDATE AVAILABLE!", 28f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            _titleText.enableAutoSizing = true;
            _titleText.fontSizeMin = 18f;
            _titleText.fontSizeMax = 30f;
            _titleText.outlineWidth = 0.22f;
            _titleText.outlineColor = new Color32(42, 16, 4, 255);
            StretchFill(_titleText.rectTransform, 14f, 6f);

            // 7. 3 Corner Rivets + Red Circular 'X' Close Button
            CreateCornerRivet(winGo.transform, new Vector2(0f, 1f), new Vector2(18f, -18f));
            CreateCornerRivet(winGo.transform, new Vector2(0f, 0f), new Vector2(18f, 18f));
            CreateCornerRivet(winGo.transform, new Vector2(1f, 0f), new Vector2(-18f, 18f));

            _closeBtnGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            _closeBtnGo.transform.SetParent(winGo.transform, false);
            var closeRt = _closeBtnGo.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 1f);
            closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(0.5f, 0.5f);
            closeRt.anchoredPosition = new Vector2(-10f, -10f);
            closeRt.sizeDelta = new Vector2(56f, 56f);
            var closeImg = _closeBtnGo.GetComponent<Image>();
            closeImg.sprite = GetCircleSprite();
            closeImg.color = ColCoralRed;
            var closeOut = _closeBtnGo.AddComponent<Outline>();
            closeOut.effectColor = ColDarkMahogany;
            closeOut.effectDistance = new Vector2(3f, -3f);
            _closeBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide();
            });

            var xTxt = CreateLabel(_closeBtnGo.transform, "X", "X", 26f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            xTxt.outlineWidth = 0.20f;
            xTxt.outlineColor = new Color32(42, 8, 4, 255);
            StretchFill(xTxt.rectTransform, 0f, 0f);

            _modalRoot.SetActive(false);
        }

        private void CreateCornerRivet(Transform parent, Vector2 anchor, Vector2 offset)
        {
            var rGo = new GameObject("Rivet", typeof(RectTransform), typeof(Image));
            rGo.transform.SetParent(parent, false);
            var rt = rGo.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(22f, 22f);
            var img = rGo.GetComponent<Image>();
            img.sprite = GetRivetSprite();
            img.raycastTarget = false;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void StretchFill(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        private static Sprite GetRoundedRectSprite()
        {
            if (_roundedRectSprite != null) return _roundedRectSprite;
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float r = 14f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float cx = Mathf.Clamp(x, r, sz - 1 - r);
                    float cy = Mathf.Clamp(y, r, sz - 1 - r);
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(r - d + 0.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _roundedRectSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
            return _roundedRectSprite;
        }

        private static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float a = Mathf.Clamp01(half - 1f - d + 0.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _circleSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _circleSprite;
        }

        private static Sprite GetRivetSprite()
        {
            if (_rivetSprite != null) return _rivetSprite;
            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 1f) { tex.SetPixel(x, y, Color.clear); continue; }
                    if (r > 0.80f) { tex.SetPixel(x, y, new Color(0.20f, 0.10f, 0.04f, 1f)); continue; }
                    float spec = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(dx, dy), new Vector2(-0.30f, 0.35f)) * 1.4f);
                    Color baseMetal = new Color(0.52f, 0.56f, 0.62f, 1f);
                    tex.SetPixel(x, y, Color.Lerp(baseMetal, Color.white, spec * 0.85f));
                }
            }
            tex.Apply();
            _rivetSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _rivetSprite;
        }

        #endregion
    }
}
