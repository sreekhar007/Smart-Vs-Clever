using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Leaderboard
{
    /// <summary>
    /// Sleek, mobile-first Daily Leaderboard HUD Modal.
    /// Displays Top 10 players with Google Play Games names and scores,
    /// live 24-hour UTC reset countdown, current player's standing,
    /// and a 24-hour reward claim banner.
    /// </summary>
    public class LeaderboardModal : MonoBehaviour
    {
        public static LeaderboardModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalRoot;
        private RectTransform _windowRect;
        private TextMeshProUGUI _countdownText;
        private GameObject _claimBannerGo;
        private TextMeshProUGUI _claimBannerText;
        private Button _claimBtn;
        private TextMeshProUGUI _claimBtnText;
        private Transform _rowsContainer;
        private TextMeshProUGUI _currentPlayerStandingText;

        private List<GameObject> _rowGameObjects = new List<GameObject>();
        private int _pendingRewardRank = 0;
        private int _pendingRewardCoins = 0;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                BuildUI();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void Update()
        {
            if (_modalRoot != null && _modalRoot.activeSelf && _countdownText != null)
            {
                if (DailyLeaderboardManager.Instance != null)
                {
                    _countdownText.text = $"Resets in: <color=#00FF88><b>{DailyLeaderboardManager.Instance.GetFormattedTimeUntilReset()}</b></color>";
                }
            }
        }

        public async void Show()
        {
            if (_modalRoot == null)
            {
                BuildUI();
            }

            _modalRoot.SetActive(true);

            // 1. Check for yesterday's unclaimed rewards
            CheckYesterdayReward();

            // 2. Fetch and render live leaderboard
            await RefreshDataAsync();
        }

        public void Hide()
        {
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        public async Task RefreshDataAsync()
        {
            if (DailyLeaderboardManager.Instance == null) return;

            var top10 = await DailyLeaderboardManager.Instance.FetchDailyLeaderboardAsync();
            var myEntry = DailyLeaderboardManager.Instance.CurrentPlayerEntry;

            RenderLeaderboardRows(top10, myEntry);
        }

        private async void CheckYesterdayReward()
        {
            if (DailyLeaderboardManager.Instance == null) return;

            var (hasReward, rank, rewardCoins) = await DailyLeaderboardManager.Instance.CheckYesterdayRewardAsync();
            if (hasReward && rewardCoins > 0)
            {
                _pendingRewardRank = rank;
                _pendingRewardCoins = rewardCoins;

                if (_claimBannerGo != null)
                {
                    _claimBannerGo.SetActive(true);
                    if (_claimBannerText != null)
                    {
                        _claimBannerText.text = $"<color=#FFD700><b>YESTERDAY'S REWARD!</b></color> You placed <b>#{rank}</b>!";
                    }
                    if (_claimBtnText != null)
                    {
                        _claimBtnText.text = $"CLAIM +{rewardCoins:N0} COINS";
                    }
                }
            }
            else
            {
                if (_claimBannerGo != null)
                {
                    _claimBannerGo.SetActive(false);
                }
            }
        }

        private async void OnClaimClicked()
        {
            if (_pendingRewardCoins <= 0 || DailyLeaderboardManager.Instance == null) return;

            bool success = await DailyLeaderboardManager.Instance.ClaimYesterdayRewardAsync(_pendingRewardRank, _pendingRewardCoins);
            if (success)
            {
                if (_claimBtn != null) _claimBtn.interactable = false;
                if (_claimBtnText != null) _claimBtnText.text = "CLAIMED!";
                if (_claimBannerText != null)
                {
                    _claimBannerText.text = $"<color=#00FF88><b>Reward Claimed!</b></color> +{_pendingRewardCoins:N0} Coins added to your account!";
                }

                // Animate and hide banner after 2.5s
                await System.Threading.Tasks.Task.Delay(2500);
                if (_claimBannerGo != null) _claimBannerGo.SetActive(false);
            }
        }

        private void RenderLeaderboardRows(List<LeaderboardEntryModel> top10, LeaderboardEntryModel myEntry)
        {
            foreach (var go in _rowGameObjects)
            {
                if (go != null) Destroy(go);
            }
            _rowGameObjects.Clear();

            if (_rowsContainer == null) return;

            for (int i = 0; i < top10.Count; i++)
            {
                var entry = top10[i];
                var rowGo = CreateRowElement(_rowsContainer, entry, i);
                _rowGameObjects.Add(rowGo);
            }

            if (_currentPlayerStandingText != null)
            {
                if (myEntry != null)
                {
                    string rankStr = myEntry.Rank <= 10 ? $"#{myEntry.Rank}" : $"#{myEntry.Rank} (Top {(myEntry.Rank * 5)}%)";
                    string myWinStr = myEntry.Score == 1 ? "1 Win" : $"{myEntry.Score:N0} Wins";
                    _currentPlayerStandingText.text = $"YOUR STANDING: <color=#00FF88><b>{rankStr}</b></color>  |  <b>{myEntry.DisplayName}</b>  |  <b>{myWinStr}</b>";
                }
                else
                {
                    _currentPlayerStandingText.text = "Win an Online Match today to enter the Daily Leaderboard!";
                }
            }
        }

        private GameObject CreateRowElement(Transform parent, LeaderboardEntryModel entry, int index)
        {
            var row = new GameObject($"Row_{entry.Rank}", typeof(RectTransform), typeof(Image));
            row.transform.SetParent(parent, false);

            var rt = row.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(800, 48);

            // Background color (Highlight local player with glowing cyan tint)
            var img = row.GetComponent<Image>();
            if (entry.IsCurrentPlayer)
            {
                img.color = new Color(0.0f, 0.45f, 0.55f, 0.95f); // Glowing Cyan/Teal
            }
            else
            {
                img.color = (index % 2 == 0)
                    ? new Color(0.12f, 0.08f, 0.05f, 0.85f)  // Dark wood
                    : new Color(0.18f, 0.12f, 0.08f, 0.85f); // Medium wood
            }

            // 1. Rank Badge
            string rankColor;
            string rankPrefix = "";
            switch (entry.Rank)
            {
                case 1: rankColor = "#FFD700"; rankPrefix = "[1ST]"; break; // Gold
                case 2: rankColor = "#C0C0C0"; rankPrefix = "[2ND]"; break; // Silver
                case 3: rankColor = "#CD7F32"; rankPrefix = "[3RD]"; break; // Bronze
                default: rankColor = "#E0B070"; rankPrefix = $"[#{entry.Rank}]"; break;
            }

            CreateText(row.transform, $"<color={rankColor}><b>{rankPrefix}</b></color>", 24, new Vector2(-330, 0), TextAlignmentOptions.Left, 100);

            // 2. Player Name (Google Play Games identity)
            string nameColor = entry.IsCurrentPlayer ? "#00FFFF" : "#FFFFFF";
            string displayName = entry.DisplayName;
            if (displayName.Length > 16) displayName = displayName.Substring(0, 14) + "..";
            CreateText(row.transform, $"<color={nameColor}><b>{displayName}</b></color>", 23, new Vector2(-120, 0), TextAlignmentOptions.Left, 300);

            // 3. Wins Count
            string winStr = entry.Score == 1 ? "1 Win" : $"{entry.Score:N0} Wins";
            CreateText(row.transform, $"<color=#FFDD88><b>{winStr}</b></color>", 22, new Vector2(140, 0), TextAlignmentOptions.Right, 160);

            // 4. Reward Coins Badge
            string rewardStr = entry.RewardCoins > 0 ? $"+{entry.RewardCoins:N0} COINS" : "-";
            CreateText(row.transform, $"<color=#00FF88><b>{rewardStr}</b></color>", 20, new Vector2(300, 0), TextAlignmentOptions.Right, 180);

            return row;
        }

        #region UI Construction Pipeline

        private void BuildUI()
        {
            var canvasGo = new GameObject("DailyLeaderboardCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 95;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Fullscreen backdrop
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalRoot.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.02f, 0.02f, 0.04f, 0.88f);

            // Main Wood Window
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            _windowRect = winGo.GetComponent<RectTransform>();
            _windowRect.sizeDelta = new Vector2(920, 820);
            _windowRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.15f, 0.09f, 0.05f, 0.98f); // Deep carved wood

            // Gold Outer Border
            var borderGo = new GameObject("Border", typeof(RectTransform), typeof(Outline));
            borderGo.transform.SetParent(winGo.transform, false);
            var bRect = borderGo.GetComponent<RectTransform>();
            bRect.anchorMin = Vector2.zero;
            bRect.anchorMax = Vector2.one;
            bRect.sizeDelta = Vector2.zero;
            var outline = winGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.65f, 0.25f, 1f); // Rich gold
            outline.effectDistance = new Vector2(5f, -5f);

            // Header Ribbon
            var headerGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(winGo.transform, false);
            var hRect = headerGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.sizeDelta = new Vector2(0, 90);
            headerGo.GetComponent<Image>().color = new Color(0.25f, 0.14f, 0.07f, 1f);

            // Title Text
            CreateText(headerGo.transform, "<color=#FFD700><b>DAILY LEADERBOARD</b></color>", 38, new Vector2(0, -28), TextAlignmentOptions.Center, 800);

            // Subtitle & Countdown
            var timerGo = CreateText(winGo.transform, "Resets in: 24h 00m 00s", 22, new Vector2(0, 310), TextAlignmentOptions.Center, 800);
            _countdownText = timerGo.GetComponent<TextMeshProUGUI>();

            // Reward Rules Info
            CreateText(winGo.transform, "<color=#C0C0C0>Top 10 players with the most match wins today earn daily coin rewards!</color>", 19, new Vector2(0, 280), TextAlignmentOptions.Center, 800);

            // Yesterday Reward Banner (Hidden by default)
            _claimBannerGo = new GameObject("ClaimRewardBanner", typeof(RectTransform), typeof(Image));
            _claimBannerGo.transform.SetParent(winGo.transform, false);
            var cbRect = _claimBannerGo.GetComponent<RectTransform>();
            cbRect.sizeDelta = new Vector2(840, 54);
            cbRect.anchoredPosition = new Vector2(0, 235);
            _claimBannerGo.GetComponent<Image>().color = new Color(0.35f, 0.22f, 0.05f, 1f); // Warm gold plate

            var cbOutline = _claimBannerGo.AddComponent<Outline>();
            cbOutline.effectColor = new Color(1f, 0.85f, 0.3f, 1f);
            cbOutline.effectDistance = new Vector2(2f, -2f);

            var cbTextGo = CreateText(_claimBannerGo.transform, "YESTERDAY'S REWARD!", 20, new Vector2(-160, 0), TextAlignmentOptions.Left, 480);
            _claimBannerText = cbTextGo.GetComponent<TextMeshProUGUI>();

            // Claim Button
            var claimBtnGo = new GameObject("ClaimBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            claimBtnGo.transform.SetParent(_claimBannerGo.transform, false);
            var clRect = claimBtnGo.GetComponent<RectTransform>();
            clRect.sizeDelta = new Vector2(220, 40);
            clRect.anchoredPosition = new Vector2(290, 0);
            claimBtnGo.GetComponent<Image>().color = new Color(0.05f, 0.65f, 0.25f, 1f); // Bright green
            _claimBtn = claimBtnGo.GetComponent<Button>();
            _claimBtn.onClick.AddListener(OnClaimClicked);

            var clTextGo = CreateText(claimBtnGo.transform, "CLAIM REWARD", 18, Vector2.zero, TextAlignmentOptions.Center, 200);
            _claimBtnText = clTextGo.GetComponent<TextMeshProUGUI>();
            _claimBannerGo.SetActive(false);

            // Table Header Bar
            var tableHeader = new GameObject("TableHeader", typeof(RectTransform), typeof(Image));
            tableHeader.transform.SetParent(winGo.transform, false);
            var thRect = tableHeader.GetComponent<RectTransform>();
            thRect.sizeDelta = new Vector2(820, 36);
            thRect.anchoredPosition = new Vector2(0, 185);
            tableHeader.GetComponent<Image>().color = new Color(0.08f, 0.05f, 0.03f, 0.9f);

            CreateText(tableHeader.transform, "<color=#AAAAAA>RANK</color>", 18, new Vector2(-330, 0), TextAlignmentOptions.Left, 100);
            CreateText(tableHeader.transform, "<color=#AAAAAA>PLAYER</color>", 18, new Vector2(-120, 0), TextAlignmentOptions.Left, 300);
            CreateText(tableHeader.transform, "<color=#AAAAAA>WINS</color>", 18, new Vector2(140, 0), TextAlignmentOptions.Right, 160);
            CreateText(tableHeader.transform, "<color=#AAAAAA>DAILY PRIZE</color>", 18, new Vector2(300, 0), TextAlignmentOptions.Right, 180);

            // Rows Container
            var rowsContainerGo = new GameObject("RowsContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            rowsContainerGo.transform.SetParent(winGo.transform, false);
            var rcRect = rowsContainerGo.GetComponent<RectTransform>();
            rcRect.sizeDelta = new Vector2(820, 480);
            rcRect.anchoredPosition = new Vector2(0, -75);
            var vlg = rowsContainerGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            _rowsContainer = rowsContainerGo.transform;

            // Sticky Bottom Player Standing Bar
            var standingBar = new GameObject("PlayerStandingBar", typeof(RectTransform), typeof(Image));
            standingBar.transform.SetParent(winGo.transform, false);
            var sbRect = standingBar.GetComponent<RectTransform>();
            sbRect.sizeDelta = new Vector2(840, 52);
            sbRect.anchoredPosition = new Vector2(0, -335);
            standingBar.GetComponent<Image>().color = new Color(0.04f, 0.18f, 0.25f, 0.98f); // Distinct deep teal

            var sbOutline = standingBar.AddComponent<Outline>();
            sbOutline.effectColor = new Color(0.0f, 0.85f, 1.0f, 0.9f); // Bright cyan outline
            sbOutline.effectDistance = new Vector2(2f, -2f);

            var standTextGo = CreateText(standingBar.transform, "YOUR STANDING: Calculating...", 22, Vector2.zero, TextAlignmentOptions.Center, 800);
            _currentPlayerStandingText = standTextGo.GetComponent<TextMeshProUGUI>();

            // Close Button (Top-Right X)
            var closeBtnGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeBtnGo.transform.SetParent(winGo.transform, false);
            var clbRect = closeBtnGo.GetComponent<RectTransform>();
            clbRect.anchorMin = new Vector2(1f, 1f);
            clbRect.anchorMax = new Vector2(1f, 1f);
            clbRect.sizeDelta = new Vector2(60, 60);
            clbRect.anchoredPosition = new Vector2(-20, -20);
            closeBtnGo.GetComponent<Image>().color = new Color(0.75f, 0.15f, 0.15f, 1f); // Red
            closeBtnGo.GetComponent<Button>().onClick.AddListener(Hide);
            CreateText(closeBtnGo.transform, "<b>X</b>", 28, Vector2.zero, TextAlignmentOptions.Center, 60);

            _modalRoot.SetActive(false);
        }

        private GameObject CreateText(Transform parent, string content, float fontSize, Vector2 anchoredPos, TextAlignmentOptions alignment, float width = 400)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 40);
            rt.anchoredPosition = anchoredPos;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = Color.white;

            return go;
        }

        #endregion
    }
}
