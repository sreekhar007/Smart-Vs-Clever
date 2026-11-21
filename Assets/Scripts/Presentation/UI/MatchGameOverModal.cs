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
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.OnMatchOver -= HandleMatchOver;
            }
            if (Instance == this) Instance = null;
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
            bgRect.sizeDelta = Vector2.zero;
            _modalContainer.GetComponent<Image>().color = new Color(0f, 0f, 0.05f, 0.88f);

            // Dialog Window
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalContainer.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = new Vector2(800, 560);
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.10f, 0.14f, 0.22f, 0.98f);

            // Top Header Accent Bar
            var accentBar = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
            accentBar.transform.SetParent(winGo.transform, false);
            var abRect = accentBar.GetComponent<RectTransform>();
            abRect.anchorMin = new Vector2(0f, 1f);
            abRect.anchorMax = new Vector2(1f, 1f);
            abRect.pivot = new Vector2(0.5f, 1f);
            abRect.sizeDelta = new Vector2(0f, 10f);
            accentBar.GetComponent<Image>().color = new Color(0.0f, 0.9f, 1.0f, 1f);

            // Winner Announcement Title
            var titleGo = CreateTextElement(winGo.transform, "MATCH OVER", 44, new Vector2(0, 190), Color.white, FontStyles.Bold);
            _winnerTitleText = titleGo.GetComponent<TextMeshProUGUI>();

            // Scores Display Container
            var scoreCard = new GameObject("ScoreCard", typeof(RectTransform), typeof(Image));
            scoreCard.transform.SetParent(winGo.transform, false);
            var scRect = scoreCard.GetComponent<RectTransform>();
            scRect.sizeDelta = new Vector2(680, 140);
            scRect.anchoredPosition = new Vector2(0, 70);
            scoreCard.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.15f, 0.95f);

            // Smart Score Box (Left)
            var p1Box = CreateTextElement(scoreCard.transform, "SMART (P1)\n0", 30, new Vector2(-160, 0), new Color(0.0f, 0.9f, 1.0f), FontStyles.Bold);
            _smartScoreText = p1Box.GetComponent<TextMeshProUGUI>();

            // VS Divider (Center)
            CreateTextElement(scoreCard.transform, "VS", 28, Vector2.zero, new Color(0.5f, 0.6f, 0.7f), FontStyles.Bold);

            // Clever Score Box (Right)
            var p2Box = CreateTextElement(scoreCard.transform, "CLEVER (P2)\n0", 30, new Vector2(160, 0), new Color(1.0f, 0.7f, 0.0f), FontStyles.Bold);
            _cleverScoreText = p2Box.GetComponent<TextMeshProUGUI>();

            // Stats Subtext
            var statsGo = CreateTextElement(winGo.transform, "Total squares claimed: 0", 22, new Vector2(0, -35), new Color(0.75f, 0.85f, 0.95f));
            _statsSubtext = statsGo.GetComponent<TextMeshProUGUI>();

            // Rematch Button
            var rematchGo = CreateActionButton(winGo.transform, "PLAY AGAIN", new Vector2(-170, -170), new Vector2(280, 70), new Color(0.12f, 0.75f, 0.38f), OnRematchClicked);
            _rematchBtn = rematchGo.GetComponent<Button>();
            _rematchBtnLabel = rematchGo.GetComponentInChildren<TextMeshProUGUI>();

            // Main Menu Button
            CreateActionButton(winGo.transform, "MAIN MENU", new Vector2(170, -170), new Vector2(280, 70), new Color(0.35f, 0.4f, 0.5f), OnMainMenuClicked);

            _modalContainer.SetActive(false);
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
                _statsSubtext.text = $"Squares Completed: {revealed} of 25";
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

            // Record match outcome for Behavior-Adaptive Ad Mediation
            PlayerId localPlayerId = gm != null ? gm.LocalPlayerId : PlayerId.Smart;
            bool isLocalWinner = winner.HasValue && winner.Value == localPlayerId;
            CleverVsSmart.Containers.SecureServices.Shop.AdManager.RecordMatchFinished(isLocalWinner);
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
