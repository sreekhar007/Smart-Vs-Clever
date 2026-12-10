using System;
using System.Collections;
using CleverVsSmart.Containers.SecureServices.Audio;
using CleverVsSmart.Containers.SecureServices.CloudData;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Global Jungle-themed Connectivity Monitor & Offline Guard.
    /// - Blocks Online Mode, Random Match, Create/Join Room, Daily Rewards, Leaderboard, and Store when offline.
    /// - Allows Offline Play (Pass & Play), Rules, and Settings seamlessly without internet.
    /// - Automatically detects when internet returns, closes the offline popup, syncs Firebase wallet,
    ///   and checks Daily Login Rewards if on HomeSceen.
    /// </summary>
    public class OfflineConnectionGuard : MonoBehaviour
    {
        public static OfflineConnectionGuard Instance { get; private set; }
        public static bool IsOpen { get; private set; } = false;
        public static event Action OnBackOnline;

        public static bool IsOnline => Application.internetReachability != NetworkReachability.NotReachable;

        private Canvas _canvas;
        private GameObject _modalRoot;
        private RectTransform _windowRt;
        private TextMeshProUGUI _messageText;
        private TextMeshProUGUI _liveStatusText;

        private GameObject _toastGo;
        private TextMeshProUGUI _toastText;
        private Coroutine _toastRoutine;
        private Coroutine _popRoutine;

        private bool _wasOnline = true;
        private float _nextCheckTime = 0f;

        // Warm Jungle Wood & Parchment Palette
        private static readonly Color ColParchment = new Color(0.96f, 0.85f, 0.62f, 1f);
        private static readonly Color ColDarkWood = new Color(0.30f, 0.14f, 0.04f, 1f);
        private static readonly Color ColCarvedWood = new Color(0.44f, 0.21f, 0.06f, 1f);
        private static readonly Color ColHeaderCrimson = new Color(0.76f, 0.18f, 0.12f, 1f);
        private static readonly Color ColGoldBorder = new Color(0.98f, 0.76f, 0.18f, 1f);
        private static readonly Color ColDarkInk = new Color(0.28f, 0.13f, 0.03f, 1f);
        private static readonly Color ColEmerald = new Color(0.16f, 0.68f, 0.26f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInstance();
        }

        public static OfflineConnectionGuard EnsureInstance()
        {
            if (Instance != null) return Instance;
            var existing = FindFirstObjectByType<OfflineConnectionGuard>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }
            var go = new GameObject("[OfflineConnectionGuard]");
            Instance = go.AddComponent<OfflineConnectionGuard>();
            return Instance;
        }

        /// <summary>
        /// Returns true if the device has internet. Otherwise displays the Jungle Offline popup and returns false.
        /// </summary>
        public static bool EnsureOnlineOrShowPopup(string featureName = "Online Mode")
        {
            EnsureInstance();
            if (IsOnline) return true;
            Instance.ShowOfflineModal(featureName);
            return false;
        }

        public static void ShowOfflinePopup(string featureName = "Online Mode")
        {
            EnsureInstance();
            Instance.ShowOfflineModal(featureName);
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
            _wasOnline = IsOnline;
            BuildUI();
        }

        private void OnDestroy()
        {
            IsOpen = false;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            // Animate waiting dots while offline modal is visible
            if (IsOpen && _liveStatusText != null)
            {
                int dots = (Mathf.FloorToInt(now * 2.2f) % 3) + 1;
                _liveStatusText.text = "Waiting for internet connection" + new string('.', dots);
            }

            // Poll reachability every 1.0s
            if (now < _nextCheckTime) return;
            _nextCheckTime = now + 1.0f;

            bool onlineNow = IsOnline;
            if (onlineNow && !_wasOnline)
            {
                _wasOnline = true;
                HandleInternetRestored();
            }
            else if (!onlineNow && _wasOnline)
            {
                _wasOnline = false;
            }
        }

        private void HandleInternetRestored()
        {
            Debug.Log("<color=#33FF99><b>[OfflineConnectionGuard] Internet connection restored! Resuming online services...</b></color>");

            if (IsOpen)
            {
                HideModal();
            }

            ShowStatusToast("BACK ONLINE! ALL MODES & REWARDS READY.");

            // Refresh Firebase wallet & Daily Login Reward if on HomeSceen
            if (FirebaseEconomyService.Instance != null)
            {
                _ = FirebaseEconomyService.Instance.RefreshWalletFromFirebaseAsync(force: true);
            }

            string sceneName = SceneManager.GetActiveScene().name;
            if ((sceneName == "HomeSceen" || sceneName == "HomeScreen" || sceneName == "Home") &&
                DailyLoginRewardModal.Instance != null)
            {
                _ = DailyLoginRewardModal.Instance.TryCheckAndShowDailyRewardAsync();
            }

            OnBackOnline?.Invoke();
        }

        public void ShowOfflineModal(string featureName)
        {
            if (_modalRoot == null) BuildUI();

            if (_messageText != null)
            {
                _messageText.text =
                    $"<b>{featureName}</b> requires an active internet connection.\n\n" +
                    "Turn on Wi-Fi or mobile data to play Online, Rooms & Rewards — or enjoy <b>Offline Mode</b> right now!";
            }

            _modalRoot.SetActive(true);
            IsOpen = true;

            if (_popRoutine != null) StopCoroutine(_popRoutine);
            _popRoutine = StartCoroutine(PopInRoutine(_windowRt));
        }

        public void HideModal()
        {
            IsOpen = false;
            if (_modalRoot != null) _modalRoot.SetActive(false);
        }

        private void OnRetryClicked()
        {
            AudioManager.Instance?.PlayButtonClick();
            if (IsOnline)
            {
                _wasOnline = true;
                HandleInternetRestored();
            }
            else
            {
                if (_windowRt != null) StartCoroutine(ShakeRoutine(_windowRt));
                ShowStatusToast("STILL OFFLINE — CHECK WI-FI OR MOBILE DATA.");
            }
        }

        private void OnOkClicked()
        {
            AudioManager.Instance?.PlayButtonClick();
            HideModal();
        }

        public void ShowStatusToast(string message)
        {
            if (_toastGo == null || _toastText == null) return;
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastSlideRoutine(message));
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("OfflineGuardCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 980;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // 1. Offline Modal Backdrop
            _modalRoot = new GameObject("OfflineModal_Backdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRt = _modalRoot.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.08f, 0.04f, 0.01f, 0.78f);

            // Wooden Outer Frame
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(780f, 470f);
            _windowRt.anchoredPosition = new Vector2(0f, -12f);
            winGo.GetComponent<Image>().color = ColCarvedWood;
            var winOut = winGo.AddComponent<Outline>();
            winOut.effectColor = ColGoldBorder;
            winOut.effectDistance = new Vector2(5f, -5f);

            // Cream Parchment Interior
            var innerGo = new GameObject("Parchment", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(winGo.transform, false);
            var inRt = innerGo.GetComponent<RectTransform>();
            inRt.anchorMin = Vector2.zero;
            inRt.anchorMax = Vector2.one;
            inRt.offsetMin = new Vector2(15f, 15f);
            inRt.offsetMax = new Vector2(-15f, -15f);
            innerGo.GetComponent<Image>().color = ColParchment;
            var inOut = innerGo.AddComponent<Outline>();
            inOut.effectColor = ColDarkWood;
            inOut.effectDistance = new Vector2(3f, -3f);

            // Overlapping Crimson-Gold Header Ribbon
            var ribGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            ribGo.transform.SetParent(winGo.transform, false);
            var ribRt = ribGo.GetComponent<RectTransform>();
            ribRt.sizeDelta = new Vector2(540f, 82f);
            ribRt.anchoredPosition = new Vector2(0f, 232f);
            ribGo.GetComponent<Image>().color = ColHeaderCrimson;
            var ribOut = ribGo.AddComponent<Outline>();
            ribOut.effectColor = ColGoldBorder;
            ribOut.effectDistance = new Vector2(4f, -4f);

            var titleTmp = CreateLabel(ribGo.transform, "HeaderTitle", "NO INTERNET", 38f, Color.white, FontStyles.Bold);
            titleTmp.outlineWidth = 0.22f;
            titleTmp.outlineColor = new Color32(55, 16, 4, 255);

            // Body Content Layout
            var vlg = innerGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(42, 42, 62, 28);
            vlg.spacing = 20f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Main Explanation Text
            var msgGo = new GameObject("Message", typeof(RectTransform), typeof(TextMeshProUGUI));
            msgGo.transform.SetParent(innerGo.transform, false);
            msgGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 168f);
            _messageText = msgGo.GetComponent<TextMeshProUGUI>();
            _messageText.text = "You are offline.";
            _messageText.fontSize = 26f;
            _messageText.enableAutoSizing = true;
            _messageText.fontSizeMin = 18f;
            _messageText.fontSizeMax = 26f;
            _messageText.alignment = TextAlignmentOptions.Center;
            _messageText.color = ColDarkInk;
            _messageText.raycastTarget = false;

            // Live Waiting Status Pill
            var pillGo = new GameObject("StatusPill", typeof(RectTransform), typeof(Image));
            pillGo.transform.SetParent(innerGo.transform, false);
            pillGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 52f);
            pillGo.GetComponent<Image>().color = ColDarkWood;
            var pillOut = pillGo.AddComponent<Outline>();
            pillOut.effectColor = ColGoldBorder;
            pillOut.effectDistance = new Vector2(2f, -2f);

            _liveStatusText = CreateLabel(pillGo.transform, "LiveStatus", "Waiting for internet connection...", 22f, new Color(1f, 0.88f, 0.35f, 1f), FontStyles.Bold);

            // Buttons Row
            var btnRow = new GameObject("ButtonsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRow.transform.SetParent(innerGo.transform, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 74f);
            var hlg = btnRow.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(20, 20, 0, 0);
            hlg.spacing = 24f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            CreateButton(btnRow.transform, "TRY AGAIN", ColEmerald, OnRetryClicked);
            CreateButton(btnRow.transform, "PLAY OFFLINE", new Color(0.66f, 0.30f, 0.08f, 1f), OnOkClicked);

            _modalRoot.SetActive(false);

            // 2. Top Status Toast Banner (Wood + Gold Pill)
            _toastGo = new GameObject("ConnectivityToast", typeof(RectTransform), typeof(Image));
            _toastGo.transform.SetParent(canvasGo.transform, false);
            var trt = _toastGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.5f, 1f);
            trt.anchorMax = new Vector2(0.5f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.sizeDelta = new Vector2(720f, 60f);
            trt.anchoredPosition = new Vector2(0f, 70f);
            var toastImg = _toastGo.GetComponent<Image>();
            toastImg.color = ColDarkWood;
            toastImg.raycastTarget = false;
            var toastOut = _toastGo.AddComponent<Outline>();
            toastOut.effectColor = ColGoldBorder;
            toastOut.effectDistance = new Vector2(3f, -3f);

            _toastText = CreateLabel(_toastGo.transform, "ToastLabel", "", 23f, new Color(1f, 0.94f, 0.72f, 1f), FontStyles.Bold);
            _toastGo.SetActive(false);
        }

        private TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float maxFont, Color color, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(14f, 4f);
            rt.offsetMax = new Vector2(-14f, -4f);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = maxFont;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 14f;
            tmp.fontSizeMax = maxFont;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private void CreateButton(Transform parent, string label, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgColor;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = ColDarkWood;
            outline.effectDistance = new Vector2(3f, -3f);
            go.GetComponent<Button>().onClick.AddListener(onClick);

            var tmp = CreateLabel(go.transform, "Label", label, 25f, Color.white, FontStyles.Bold);
            tmp.outlineWidth = 0.18f;
            tmp.outlineColor = new Color32(42, 18, 4, 255);
        }

        private IEnumerator PopInRoutine(RectTransform target)
        {
            if (target == null) yield break;
            float elapsed = 0f;
            const float dur = 0.26f;
            target.localScale = Vector3.one * 0.78f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                target.localScale = Vector3.one * Mathf.LerpUnclamped(0.78f, 1f, eased);
                yield return null;
            }
            target.localScale = Vector3.one;
            _popRoutine = null;
        }

        private IEnumerator ShakeRoutine(RectTransform target)
        {
            if (target == null) yield break;
            Vector2 orig = target.anchoredPosition;
            float elapsed = 0f;
            const float dur = 0.28f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float decay = 1f - Mathf.Clamp01(elapsed / dur);
                target.anchoredPosition = orig + new Vector2(Mathf.Sin(elapsed * 55f) * 14f * decay, 0f);
                yield return null;
            }
            target.anchoredPosition = orig;
        }

        private IEnumerator ToastSlideRoutine(string message)
        {
            _toastText.text = message;
            _toastGo.SetActive(true);
            var rt = _toastGo.GetComponent<RectTransform>();

            float elapsed = 0f;
            while (elapsed < 0.20f)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / 0.20f);
                rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(70f, -20f, 1f - Mathf.Pow(1f - t, 3f)));
                yield return null;
            }
            rt.anchoredPosition = new Vector2(0f, -20f);

            yield return new WaitForSecondsRealtime(2.8f);

            elapsed = 0f;
            while (elapsed < 0.18f)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / 0.18f);
                rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-20f, 70f, t * t));
                yield return null;
            }
            _toastGo.SetActive(false);
            _toastRoutine = null;
        }
    }
}
