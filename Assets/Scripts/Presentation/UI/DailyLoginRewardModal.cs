using System;
using System.Collections;
using CleverVsSmart.Containers.SecureServices.Rewards;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Jungle-Parchment 7-Day Weekly Daily Login Reward Modal.
    /// Automatically pops up on HomeSceen after 12:00 AM local midnight for every Google Play account
    /// until the player claims today's reward (50 -> 150 -> 200 -> 250 -> 300 -> 350 -> 500 coins).
    /// Closing via 'X' dismisses it for now, and it will reappear next time HomeSceen opens on the same day until claimed!
    /// </summary>
    public class DailyLoginRewardModal : MonoBehaviour
    {
        public static DailyLoginRewardModal Instance { get; private set; }
        public static bool IsOpen { get; private set; } = false;

        private Canvas _canvas;
        private GameObject _modalRoot;
        private Transform _frameTransform;
        private TextMeshProUGUI _resetTimerText;
        private TextMeshProUGUI _statusText;
        private Button _claimButton;
        private TextMeshProUGUI _claimButtonText;

        private readonly Image[] _dayCardBgs = new Image[7];
        private readonly Outline[] _dayCardOutlines = new Outline[7];
        private readonly TextMeshProUGUI[] _dayStatusLabels = new TextMeshProUGUI[7];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            IsOpen = false;
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (scene.name == "HomeSceen" || scene.name == "HomeScreen" || scene.name == "Home")
            {
                if (FindFirstObjectByType<DailyLoginRewardModal>() == null)
                {
                    var go = new GameObject("[DailyLoginRewardModal]");
                    go.AddComponent<DailyLoginRewardModal>();
                }
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildUI();
        }

        private async void Start()
        {
            if (DailyLoginRewardService.Instance == null)
            {
                new GameObject("[DailyLoginRewardService]").AddComponent<DailyLoginRewardService>();
            }

            // Give HomeSceen ~0.55s to finish curtain transition before popping up smoothly
            await System.Threading.Tasks.Task.Delay(550);
            if (this == null || !gameObject.activeInHierarchy) return;

            await TryCheckAndShowDailyRewardAsync();
        }

        public async System.Threading.Tasks.Task TryCheckAndShowDailyRewardAsync()
        {
            // Never show Daily Login Reward popup while offline!
            if (!OfflineConnectionGuard.IsOnline) return;
            if (IsOpen || this == null || !gameObject.activeInHierarchy) return;

            // Wait up to 3.5s on cold start / fresh rebuild for Google Play Games auth to settle
            // so we ALWAYS check Firebase with the player's REAL Google Play account UID (never a temp pre-auth ID!)
            var auth = CleverVsSmart.Containers.SecureServices.Auth.GoogleFirebaseAuthManager.Instance;
            float authWait = 0f;
            while (auth != null && !auth.IsSignedIn && authWait < 3.5f)
            {
                await System.Threading.Tasks.Task.Delay(150);
                authWait += 0.15f;
                if (this == null || !gameObject.activeInHierarchy || !OfflineConnectionGuard.IsOnline) return;
                auth = CleverVsSmart.Containers.SecureServices.Auth.GoogleFirebaseAuthManager.Instance;
            }

            if (DailyLoginRewardService.Instance == null)
            {
                new GameObject("[DailyLoginRewardService]").AddComponent<DailyLoginRewardService>();
            }

            var status = await DailyLoginRewardService.Instance.CheckDailyStatusFromFirebaseAsync();
            if (this == null || !OfflineConnectionGuard.IsOnline) return;

            if (status != null && status.IsLoaded && status.CanClaimToday)
            {
                Show(status);
            }
        }

        private void OnDestroy()
        {
            IsOpen = false;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsOpen || _resetTimerText == null || DailyLoginRewardService.Instance == null) return;
            TimeSpan rem = DailyLoginRewardService.Instance.GetTimeUntilNextMidnight();
            _resetTimerText.text = $"NEXT RESET IN {rem.Hours:00}:{rem.Minutes:00}:{rem.Seconds:00}";
        }

        public void Show(DailyLoginStatus status)
        {
            if (_modalRoot == null || status == null) return;
            RefreshDayCards(status);
            _modalRoot.SetActive(true);
            IsOpen = true;
            if (_frameTransform != null) StartCoroutine(SpringPopRoutine(_frameTransform));
        }

        public void Hide()
        {
            IsOpen = false;
            if (_modalRoot != null) _modalRoot.SetActive(false);
        }

        private void RefreshDayCards(DailyLoginStatus status)
        {
            int activeDay = Mathf.Clamp(status.CurrentStreakDay, 1, 7);

            for (int i = 0; i < 7; i++)
            {
                int dayNum = i + 1;
                bool isPastClaimed = (dayNum < activeDay) || (dayNum == activeDay && !status.CanClaimToday);
                bool isTodayClaimable = (dayNum == activeDay && status.CanClaimToday);

                if (_dayCardBgs[i] != null)
                {
                    if (isTodayClaimable)
                        _dayCardBgs[i].color = new Color(0.18f, 0.66f, 0.22f, 1f); // Bright green active card
                    else if (isPastClaimed)
                        _dayCardBgs[i].color = new Color(0.24f, 0.42f, 0.20f, 0.92f); // Claimed dark green
                    else if (dayNum == 7)
                        _dayCardBgs[i].color = new Color(0.62f, 0.34f, 0.06f, 1f); // Gold jackpot preview
                    else
                        _dayCardBgs[i].color = new Color(0.36f, 0.18f, 0.06f, 0.96f); // Locked future wood
                }

                if (_dayCardOutlines[i] != null)
                {
                    _dayCardOutlines[i].effectColor = isTodayClaimable
                        ? new Color(1f, 0.92f, 0.20f, 1f)
                        : new Color(0.82f, 0.58f, 0.18f, 0.75f);
                    _dayCardOutlines[i].effectDistance = isTodayClaimable ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
                }

                if (_dayStatusLabels[i] != null)
                {
                    if (isPastClaimed)
                    {
                        _dayStatusLabels[i].text = "CLAIMED";
                        _dayStatusLabels[i].color = new Color(0.65f, 1f, 0.68f, 1f);
                    }
                    else if (isTodayClaimable)
                    {
                        _dayStatusLabels[i].text = "TODAY!";
                        _dayStatusLabels[i].color = new Color(1f, 0.94f, 0.26f, 1f);
                    }
                    else
                    {
                        _dayStatusLabels[i].text = dayNum == 7 ? "JACKPOT" : "LOCKED";
                        _dayStatusLabels[i].color = new Color(0.95f, 0.84f, 0.62f, 0.85f);
                    }
                }
            }

            if (_claimButton != null) _claimButton.interactable = status.CanClaimToday;
            if (_claimButtonText != null)
            {
                _claimButtonText.text = status.CanClaimToday
                    ? $"CLAIM +{status.TodayRewardCoins} COINS"
                    : "CLAIMED TODAY!";
            }
            if (_statusText != null)
            {
                _statusText.text = status.CanClaimToday
                    ? $"DAY {activeDay} STREAK REWARD READY!  •  COME BACK DAILY TO UNLOCK +500 JACKPOT!"
                    : "COME BACK TOMORROW AFTER 12:00 AM FOR YOUR NEXT REWARD!";
            }
        }

        private async void OnClaimClicked()
        {
            if (DailyLoginRewardService.Instance == null) return;
            if (_claimButton != null) _claimButton.interactable = false;
            if (_claimButtonText != null) _claimButtonText.text = "CLAIMING REWARD...";

            var (success, awarded, msg) = await DailyLoginRewardService.Instance.ClaimTodayRewardAsync();
            if (this == null) return;

            if (success)
            {
                if (_statusText != null) _statusText.text = msg;
                if (_claimButtonText != null) _claimButtonText.text = $"+{awarded} COINS ADDED!";
                RefreshDayCards(DailyLoginRewardService.Instance.Status);
                HomeTopBarPresenter.Instance?.RefreshDisplay();
                StartCoroutine(CloseAfterCelebrationRoutine());
            }
            else
            {
                if (_statusText != null) _statusText.text = msg;
                if (_claimButton != null) _claimButton.interactable = true;
                if (_claimButtonText != null) _claimButtonText.text = "RETRY CLAIM";
            }
        }

        private IEnumerator CloseAfterCelebrationRoutine()
        {
            yield return new WaitForSecondsRealtime(1.1f);
            Hide();
        }

        private IEnumerator SpringPopRoutine(Transform target)
        {
            float elapsed = 0f;
            float duration = 0.24f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float s = t < 0.7f
                    ? Mathf.Lerp(0.82f, 1.05f, t / 0.7f)
                    : Mathf.Lerp(1.05f, 1.0f, (t - 0.7f) / 0.3f);
                target.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            target.localScale = Vector3.one;
        }

        #region Jungle-Parchment UI Builder

        private void BuildUI()
        {
            var canvasGo = new GameObject("DailyLoginCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 140;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Dimmed Backdrop (blocks background sprite taps while open)
            _modalRoot = new GameObject("DailyBackdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRt = _modalRoot.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.06f, 0.03f, 0.01f, 0.80f);

            // Wooden Outer Frame
            var frame = new GameObject("WoodenFrame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(_modalRoot.transform, false);
            _frameTransform = frame.transform;
            var fRt = frame.GetComponent<RectTransform>();
            fRt.sizeDelta = new Vector2(1020f, 690f);
            fRt.anchoredPosition = Vector2.zero;
            frame.GetComponent<Image>().color = new Color(0.45f, 0.22f, 0.06f, 1f);
            var fOut = frame.AddComponent<Outline>();
            fOut.effectColor = new Color(0.96f, 0.74f, 0.20f, 1f);
            fOut.effectDistance = new Vector2(5f, -5f);

            // Parchment Inner Container with VerticalLayoutGroup
            var inner = new GameObject("ParchmentInner", typeof(RectTransform), typeof(Image));
            inner.transform.SetParent(frame.transform, false);
            var iRt = inner.GetComponent<RectTransform>();
            iRt.anchorMin = Vector2.zero;
            iRt.anchorMax = Vector2.one;
            iRt.offsetMin = new Vector2(18f, 18f);
            iRt.offsetMax = new Vector2(-18f, -18f);
            inner.GetComponent<Image>().color = new Color(0.95f, 0.80f, 0.50f, 1f);

            var vlg = inner.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(30, 30, 48, 24);
            vlg.spacing = 18f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Floating Top Header Banner
            var header = new GameObject("HeaderBanner", typeof(RectTransform), typeof(Image));
            header.transform.SetParent(frame.transform, false);
            var hRt = header.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.16f, 0.91f);
            hRt.anchorMax = new Vector2(0.84f, 1.05f);
            hRt.offsetMin = Vector2.zero;
            hRt.offsetMax = Vector2.zero;
            header.GetComponent<Image>().color = new Color(0.78f, 0.34f, 0.06f, 1f);
            var hOut = header.AddComponent<Outline>();
            hOut.effectColor = new Color(1f, 0.86f, 0.30f, 1f);
            hOut.effectDistance = new Vector2(3f, -3f);
            CreateText(header.transform, "Title", "DAILY LOGIN REWARDS", 34f, Color.white);

            // Top-Right Close 'X' Button (dismisses for now; popup returns same day until claimed!)
            var closeGo = new GameObject("CloseXBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(frame.transform, false);
            var cRt = closeGo.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 0.5f);
            cRt.sizeDelta = new Vector2(64f, 64f);
            cRt.anchoredPosition = new Vector2(-12f, -12f);
            closeGo.GetComponent<Image>().color = new Color(0.82f, 0.16f, 0.12f, 1f);
            var cOut = closeGo.AddComponent<Outline>();
            cOut.effectColor = new Color(1f, 0.86f, 0.30f, 1f);
            cOut.effectDistance = new Vector2(3f, -3f);
            closeGo.GetComponent<Button>().onClick.AddListener(Hide);
            CreateText(closeGo.transform, "X", "X", 32f, Color.white);

            // Real-Time Local Midnight Reset Countdown
            var timerBox = new GameObject("ResetTimerRow", typeof(RectTransform));
            timerBox.transform.SetParent(inner.transform, false);
            timerBox.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 36f);
            _resetTimerText = CreateText(timerBox.transform, "ResetTimer", "NEXT RESET IN 00:00:00", 22f, new Color(0.45f, 0.16f, 0.04f, 1f));

            // Row 1: Days 1 - 4
            var row1 = CreateDayRow(inner.transform, "DaysRow1", 170f);
            for (int i = 0; i < 4; i++) BuildDayCard(row1.transform, i, flexibleWeight: 1f);

            // Row 2: Days 5, 6 + Wide Day 7 JACKPOT
            var row2 = CreateDayRow(inner.transform, "DaysRow2", 170f);
            BuildDayCard(row2.transform, 4, flexibleWeight: 1f);
            BuildDayCard(row2.transform, 5, flexibleWeight: 1f);
            BuildDayCard(row2.transform, 6, flexibleWeight: 2.08f);

            // Status Line
            var statusBox = new GameObject("StatusRow", typeof(RectTransform));
            statusBox.transform.SetParent(inner.transform, false);
            statusBox.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 34f);
            _statusText = CreateText(statusBox.transform, "StatusText", "CLAIM YOUR DAILY FREE COINS!", 20f, new Color(0.32f, 0.14f, 0.04f, 1f));

            // Big Green CLAIM Button
            var claimWrap = new GameObject("ClaimRow", typeof(RectTransform));
            claimWrap.transform.SetParent(inner.transform, false);
            claimWrap.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 82f);

            var claimGo = new GameObject("ClaimBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            claimGo.transform.SetParent(claimWrap.transform, false);
            var clRt = claimGo.GetComponent<RectTransform>();
            clRt.anchorMin = new Vector2(0.24f, 0f);
            clRt.anchorMax = new Vector2(0.76f, 1f);
            clRt.offsetMin = Vector2.zero;
            clRt.offsetMax = Vector2.zero;
            claimGo.GetComponent<Image>().color = new Color(0.14f, 0.72f, 0.18f, 1f);
            var clOut = claimGo.AddComponent<Outline>();
            clOut.effectColor = new Color(1f, 0.90f, 0.24f, 1f);
            clOut.effectDistance = new Vector2(3f, -3f);

            _claimButton = claimGo.GetComponent<Button>();
            _claimButton.onClick.AddListener(OnClaimClicked);
            _claimButtonText = CreateText(claimGo.transform, "ClaimLabel", "CLAIM +50 COINS", 30f, Color.white);

            _modalRoot.SetActive(false);
        }

        private GameObject CreateDayRow(Transform parent, string name, float height)
        {
            var row = new GameObject(name, typeof(RectTransform));
            row.transform.SetParent(parent, false);
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);

            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row;
        }

        private void BuildDayCard(Transform parent, int index, float flexibleWeight)
        {
            int dayNum = index + 1;
            int coins = DailyLoginRewardService.WeeklyRewards[index];

            var card = new GameObject($"Day_{dayNum}_Card", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);
            var le = card.AddComponent<LayoutElement>();
            le.flexibleWidth = flexibleWeight;

            _dayCardBgs[index] = card.GetComponent<Image>();
            _dayCardBgs[index].color = new Color(0.36f, 0.18f, 0.06f, 0.96f);

            _dayCardOutlines[index] = card.AddComponent<Outline>();
            _dayCardOutlines[index].effectColor = new Color(0.82f, 0.58f, 0.18f, 0.8f);
            _dayCardOutlines[index].effectDistance = new Vector2(2f, -2f);

            var vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 10, 10);
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            var dayLbl = CreateText(card.transform, "DayNum", dayNum == 7 ? "DAY 7  •  WEEKLY BONUS" : $"DAY {dayNum}", 20f, new Color(1f, 0.92f, 0.72f, 1f));
            var amtLbl = CreateText(card.transform, "CoinsAmt", $"+{coins} COINS", dayNum == 7 ? 34f : 28f, new Color(1f, 0.90f, 0.24f, 1f));
            _dayStatusLabels[index] = CreateText(card.transform, "Status", "LOCKED", 18f, Color.white);
        }

        private TextMeshProUGUI CreateText(Transform parent, string name, string text, float maxFontSize, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8f, 4f);
            rt.offsetMax = new Vector2(-8f, -4f);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = maxFontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 12f;
            tmp.fontSizeMax = maxFontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Midline;
            tmp.raycastTarget = false;
            return tmp;
        }

        #endregion
    }
}
