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
        private Outline _codeBoxOutline;
        private TextMeshProUGUI _waitingDurationText;
        private TextMeshProUGUI _waitingStatusText;
        private Button _startGameBtn;
        private Image _startGameBtnImage;
        private TextMeshProUGUI _startGameBtnText;

        private GameObject _matchmakingOverlayGo;
        private RectTransform _matchmakingRadarRing;
        private TextMeshProUGUI _matchmakingStatusText;
        private TextMeshProUGUI _matchmakingOpponentText;

        private GameObject _toastBannerGo;
        private TextMeshProUGUI _toastText;
        private Coroutine _toastCoroutine;

        // Warm Jungle Wood & Parchment Palette (matches Online_Sceen & DailyLoginRewardModal)
        private static readonly Color ColParchment = new Color(0.96f, 0.85f, 0.62f, 0.99f);
        private static readonly Color ColDarkWood = new Color(0.30f, 0.14f, 0.04f, 1f);
        private static readonly Color ColRichWood = new Color(0.42f, 0.21f, 0.07f, 1f);
        private static readonly Color ColHeaderRibbon = new Color(0.79f, 0.31f, 0.05f, 1f);
        private static readonly Color ColGoldBorder = new Color(0.96f, 0.72f, 0.16f, 1f);
        private static readonly Color ColDarkInk = new Color(0.28f, 0.13f, 0.03f, 1f);
        private static readonly Color ColEmerald = new Color(0.16f, 0.68f, 0.28f, 1f);
        private static readonly Color ColSkyBlue = new Color(0.12f, 0.56f, 0.88f, 1f);
        private static readonly Color ColAmberBtn = new Color(0.90f, 0.52f, 0.10f, 1f);
        private static readonly Color ColCrimson = new Color(0.78f, 0.18f, 0.16f, 1f);
        private static readonly Color ColMutedWood = new Color(0.50f, 0.35f, 0.20f, 0.95f);

        private static Sprite _radarRingSprite;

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

            // Continuous polling check + live animations while waiting room modal is active
            if (_waitingRoomModalGo != null && _waitingRoomModalGo.activeSelf)
            {
                float t = Time.unscaledTime;

                // Live golden breathing glow on the Room Code box border
                if (_codeBoxOutline != null)
                {
                    float pulse = (Mathf.Sin(t * 3.8f) + 1f) * 0.5f;
                    _codeBoxOutline.effectColor = Color.Lerp(
                        new Color(0.86f, 0.56f, 0.10f, 0.95f),
                        new Color(1.0f, 0.92f, 0.42f, 1.0f),
                        pulse);
                }

                // Live subtle pulse on Room Code text
                if (_roomCodeDisplayText != null)
                {
                    float s = 1f + Mathf.Sin(t * 2.6f) * 0.025f;
                    _roomCodeDisplayText.rectTransform.localScale = new Vector3(s, s, 1f);
                }

                // Live pulse on Start Match button when ready!
                if (_startGameBtn != null && _startGameBtn.interactable)
                {
                    float s = 1f + Mathf.Sin(t * 4.5f) * 0.03f;
                    _startGameBtn.transform.localScale = new Vector3(s, s, 1f);
                }
                else if (_startGameBtn != null)
                {
                    _startGameBtn.transform.localScale = Vector3.one;
                }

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
                            _waitingStatusText.text = "Player 2 (Clever) connected! Ready to battle!";
                            _waitingStatusText.color = new Color(0.10f, 0.52f, 0.20f, 1f);
                        }
                    }
                    else if (_waitingStatusText != null && _waitingStatusText.text.StartsWith("Waiting for Player 2", StringComparison.OrdinalIgnoreCase))
                    {
                        // Animated live dots so player sees the room is actively listening
                        int dotCount = (Mathf.FloorToInt(t * 2.2f) % 3) + 1;
                        string dots = new string('.', dotCount);
                        _waitingStatusText.text = $"Waiting for Player 2 (Clever) to join{dots}";
                    }
                }
            }

            // Live rotating golden radar ring during Random Matchmaking
            if (_matchmakingOverlayGo != null && _matchmakingOverlayGo.activeSelf && _matchmakingRadarRing != null)
            {
                _matchmakingRadarRing.Rotate(0f, 0f, -150f * Time.unscaledDeltaTime);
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
            _createRoomModalGo = CreateModalContainer("CreateRoomModal", new Vector2(760, 480), "CREATE CUSTOM ROOM");
            Transform win = _createRoomModalGo.transform.Find("Window") ?? _createRoomModalGo.transform;

            CreateTextElement(win, "Choose your match timer:", 24, new Vector2(0, 128), ColDarkInk, FontStyles.Bold);

            // 3 Duration Option Buttons: 5 Min, 7 Min, 10 Min
            var btn5 = CreateActionButton(win, "5 MIN\n<size=17>Blitz</size>", new Vector2(-215, 22), new Vector2(190, 114), ColRichWood, () => SelectRoomDuration(5));
            var btn7 = CreateActionButton(win, "7 MIN\n<size=17>Classic</size>", new Vector2(0, 22), new Vector2(190, 114), ColEmerald, () => SelectRoomDuration(7));
            var btn10 = CreateActionButton(win, "10 MIN\n<size=17>Strategy</size>", new Vector2(215, 22), new Vector2(190, 114), ColRichWood, () => SelectRoomDuration(10));

            _duration5MinImg = btn5.GetComponent<Image>();
            _duration7MinImg = btn7.GetComponent<Image>();
            _duration10MinImg = btn10.GetComponent<Image>();

            // Confirm Create Room Button
            CreateActionButton(win, "CREATE ROOM", new Vector2(0, -120), new Vector2(360, 74), ColEmerald, OnConfirmCreateRoomClicked);

            // Close (X) Button anchored cleanly on top-right corner of the wood frame
            CreateActionButton(win, "X", new Vector2(358, 222), new Vector2(56, 56), ColCrimson, HideCreateRoomDurationModal);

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
            Color selectedColor = ColEmerald;
            Color unselectedColor = ColRichWood;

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
            _joinModalGo = CreateModalContainer("JoinRoomModal", new Vector2(740, 480), "JOIN ROOM");
            Transform win = _joinModalGo.transform.Find("Window") ?? _joinModalGo.transform;

            CreateTextElement(win, "Enter 6-character room code or paste invite link:", 23, new Vector2(0, 122), ColDarkInk, FontStyles.Bold);

            // Carved Wood Input Field
            var inputGo = new GameObject("RoomCodeInput", typeof(RectTransform), typeof(Image));
            inputGo.transform.SetParent(win, false);
            var inRect = inputGo.GetComponent<RectTransform>();
            inRect.sizeDelta = new Vector2(460, 78);
            inRect.anchoredPosition = new Vector2(-62, 26);
            inputGo.GetComponent<Image>().color = ColDarkWood;
            var inOutline = inputGo.AddComponent<Outline>();
            inOutline.effectColor = ColGoldBorder;
            inOutline.effectDistance = new Vector2(3, -3);

            var textChild = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textChild.transform.SetParent(inputGo.transform, false);
            var textRect = textChild.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(20, 0);
            textRect.offsetMax = new Vector2(-20, 0);

            _joinCodeInput = inputGo.AddComponent<TMP_InputField>();
            var tmpText = textChild.GetComponent<TextMeshProUGUI>();
            tmpText.fontSize = 36;
            tmpText.fontStyle = FontStyles.Bold;
            tmpText.alignment = TextAlignmentOptions.Center;
            tmpText.color = new Color(1f, 0.88f, 0.28f, 1f);
            _joinCodeInput.textViewport = inRect;
            _joinCodeInput.textComponent = tmpText;
            _joinCodeInput.characterLimit = 12;

            // Paste Button
            CreateActionButton(win, "PASTE", new Vector2(236, 26), new Vector2(118, 78), ColSkyBlue, OnPasteClicked);

            // Error Text
            var errGo = CreateTextElement(win, "", 21, new Vector2(0, -45), new Color(0.75f, 0.10f, 0.08f, 1f), FontStyles.Bold);
            _joinErrorText = errGo.GetComponent<TextMeshProUGUI>();

            // Join Button
            CreateActionButton(win, "CONNECT & PLAY", new Vector2(0, -120), new Vector2(360, 74), ColEmerald, OnConfirmJoinClicked);

            // Close (X) Button
            CreateActionButton(win, "X", new Vector2(348, 222), new Vector2(56, 56), ColCrimson, HideJoinRoomModal);

            _joinModalGo.SetActive(false);
        }

        private void BuildWaitingRoomModal()
        {
            _waitingRoomModalGo = CreateModalContainer("WaitingRoomModal", new Vector2(780, 560), "ROOM CREATED!");
            Transform win = _waitingRoomModalGo.transform.Find("Window") ?? _waitingRoomModalGo.transform;

            var durGo = CreateTextElement(win, "MATCH TIMER: 5 MIN", 23, new Vector2(0, 178), new Color(0.70f, 0.28f, 0.02f, 1f), FontStyles.Bold);
            _waitingDurationText = durGo.GetComponent<TextMeshProUGUI>();

            CreateTextElement(win, "Share this code with your friend to play together:", 21, new Vector2(0, 142), ColDarkInk, FontStyles.Bold);

            // Carved Mahogany Room Code Plaque with Live Glowing Gold Rim
            var codeBox = new GameObject("CodeBox", typeof(RectTransform), typeof(Image));
            codeBox.transform.SetParent(win, false);
            var cbRect = codeBox.GetComponent<RectTransform>();
            cbRect.sizeDelta = new Vector2(540, 102);
            cbRect.anchoredPosition = new Vector2(0, 62);
            codeBox.GetComponent<Image>().color = ColDarkWood;
            _codeBoxOutline = codeBox.AddComponent<Outline>();
            _codeBoxOutline.effectColor = ColGoldBorder;
            _codeBoxOutline.effectDistance = new Vector2(4, -4);

            var codeTextGo = CreateTextElement(codeBox.transform, "------", 58, Vector2.zero, new Color(1f, 0.88f, 0.20f, 1f), FontStyles.Bold);
            _roomCodeDisplayText = codeTextGo.GetComponent<TextMeshProUGUI>();
            _roomCodeDisplayText.characterSpacing = 8f;

            // Copy & Share Buttons
            CreateActionButton(win, "COPY CODE", new Vector2(-148, -32), new Vector2(252, 64), ColSkyBlue, OnCopyCodeClicked);
            CreateActionButton(win, "SHARE LINK", new Vector2(148, -32), new Vector2(252, 64), ColAmberBtn, OnShareLinkClicked);

            // Live Waiting Status Text
            var statusGo = CreateTextElement(win, "Waiting for Player 2 (Clever) to join...", 24, new Vector2(0, -100), new Color(0.12f, 0.48f, 0.18f, 1f), FontStyles.Bold);
            _waitingStatusText = statusGo.GetComponent<TextMeshProUGUI>();

            // Start Game Button
            var startBtnGo = CreateActionButton(win, "START MATCH", new Vector2(0, -172), new Vector2(390, 66), ColEmerald, OnHostStartMatchClicked);
            _startGameBtn = startBtnGo.GetComponent<Button>();
            _startGameBtnImage = startBtnGo.GetComponent<Image>();
            _startGameBtnText = startBtnGo.GetComponentInChildren<TextMeshProUGUI>();
            SetStartButtonEnabled(false);

            // Cancel Button
            CreateActionButton(win, "CANCEL ROOM", new Vector2(0, -238), new Vector2(230, 48), ColCrimson, OnCancelRoomClicked);

            _waitingRoomModalGo.SetActive(false);
        }

        private void BuildMatchmakingOverlay()
        {
            _matchmakingOverlayGo = CreateModalContainer("MatchmakingOverlay", new Vector2(760, 480), "RANDOM MATCHMAKING");
            Transform win = _matchmakingOverlayGo.transform.Find("Window") ?? _matchmakingOverlayGo.transform;

            CreateTextElement(win, "Connecting with players around the world...", 23, new Vector2(0, 128), ColDarkInk, FontStyles.Bold);

            // Live Rotating Golden Radar Ring
            var ringGo = new GameObject("RadarSpinner", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(win, false);
            _matchmakingRadarRing = ringGo.GetComponent<RectTransform>();
            _matchmakingRadarRing.sizeDelta = new Vector2(78, 78);
            _matchmakingRadarRing.anchoredPosition = new Vector2(0, 44);
            var ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = GetRadarRingSprite();
            ringImg.color = ColHeaderRibbon;

            var statusGo = CreateTextElement(win, "Searching for opponent...", 30, new Vector2(0, -32), new Color(0.12f, 0.50f, 0.20f, 1f), FontStyles.Bold);
            _matchmakingStatusText = statusGo.GetComponent<TextMeshProUGUI>();

            var oppGo = CreateTextElement(win, "", 23, new Vector2(0, -82), ColDarkInk, FontStyles.Bold);
            _matchmakingOpponentText = oppGo.GetComponent<TextMeshProUGUI>();

            CreateActionButton(win, "CANCEL SEARCH", new Vector2(0, -162), new Vector2(310, 64), ColCrimson, OnCancelMatchmakingClicked);

            _matchmakingOverlayGo.SetActive(false);
        }

        private void BuildToastBanner()
        {
            _toastBannerGo = new GameObject("ToastBanner", typeof(RectTransform), typeof(Image));
            _toastBannerGo.transform.SetParent(_canvas.transform, false);
            var rect = _toastBannerGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(680, 62);
            rect.anchoredPosition = new Vector2(0, -24);
            _toastBannerGo.GetComponent<Image>().color = ColDarkWood;

            var outline = _toastBannerGo.AddComponent<Outline>();
            outline.effectColor = ColGoldBorder;
            outline.effectDistance = new Vector2(3, -3);

            var textGo = CreateTextElement(_toastBannerGo.transform, "", 24, Vector2.zero, new Color(1f, 0.94f, 0.72f, 1f), FontStyles.Bold);
            _toastText = textGo.GetComponent<TextMeshProUGUI>();

            _toastBannerGo.SetActive(false);
        }

        private GameObject CreateModalContainer(string name, Vector2 size, string headerTitle)
        {
            // Warm dark sepia backdrop
            var bgGo = new GameObject(name + "_Backdrop", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_canvas.transform, false);
            var bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.08f, 0.04f, 0.01f, 0.72f);

            // Warm Jungle Parchment Dialog Window with Thick Carved Wood Border
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(bgGo.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = size;
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = ColParchment;

            var woodBorder = winGo.AddComponent<Outline>();
            woodBorder.effectColor = ColDarkWood;
            woodBorder.effectDistance = new Vector2(7, -7);

            // Subtle warm inner gold trim
            var innerTrim = new GameObject("InnerTrim", typeof(RectTransform), typeof(Image));
            innerTrim.transform.SetParent(winGo.transform, false);
            var trimRt = innerTrim.GetComponent<RectTransform>();
            trimRt.anchorMin = Vector2.zero;
            trimRt.anchorMax = Vector2.one;
            trimRt.offsetMin = new Vector2(10, 10);
            trimRt.offsetMax = new Vector2(-10, -10);
            var trimImg = innerTrim.GetComponent<Image>();
            trimImg.color = new Color(1f, 0.96f, 0.84f, 0.25f);
            trimImg.raycastTarget = false;

            // Jungle Header Ribbon Banner overlapping the top edge (matches DailyLoginRewardModal!)
            if (!string.IsNullOrEmpty(headerTitle))
            {
                var ribbonGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
                ribbonGo.transform.SetParent(winGo.transform, false);
                var ribRt = ribbonGo.GetComponent<RectTransform>();
                ribRt.sizeDelta = new Vector2(Mathf.Min(size.x * 0.72f, 520f), 74f);
                ribRt.anchoredPosition = new Vector2(0f, size.y * 0.5f - 8f);
                ribbonGo.GetComponent<Image>().color = ColHeaderRibbon;

                var ribOutline = ribbonGo.AddComponent<Outline>();
                ribOutline.effectColor = ColGoldBorder;
                ribOutline.effectDistance = new Vector2(3, -3);

                var titleGo = CreateTextElement(ribbonGo.transform, headerTitle, 34, Vector2.zero, Color.white, FontStyles.Bold);
                var titleTmp = titleGo.GetComponent<TextMeshProUGUI>();
                titleTmp.outlineWidth = 0.20f;
                titleTmp.outlineColor = new Color32(55, 22, 4, 255);
            }

            return bgGo;
        }

        private static Sprite GetRadarRingSprite()
        {
            if (_radarRingSprite != null) return _radarRingSprite;
            const int sz = 96;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            Color[] px = new Color[sz * sz];
            float half = sz * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx); // -PI..PI
                    float arc = (ang + Mathf.PI) / (2f * Mathf.PI); // 0..1 comet tail
                    float ring = (r >= 0.62f && r <= 0.92f) ? 1f : 0f;
                    float alpha = ring * Mathf.Pow(arc, 1.5f);
                    px[y * sz + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _radarRingSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _radarRingSprite;
        }

        private void PlayModalPopIn(GameObject modalBackdrop)
        {
            if (modalBackdrop == null) return;
            Transform win = modalBackdrop.transform.Find("Window");
            if (win != null)
            {
                StartCoroutine(ModalPopInRoutine(win));
            }
        }

        private IEnumerator ModalPopInRoutine(Transform win)
        {
            float elapsed = 0f;
            const float duration = 0.24f;
            win.localScale = Vector3.one * 0.82f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Smooth EaseOutBack elastic bounce
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                win.localScale = Vector3.one * Mathf.LerpUnclamped(0.82f, 1f, eased);
                yield return null;
            }
            win.localScale = Vector3.one;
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
            var btnOutline = btnGo.AddComponent<Outline>();
            btnOutline.effectColor = ColDarkWood;
            btnOutline.effectDistance = new Vector2(3, -3);

            var btn = btnGo.GetComponent<Button>();
            btn.onClick.AddListener(onClick);

            // Button label
            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblGo.transform.SetParent(btnGo.transform, false);
            var lrt = lblGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(8, 4);
            lrt.offsetMax = new Vector2(-8, -4);

            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 24;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.outlineWidth = 0.16f;
            tmp.outlineColor = new Color32(42, 18, 4, 255);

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
                PlayModalPopIn(_createRoomModalGo);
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
                PlayModalPopIn(_joinModalGo);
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
                        _waitingStatusText.text = "Player 2 (Clever) connected! Ready to battle!";
                        _waitingStatusText.color = new Color(0.10f, 0.52f, 0.20f, 1f);
                    }
                    else
                    {
                        _waitingStatusText.text = "Waiting for Player 2 (Clever) to join...";
                        _waitingStatusText.color = new Color(0.12f, 0.48f, 0.18f, 1f);
                    }
                }
                if (_startGameBtn != null) _startGameBtn.gameObject.SetActive(true);
                SetStartButtonEnabled(isOpponentReady);
                _waitingRoomModalGo.SetActive(true);
                PlayModalPopIn(_waitingRoomModalGo);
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
                    _waitingStatusText.color = new Color(0.10f, 0.52f, 0.20f, 1f);
                }
                if (_startGameBtn != null) _startGameBtn.gameObject.SetActive(false);
                _waitingRoomModalGo.SetActive(true);
                PlayModalPopIn(_waitingRoomModalGo);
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
                PlayModalPopIn(_matchmakingOverlayGo);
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
                _matchmakingStatusText.color = new Color(0.10f, 0.52f, 0.18f, 1f);
            }
            if (_matchmakingOpponentText != null)
            {
                _matchmakingOpponentText.text = $"Opponent: <b>{opponentName}</b> {flag}  |  <color=#147A32>{pingMs}ms</color>";
            }
        }

        public void ResetMatchmakingDetails()
        {
            if (_matchmakingStatusText != null)
            {
                _matchmakingStatusText.text = "Searching for opponent...";
                _matchmakingStatusText.color = new Color(0.12f, 0.48f, 0.18f, 1f);
            }
            if (_matchmakingOpponentText != null)
            {
                _matchmakingOpponentText.text = "";
            }
        }

        public void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message) || _toastBannerGo == null || _toastText == null) return;
            // Never expose internal backend/networking implementation details in player-facing toasts!
            if (message.IndexOf("Relay", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("UGS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("Gaming Services", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("Driver", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("anonymously", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("Signed in as", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("Firebase", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("Firestore", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }
            // Never flash "Disconnected." toast while Random Matchmaking overlay is actively launching a match!
            if (_matchmakingOverlayGo != null && _matchmakingOverlayGo.activeSelf &&
                message.IndexOf("Disconnected", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            if (_toastCoroutine != null) StopCoroutine(_toastCoroutine);
            _toastCoroutine = StartCoroutine(ToastRoutine(message));
        }

        private IEnumerator ToastRoutine(string message)
        {
            _toastText.text = message;
            _toastBannerGo.SetActive(true);
            var rt = _toastBannerGo.GetComponent<RectTransform>();
            if (rt != null)
            {
                float elapsed = 0f;
                const float slideIn = 0.22f;
                while (elapsed < slideIn)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / slideIn);
                    float ease = 1f - Mathf.Pow(1f - t, 3f);
                    rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(70f, -20f, ease));
                    yield return null;
                }
                rt.anchoredPosition = new Vector2(0f, -20f);
            }

            yield return new WaitForSecondsRealtime(3.2f);

            if (rt != null)
            {
                float elapsed = 0f;
                const float slideOut = 0.18f;
                while (elapsed < slideOut)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / slideOut);
                    rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-20f, 70f, t * t));
                    yield return null;
                }
            }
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
                // Lush Jungle Emerald when ready; warm carved muted wood when waiting
                _startGameBtnImage.color = isEnabled ? ColEmerald : ColMutedWood;
            }

            if (_startGameBtnText != null)
            {
                _startGameBtnText.text = isEnabled ? "START MATCH" : "WAITING FOR OPPONENT...";
                _startGameBtnText.color = isEnabled
                    ? Color.white
                    : new Color(0.95f, 0.88f, 0.74f, 0.85f);
            }
        }

        private void HandlePeerConnectedInWaitingRoom()
        {
            if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
            {
                if (_waitingStatusText != null)
                {
                    _waitingStatusText.text = "Player 2 (Clever) connected! Ready to battle!";
                    _waitingStatusText.color = new Color(0.10f, 0.52f, 0.18f, 1f);
                }
                SetStartButtonEnabled(true);
                ShowToast("Player 2 connected! Click START MATCH to begin.");
            }
        }

        private void HandleOpponentJoinedWaitingRoom()
        {
            if (_waitingStatusText != null)
            {
                _waitingStatusText.text = "Player 2 (Clever) connected! Ready to battle!";
                _waitingStatusText.color = new Color(0.10f, 0.52f, 0.18f, 1f);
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
                    _waitingStatusText.color = new Color(0.72f, 0.34f, 0.04f, 1f);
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
                    _waitingStatusText.color = new Color(0.75f, 0.12f, 0.10f, 1f);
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
