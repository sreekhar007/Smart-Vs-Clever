using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Networking;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Sleek, mobile-first Game Over Modal for Clever vs Smart.
    /// Displays winner announcement, final scores, rematch button, and return to main menu.
    /// Uses zero raw emojis to prevent square missing-glyph boxes.
    /// </summary>
    public class MatchGameOverModal : MonoBehaviour
    {
        public static MatchGameOverModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalContainer;
        private TextMeshProUGUI _winnerTitleText;
        private TextMeshProUGUI _smartScoreText;
        private TextMeshProUGUI _cleverScoreText;
        private TextMeshProUGUI _statsSubtext;
        private Button _rematchBtn;
        private TextMeshProUGUI _rematchBtnLabel;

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
            if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
            {
                if (FindFirstObjectByType<MatchGameOverModal>() == null)
                {
                    var go = new GameObject("[MatchGameOverModal]");
                    go.AddComponent<MatchGameOverModal>();
                    Debug.Log("[MatchGameOverModal] Auto-bootstrapped in " + scene.name);
                }
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
                return;
            }

            BuildUI();
        }

        private void Start()
        {
            if (GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.OnMatchOver += HandleMatchOver;
            }
            if (CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance != null)
            {
                CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance.OnMatchSettled += HandleEconomySettled;
            }
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.OnMatchOver -= HandleMatchOver;
            }
            if (CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance != null)
            {
                CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance.OnMatchSettled -= HandleEconomySettled;
            }
            if (Instance == this) Instance = null;
        }

        private void HandleEconomySettled(int coinDelta, string summary)
        {
            if (_statsSubtext == null || string.IsNullOrEmpty(summary)) return;
            int revealed = GameManager.Instance?.GridModel?.CountTotalRevealedVertices() ?? 0;
            string colorHex = coinDelta > 0 ? "#FFD700" : (coinDelta < 0 ? "#FF6655" : "#88EEFF");
            _statsSubtext.text = $"Squares Completed: {revealed} of 25\n<color={colorHex}><b>{summary}</b></color>";
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("GameOverCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 90;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Modal Backdrop
            _modalContainer = new GameObject("GameOverBackdrop", typeof(RectTransform), typeof(Image));
            _modalContainer.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalContainer.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            _modalContainer.GetComponent<Image>().color = new Color(0.06f, 0.03f, 0.01f, 0.84f);

            // Wooden Outer Frame
            var winGo = new GameObject("WoodenFrame", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalContainer.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = new Vector2(860f, 600f);
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.45f, 0.22f, 0.06f, 1f);
            var winOutline = winGo.AddComponent<Outline>();
            winOutline.effectColor = new Color(0.96f, 0.74f, 0.20f, 1f);
            winOutline.effectDistance = new Vector2(5f, -5f);

            // Warm Parchment Inner Panel with structured VerticalLayoutGroup (proper child hierarchy, padding & spacing!)
            var innerPanel = new GameObject("ParchmentContent", typeof(RectTransform), typeof(Image));
            innerPanel.transform.SetParent(winGo.transform, false);
            var innerRt = innerPanel.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(18f, 18f);
            innerRt.offsetMax = new Vector2(-18f, -18f);
            innerPanel.GetComponent<Image>().color = new Color(0.95f, 0.80f, 0.50f, 1f);

            var vLayout = innerPanel.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(38, 38, 30, 30);
            vLayout.spacing = 22f;
            vLayout.childAlignment = TextAnchor.MiddleCenter;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            // 1. Top Winner Header Banner
            var headerCard = new GameObject("WinnerBanner", typeof(RectTransform), typeof(Image));
            headerCard.transform.SetParent(innerPanel.transform, false);
            headerCard.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 96f);
            headerCard.GetComponent<Image>().color = new Color(0.32f, 0.15f, 0.04f, 1f);
            var hdrOutline = headerCard.AddComponent<Outline>();
            hdrOutline.effectColor = new Color(1f, 0.82f, 0.22f, 1f);
            hdrOutline.effectDistance = new Vector2(3f, -3f);

            var titleGo = CreateFittedChildText(headerCard.transform, "WinnerTitle", "MATCH OVER", 42f, Color.white, FontStyles.Bold, padX: 20f, padY: 10f);
            _winnerTitleText = titleGo.GetComponent<TextMeshProUGUI>();

            // 2. Scores Row Container (HorizontalLayoutGroup with crisp spacing)
            var scoreRow = new GameObject("ScoreRow", typeof(RectTransform), typeof(Image));
            scoreRow.transform.SetParent(innerPanel.transform, false);
            scoreRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 150f);
            scoreRow.GetComponent<Image>().color = new Color(0.28f, 0.13f, 0.04f, 0.96f);
            var scOutline = scoreRow.AddComponent<Outline>();
            scOutline.effectColor = new Color(0.86f, 0.62f, 0.18f, 0.9f);
            scOutline.effectDistance = new Vector2(2f, -2f);

            var scLayout = scoreRow.AddComponent<HorizontalLayoutGroup>();
            scLayout.padding = new RectOffset(28, 28, 16, 16);
            scLayout.spacing = 18f;
            scLayout.childAlignment = TextAnchor.MiddleCenter;
            scLayout.childControlWidth = true;
            scLayout.childControlHeight = true;
            scLayout.childForceExpandWidth = true;
            scLayout.childForceExpandHeight = true;

            var p1Card = new GameObject("SmartScoreCard", typeof(RectTransform), typeof(Image));
            p1Card.transform.SetParent(scoreRow.transform, false);
            p1Card.GetComponent<Image>().color = new Color(0.10f, 0.36f, 0.68f, 0.95f);
            _smartScoreText = CreateFittedChildText(p1Card.transform, "SmartText", "SMART (P1)\n0", 30f, Color.white, FontStyles.Bold, padX: 12f, padY: 8f).GetComponent<TextMeshProUGUI>();

            var vsGo = new GameObject("VSBadge", typeof(RectTransform));
            vsGo.transform.SetParent(scoreRow.transform, false);
            var vsLe = vsGo.AddComponent<LayoutElement>();
            vsLe.flexibleWidth = 0f;
            vsLe.preferredWidth = 76f;
            CreateFittedChildText(vsGo.transform, "VSText", "VS", 30f, new Color(1f, 0.88f, 0.30f, 1f), FontStyles.Bold, padX: 4f, padY: 4f);

            var p2Card = new GameObject("CleverScoreCard", typeof(RectTransform), typeof(Image));
            p2Card.transform.SetParent(scoreRow.transform, false);
            p2Card.GetComponent<Image>().color = new Color(0.76f, 0.20f, 0.12f, 0.95f);
            _cleverScoreText = CreateFittedChildText(p2Card.transform, "CleverText", "CLEVER (P2)\n0", 30f, Color.white, FontStyles.Bold, padX: 12f, padY: 8f).GetComponent<TextMeshProUGUI>();

            // 3. Stats & Coin Payout Box
            var statsCard = new GameObject("StatsAndPayoutCard", typeof(RectTransform), typeof(Image));
            statsCard.transform.SetParent(innerPanel.transform, false);
            statsCard.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 108f);
            statsCard.GetComponent<Image>().color = new Color(0.36f, 0.18f, 0.05f, 0.92f);

            var statsGo = CreateFittedChildText(statsCard.transform, "StatsText", "Squares Completed: 0 of 25", 24f, new Color(1f, 0.95f, 0.82f, 1f), FontStyles.Bold, padX: 20f, padY: 12f);
            _statsSubtext = statsGo.GetComponent<TextMeshProUGUI>();

            // 4. Action Buttons Row (HorizontalLayoutGroup with clean padding & 26px gap)
            var btnRow = new GameObject("ActionButtonsRow", typeof(RectTransform));
            btnRow.transform.SetParent(innerPanel.transform, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 78f);

            var btnLayout = btnRow.AddComponent<HorizontalLayoutGroup>();
            btnLayout.padding = new RectOffset(32, 32, 0, 0);
            btnLayout.spacing = 28f;
            btnLayout.childAlignment = TextAnchor.MiddleCenter;
            btnLayout.childControlWidth = true;
            btnLayout.childControlHeight = true;
            btnLayout.childForceExpandWidth = true;
            btnLayout.childForceExpandHeight = true;

            var rematchGo = CreateActionButton(btnRow.transform, "PLAY AGAIN", Vector2.zero, new Vector2(280, 74), new Color(0.14f, 0.72f, 0.22f), OnRematchClicked);
            _rematchBtn = rematchGo.GetComponent<Button>();
            _rematchBtnLabel = rematchGo.GetComponentInChildren<TextMeshProUGUI>();

            CreateActionButton(btnRow.transform, "MAIN MENU", Vector2.zero, new Vector2(280, 74), new Color(0.68f, 0.30f, 0.08f), OnMainMenuClicked);

            _modalContainer.SetActive(false);
        }

        private GameObject CreateFittedChildText(Transform parent, string name, string text, float maxFontSize, Color color, FontStyles style, float padX, float padY)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = maxFontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 14f;
            tmp.fontSizeMax = maxFontSize;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Midline;
            tmp.color = color;
            tmp.raycastTarget = false;
            return go;
        }

        private GameObject CreateTextElement(Transform parent, string text, float fontSize, Vector2 pos, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(760, 90);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;

            return go;
        }

        private GameObject CreateActionButton(Transform parent, string label, Vector2 pos, Vector2 size, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);

            var rt = btnGo.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            btnGo.GetComponent<Image>().color = bgColor;
            var btn = btnGo.GetComponent<Button>();
            btn.onClick.AddListener(onClick);

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblGo.transform.SetParent(btnGo.transform, false);
            var lrt = lblGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.sizeDelta = Vector2.zero;

            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 24;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;

            return btnGo;
        }

        public void HandleMatchOver(PlayerId? winner)
        {
            if (_modalContainer == null) return;

            var gm = GameManager.Instance;
            int p1Score = gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Smart) : 0;
            int p2Score = gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Clever) : 0;

            if (_winnerTitleText != null)
            {
                if (winner.HasValue)
                {
                    bool isForfeit = CleverVsSmart.Networking.NetworkMatchController.Instance != null &&
                                     CleverVsSmart.Networking.NetworkMatchController.Instance.IsForfeitWin;
                    string suffix = isForfeit ? "\n<size=22><color=#FFCC00>(Opponent Disconnected)</color></size>" : "";

                    if (winner.Value == PlayerId.Smart)
                    {
                        string winLabel = CleverVsSmart.AI.CleverBotEngine.IsBotMatch ? "YOU WIN!" : "SMART (PLAYER 1) WINS!";
                        _winnerTitleText.text = $"{winLabel}{suffix}";
                        _winnerTitleText.color = new Color(0.0f, 0.9f, 1.0f);
                    }
                    else
                    {
                        string oppName = (CleverVsSmart.AI.CleverBotEngine.IsBotMatch && CleverVsSmart.AI.CleverBotEngine.CurrentPersona != null)
                            ? CleverVsSmart.AI.CleverBotEngine.CurrentPersona.DisplayName.ToUpper()
                            : "CLEVER (PLAYER 2)";
                        _winnerTitleText.text = $"{oppName} WINS!{suffix}";
                        _winnerTitleText.color = new Color(1.0f, 0.7f, 0.0f);
                    }
                }
                else
                {
                    _winnerTitleText.text = "IT'S A DRAW!";
                    _winnerTitleText.color = Color.white;
                }
            }

            if (_smartScoreText != null)
            {
                string p1Label = CleverVsSmart.AI.CleverBotEngine.IsBotMatch ? "YOU" : "SMART (P1)";
                _smartScoreText.text = $"{p1Label}\n{p1Score}";
            }

            if (_cleverScoreText != null)
            {
                string p2Label = (CleverVsSmart.AI.CleverBotEngine.IsBotMatch && CleverVsSmart.AI.CleverBotEngine.CurrentPersona != null)
                    ? CleverVsSmart.AI.CleverBotEngine.CurrentPersona.DisplayName.ToUpper()
                    : "CLEVER (P2)";
                _cleverScoreText.text = $"{p2Label}\n{p2Score}";
            }

            if (_statsSubtext != null && gm?.GridModel != null)
            {
                int revealed = gm.GridModel.CountTotalRevealedVertices();
                var econ = CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance;
                if (econ != null && !string.IsNullOrEmpty(econ.LastMatchSettlementSummary))
                {
                    string colorHex = econ.LastMatchCoinDelta > 0 ? "#FFD700" : (econ.LastMatchCoinDelta < 0 ? "#FF6655" : "#88EEFF");
                    _statsSubtext.text = $"Squares Completed: {revealed} of 25\n<color={colorHex}><b>{econ.LastMatchSettlementSummary}</b></color>";
                }
                else
                {
                    _statsSubtext.text = $"Squares Completed: {revealed} of 25";
                }
            }

            bool isOnline = gm?.NetworkSession != null && gm.NetworkSession.IsMultiplayerOnline;
            if (isOnline)
            {
                bool isConnected = ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected;
                bool isHost = ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost;
                if (!isConnected)
                {
                    if (_rematchBtn != null) _rematchBtn.interactable = false;
                    if (_rematchBtnLabel != null) _rematchBtnLabel.text = "DISCONNECTED";
                }
                else if (!isHost)
                {
                    if (_rematchBtn != null) _rematchBtn.interactable = false;
                    if (_rematchBtnLabel != null) _rematchBtnLabel.text = "WAITING FOR HOST...";
                }
                else
                {
                    if (_rematchBtn != null) _rematchBtn.interactable = true;
                    if (_rematchBtnLabel != null) _rematchBtnLabel.text = "REMATCH";
                }
            }
            else
            {
                if (_rematchBtn != null) _rematchBtn.interactable = true;
                if (_rematchBtnLabel != null) _rematchBtnLabel.text = "PLAY AGAIN";
            }

            _modalContainer.SetActive(true);

            // Record match outcome for Behavior-Adaptive Ad Engine & Firebase Telemetry
            PlayerId localPlayerId = gm != null ? gm.LocalPlayerId : PlayerId.Smart;
            bool isLocalWinner = winner.HasValue && winner.Value == localPlayerId;
            bool wasForfeit = NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsForfeitWin && !isLocalWinner;
            CleverVsSmart.Containers.SecureServices.Shop.AdManager.RecordMatchFinished(isLocalWinner, isOnline, wasForfeit);
        }

        public void Hide()
        {
            if (_modalContainer != null)
            {
                _modalContainer.SetActive(false);
            }
        }

        private void OnRematchClicked()
        {
            Hide();

            bool isOnline = GameManager.Instance != null &&
                            GameManager.Instance.NetworkSession != null &&
                            GameManager.Instance.NetworkSession.IsMultiplayerOnline;

            if (isOnline)
            {
                // Skip full-screen interstitial ad on live online Rematch so Unity's Update() loop
                // does not pause and drop the Unity Relay keepalive while the opponent is waiting.
                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    int newSeed = UnityEngine.Random.Range(10000, 999999);
                    NetworkMatchController.Instance?.TriggerRematch(newSeed);
                }
                return;
            }

            CleverVsSmart.Containers.SecureServices.Shop.AdManager.TryShowPostMatchAd(() =>
            {
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.StartNewMatch();
                }
            });
        }

        private void OnMainMenuClicked()
        {
            Hide();

            CleverVsSmart.Containers.SecureServices.Shop.AdManager.TryShowPostMatchAd(() =>
            {
                if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
                if (LobbyManager.Instance != null) LobbyManager.Instance.LeaveOrDeleteLobby();
                SceneManager.LoadScene("HomeSceen");
            });
        }
    }
}
