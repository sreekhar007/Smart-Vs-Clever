using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CleverVsSmart.Networking;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Self-contained modal system for Multiplayer Online Mode.
    /// Provides:
    /// 1. Join Room Modal (Code input, Paste from Clipboard, Join, Cancel).
    /// 2. Room Code Display & Waiting Room (Big Code Display, Copy Code, Share Link, Start Game).
    /// 3. Random Matchmaking Radar Overlay (Worldwide search animation & status).
    /// 4. Toast Notification popup for live user feedback.
    /// </summary>
    public class MultiplayerRoomModals : MonoBehaviour
    {
        public static MultiplayerRoomModals Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _joinModalGo;
        private TMP_InputField _joinCodeInput;
        private TextMeshProUGUI _joinErrorText;

        private GameObject _createRoomModalGo;
        private Image _duration5MinImg;
        private Image _duration7MinImg;
        private Image _duration10MinImg;
        private int _selectedDurationMinutes = 7;
        private Action<int> _onCreateRoomDurationConfirmed;

        private GameObject _waitingRoomModalGo;
        private TextMeshProUGUI _roomCodeDisplayText;
        private TextMeshProUGUI _waitingDurationText;
        private TextMeshProUGUI _waitingStatusText;
        private Button _startGameBtn;
        private Image _startGameBtnImage;
        private TextMeshProUGUI _startGameBtnText;

        private GameObject _matchmakingOverlayGo;
        private TextMeshProUGUI _matchmakingStatusText;
        private TextMeshProUGUI _matchmakingOpponentText;

        private GameObject _toastBannerGo;
        private TextMeshProUGUI _toastText;
        private Coroutine _toastCoroutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            CheckAndBootstrap(scene);
        }

        public static void EnsureNetworkServicesExist()
        {
            if (ConnectionManager.Instance == null)
            {
                var connGo = new GameObject("[ConnectionManager]");
                connGo.AddComponent<ConnectionManager>();
            }
            if (LobbyManager.Instance == null)
            {
                var lobbyGo = new GameObject("[LobbyManager]");
                lobbyGo.AddComponent<LobbyManager>();
            }
            if (NetworkMatchController.Instance == null)
            {
                var netGo = new GameObject("[NetworkMatchController]");
                netGo.AddComponent<NetworkMatchController>();
            }
        }

        public static void FixEventSystemInputModule(UnityEngine.EventSystems.EventSystem es)
        {
            if (es == null) return;

            try
            {
#if ENABLE_INPUT_SYSTEM
                var standalone = es.GetComponent<UnityEngine.EventSystems.StandaloneInputModule>();
                if (standalone != null)
                {
                    standalone.enabled = false;
                    if (Application.isPlaying)
                    {
                        Destroy(standalone);
                    }
                    else
                    {
                        DestroyImmediate(standalone);
                    }
                }
                if (es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>() == null)
                {
                    es.gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                }
#else
                var standalone = es.GetComponent<UnityEngine.EventSystems.StandaloneInputModule>();
                if (standalone == null)
                {
                    es.gameObject.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
                }
#endif

                // Ensure Camera has Physics2DRaycaster so clicks on 2D Sprite Colliders trigger EventSystem
                var cam = Camera.main ?? FindFirstObjectByType<Camera>();
                if (cam != null && cam.GetComponent<UnityEngine.EventSystems.Physics2DRaycaster>() == null)
                {
                    cam.gameObject.AddComponent<UnityEngine.EventSystems.Physics2DRaycaster>();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MultiplayerRoomModals] FixEventSystemInputModule non-fatal warning: {ex.Message}");
            }
        }

        private static void CheckAndBootstrap(UnityEngine.SceneManagement.Scene scene)
        {
            var es = FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>();
            if (es != null)
            {
                FixEventSystemInputModule(es);
            }

            if (scene.name == "Online_Sceen" || scene.name == "OnlineScene")
            {
                EnsureNetworkServicesExist();
                if (FindFirstObjectByType<MultiplayerRoomModals>() == null)
                {
                    var go = new GameObject("[MultiplayerRoomModals]");
                    go.AddComponent<MultiplayerRoomModals>();
                    Debug.Log("[MultiplayerRoomModals] Auto-bootstrapped in Online_Sceen!");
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

            BuildUIHierarchy();
        }

        private bool _isSubscribedToManagers = false;

        private void SubscribeToManagers()
        {
            if (_isSubscribedToManagers) return;

            bool subscribedLobby = false;
            bool subscribedConn = false;

            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.OnOpponentJoined -= HandleOpponentJoinedWaitingRoom;
                LobbyManager.Instance.OnOpponentJoined += HandleOpponentJoinedWaitingRoom;
                LobbyManager.Instance.OnLobbyStatus -= ShowToast;
                LobbyManager.Instance.OnLobbyStatus += ShowToast;
                LobbyManager.Instance.OnLobbyError -= ShowToast;
                LobbyManager.Instance.OnLobbyError += ShowToast;
                subscribedLobby = true;
            }

            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.OnPeerConnected -= HandlePeerConnectedInWaitingRoom;
                ConnectionManager.Instance.OnPeerConnected += HandlePeerConnectedInWaitingRoom;
                ConnectionManager.Instance.OnPeerDisconnected -= HandlePeerDisconnectedInWaitingRoom;
                ConnectionManager.Instance.OnPeerDisconnected += HandlePeerDisconnectedInWaitingRoom;
                ConnectionManager.Instance.OnStatusChanged -= HandleConnectionStatusChanged;
                ConnectionManager.Instance.OnStatusChanged += HandleConnectionStatusChanged;
                ConnectionManager.Instance.OnError -= HandleConnectionError;
                ConnectionManager.Instance.OnError += HandleConnectionError;
                subscribedConn = true;
            }

            if (subscribedLobby && subscribedConn)
            {
                _isSubscribedToManagers = true;
            }
        }

        private void Start()
        {
            SubscribeToManagers();
        }

        private void Update()
        {
            SubscribeToManagers();

            // Continuous polling check while waiting room modal is active on Host
            if (_waitingRoomModalGo != null && _waitingRoomModalGo.activeSelf)
            {
                var conn = ConnectionManager.Instance;
                var lobby = LobbyManager.Instance;

                if (conn != null && conn.IsHost)
                {
                    bool isTransportConnected = conn.IsConnected || conn.PeerConnection.IsCreated;
                    bool isLobbyOpponentPresent = lobby != null && lobby.CurrentLobby != null &&
                                                  lobby.CurrentLobby.Players != null && lobby.CurrentLobby.Players.Count >= 2;

                    if (isTransportConnected || isLobbyOpponentPresent)
                    {
                        if (_startGameBtn != null && !_startGameBtn.interactable)
                        {
                            SetStartButtonEnabled(true);
                        }
                        if (_waitingStatusText != null && _waitingStatusText.text.StartsWith("Waiting", StringComparison.OrdinalIgnoreCase))
                        {
                            _waitingStatusText.text = "Player 2 (Clever) connected! Match ready.";
                            _waitingStatusText.color = new Color(0.2f, 1f, 0.45f);
                        }
                    }
                }
            }
        }

        private void OnDestroy()
        {
            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.OnOpponentJoined -= HandleOpponentJoinedWaitingRoom;
                LobbyManager.Instance.OnLobbyStatus -= ShowToast;
                LobbyManager.Instance.OnLobbyError -= ShowToast;
            }
            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.OnPeerConnected -= HandlePeerConnectedInWaitingRoom;
                ConnectionManager.Instance.OnPeerDisconnected -= HandlePeerDisconnectedInWaitingRoom;
                ConnectionManager.Instance.OnStatusChanged -= HandleConnectionStatusChanged;
                ConnectionManager.Instance.OnError -= HandleConnectionError;
            }
            if (Instance == this) Instance = null;
        }

        #region UI Construction

        private void BuildUIHierarchy()
        {
            // Ensure Canvas exists
            _canvas = GetComponentInChildren<Canvas>();
            if (_canvas == null)
            {
                var canvasGo = new GameObject("MultiplayerModalsCanvas");
                canvasGo.transform.SetParent(transform, false);
                _canvas = canvasGo.AddComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 100; // Render on top of sprites

                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 1.0f;

                canvasGo.AddComponent<GraphicRaycaster>();
            }

            // Ensure EventSystem exists and is compatible with Unity Input System
            var es = FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>();
            if (es == null)
            {
                var esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
            }
            FixEventSystemInputModule(es);

            BuildCreateRoomModal();
            BuildJoinRoomModal();
            BuildWaitingRoomModal();
            BuildMatchmakingOverlay();
            BuildToastBanner();
        }

        private void BuildCreateRoomModal()
        {
            _createRoomModalGo = CreateModalContainer("CreateRoomModal", new Vector2(720, 460));
            Transform win = _createRoomModalGo.transform.Find("Window") ?? _createRoomModalGo.transform;

            CreateTextElement(win, "CREATE CUSTOM ROOM", 38, new Vector2(0, 165), Color.white, FontStyles.Bold);
            CreateTextElement(win, "Select match timer before creating room:", 22, new Vector2(0, 110), new Color(0.85f, 0.88f, 0.94f));

            // 3 Duration Option Buttons: 5 Min, 7 Min, 10 Min
            var btn5 = CreateActionButton(win, "5 MIN\n<size=17>Blitz</size>", new Vector2(-210, 15), new Vector2(185, 110), new Color(0.20f, 0.26f, 0.36f), () => SelectRoomDuration(5));
            var btn7 = CreateActionButton(win, "7 MIN\n<size=17>Classic</size>", new Vector2(0, 15), new Vector2(185, 110), new Color(0.15f, 0.72f, 0.42f), () => SelectRoomDuration(7));
            var btn10 = CreateActionButton(win, "10 MIN\n<size=17>Strategy</size>", new Vector2(210, 15), new Vector2(185, 110), new Color(0.20f, 0.26f, 0.36f), () => SelectRoomDuration(10));

            _duration5MinImg = btn5.GetComponent<Image>();
            _duration7MinImg = btn7.GetComponent<Image>();
            _duration10MinImg = btn10.GetComponent<Image>();

            // Confirm Create Room Button
            CreateActionButton(win, "CREATE ROOM", new Vector2(0, -115), new Vector2(360, 72), new Color(0.15f, 0.78f, 0.35f), OnConfirmCreateRoomClicked);

            // Close (X) Button
            CreateActionButton(win, "X", new Vector2(320, 190), new Vector2(50, 50), new Color(0.8f, 0.25f, 0.25f), HideCreateRoomDurationModal);

            RefreshDurationSelectionVisuals();
            _createRoomModalGo.SetActive(false);
        }

        private void SelectRoomDuration(int minutes)
        {
            _selectedDurationMinutes = minutes;
            RefreshDurationSelectionVisuals();
        }

        private void RefreshDurationSelectionVisuals()
        {
            Color selectedColor = new Color(0.15f, 0.72f, 0.42f, 1f);
            Color unselectedColor = new Color(0.20f, 0.26f, 0.36f, 1f);

            if (_duration5MinImg != null) _duration5MinImg.color = (_selectedDurationMinutes == 5) ? selectedColor : unselectedColor;
            if (_duration7MinImg != null) _duration7MinImg.color = (_selectedDurationMinutes == 7) ? selectedColor : unselectedColor;
            if (_duration10MinImg != null) _duration10MinImg.color = (_selectedDurationMinutes == 10) ? selectedColor : unselectedColor;
        }

        private void OnConfirmCreateRoomClicked()
        {
            int durationSeconds = _selectedDurationMinutes * 60;
            HideCreateRoomDurationModal();
            _onCreateRoomDurationConfirmed?.Invoke(durationSeconds);
        }

        private void BuildJoinRoomModal()
        {
            _joinModalGo = CreateModalContainer("JoinRoomModal", new Vector2(700, 480));

            // Title
            CreateTextElement(_joinModalGo.transform, "JOIN ROOM", 40, new Vector2(0, 160), Color.white, FontStyles.Bold);
            CreateTextElement(_joinModalGo.transform, "Enter 6-character room code or paste invite link:", 22, new Vector2(0, 105), new Color(0.85f, 0.85f, 0.85f));

            // Input Field
            var inputGo = new GameObject("RoomCodeInput", typeof(RectTransform), typeof(Image));
            inputGo.transform.SetParent(_joinModalGo.transform, false);
            var inRect = inputGo.GetComponent<RectTransform>();
            inRect.sizeDelta = new Vector2(480, 75);
            inRect.anchoredPosition = new Vector2(-50, 20);
            inputGo.GetComponent<Image>().color = new Color(0.12f, 0.16f, 0.22f, 0.95f);

            var textChild = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textChild.transform.SetParent(inputGo.transform, false);
            var textRect = textChild.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(20, 0);
            textRect.offsetMax = new Vector2(-20, 0);

            _joinCodeInput = inputGo.AddComponent<TMP_InputField>();
            var tmpText = textChild.GetComponent<TextMeshProUGUI>();
            tmpText.fontSize = 32;
            tmpText.alignment = TextAlignmentOptions.Center;
            tmpText.color = Color.white;
            _joinCodeInput.textViewport = inRect;
            _joinCodeInput.textComponent = tmpText;
            _joinCodeInput.characterLimit = 12;

            // Paste Button
            CreateActionButton(_joinModalGo.transform, "PASTE", new Vector2(230, 20), new Vector2(100, 75), new Color(0.2f, 0.6f, 0.9f), OnPasteClicked);

            // Error Text
            var errGo = CreateTextElement(_joinModalGo.transform, "", 20, new Vector2(0, -45), new Color(1f, 0.4f, 0.4f));
            _joinErrorText = errGo.GetComponent<TextMeshProUGUI>();

            // Join Button
            CreateActionButton(_joinModalGo.transform, "CONNECT & PLAY", new Vector2(0, -115), new Vector2(360, 70), new Color(0.15f, 0.78f, 0.35f), OnConfirmJoinClicked);

            // Close (X) Button
            CreateActionButton(_joinModalGo.transform, "X", new Vector2(310, 200), new Vector2(50, 50), new Color(0.8f, 0.25f, 0.25f), HideJoinRoomModal);

            _joinModalGo.SetActive(false);
        }

        private void BuildWaitingRoomModal()
        {
            _waitingRoomModalGo = CreateModalContainer("WaitingRoomModal", new Vector2(750, 540));

            CreateTextElement(_waitingRoomModalGo.transform, "ROOM CREATED!", 42, new Vector2(0, 195), Color.white, FontStyles.Bold);
            var durGo = CreateTextElement(_waitingRoomModalGo.transform, "MATCH TIMER: 5 MIN", 22, new Vector2(0, 150), new Color(1f, 0.88f, 0.35f), FontStyles.Bold);
            _waitingDurationText = durGo.GetComponent<TextMeshProUGUI>();
            CreateTextElement(_waitingRoomModalGo.transform, "Share this code with your friend to play together:", 20, new Vector2(0, 115), new Color(0.85f, 0.85f, 0.85f));

            // Room Code Display Box
            var codeBox = new GameObject("CodeBox", typeof(RectTransform), typeof(Image));
            codeBox.transform.SetParent(_waitingRoomModalGo.transform, false);
            var cbRect = codeBox.GetComponent<RectTransform>();
            cbRect.sizeDelta = new Vector2(520, 95);
            cbRect.anchoredPosition = new Vector2(0, 55);
            codeBox.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.18f, 0.98f);

            var codeTextGo = CreateTextElement(codeBox.transform, "------", 54, Vector2.zero, new Color(1f, 0.84f, 0f), FontStyles.Bold);
            _roomCodeDisplayText = codeTextGo.GetComponent<TextMeshProUGUI>();

            // Copy & Share Buttons
            CreateActionButton(_waitingRoomModalGo.transform, "COPY CODE", new Vector2(-150, -30), new Vector2(240, 60), new Color(0.2f, 0.65f, 0.95f), OnCopyCodeClicked);
            CreateActionButton(_waitingRoomModalGo.transform, "SHARE LINK", new Vector2(150, -30), new Vector2(240, 60), new Color(0.95f, 0.55f, 0.15f), OnShareLinkClicked);

            // Status Text
            var statusGo = CreateTextElement(_waitingRoomModalGo.transform, "Waiting for Player 2 (Clever) to join...", 24, new Vector2(0, -95), new Color(0.35f, 0.9f, 0.55f));
            _waitingStatusText = statusGo.GetComponent<TextMeshProUGUI>();

            // Start Game Button
            var startBtnGo = CreateActionButton(_waitingRoomModalGo.transform, "START MATCH", new Vector2(0, -170), new Vector2(340, 65), new Color(0.15f, 0.78f, 0.35f), OnHostStartMatchClicked);
            _startGameBtn = startBtnGo.GetComponent<Button>();
            _startGameBtnImage = startBtnGo.GetComponent<Image>();
            _startGameBtnText = startBtnGo.GetComponentInChildren<TextMeshProUGUI>();
            SetStartButtonEnabled(false);

            // Close / Cancel Button
            CreateActionButton(_waitingRoomModalGo.transform, "CANCEL ROOM", new Vector2(0, -235), new Vector2(200, 45), new Color(0.55f, 0.2f, 0.2f), OnCancelRoomClicked);

            _waitingRoomModalGo.SetActive(false);
        }

        private void BuildMatchmakingOverlay()
        {
            _matchmakingOverlayGo = new GameObject("MatchmakingOverlay", typeof(RectTransform), typeof(Image));
            _matchmakingOverlayGo.transform.SetParent(_canvas.transform, false);
            var rect = _matchmakingOverlayGo.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            _matchmakingOverlayGo.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.1f, 0.92f);

            CreateTextElement(_matchmakingOverlayGo.transform, "RANDOM MATCHMAKING", 48, new Vector2(0, 150), Color.white, FontStyles.Bold);
            CreateTextElement(_matchmakingOverlayGo.transform, "Connecting with players around the world...", 26, new Vector2(0, 80), new Color(0.8f, 0.85f, 0.95f));

            var statusGo = CreateTextElement(_matchmakingOverlayGo.transform, "Searching for opponent...", 32, new Vector2(0, -10), new Color(0.2f, 0.85f, 0.45f));
            _matchmakingStatusText = statusGo.GetComponent<TextMeshProUGUI>();

            var oppGo = CreateTextElement(_matchmakingOverlayGo.transform, "", 24, new Vector2(0, -75), new Color(1f, 0.85f, 0.35f));
            _matchmakingOpponentText = oppGo.GetComponent<TextMeshProUGUI>();

            CreateActionButton(_matchmakingOverlayGo.transform, "CANCEL SEARCH", new Vector2(0, -180), new Vector2(300, 65), new Color(0.85f, 0.25f, 0.25f), OnCancelMatchmakingClicked);

            _matchmakingOverlayGo.SetActive(false);
        }

        private void BuildToastBanner()
        {
            _toastBannerGo = new GameObject("ToastBanner", typeof(RectTransform), typeof(Image));
            _toastBannerGo.transform.SetParent(_canvas.transform, false);
            var rect = _toastBannerGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(750, 70);
            rect.anchoredPosition = new Vector2(0, -60);
            _toastBannerGo.GetComponent<Image>().color = new Color(0.08f, 0.14f, 0.22f, 0.96f);

            var textGo = CreateTextElement(_toastBannerGo.transform, "", 24, Vector2.zero, Color.white);
            _toastText = textGo.GetComponent<TextMeshProUGUI>();

            _toastBannerGo.SetActive(false);
        }

        private GameObject CreateModalContainer(string name, Vector2 size)
        {
            // Dim background
            var bgGo = new GameObject(name + "_Backdrop", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_canvas.transform, false);
            var bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.75f);

            // Dialog Window
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(bgGo.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = size;
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.12f, 0.18f, 0.26f, 0.98f);

            return bgGo;
        }

        private GameObject CreateTextElement(Transform parent, string text, float fontSize, Vector2 pos, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(800, 60);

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

            // Button label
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

        #endregion

        #region Public Modal Control

        public void ShowCreateRoomDurationModal(Action<int> onConfirmDuration)
        {
            _onCreateRoomDurationConfirmed = onConfirmDuration;
            RefreshDurationSelectionVisuals();
            if (_createRoomModalGo != null)
            {
                _createRoomModalGo.SetActive(true);
            }
        }

        public void HideCreateRoomDurationModal()
        {
            if (_createRoomModalGo != null)
            {
                _createRoomModalGo.SetActive(false);
            }
        }

        public void ShowJoinRoomModal()
        {
            if (_joinModalGo != null)
            {
                if (_joinCodeInput != null) _joinCodeInput.text = "";
                if (_joinErrorText != null) _joinErrorText.text = "";
                _joinModalGo.SetActive(true);
            }
        }

        public void HideJoinRoomModal()
        {
            if (_joinModalGo != null) _joinModalGo.SetActive(false);
        }

        private void RefreshWaitingDurationLabel()
        {
            if (_waitingDurationText != null)
            {
                int mins = Mathf.RoundToInt(CleverVsSmart.Presentation.GameManager.GetEffectiveMatchDurationSeconds() / 60f);
                _waitingDurationText.text = $"MATCH TIMER: {mins} MIN";
            }
        }

        public void ShowWaitingRoomModal(string roomCode)
        {
            if (_waitingRoomModalGo != null)
            {
                if (_roomCodeDisplayText != null) _roomCodeDisplayText.text = roomCode;
                RefreshWaitingDurationLabel();

                var conn = ConnectionManager.Instance;
                var lobby = LobbyManager.Instance;
                bool isOpponentReady = (conn != null && (conn.IsConnected || conn.PeerConnection.IsCreated)) ||
                                       (lobby != null && lobby.CurrentLobby != null && lobby.CurrentLobby.Players != null && lobby.CurrentLobby.Players.Count >= 2);

                if (_waitingStatusText != null)
                {
                    if (isOpponentReady)
                    {
                        _waitingStatusText.text = "Player 2 (Clever) connected! Match ready.";
                        _waitingStatusText.color = new Color(0.2f, 1f, 0.45f);
                    }
                    else
                    {
                        _waitingStatusText.text = "Waiting for Player 2 (Clever) to join...";
                        _waitingStatusText.color = new Color(0.35f, 0.9f, 0.55f);
                    }
                }
                if (_startGameBtn != null) _startGameBtn.gameObject.SetActive(true);
                SetStartButtonEnabled(isOpponentReady);
                _waitingRoomModalGo.SetActive(true);
            }
        }

        public void ShowClientWaitingModal(string roomCode)
        {
            if (_waitingRoomModalGo != null)
            {
                if (_roomCodeDisplayText != null) _roomCodeDisplayText.text = roomCode;
                RefreshWaitingDurationLabel();
                if (_waitingStatusText != null)
                {
                    _waitingStatusText.text = "Connected! Waiting for Host to start match...";
                    _waitingStatusText.color = new Color(0.2f, 1f, 0.5f);
                }
                if (_startGameBtn != null) _startGameBtn.gameObject.SetActive(false);
                _waitingRoomModalGo.SetActive(true);
            }
        }

        public void HideWaitingRoomModal()
        {
            if (_waitingRoomModalGo != null) _waitingRoomModalGo.SetActive(false);
        }

        public void ShowMatchmakingOverlay()
        {
            if (_matchmakingOverlayGo != null)
            {
                ResetMatchmakingDetails();
                _matchmakingOverlayGo.SetActive(true);
            }
        }

        public void HideMatchmakingOverlay()
        {
            if (_matchmakingOverlayGo != null) _matchmakingOverlayGo.SetActive(false);
        }

        public void UpdateMatchmakingStatus(string status, Color? color = null)
        {
            if (_matchmakingStatusText != null)
            {
                _matchmakingStatusText.text = status;
                if (color.HasValue) _matchmakingStatusText.color = color.Value;
            }
        }

        public void ShowMatchFoundCard(string opponentName, string flag, int level, int pingMs)
        {
            if (_matchmakingStatusText != null)
            {
                _matchmakingStatusText.text = "MATCH FOUND!";
                _matchmakingStatusText.color = new Color(0.2f, 1f, 0.45f);
            }
            if (_matchmakingOpponentText != null)
            {
                _matchmakingOpponentText.text = $"Opponent: <b>{opponentName}</b> {flag}  |  Lv.{level}  |  <color=#2ECC71>{pingMs}ms</color>";
            }
        }

        public void ResetMatchmakingDetails()
        {
            if (_matchmakingStatusText != null)
            {
                _matchmakingStatusText.text = "Searching for opponent...";
                _matchmakingStatusText.color = new Color(0.2f, 0.85f, 0.45f);
            }
            if (_matchmakingOpponentText != null)
            {
                _matchmakingOpponentText.text = "";
            }
        }

        public void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message) || _toastBannerGo == null || _toastText == null) return;

            if (_toastCoroutine != null) StopCoroutine(_toastCoroutine);
            _toastCoroutine = StartCoroutine(ToastRoutine(message));
        }

        private IEnumerator ToastRoutine(string message)
        {
            _toastText.text = message;
            _toastBannerGo.SetActive(true);
            yield return new WaitForSecondsRealtime(3.5f);
            _toastBannerGo.SetActive(false);
            _toastCoroutine = null;
        }

        #endregion

        #region User Actions

        private void OnPasteClicked()
        {
            string clip = GUIUtility.systemCopyBuffer;
            if (!string.IsNullOrEmpty(clip))
            {
                clip = clip.Trim().ToUpper();
                // If full invite link was copied, extract code
                if (clip.Contains("CODE:"))
                {
                    int idx = clip.IndexOf("CODE:", StringComparison.OrdinalIgnoreCase);
                    clip = clip.Substring(idx + 5).Trim();
                }
                if (_joinCodeInput != null)
                {
                    _joinCodeInput.text = clip;
                    ShowToast("Pasted code from clipboard!");
                }
            }
        }

        private async void OnConfirmJoinClicked()
        {
            string code = _joinCodeInput?.text?.Trim();
            if (string.IsNullOrEmpty(code))
            {
                if (_joinErrorText != null) _joinErrorText.text = "Please enter a valid room code!";
                return;
            }

            if (_joinErrorText != null) _joinErrorText.text = "Connecting to room...";

            bool success = await LobbyManager.Instance.JoinLobbyByCode(code);
            if (success)
            {
                HideJoinRoomModal();
                ShowClientWaitingModal(code);
                ShowToast("Joined room! Waiting for Host to start match...");
            }
            else
            {
                if (_joinErrorText != null) _joinErrorText.text = "Could not find room or room is full.";
            }
        }

        private void OnCopyCodeClicked()
        {
            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.CopyRoomCodeToClipboard();
                ShowToast("Room Code copied to clipboard!");
            }
        }

        private void OnShareLinkClicked()
        {
            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.CopyRoomShareLinkToClipboard();
                ShowToast("Invite link copied to clipboard!");
            }
        }

        public void SetStartButtonEnabled(bool isEnabled)
        {
            if (_startGameBtn != null)
            {
                _startGameBtn.interactable = isEnabled;
            }

            if (_startGameBtnImage != null)
            {
                // Vibrant green when enabled (#27AE60); dark muted slate when disabled (#2A3342)
                _startGameBtnImage.color = isEnabled 
                    ? new Color(0.15f, 0.78f, 0.35f, 1f) 
                    : new Color(0.24f, 0.28f, 0.36f, 0.85f);
            }

            if (_startGameBtnText != null)
            {
                _startGameBtnText.text = isEnabled ? "START MATCH" : "WAITING FOR OPPONENT...";
                _startGameBtnText.color = isEnabled 
                    ? Color.white 
                    : new Color(0.65f, 0.7f, 0.78f, 0.75f);
            }
        }

        private void HandlePeerConnectedInWaitingRoom()
        {
            if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
            {
                if (_waitingStatusText != null)
                {
                    _waitingStatusText.text = "Player 2 (Clever) connected! Match ready.";
                    _waitingStatusText.color = new Color(0.2f, 1f, 0.45f);
                }
                SetStartButtonEnabled(true);
                ShowToast("Player 2 connected via Relay! Click START MATCH to begin.");
            }
        }

        private void HandleOpponentJoinedWaitingRoom()
        {
            if (_waitingStatusText != null)
            {
                _waitingStatusText.text = "Player 2 (Clever) connected! Match ready.";
                _waitingStatusText.color = new Color(0.2f, 1f, 0.45f);
            }
            SetStartButtonEnabled(true);
            ShowToast("Player 2 joined! Click START MATCH to begin.");
        }

        private void HandlePeerDisconnectedInWaitingRoom()
        {
            if (_waitingRoomModalGo != null && _waitingRoomModalGo.activeSelf)
            {
                if (_waitingStatusText != null)
                {
                    _waitingStatusText.text = "Player 2 left. Waiting for another player...";
                    _waitingStatusText.color = new Color(0.95f, 0.65f, 0.2f);
                }
                SetStartButtonEnabled(false);
                ShowToast("Player 2 disconnected.");
            }
        }

        private void HandleConnectionStatusChanged(string status)
        {
            ShowToast(status);
            if (!string.IsNullOrEmpty(status) && status.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            {
                if (_waitingStatusText != null)
                {
                    _waitingStatusText.text = "Room timed out due to inactivity. Recreate room.";
                    _waitingStatusText.color = new Color(1f, 0.4f, 0.4f);
                }
                SetStartButtonEnabled(false);
            }
        }

        private void HandleConnectionError(string err)
        {
            ShowToast(err);
            if (!string.IsNullOrEmpty(err) && err.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            {
                if (_waitingStatusText != null)
                {
                    _waitingStatusText.text = "Room timed out. Please recreate room.";
                    _waitingStatusText.color = new Color(1f, 0.4f, 0.4f);
                }
                SetStartButtonEnabled(false);
            }
        }

        private void OnHostStartMatchClicked()
        {
            if (_startGameBtn == null || !_startGameBtn.interactable)
            {
                ShowToast("Waiting for opponent to join first...");
                return;
            }

            if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
            {
                var conn = ConnectionManager.Instance;
                var lobby = LobbyManager.Instance;
                bool isOpponentReady = (conn != null && (conn.IsConnected || conn.PeerConnection.IsCreated)) ||
                                       (lobby != null && lobby.CurrentLobby != null && lobby.CurrentLobby.Players != null && lobby.CurrentLobby.Players.Count >= 2);

                if (!isOpponentReady)
                {
                    ShowToast("Waiting for opponent connection to finalize...");
                    return;
                }
                ShowToast("Starting match...");
                ConnectionManager.Instance.StartGame();
            }
        }

        private void OnCancelRoomClicked()
        {
            HideWaitingRoomModal();
            if (LobbyManager.Instance != null) LobbyManager.Instance.LeaveOrDeleteLobby();
            if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
            ShowToast("Room disbanded.");
        }

        private void OnCancelMatchmakingClicked()
        {
            if (MatchmakingCoordinator.Instance != null)
            {
                MatchmakingCoordinator.Instance.CancelMatchmaking();
            }
            else
            {
                HideMatchmakingOverlay();
                if (LobbyManager.Instance != null) LobbyManager.Instance.LeaveOrDeleteLobby();
                if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
                ShowToast("Matchmaking cancelled.");
            }
        }

        #endregion
    }
}
