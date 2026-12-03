using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CleverVsSmart.Networking;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Displays a mobile-grade Reconnection Grace Period overlay (Ludo / Chess standard)
    /// when an opponent disconnects, showing a live countdown (e.g. 30s) and automatic forfeit notification,
    /// as well as a live Ping / Latency HUD badge.
    /// </summary>
    public class MultiplayerReconnectionOverlay : MonoBehaviour
    {
        public static MultiplayerReconnectionOverlay Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _reconnectionModalObj;
        private TextMeshProUGUI _countdownText;
        private TextMeshProUGUI _statusSubtext;

        private GameObject _pingBadgeObj;
        private TextMeshProUGUI _pingText;
        private Image _pingDot;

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
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += HandleSceneLoaded;
            UpdateVisibilityForScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);

            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnOpponentConnectionStatusChanged += HandleReconnectionStatus;
            }

            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.OnPingUpdated += HandlePingUpdated;
            }
        }

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnOpponentConnectionStatusChanged -= HandleReconnectionStatus;
            }

            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.OnPingUpdated -= HandlePingUpdated;
            }

            if (Instance == this) Instance = null;
        }

        private void HandleSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            UpdateVisibilityForScene(scene.name);
        }

        private void UpdateVisibilityForScene(string sceneName)
        {
            bool isGameplay = sceneName == "MainGameesceeen" || sceneName == "MainGameScene";
            if (_pingBadgeObj != null) _pingBadgeObj.SetActive(isGameplay);
            if (!isGameplay && _reconnectionModalObj != null) _reconnectionModalObj.SetActive(false);
        }

        private void HandleReconnectionStatus(bool isReconnecting, float remainingSeconds)
        {
            if (_reconnectionModalObj == null) return;

            if (isReconnecting)
            {
                _reconnectionModalObj.SetActive(true);
                int sec = Mathf.CeilToInt(remainingSeconds);
                if (_countdownText != null)
                {
                    _countdownText.text = $"{sec}s";
                }
                if (_statusSubtext != null)
                {
                    _statusSubtext.text = $"Opponent lost connection.\nWaiting for reconnection ({sec}s)...\nIf they do not return, you win by forfeit.";
                }
            }
            else
            {
                _reconnectionModalObj.SetActive(false);
            }
        }

        private void HandlePingUpdated(int pingMs)
        {
            if (_pingText == null || _pingDot == null) return;

            Color pingCol;
            string icon;
            if (pingMs < 80)
            {
                pingCol = new Color(0.2f, 1f, 0.4f); // Green
                icon = "🟢";
            }
            else if (pingMs < 180)
            {
                pingCol = new Color(1f, 0.85f, 0.2f); // Yellow
                icon = "🟡";
            }
            else
            {
                pingCol = new Color(1f, 0.3f, 0.3f); // Red
                icon = "🔴";
            }

            _pingText.text = $"{icon} {pingMs} ms";
            _pingText.color = pingCol;
            _pingDot.color = pingCol;
        }

        private void BuildUI()
        {
            // 1. Root Canvas
            var canvasGo = new GameObject("ReconnectionOverlayCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 999; // Render above all gameplay and HUD elements

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // 2. Ping Badge (Top-Right HUD pill, cleanly below Clever player card)
            _pingBadgeObj = new GameObject("HUD_PingBadge");
            _pingBadgeObj.transform.SetParent(_canvas.transform, false);
            var pingRect = _pingBadgeObj.AddComponent<RectTransform>();
            pingRect.anchorMin = new Vector2(1f, 1f);
            pingRect.anchorMax = new Vector2(1f, 1f);
            pingRect.pivot = new Vector2(1f, 1f);
            pingRect.anchoredPosition = new Vector2(-145f, -94f);
            pingRect.sizeDelta = new Vector2(165f, 40f);

            var pingBg = _pingBadgeObj.AddComponent<Image>();
            pingBg.color = new Color(0.05f, 0.08f, 0.12f, 0.82f);

            var dotGo = new GameObject("Dot");
            dotGo.transform.SetParent(_pingBadgeObj.transform, false);
            var dotRect = dotGo.AddComponent<RectTransform>();
            dotRect.anchorMin = new Vector2(0f, 0.5f);
            dotRect.anchorMax = new Vector2(0f, 0.5f);
            dotRect.anchoredPosition = new Vector2(25f, 0f);
            dotRect.sizeDelta = new Vector2(14f, 14f);
            _pingDot = dotGo.AddComponent<Image>();
            _pingDot.color = new Color(0.2f, 1f, 0.4f);

            var pingTextGo = new GameObject("PingText");
            pingTextGo.transform.SetParent(_pingBadgeObj.transform, false);
            var ptRect = pingTextGo.AddComponent<RectTransform>();
            ptRect.anchorMin = Vector2.zero;
            ptRect.anchorMax = Vector2.one;
            ptRect.offsetMin = new Vector2(45f, 0f);
            ptRect.offsetMax = new Vector2(-10f, 0f);

            _pingText = pingTextGo.AddComponent<TextMeshProUGUI>();
            _pingText.fontSize = 24;
            _pingText.alignment = TextAlignmentOptions.MidlineLeft;
            _pingText.text = "🟢 -- ms";
            _pingText.color = new Color(0.2f, 1f, 0.4f);

            // Hide ping pill if not online
            bool isOnline = ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected;
            _pingBadgeObj.SetActive(isOnline);

            // 3. Reconnection Modal (Center Dialog)
            _reconnectionModalObj = new GameObject("ReconnectionModal");
            _reconnectionModalObj.transform.SetParent(_canvas.transform, false);
            var modalRect = _reconnectionModalObj.AddComponent<RectTransform>();
            modalRect.anchorMin = Vector2.zero;
            modalRect.anchorMax = Vector2.one;
            modalRect.offsetMin = Vector2.zero;
            modalRect.offsetMax = Vector2.zero;

            var dimmerImg = _reconnectionModalObj.AddComponent<Image>();
            dimmerImg.color = new Color(0f, 0f, 0f, 0.85f);

            // Dialog Box
            var dialogGo = new GameObject("DialogBox");
            dialogGo.transform.SetParent(_reconnectionModalObj.transform, false);
            var dialogRect = dialogGo.AddComponent<RectTransform>();
            dialogRect.anchorMin = new Vector2(0.5f, 0.5f);
            dialogRect.anchorMax = new Vector2(0.5f, 0.5f);
            dialogRect.sizeDelta = new Vector2(760f, 520f);

            var dialogBg = dialogGo.AddComponent<Image>();
            dialogBg.color = new Color(0.08f, 0.12f, 0.18f, 0.98f);

            // Warning Title
            var titleGo = new GameObject("TitleText");
            titleGo.transform.SetParent(dialogGo.transform, false);
            var titleRect = titleGo.AddComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 0.75f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.offsetMin = new Vector2(30f, 0f);
            titleRect.offsetMax = new Vector2(-30f, -20f);

            var titleText = titleGo.AddComponent<TextMeshProUGUI>();
            titleText.text = "⚠️ OPPONENT DISCONNECTED";
            titleText.fontSize = 42;
            titleText.fontStyle = FontStyles.Bold;
            titleText.alignment = TextAlignmentOptions.Center;
            titleText.color = new Color(1f, 0.75f, 0.2f);

            // Big Countdown Timer
            var countGo = new GameObject("CountdownText");
            countGo.transform.SetParent(dialogGo.transform, false);
            var countRect = countGo.AddComponent<RectTransform>();
            countRect.anchorMin = new Vector2(0f, 0.40f);
            countRect.anchorMax = new Vector2(1f, 0.75f);
            countRect.offsetMin = Vector2.zero;
            countRect.offsetMax = Vector2.zero;

            _countdownText = countGo.AddComponent<TextMeshProUGUI>();
            _countdownText.text = "30s";
            _countdownText.fontSize = 72;
            _countdownText.fontStyle = FontStyles.Bold;
            _countdownText.alignment = TextAlignmentOptions.Center;
            _countdownText.color = new Color(1f, 0.35f, 0.35f);

            // Subtext Explanation
            var subGo = new GameObject("Subtext");
            subGo.transform.SetParent(dialogGo.transform, false);
            var subRect = subGo.AddComponent<RectTransform>();
            subRect.anchorMin = new Vector2(0f, 0f);
            subRect.anchorMax = new Vector2(1f, 0.40f);
            subRect.offsetMin = new Vector2(40f, 30f);
            subRect.offsetMax = new Vector2(-40f, 0f);

            _statusSubtext = subGo.AddComponent<TextMeshProUGUI>();
            _statusSubtext.text = "Waiting for player to reconnect (30s)...\nIf they fail to return, you win by forfeit.";
            _statusSubtext.fontSize = 28;
            _statusSubtext.alignment = TextAlignmentOptions.Center;
            _statusSubtext.color = new Color(0.85f, 0.90f, 0.95f);

            _reconnectionModalObj.SetActive(false);
        }
    }
}
