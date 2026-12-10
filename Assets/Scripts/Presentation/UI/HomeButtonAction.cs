using System;
using CleverVsSmart.AI;
using CleverVsSmart.Containers.SecureServices.Leaderboard;
using CleverVsSmart.Containers.SecureServices.Shop;
using CleverVsSmart.Networking;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    public enum HomeActionType
    {
        None = 0,
        OfflinePlay,
        OnlinePlay,
        OpenShop,
        OpenFreeAds,
        OpenLeaderboard,
        OpenRules,
        OpenSettings,
        OpenCredits,
        GoBackToHome,
        OpenCustomPopup,
        CloseCustomPopup,
        OnlineRandomMatch,
        OnlineCreateRoom,
        OnlineJoinRoom,
        SelectCustomRoom5Min,
        SelectCustomRoom7Min,
        SelectCustomRoom10Min,
        ConfirmCreateCustomRoom,
        ConfirmJoinCustomRoom,
        PasteJoinRoomCode,
        ToggleMusic,
        ToggleSfx
    }

    /// <summary>
    /// Universal Home Screen button mapper.
    /// Drop onto ANY 2D Sprite or UI Button and select the desired Action Type from the Inspector dropdown.
    /// Supports both your own hand-designed Canvas Popups (drag into Custom Popup Target) and built-in modals.
    /// Automatically handles BoxCollider2D, UIButtonJuice, Unity UI Button, and Physics2DRaycaster.
    /// </summary>
    public class HomeButtonAction : MonoBehaviour, IPointerClickHandler, IPointerDownHandler
    {
        [Header("Button Action")]
        [SerializeField] private HomeActionType actionType = HomeActionType.None;

        [Header("Custom Hand-Designed Popup (Optional)")]
        [Tooltip("Drag your own designed Popup Panel or Canvas here. When assigned, clicking this button opens (or closes) YOUR popup directly instead of the default code modal!")]
        [SerializeField] private GameObject customPopupTarget;
        [Tooltip("Play a smooth spring pop-in animation when opening your custom popup.")]
        [SerializeField] private bool animatePopupOpen = true;

        [Header("Button Click Sound (SFX)")]
        [Tooltip("Play button click SFX when pressed (controlled by Settings -> SOUND SFX ON/OFF).")]
        [SerializeField] private bool playClickSound = true;
        [Tooltip("Optional custom sound for this button. Leave empty to automatically use your default button sound from Assets/GameSounds/.")]
        [SerializeField] private AudioClip customClickSfx;

        [Header("Scene Transition (for Offline / Online / Back)")]
        [SerializeField] private SceneTransitionType transitionStyle = SceneTransitionType.CurtainSplit;
        [Range(0.15f, 0.8f)]
        [SerializeField] private float transitionDuration = 0.32f;
        [Tooltip("Pick the curtain / transition background color in the Inspector.")]
        [SerializeField] private Color transitionBackgroundColor = new Color(0.36f, 0.20f, 0.09f, 1f);
        [Tooltip("Pick the curtain / transition border trim color in the Inspector.")]
        [SerializeField] private Color transitionBorderColor = new Color(1f, 0.78f, 0.22f, 1f);

        private static GameObject _currentlyOpenPopup;
        private static int _selectedCustomRoomDurationSeconds = 0; // 0 = nothing selected yet (player must choose 5, 7, or 10 min)
        private static readonly System.Collections.Generic.List<HomeButtonAction> _activeTimerChoiceButtons =
            new System.Collections.Generic.List<HomeButtonAction>();
        private static readonly System.Collections.Generic.List<HomeButtonAction> _activeConfirmCreateButtons =
            new System.Collections.Generic.List<HomeButtonAction>();
        private static TMPro.TMP_InputField _activeJoinCodeInput;
        private static TMPro.TextMeshProUGUI _activeJoinStatusText;
        private static bool _isJoiningRoomInFlight = false;

        private float _lastTriggerTime = -1f;
        private float _lastPointerDownSfxTime = -1f;
        private bool _wiredToJuiceOrButton = false;
        private bool _isWorldSpriteButton = false;
        private Vector3 _baseLocalScale = Vector3.one;
        private bool _capturedBaseScale = false;

        private Vector3 GetBaseLocalScale()
        {
            if (!_capturedBaseScale)
            {
                _baseLocalScale = transform.localScale;
                _capturedBaseScale = true;
            }
            return _baseLocalScale;
        }

        private void Awake()
        {
            GetBaseLocalScale();
        }

        private void Start()
        {
            // 1. Ensure 2D Sprite buttons have a BoxCollider2D + Physics2DRaycaster on Main Camera
            if (GetComponent<SpriteRenderer>() != null)
            {
                _isWorldSpriteButton = true;
                if (GetComponent<Collider2D>() == null)
                {
                    gameObject.AddComponent<BoxCollider2D>();
                }

                var cam = Camera.main;
                if (cam != null && cam.GetComponent<Physics2DRaycaster>() == null)
                {
                    cam.gameObject.AddComponent<Physics2DRaycaster>();
                }
            }

            // 2. Auto-hook into UIButtonJuice if present (runs in Start after Awake to guarantee zero collision)
            var juice = GetComponent<UIButtonJuice>();
            if (juice != null)
            {
                if (juice.onClick == null) juice.onClick = new UnityEngine.Events.UnityEvent();
                juice.onClick.RemoveAllListeners();
                juice.onClick.AddListener(ExecuteAction);
                _wiredToJuiceOrButton = true;
            }

            // 3. Auto-hook into Unity UI Button if present
            var uiBtn = GetComponent<Button>();
            if (uiBtn != null)
            {
                uiBtn.onClick.RemoveAllListeners();
                uiBtn.onClick.AddListener(ExecuteAction);
                _wiredToJuiceOrButton = true;
            }

            // 4. Register Custom Room timer choice & confirm buttons so their highlight updates together
            if (IsCustomRoomTimerChoiceAction(actionType))
            {
                if (!_activeTimerChoiceButtons.Contains(this))
                {
                    _activeTimerChoiceButtons.Add(this);
                }
                RefreshTimerChoiceHighlights();
            }
            else if (actionType == HomeActionType.ConfirmCreateCustomRoom)
            {
                if (!_activeConfirmCreateButtons.Contains(this))
                {
                    _activeConfirmCreateButtons.Add(this);
                }
                RefreshTimerChoiceHighlights();
            }
            else if (actionType == HomeActionType.ToggleMusic || actionType == HomeActionType.ToggleSfx)
            {
                RefreshAudioToggleVisual();
            }
        }

        private void OnDestroy()
        {
            _activeTimerChoiceButtons.Remove(this);
            _activeConfirmCreateButtons.Remove(this);
        }

        private static bool IsCustomRoomTimerChoiceAction(HomeActionType type)
        {
            return type == HomeActionType.SelectCustomRoom5Min ||
                   type == HomeActionType.SelectCustomRoom7Min ||
                   type == HomeActionType.SelectCustomRoom10Min;
        }

        private static int GetDurationSecondsForAction(HomeActionType type)
        {
            switch (type)
            {
                case HomeActionType.SelectCustomRoom5Min: return 300;
                case HomeActionType.SelectCustomRoom10Min: return 600;
                default: return 420;
            }
        }

        private bool IsBlockedByOpenPopup()
        {
            // UI buttons inside a popup (like CloseCustomPopup 'X') are never blocked
            if (actionType == HomeActionType.CloseCustomPopup || !_isWorldSpriteButton)
            {
                return false;
            }

            // Block background 2D sprite buttons whenever any modal or OfflineConnectionGuard is open
            if (LeaveMatchConfirmModal.IsOpen || DailyLoginRewardModal.IsOpen || OfflineConnectionGuard.IsOpen)
            {
                return true;
            }
            if (_currentlyOpenPopup != null && _currentlyOpenPopup.activeInHierarchy)
            {
                return true;
            }

            return false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (IsBlockedByOpenPopup()) return;
            // Fire button SFX immediately on finger/mouse press so it syncs 100% with the squish animation!
            if (playClickSound && actionType != HomeActionType.ToggleSfx)
            {
                _lastPointerDownSfxTime = Time.unscaledTime;
                EnsureAudioManagerExists();
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayButtonClick(customClickSfx);
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (IsBlockedByOpenPopup()) return;
            if (!_wiredToJuiceOrButton)
            {
                ExecuteAction();
            }
        }

        private void OnMouseDown()
        {
            if (IsBlockedByOpenPopup()) return;
            if (!_wiredToJuiceOrButton)
            {
                ExecuteAction();
            }
        }

        public void ExecuteAction()
        {
            if (IsBlockedByOpenPopup()) return;

            // Debounce to prevent accidental double-taps
            if (Time.unscaledTime - _lastTriggerTime < 0.25f) return;
            _lastTriggerTime = Time.unscaledTime;

            // Play button click SFX if not already played on OnPointerDown (e.g. triggered via keyboard/script)
            if (playClickSound && actionType != HomeActionType.ToggleSfx && (Time.unscaledTime - _lastPointerDownSfxTime > 0.35f))
            {
                EnsureAudioManagerExists();
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayButtonClick(customClickSfx);
            }

            Debug.Log($"[HomeButtonAction] '{gameObject.name}' triggered -> {actionType}");

            switch (actionType)
            {
                case HomeActionType.OfflinePlay:
                    CleverBotEngine.IsBotMatch = false;
                    GameManager.IsOnlineMatch = false;
                    GameManager.SelectedMatchDurationSeconds = 300f;
                    if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
                    if (LobbyManager.Instance != null) LobbyManager.Instance.LeaveOrDeleteLobby();
                    SceneTransitionManager.LoadScene("MainGameesceeen", transitionStyle, transitionDuration, transitionBackgroundColor, transitionBorderColor);
                    break;

                case HomeActionType.OnlinePlay:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Online Mode")) break;
                    CleverBotEngine.IsBotMatch = false;
                    GameManager.IsOnlineMatch = true;
                    SceneTransitionManager.LoadScene("Online_Sceen", transitionStyle, transitionDuration, transitionBackgroundColor, transitionBorderColor);
                    break;

                case HomeActionType.GoBackToHome:
                    string activeScene = SceneManager.GetActiveScene().name;
                    bool isInGameScene = (activeScene == "MainGameesceeen" || activeScene == "MainGameScene");
                    bool isMatchAlreadyOver = GameManager.Instance != null &&
                                              GameManager.Instance.StateMachine?.CurrentState is CleverVsSmart.Core.StateMachine.MatchOverState;

                    if (isInGameScene && !isMatchAlreadyOver)
                    {
                        bool isOnlineActive = GameManager.IsOnlineMatch ||
                                              (ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected);
                        LeaveMatchConfirmModal.ShowConfirm(isOnlineActive, () => PerformLeaveToHome(isOnlineActive));
                    }
                    else
                    {
                        PerformLeaveToHome(false);
                    }
                    break;

                case HomeActionType.OpenCustomPopup:
                    OpenCustomPopup();
                    break;

                case HomeActionType.CloseCustomPopup:
                    if (customPopupTarget != null)
                    {
                        var parentCanvas = customPopupTarget.GetComponentInParent<Canvas>(true);
                        if (parentCanvas != null)
                        {
                            var dim = parentCanvas.transform.Find("__AutoEdgeDim");
                            if (dim != null) dim.gameObject.SetActive(false);
                        }
                        customPopupTarget.SetActive(false);
                        if (_currentlyOpenPopup == customPopupTarget)
                        {
                            _currentlyOpenPopup = null;
                        }
                    }
                    break;

                case HomeActionType.OpenShop:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Shop")) break;
                    if (TryOpenCustomPopup()) break;
                    var shop = CoinShopModal.Instance ?? FindFirstObjectByType<CoinShopModal>();
                    if (shop == null) shop = new GameObject("[CoinShopModal]").AddComponent<CoinShopModal>();
                    shop.Show();
                    break;

                case HomeActionType.OpenFreeAds:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Free Rewards")) break;
                    if (TryOpenCustomPopup()) break;
                    var freeAds = FreeAdsModal.Instance ?? FindFirstObjectByType<FreeAdsModal>();
                    if (freeAds == null) freeAds = new GameObject("[FreeAdsModal]").AddComponent<FreeAdsModal>();
                    freeAds.Show();
                    break;

                case HomeActionType.OpenLeaderboard:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Leaderboard")) break;
                    if (TryOpenCustomPopup()) break;
                    var lb = LeaderboardModal.Instance ?? FindFirstObjectByType<LeaderboardModal>();
                    if (lb == null) lb = new GameObject("[LeaderboardModal]").AddComponent<LeaderboardModal>();
                    lb.Show();
                    break;

                case HomeActionType.OpenRules:
                    if (TryOpenCustomPopup()) break;
                    var rules = GameRulesModal.Instance ?? FindFirstObjectByType<GameRulesModal>();
                    if (rules == null) rules = new GameObject("[GameRulesModal]").AddComponent<GameRulesModal>();
                    rules.Show();
                    break;

                case HomeActionType.OpenSettings:
                    if (TryOpenCustomPopup()) break;
                    var settings = SettingsModal.Instance ?? FindFirstObjectByType<SettingsModal>();
                    if (settings == null) settings = new GameObject("[SettingsModal]").AddComponent<SettingsModal>();
                    settings.Show();
                    break;

                case HomeActionType.OpenCredits:
                    if (TryOpenCustomPopup()) break;
                    var credits = CreditsModal.Instance ?? FindFirstObjectByType<CreditsModal>();
                    if (credits == null) credits = new GameObject("[CreditsModal]").AddComponent<CreditsModal>();
                    credits.Show();
                    break;

                case HomeActionType.OnlineRandomMatch:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Random Match")) break;
                    ExecuteOnlineRandomMatch();
                    break;

                case HomeActionType.OnlineCreateRoom:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Create Room")) break;
                    ExecuteOnlineCreateRoom();
                    break;

                case HomeActionType.OnlineJoinRoom:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Join Room")) break;
                    ExecuteOnlineJoinRoom();
                    break;

                case HomeActionType.SelectCustomRoom5Min:
                    SelectCustomRoomDuration(300);
                    break;

                case HomeActionType.SelectCustomRoom7Min:
                    SelectCustomRoomDuration(420);
                    break;

                case HomeActionType.SelectCustomRoom10Min:
                    SelectCustomRoomDuration(600);
                    break;

                case HomeActionType.ConfirmCreateCustomRoom:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Create Room")) break;
                    ExecuteConfirmCreateCustomRoom();
                    break;

                case HomeActionType.ConfirmJoinCustomRoom:
                    if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Join Room")) break;
                    ExecuteConfirmJoinCustomRoom();
                    break;

                case HomeActionType.PasteJoinRoomCode:
                    ExecutePasteJoinRoomCode();
                    break;

                case HomeActionType.ToggleMusic:
                    EnsureAudioManagerExists();
                    CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.ToggleMusic();
                    RefreshAudioToggleVisual();
                    break;

                case HomeActionType.ToggleSfx:
                    EnsureAudioManagerExists();
                    CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.ToggleSfx();
                    // Play a crisp confirmation click if SFX was just turned ON
                    if (playClickSound && CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance != null &&
                        CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance.IsSfxEnabled)
                    {
                        CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance.PlayButtonClick(customClickSfx);
                    }
                    RefreshAudioToggleVisual();
                    break;
            }
        }

        private static void EnsureAudioManagerExists()
        {
            if (CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance == null)
            {
                var go = new GameObject("[AudioManager]");
                go.AddComponent<CleverVsSmart.Containers.SecureServices.Audio.AudioManager>();
            }
        }

        private void RefreshAudioToggleVisual()
        {
            var mgr = CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance;
            bool isOn = actionType == HomeActionType.ToggleMusic
                ? (mgr == null || mgr.IsMusicEnabled)
                : (mgr == null || mgr.IsSfxEnabled);

            var img = GetComponent<Image>();
            if (img != null) img.color = isOn ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);

            var sr = GetComponent<SpriteRenderer>();
            if (sr != null) sr.color = isOn ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);

            var label = GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
            if (label != null)
            {
                string prefix = actionType == HomeActionType.ToggleMusic ? "MUSIC: " : "SFX: ";
                if (label.text.ToUpperInvariant().Contains("ON") || label.text.ToUpperInvariant().Contains("OFF"))
                {
                    label.text = isOn ? $"{prefix}ON" : $"{prefix}OFF";
                }
            }
        }

        private void PerformLeaveToHome(bool sendOnlineForfeit)
        {
            if (sendOnlineForfeit && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.SendIntentionalForfeit();
            }

            CleverBotEngine.IsBotMatch = false;
            GameManager.IsOnlineMatch = false;
            GameManager.SelectedMatchDurationSeconds = 300f;
            if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
            if (LobbyManager.Instance != null) LobbyManager.Instance.LeaveOrDeleteLobby();
            SceneTransitionManager.LoadScene("HomeSceen", SceneTransitionType.BlindsWave, transitionDuration, transitionBackgroundColor, transitionBorderColor);
        }

        private void EnsureOnlineNetworkingReady()
        {
            MultiplayerRoomModals.EnsureNetworkServicesExist();
            if (MultiplayerRoomModals.Instance == null && FindFirstObjectByType<MultiplayerRoomModals>() == null)
            {
                var modalGo = new GameObject("[MultiplayerModals]");
                modalGo.AddComponent<MultiplayerRoomModals>();
            }
        }

        private bool CheckMinimumCoinsForOnline()
        {
            var econ = CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance;
            if (econ != null && econ.IsWalletLoaded && !econ.HasMinimumCoinsForMatch())
            {
                MultiplayerRoomModals.Instance?.ShowToast($"Need at least {CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.MinimumBidCoins} coins to play online!");
                return false;
            }
            return true;
        }

        private void ExecuteOnlineRandomMatch()
        {
            EnsureOnlineNetworkingReady();
            if (!CheckMinimumCoinsForOnline()) return;
            GameManager.SelectedMatchDurationSeconds = 300f;
            if (MatchmakingCoordinator.Instance != null)
            {
                MatchmakingCoordinator.Instance.StartRandomMatchmaking();
            }
            else
            {
                var coordGo = new GameObject("[MatchmakingCoordinator]");
                var coord = coordGo.AddComponent<MatchmakingCoordinator>();
                coord.StartRandomMatchmaking();
            }
        }

        private void ExecuteOnlineJoinRoom()
        {
            EnsureOnlineNetworkingReady();
            if (!CheckMinimumCoinsForOnline()) return;
            GameManager.IsOnlineMatch = true;

            if (customPopupTarget == null)
            {
                customPopupTarget = FindSceneObjectByNameInactive("joinroom");
            }
            if (customPopupTarget != null)
            {
                OpenCustomPopup();
                EnsureJoinRoomPopupWired(customPopupTarget);
                return;
            }

            MultiplayerRoomModals.Instance?.ShowJoinRoomModal();
        }

        private void ExecuteOnlineCreateRoom()
        {
            EnsureOnlineNetworkingReady();
            if (!CheckMinimumCoinsForOnline()) return;
            GameManager.IsOnlineMatch = true;

            // Auto-locate the hand-designed 'customroomtimer' popup in Online_Sceen even if not dragged in Inspector
            if (customPopupTarget == null)
            {
                customPopupTarget = FindSceneObjectByNameInactive("customroomtimer");
            }

            if (customPopupTarget != null)
            {
                _selectedCustomRoomDurationSeconds = 0; // Require player to pick 5, 7, or 10 MIN
                OpenCustomPopup();
                EnsureCustomRoomTimerPopupWired(customPopupTarget);
                RefreshTimerChoiceHighlights();
                return;
            }

            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowCreateRoomDurationModal(CreateRoomWithDuration);
            }
            else
            {
                CreateRoomWithDuration(300);
            }
        }

        private void SelectCustomRoomDuration(int durationSeconds)
        {
            _selectedCustomRoomDurationSeconds = durationSeconds;
            GameManager.SelectedMatchDurationSeconds = durationSeconds;
            RefreshTimerChoiceHighlights();

            // Juicy spring pop animation on the selected timer button
            StopCoroutine(nameof(TimerSelectPopRoutine));
            StartCoroutine(TimerSelectPopRoutine(transform));

            Debug.Log($"[HomeButtonAction] Selected Custom Room duration: {durationSeconds / 60} MIN ({durationSeconds}s)");
        }

        private void ExecuteConfirmCreateCustomRoom()
        {
            EnsureOnlineNetworkingReady();
            GameManager.IsOnlineMatch = true;

            // Require an explicit 5 / 7 / 10 MIN selection before creating the room!
            if (_selectedCustomRoomDurationSeconds <= 0)
            {
                MultiplayerRoomModals.Instance?.ShowToast("Please select 5 MIN, 7 MIN, or 10 MIN first!");
                StartCoroutine(AttentionShakeConfirmAndTimersRoutine());
                return;
            }

            // Close the custom room timer popup cleanly before launching Relay + Waiting Room
            GameObject popupToClose = customPopupTarget != null ? customPopupTarget : _currentlyOpenPopup;
            if (popupToClose == null)
            {
                var canvas = GetComponentInParent<Canvas>(true);
                if (canvas != null) popupToClose = canvas.gameObject;
            }
            ClosePopupObject(popupToClose);

            CreateRoomWithDuration(_selectedCustomRoomDurationSeconds);
        }

        private System.Collections.IEnumerator TimerSelectPopRoutine(Transform target)
        {
            if (target == null) yield break;
            Vector3 baseScale = GetBaseLocalScale();
            float elapsed = 0f;
            float duration = 0.24f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Crisp elastic overshoot pop relative to the button's exact designer scale!
                float mult = t < 0.45f
                    ? Mathf.Lerp(0.92f, 1.15f, t / 0.45f)
                    : Mathf.Lerp(1.15f, 1.08f, (t - 0.45f) / 0.55f);
                target.localScale = new Vector3(baseScale.x * mult, baseScale.y * mult, baseScale.z);
                yield return null;
            }
            target.localScale = new Vector3(baseScale.x * 1.08f, baseScale.y * 1.08f, baseScale.z);
        }

        private System.Collections.IEnumerator AttentionShakeConfirmAndTimersRoutine()
        {
            // Briefly flash all 3 timer outlines golden-orange and gently wiggle them so player knows to pick one
            var glows = new System.Collections.Generic.List<GameObject>();
            foreach (var btn in _activeTimerChoiceButtons)
            {
                if (btn == null || !btn.gameObject.activeInHierarchy) continue;
                var glow = btn.transform.Find("__TimerSelectionGlow");
                if (glow != null)
                {
                    glow.gameObject.SetActive(true);
                    glows.Add(glow.gameObject);
                }
            }

            float elapsed = 0f;
            float duration = 0.36f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float pulse = 1f + Mathf.Sin(elapsed * 28f) * 0.06f;
                foreach (var btn in _activeTimerChoiceButtons)
                {
                    if (btn != null && btn.gameObject.activeInHierarchy)
                    {
                        Vector3 bs = btn.GetBaseLocalScale();
                        btn.transform.localScale = new Vector3(bs.x * pulse, bs.y * pulse, bs.z);
                    }
                }
                yield return null;
            }

            foreach (var btn in _activeTimerChoiceButtons)
            {
                if (btn != null) btn.transform.localScale = btn.GetBaseLocalScale();
            }
            // Hide temporary flash if still unselected
            if (_selectedCustomRoomDurationSeconds <= 0)
            {
                foreach (var g in glows)
                {
                    if (g != null) g.SetActive(false);
                }
            }
        }

        private static void ClosePopupObject(GameObject target)
        {
            if (target == null) return;
            var parentCanvas = target.GetComponentInParent<Canvas>(true);
            if (parentCanvas != null)
            {
                var dim = parentCanvas.transform.Find("__AutoEdgeDim");
                if (dim != null) dim.gameObject.SetActive(false);
            }
            target.SetActive(false);
            if (_currentlyOpenPopup == target)
            {
                _currentlyOpenPopup = null;
            }
        }

        private static GameObject FindSceneObjectByNameInactive(string targetName)
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (string.Equals(root.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                    return root;
                var child = FindChildRecursive(root.transform, targetName);
                if (child != null) return child.gameObject;
            }
            return null;
        }

        /// <summary>
        /// Ensures the hand-designed 'customroomtimer' popup has clickable 5 MIN, 7 MIN, 10 MIN, CREATE ROOM, and Close (X) buttons.
        /// If you already added your own child buttons with HomeButtonAction in the Inspector, this yields to them automatically!
        /// </summary>
        private static void EnsureCustomRoomTimerPopupWired(GameObject popupRoot)
        {
            if (popupRoot == null) return;

            var existingActions = popupRoot.GetComponentsInChildren<HomeButtonAction>(true);
            bool hasTimerButtons = false;
            bool hasConfirmButton = false;
            foreach (var act in existingActions)
            {
                if (IsCustomRoomTimerChoiceAction(act.actionType)) hasTimerButtons = true;
                if (act.actionType == HomeActionType.ConfirmCreateCustomRoom) hasConfirmButton = true;
            }

            if (hasTimerButtons && hasConfirmButton)
            {
                RefreshTimerChoiceHighlights();
                return;
            }

            Transform frame = FindChildRecursive(popupRoot.transform, "Frame") ?? popupRoot.transform;

            if (!hasTimerButtons)
            {
                // 5 MIN Blitz (Top-Left card on Frame)
                CreatePopupHotspotButton(frame, "__AutoBtn_5Min",
                    new Vector2(0.11f, 0.47f), new Vector2(0.47f, 0.74f),
                    HomeActionType.SelectCustomRoom5Min, popupRoot, withHighlightFrame: true);

                // 7 MIN Classic (Top-Right card on Frame)
                CreatePopupHotspotButton(frame, "__AutoBtn_7Min",
                    new Vector2(0.53f, 0.47f), new Vector2(0.89f, 0.74f),
                    HomeActionType.SelectCustomRoom7Min, popupRoot, withHighlightFrame: true);

                // 10 MIN Strategy (Bottom-Center card on Frame)
                CreatePopupHotspotButton(frame, "__AutoBtn_10Min",
                    new Vector2(0.32f, 0.21f), new Vector2(0.68f, 0.44f),
                    HomeActionType.SelectCustomRoom10Min, popupRoot, withHighlightFrame: true);
            }

            if (!hasConfirmButton)
            {
                // CREATE ROOM green button (Bottom edge of Frame)
                CreatePopupHotspotButton(frame, "__AutoBtn_CreateRoom",
                    new Vector2(0.22f, 0.01f), new Vector2(0.78f, 0.17f),
                    HomeActionType.ConfirmCreateCustomRoom, popupRoot, withHighlightFrame: false);
            }

            // Add a clean Close 'X' button in top-right corner if none exists
            bool hasCloseBtn = false;
            foreach (var act in popupRoot.GetComponentsInChildren<HomeButtonAction>(true))
            {
                if (act.actionType == HomeActionType.CloseCustomPopup) { hasCloseBtn = true; break; }
            }
            if (!hasCloseBtn && frame.Find("__AutoBtn_CloseX") == null)
            {
                var closeGo = new GameObject("__AutoBtn_CloseX", typeof(RectTransform), typeof(Image), typeof(Button));
                closeGo.transform.SetParent(frame, false);
                var rt = closeGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.88f, 0.85f);
                rt.anchorMax = new Vector2(0.99f, 0.98f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                var img = closeGo.GetComponent<Image>();
                img.color = new Color(0.82f, 0.18f, 0.14f, 0.95f);

                var outline = closeGo.AddComponent<Outline>();
                outline.effectColor = new Color(0.28f, 0.06f, 0.03f, 1f);
                outline.effectDistance = new Vector2(2f, -2f);

                var xTxtGo = new GameObject("Label", typeof(RectTransform));
                xTxtGo.transform.SetParent(closeGo.transform, false);
                var xRt = xTxtGo.GetComponent<RectTransform>();
                xRt.anchorMin = Vector2.zero;
                xRt.anchorMax = Vector2.one;
                xRt.offsetMin = Vector2.zero;
                xRt.offsetMax = Vector2.zero;
                var tmp = xTxtGo.AddComponent<TMPro.TextMeshProUGUI>();
                tmp.text = "X";
                tmp.fontSize = 26f;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 14f;
                tmp.fontSizeMax = 28f;
                tmp.fontStyle = TMPro.FontStyles.Bold;
                tmp.color = Color.white;
                tmp.alignment = TMPro.TextAlignmentOptions.Center;
                tmp.raycastTarget = false;

                var action = closeGo.AddComponent<HomeButtonAction>();
                action.actionType = HomeActionType.CloseCustomPopup;
                action.customPopupTarget = popupRoot;
            }
        }

        private static void CreatePopupHotspotButton(
            Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            HomeActionType type, GameObject popupRoot, bool withHighlightFrame)
        {
            if (parent.Find(name) != null) return;

            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.001f); // Invisible raycast hit target
            img.raycastTarget = true;

            if (withHighlightFrame)
            {
                var glowGo = new GameObject("__TimerSelectionGlow", typeof(RectTransform), typeof(Image));
                glowGo.transform.SetParent(go.transform, false);
                var gRt = glowGo.GetComponent<RectTransform>();
                gRt.anchorMin = Vector2.zero;
                gRt.anchorMax = Vector2.one;
                gRt.offsetMin = Vector2.zero;
                gRt.offsetMax = Vector2.zero;

                var gImg = glowGo.GetComponent<Image>();
                gImg.color = new Color(0.55f, 1f, 0.25f, 0.26f);
                gImg.raycastTarget = false;

                glowGo.SetActive(false);
            }

            var action = go.AddComponent<HomeButtonAction>();
            action.actionType = type;
            action.customPopupTarget = popupRoot;
        }

        private static void RefreshTimerChoiceHighlights()
        {
            bool anySelected = _selectedCustomRoomDurationSeconds > 0;

            for (int i = _activeTimerChoiceButtons.Count - 1; i >= 0; i--)
            {
                var btn = _activeTimerChoiceButtons[i];
                if (btn == null)
                {
                    _activeTimerChoiceButtons.RemoveAt(i);
                    continue;
                }

                bool isSelected = anySelected &&
                                  GetDurationSecondsForAction(btn.actionType) == _selectedCustomRoomDurationSeconds;
                Vector3 baseScale = btn.GetBaseLocalScale();

                // Remove any legacy outline or badge overlays
                var legacyOutline = btn.GetComponent<Outline>();
                if (legacyOutline != null) legacyOutline.enabled = false;
                var oldVisual = btn.transform.Find("__CustomSelVisual");
                if (oldVisual != null) oldVisual.gameObject.SetActive(false);

                // Toggle subtle tint overlay if using auto-hotspot mode
                var glow = btn.transform.Find("__TimerSelectionGlow");
                if (glow != null)
                {
                    glow.gameObject.SetActive(isSelected);
                    float mult = isSelected ? 1.07f : (anySelected ? 0.95f : 1.0f);
                    btn.transform.localScale = new Vector3(baseScale.x * mult, baseScale.y * mult, baseScale.z);
                }
                else
                {
                    // Clean background color highlight + gentle scale pop only (no 'SELECTED' text or border boxes)
                    float mult = isSelected ? 1.07f : (anySelected ? 0.95f : 1.0f);
                    btn.transform.localScale = new Vector3(baseScale.x * mult, baseScale.y * mult, baseScale.z);

                    var img = btn.GetComponent<Image>();
                    if (img != null && img.color.a > 0.05f)
                    {
                        if (!anySelected)
                            img.color = Color.white;
                        else if (isSelected)
                            img.color = new Color(0.85f, 1.0f, 0.72f, 1f); // Fresh bright green-gold highlight
                        else
                            img.color = new Color(0.55f, 0.55f, 0.55f, 1f); // Softly dimmed unselected
                    }
                }
            }
        }

        private async void CreateRoomWithDuration(int durationSeconds)
        {
            GameManager.SelectedMatchDurationSeconds = durationSeconds;
            int mins = Mathf.RoundToInt(durationSeconds / 60f);
            MultiplayerRoomModals.Instance?.ShowToast($"Creating {mins}-min room...");

            if (ConnectionManager.Instance == null || LobbyManager.Instance == null)
            {
                Debug.LogError("[HomeButtonAction] Networking managers not initialized!");
                return;
            }

            string relayCode = await ConnectionManager.Instance.StartHostWithRelay();
            if (string.IsNullOrEmpty(relayCode))
            {
                MultiplayerRoomModals.Instance?.ShowToast("Failed to create Relay host.");
                return;
            }

            string lobbyCode = await LobbyManager.Instance.CreateLobby(relayCode, isPrivate: true, matchDurationSeconds: durationSeconds);
            string roomCode = !string.IsNullOrEmpty(lobbyCode) ? lobbyCode : relayCode;
            MultiplayerRoomModals.Instance?.ShowWaitingRoomModal(roomCode);
        }

        private bool TryOpenCustomPopup()
        {
            if (customPopupTarget == null) return false;
            OpenCustomPopup();
            return true;
        }

        /// <summary>
        /// Automatically wires the MUSIC ON/OFF (left top pill) and SOUND SFX ON/OFF (right top pill)
        /// inside your custom 'settings' popup so tapping them toggles AudioManager live!
        /// </summary>
        private static void EnsureSettingsPopupWired(GameObject popupRoot)
        {
            if (popupRoot == null) return;

            bool hasMusicAction = false;
            bool hasSfxAction = false;
            foreach (var a in popupRoot.GetComponentsInChildren<HomeButtonAction>(true))
            {
                if (a.actionType == HomeActionType.ToggleMusic) { hasMusicAction = true; a.RefreshAudioToggleVisual(); }
                if (a.actionType == HomeActionType.ToggleSfx) { hasSfxAction = true; a.RefreshAudioToggleVisual(); }
            }
            if (hasMusicAction && hasSfxAction) return;

            Transform border = FindChildRecursive(popupRoot.transform, "Border") ?? popupRoot.transform;

            // Find the two top-row audio pills (MUSIC on left x < 0, SOUND SFX on right x > 0, both around y = 18..32)
            RectTransform musicPill = null;
            RectTransform sfxPill = null;

            for (int i = 0; i < border.childCount; i++)
            {
                var child = border.GetChild(i);
                var rt = child.GetComponent<RectTransform>();
                if (rt == null) continue;

                string lower = child.name.ToLowerInvariant();
                if (lower.Contains("music")) { musicPill = rt; continue; }
                if (lower.Contains("sfx") || lower.Contains("sound")) { sfxPill = rt; continue; }

                // Fallback positional match inside Border (top audio row: y between 16 and 34, width ~0.25..0.50)
                if (rt.anchoredPosition.y >= 16f && rt.anchoredPosition.y <= 34f && Mathf.Abs(rt.anchoredPosition.x) >= 6f)
                {
                    if (rt.anchoredPosition.x < 0f && musicPill == null) musicPill = rt;
                    else if (rt.anchoredPosition.x > 0f && sfxPill == null) sfxPill = rt;
                }
            }

            if (!hasMusicAction && musicPill != null)
            {
                var act = musicPill.GetComponent<HomeButtonAction>() ?? musicPill.gameObject.AddComponent<HomeButtonAction>();
                act.actionType = HomeActionType.ToggleMusic;
                act.customPopupTarget = popupRoot;
                if (musicPill.GetComponent<UIButtonJuice>() == null && musicPill.GetComponent<Button>() == null)
                {
                    musicPill.gameObject.AddComponent<Button>();
                }
                act.RefreshAudioToggleVisual();
                Debug.Log($"[HomeButtonAction] Auto-wired MUSIC toggle on '{musicPill.name}' inside '{popupRoot.name}'.");
            }

            if (!hasSfxAction && sfxPill != null)
            {
                var act = sfxPill.GetComponent<HomeButtonAction>() ?? sfxPill.gameObject.AddComponent<HomeButtonAction>();
                act.actionType = HomeActionType.ToggleSfx;
                act.customPopupTarget = popupRoot;
                if (sfxPill.GetComponent<UIButtonJuice>() == null && sfxPill.GetComponent<Button>() == null)
                {
                    sfxPill.gameObject.AddComponent<Button>();
                }
                act.RefreshAudioToggleVisual();
                Debug.Log($"[HomeButtonAction] Auto-wired SFX toggle on '{sfxPill.name}' inside '{popupRoot.name}'.");
            }
        }

        public static bool TryOpenCustomJoinRoomPopup()
        {
            var popup = FindSceneObjectByNameInactive("joinroom");
            if (popup == null) return false;

            if (_currentlyOpenPopup != null && _currentlyOpenPopup != popup && _currentlyOpenPopup.activeInHierarchy)
            {
                ClosePopupObject(_currentlyOpenPopup);
            }
            _currentlyOpenPopup = popup;

            Transform p = popup.transform;
            while (p != null)
            {
                if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
                p = p.parent;
            }
            var canvas = popup.GetComponentInParent<Canvas>(true);
            if (canvas != null) canvas.enabled = true;
            var raycaster = popup.GetComponentInParent<GraphicRaycaster>(true);
            if (raycaster != null) raycaster.enabled = true;
            if (popup.GetComponent<Canvas>() != null && popup.transform.childCount > 0)
            {
                popup.transform.GetChild(0).gameObject.SetActive(true);
            }

            FitPopupToAnyScreen(popup);
            EnsureJoinRoomPopupWired(popup);
            return true;
        }

        private static Transform FindChildContainsRecursive(Transform parent, string partialNameLower)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name.ToLowerInvariant().Contains(partialNameLower)) return child;
                var nested = FindChildContainsRecursive(child, partialNameLower);
                if (nested != null) return nested;
            }
            return null;
        }

        /// <summary>
        /// Automatically wires your hand-designed 'joinroom' popup:
        /// - Locates the actual dark brown input pill ('Boxes' / lower bar under 'Room Code')
        /// - Creates an UNSCALED overlay container on the root Canvas matched to the pill's exact world corners
        ///   so the text and PASTE button are 100% crisp and NEVER stretched or squished!
        /// - Links 'CONNECT TO PLAY' ('10min') and the red 'X' ('cross') via HomeButtonAction!
        /// </summary>
        private static void EnsureJoinRoomPopupWired(GameObject popupRoot)
        {
            if (popupRoot == null) return;

            Canvas rootCanvas = popupRoot.GetComponentInParent<Canvas>(true);
            RectTransform canvasRt = rootCanvas != null ? rootCanvas.GetComponent<RectTransform>() : popupRoot.GetComponent<RectTransform>();

            // Clean up any old squished children from previous version
            Transform oldRoomCo = FindChildContainsRecursive(popupRoot.transform, "roomco");
            if (oldRoomCo != null)
            {
                var oldIn = oldRoomCo.Find("__JoinCodeInput");
                if (oldIn != null) Destroy(oldIn.gameObject);
                var oldPaste = oldRoomCo.Find("__AutoBtn_Paste");
                if (oldPaste != null) Destroy(oldPaste.gameObject);
                var oldSt = oldRoomCo.Find("__JoinStatusText");
                if (oldSt != null) Destroy(oldSt.gameObject);
            }

            // Pick the actual dark brown input pill: compare 'Boxes' and 'roomco...' and choose the LOWER one (below "Room Code" title)
            Transform boxesTr = FindChildContainsRecursive(popupRoot.transform, "boxes");
            RectTransform inputPillRt = null;
            if (boxesTr != null && oldRoomCo != null)
            {
                inputPillRt = (boxesTr.position.y < oldRoomCo.position.y)
                    ? boxesTr.GetComponent<RectTransform>()
                    : oldRoomCo.GetComponent<RectTransform>();
            }
            else
            {
                Transform chosen = boxesTr ?? oldRoomCo;
                if (chosen != null) inputPillRt = chosen.GetComponent<RectTransform>();
            }

            // 1. Build an UNSCALED (1,1,1) crisp overlay container matched to the brown pill's exact screen/canvas rect!
            if (inputPillRt != null && canvasRt != null)
            {
                Canvas.ForceUpdateCanvases();
                Vector3[] worldCorners = new Vector3[4];
                inputPillRt.GetWorldCorners(worldCorners);
                Vector3 localBL = canvasRt.InverseTransformPoint(worldCorners[0]);
                Vector3 localTR = canvasRt.InverseTransformPoint(worldCorners[2]);
                float pillW = Mathf.Abs(localTR.x - localBL.x);
                float pillH = Mathf.Abs(localTR.y - localBL.y);
                Vector2 pillCenter = new Vector2((localBL.x + localTR.x) * 0.5f, (localBL.y + localTR.y) * 0.5f);

                // Fallback sane size if called before first layout frame
                if (pillW < 120f) pillW = 460f;
                if (pillH < 40f) pillH = 76f;

                // Clean up any old PASTE button or status text from previous builds
                Transform existingOverlay = canvasRt.Find("__JoinRoomInputOverlay");
                if (existingOverlay != null)
                {
                    var oldPasteBtn = existingOverlay.Find("__AutoBtn_Paste");
                    if (oldPasteBtn != null) Destroy(oldPasteBtn.gameObject);
                }

                RectTransform overlayRt;
                if (existingOverlay == null)
                {
                    var overlayGo = new GameObject("__JoinRoomInputOverlay", typeof(RectTransform));
                    overlayGo.transform.SetParent(canvasRt, false);
                    overlayRt = overlayGo.GetComponent<RectTransform>();
                }
                else
                {
                    overlayRt = existingOverlay.GetComponent<RectTransform>();
                }

                // Center dead-inside the dark brown pill cavity with crisp inner padding on all 4 sides
                overlayRt.anchorMin = new Vector2(0.5f, 0.5f);
                overlayRt.anchorMax = new Vector2(0.5f, 0.5f);
                overlayRt.pivot = new Vector2(0.5f, 0.5f);
                overlayRt.localScale = Vector3.one;
                overlayRt.anchoredPosition = new Vector2(pillCenter.x + pillW * 0.04f, pillCenter.y - pillH * 0.46f);
                overlayRt.sizeDelta = new Vector2(pillW * 0.88f, pillH * 0.58f);
                overlayRt.SetAsLastSibling();

                var existingInput = overlayRt.GetComponentInChildren<TMPro.TMP_InputField>(true);
                if (existingInput == null)
                {
                    var inputGo = new GameObject("__JoinCodeInput", typeof(RectTransform), typeof(Image));
                    inputGo.transform.SetParent(overlayRt, false);
                    var inRt = inputGo.GetComponent<RectTransform>();
                    inRt.anchorMin = Vector2.zero;
                    inRt.anchorMax = Vector2.one;
                    inRt.offsetMin = Vector2.zero;
                    inRt.offsetMax = Vector2.zero;

                    var inBg = inputGo.GetComponent<Image>();
                    inBg.color = new Color(0f, 0f, 0f, 0.01f); // Invisible tap target filling the brown pill

                    // Viewport with clean horizontal & vertical padding
                    var viewportGo = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
                    viewportGo.transform.SetParent(inputGo.transform, false);
                    var vpRt = viewportGo.GetComponent<RectTransform>();
                    vpRt.anchorMin = Vector2.zero;
                    vpRt.anchorMax = Vector2.one;
                    vpRt.offsetMin = new Vector2(22f, 6f);
                    vpRt.offsetMax = new Vector2(-22f, -6f);

                    // Clean single-line placeholder inside the brown box
                    var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
                    phGo.transform.SetParent(viewportGo.transform, false);
                    var phRt = phGo.GetComponent<RectTransform>();
                    phRt.anchorMin = Vector2.zero;
                    phRt.anchorMax = Vector2.one;
                    phRt.offsetMin = Vector2.zero;
                    phRt.offsetMax = Vector2.zero;
                    var phTmp = phGo.GetComponent<TMPro.TextMeshProUGUI>();
                    phTmp.text = "Room Code";
                    phTmp.fontSize = 26f;
                    phTmp.enableAutoSizing = true;
                    phTmp.fontSizeMin = 14f;
                    phTmp.fontSizeMax = 28f;
                    phTmp.fontStyle = TMPro.FontStyles.Bold;
                    phTmp.color = new Color(1f, 0.88f, 0.62f, 0.52f);
                    phTmp.alignment = TMPro.TextAlignmentOptions.Midline;
                    phTmp.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                    phTmp.raycastTarget = false;

                    // Crisp white typed text
                    var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
                    txtGo.transform.SetParent(viewportGo.transform, false);
                    var tRt = txtGo.GetComponent<RectTransform>();
                    tRt.anchorMin = Vector2.zero;
                    tRt.anchorMax = Vector2.one;
                    tRt.offsetMin = Vector2.zero;
                    tRt.offsetMax = Vector2.zero;
                    var tmp = txtGo.GetComponent<TMPro.TextMeshProUGUI>();
                    tmp.text = "";
                    tmp.fontSize = 36f;
                    tmp.enableAutoSizing = true;
                    tmp.fontSizeMin = 16f;
                    tmp.fontSizeMax = 38f;
                    tmp.characterSpacing = 12f;
                    tmp.fontStyle = TMPro.FontStyles.Bold;
                    tmp.color = Color.white;
                    tmp.alignment = TMPro.TextAlignmentOptions.Center;
                    tmp.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                    tmp.raycastTarget = false;

                    var inputField = inputGo.AddComponent<TMPro.TMP_InputField>();
                    inputField.textViewport = vpRt;
                    inputField.textComponent = tmp;
                    inputField.placeholder = phTmp;
                    inputField.characterLimit = 12;
                    inputField.contentType = TMPro.TMP_InputField.ContentType.Alphanumeric;
                    inputField.keyboardType = TouchScreenKeyboardType.Default;
                    inputField.shouldHideMobileInput = false;
                    inputField.caretColor = new Color(1f, 0.90f, 0.25f, 1f);
                    inputField.selectionColor = new Color(1f, 0.80f, 0.20f, 0.35f);
                    inputField.onValueChanged.AddListener(val =>
                    {
                        if (!string.IsNullOrEmpty(val))
                        {
                            string upper = val.ToUpperInvariant();
                            if (upper != val) inputField.SetTextWithoutNotify(upper);
                        }
                        if (_activeJoinStatusText != null) _activeJoinStatusText.text = "";
                    });
                    existingInput = inputField;
                }

                _activeJoinCodeInput = existingInput;
                _activeJoinCodeInput.text = "";

                // Clean small status / error message centered in the open parchment gap BELOW the brown pill
                Transform statusTr = overlayRt.Find("__JoinStatusText");
                if (statusTr == null)
                {
                    var stGo = new GameObject("__JoinStatusText", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
                    stGo.transform.SetParent(overlayRt, false);
                    statusTr = stGo.transform;
                }
                var stRt = statusTr.GetComponent<RectTransform>();
                stRt.anchorMin = new Vector2(0f, -1.32f);
                stRt.anchorMax = new Vector2(1f, -0.72f);
                stRt.offsetMin = Vector2.zero;
                stRt.offsetMax = Vector2.zero;

                var stTmp = statusTr.GetComponent<TMPro.TextMeshProUGUI>();
                stTmp.text = "";
                stTmp.fontSize = 18f;
                stTmp.enableAutoSizing = true;
                stTmp.fontSizeMin = 12f;
                stTmp.fontSizeMax = 20f;
                stTmp.fontStyle = TMPro.FontStyles.Bold;
                stTmp.color = new Color(0.76f, 0.12f, 0.06f, 1f);
                stTmp.alignment = TMPro.TextAlignmentOptions.Center;
                stTmp.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                stTmp.raycastTarget = false;
                _activeJoinStatusText = stTmp;
            }

            // 2. Wire CONNECT TO PLAY button ('10min' in Hierarchy or any existing ConfirmJoinCustomRoom button)
            bool hasConfirmJoin = false;
            foreach (var a in popupRoot.GetComponentsInChildren<HomeButtonAction>(true))
            {
                if (a.actionType == HomeActionType.ConfirmJoinCustomRoom) { hasConfirmJoin = true; break; }
            }
            if (!hasConfirmJoin)
            {
                Transform connectBtnTr = FindChildRecursive(popupRoot.transform, "10min") ??
                                         FindChildContainsRecursive(popupRoot.transform, "connect");
                if (connectBtnTr != null)
                {
                    if (connectBtnTr.GetComponent<Button>() == null) connectBtnTr.gameObject.AddComponent<Button>();
                    var act = connectBtnTr.GetComponent<HomeButtonAction>() ?? connectBtnTr.gameObject.AddComponent<HomeButtonAction>();
                    act.actionType = HomeActionType.ConfirmJoinCustomRoom;
                    act.customPopupTarget = popupRoot;
                }
            }

            // 3. Wire Red 'X' Close button ('cross (1)' in Hierarchy or any existing CloseCustomPopup button)
            bool hasClose = false;
            foreach (var a in popupRoot.GetComponentsInChildren<HomeButtonAction>(true))
            {
                if (a.actionType == HomeActionType.CloseCustomPopup) { hasClose = true; break; }
            }
            if (!hasClose)
            {
                Transform crossTr = FindChildContainsRecursive(popupRoot.transform, "cross");
                if (crossTr != null)
                {
                    if (crossTr.GetComponent<Button>() == null) crossTr.gameObject.AddComponent<Button>();
                    var act = crossTr.GetComponent<HomeButtonAction>() ?? crossTr.gameObject.AddComponent<HomeButtonAction>();
                    act.actionType = HomeActionType.CloseCustomPopup;
                    act.customPopupTarget = popupRoot;
                }
            }
        }

        private void ExecutePasteJoinRoomCode()
        {
            string clip = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrWhiteSpace(clip))
            {
                if (_activeJoinStatusText != null) _activeJoinStatusText.text = "CLIPBOARD IS EMPTY!";
                MultiplayerRoomModals.Instance?.ShowToast("Clipboard is empty!");
                return;
            }

            clip = clip.Trim().ToUpperInvariant();
            int codeIdx = clip.IndexOf("CODE:", StringComparison.OrdinalIgnoreCase);
            if (codeIdx >= 0) clip = clip.Substring(codeIdx + 5).Trim();
            int eqIdx = clip.IndexOf("CODE=", StringComparison.OrdinalIgnoreCase);
            if (eqIdx >= 0) clip = clip.Substring(eqIdx + 5).Trim();
            int spaceIdx = clip.IndexOf(' ');
            if (spaceIdx > 0) clip = clip.Substring(0, spaceIdx).Trim();

            if (_activeJoinCodeInput != null)
            {
                _activeJoinCodeInput.text = clip;
                _activeJoinCodeInput.ActivateInputField();
            }
            if (_activeJoinStatusText != null)
            {
                _activeJoinStatusText.color = new Color(0.12f, 0.56f, 0.16f, 1f);
                _activeJoinStatusText.text = $"PASTED CODE: {clip}";
            }
        }

        private async void ExecuteConfirmJoinCustomRoom()
        {
            if (_isJoiningRoomInFlight) return;
            EnsureOnlineNetworkingReady();
            GameManager.IsOnlineMatch = true;

            string code = _activeJoinCodeInput != null ? _activeJoinCodeInput.text.Trim().ToUpperInvariant() : "";
            if (string.IsNullOrEmpty(code) || code.Length < 4)
            {
                if (_activeJoinStatusText != null)
                {
                    _activeJoinStatusText.color = new Color(0.76f, 0.14f, 0.08f, 1f);
                    _activeJoinStatusText.text = "PLEASE ENTER A VALID ROOM CODE!";
                }
                MultiplayerRoomModals.Instance?.ShowToast("Please enter a valid room code!");
                return;
            }

            _isJoiningRoomInFlight = true;
            if (_activeJoinStatusText != null)
            {
                _activeJoinStatusText.color = new Color(0.14f, 0.48f, 0.78f, 1f);
                _activeJoinStatusText.text = "CONNECTING TO ROOM...";
            }

            try
            {
                bool success = LobbyManager.Instance != null && await LobbyManager.Instance.JoinLobbyByCode(code);
                if (success)
                {
                    GameObject popupToClose = customPopupTarget != null ? customPopupTarget : _currentlyOpenPopup;
                    ClosePopupObject(popupToClose);
                    MultiplayerRoomModals.Instance?.ShowClientWaitingModal(code);
                    MultiplayerRoomModals.Instance?.ShowToast("Joined room! Waiting for Host to start...");
                }
                else
                {
                    if (_activeJoinStatusText != null)
                    {
                        _activeJoinStatusText.color = new Color(0.76f, 0.12f, 0.06f, 1f);
                        _activeJoinStatusText.text = $"Room does not exist with code \"{code}\"";
                    }
                }
            }
            finally
            {
                _isJoiningRoomInFlight = false;
            }
        }

        public static bool TryOpenCustomRoomTimerPopup()
        {
            var popup = FindSceneObjectByNameInactive("customroomtimer");
            if (popup == null) return false;

            _selectedCustomRoomDurationSeconds = 0; // Require player to pick 5, 7, or 10 MIN
            if (_currentlyOpenPopup != null && _currentlyOpenPopup != popup && _currentlyOpenPopup.activeInHierarchy)
            {
                ClosePopupObject(_currentlyOpenPopup);
            }
            _currentlyOpenPopup = popup;

            Transform p = popup.transform;
            while (p != null)
            {
                if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
                p = p.parent;
            }
            var canvas = popup.GetComponentInParent<Canvas>(true);
            if (canvas != null) canvas.enabled = true;
            var raycaster = popup.GetComponentInParent<GraphicRaycaster>(true);
            if (raycaster != null) raycaster.enabled = true;
            if (popup.GetComponent<Canvas>() != null && popup.transform.childCount > 0)
            {
                popup.transform.GetChild(0).gameObject.SetActive(true);
            }

            FitPopupToAnyScreen(popup);
            EnsureCustomRoomTimerPopupWired(popup);
            RefreshTimerChoiceHighlights();
            return true;
        }

        private void OpenCustomPopup()
        {
            if (customPopupTarget == null)
            {
                Debug.LogWarning($"[HomeButtonAction] '{gameObject.name}' has no Custom Popup Target assigned!");
                return;
            }

            // Close any previously open popup first so two popups can never stack on top of each other
            if (_currentlyOpenPopup != null && _currentlyOpenPopup != customPopupTarget && _currentlyOpenPopup.activeInHierarchy)
            {
                ClosePopupObject(_currentlyOpenPopup);
            }
            _currentlyOpenPopup = customPopupTarget;

            // Ensure the target AND any disabled parent Canvas/container are all activated
            Transform p = customPopupTarget.transform;
            while (p != null)
            {
                if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
                p = p.parent;
            }
            // Ensure Canvas & GraphicRaycaster components are enabled (in case hidden via Canvas checkbox in Inspector)
            var targetCanvas = customPopupTarget.GetComponentInParent<Canvas>(true);
            if (targetCanvas != null) targetCanvas.enabled = true;
            var targetRaycaster = customPopupTarget.GetComponentInParent<GraphicRaycaster>(true);
            if (targetRaycaster != null) targetRaycaster.enabled = true;

            // Also ensure first child backdrop is active if target is the Canvas
            if (customPopupTarget.GetComponent<Canvas>() != null && customPopupTarget.transform.childCount > 0)
            {
                customPopupTarget.transform.GetChild(0).gameObject.SetActive(true);
            }

            FitPopupToAnyScreen(customPopupTarget);

            if (customPopupTarget.name.ToLowerInvariant().Contains("customroomtimer"))
            {
                _selectedCustomRoomDurationSeconds = 0; // Require explicit selection each time popup opens
                EnsureCustomRoomTimerPopupWired(customPopupTarget);
                RefreshTimerChoiceHighlights();
            }
            else if (customPopupTarget.name.ToLowerInvariant().Contains("joinroom"))
            {
                EnsureJoinRoomPopupWired(customPopupTarget);
            }
            else if (customPopupTarget.name.ToLowerInvariant().Contains("setting"))
            {
                EnsureSettingsPopupWired(customPopupTarget);
            }

            if (animatePopupOpen)
            {
                // Find the inner Frame recursively so only the wooden frame bounces (not the fullscreen backdrop)
                Transform animTarget = FindChildRecursive(customPopupTarget.transform, "Frame") ?? customPopupTarget.transform;
                StartCoroutine(PopupSpringRoutine(animTarget));
            }
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == targetName) return child;
                var nested = FindChildRecursive(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }

        /// <summary>
        /// Automatically adapts any hand-designed popup to EVERY screen ratio in the world
        /// (16:9, 18:9, 19.5:9, 20:9, 21:9, 4:3 iPads, and Foldables):
        /// 1. Configures parent CanvasScaler adaptively (Match Height on wide phones, Match Width on tablets).
        /// 2. Forces the dimmed backdrop RectTransform to full edge-to-edge Stretch (0..1) so zero side gaps appear.
        /// 3. Keeps the inner Frame centered and unstretched.
        /// </summary>
        public static void FitPopupToAnyScreen(GameObject popupRoot)
        {
            if (popupRoot == null || Screen.width <= 0 || Screen.height <= 0) return;

            float currentAspect = (float)Screen.width / (float)Screen.height;
            const float referenceAspect = 16f / 9f;

            // 1. Adapt parent Canvas & CanvasScaler for any phone or tablet
            var canvas = popupRoot.GetComponentInParent<Canvas>(true);
            if (canvas != null)
            {
                if (canvas.sortingOrder < 100) canvas.sortingOrder = 100;

                var scaler = canvas.GetComponent<CanvasScaler>();
                if (scaler != null)
                {
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    // Wide phones (>=16:9): match Height (1.0) so popup fills vertically without clipping.
                    // Narrower tablets/iPads/foldables (<16:9): match Width (0.0) so left/right edges never clip!
                    scaler.matchWidthOrHeight = (currentAspect >= referenceAspect) ? 1.0f : 0.0f;
                }
            }

            // 2. Ensure a single uniform full-screen edge-to-edge dim layer exists behind Frame
            //    and disable any non-stretched Image on the child wrapper so there is ZERO double-dim seam on 20:9 phones!
            if (canvas != null)
            {
                Transform existingDim = canvas.transform.Find("__AutoEdgeDim");
                if (existingDim == null)
                {
                    var dimGo = new GameObject("__AutoEdgeDim", typeof(RectTransform), typeof(Image));
                    dimGo.transform.SetParent(canvas.transform, false);
                    dimGo.transform.SetAsFirstSibling();
                    var dRect = dimGo.GetComponent<RectTransform>();
                    dRect.anchorMin = Vector2.zero;
                    dRect.anchorMax = Vector2.one;
                    // 20px overscan prevents 1-2px subpixel edge lines on any resolution
                    dRect.offsetMin = new Vector2(-20f, -20f);
                    dRect.offsetMax = new Vector2(20f, 20f);
                    var dImg = dimGo.GetComponent<Image>();
                    dImg.color = new Color(0.05f, 0.04f, 0.04f, 0.78f);
                    dImg.raycastTarget = true;
                }
                else
                {
                    existingDim.gameObject.SetActive(true);
                    existingDim.SetAsFirstSibling();
                }

                // Disable any fixed-width dark Image on the child wrapper (e.g. RulesPopup/RulesPopup)
                // so it doesn't double-dim the center 16:9 area!
                for (int i = 0; i < canvas.transform.childCount; i++)
                {
                    var child = canvas.transform.GetChild(i);
                    if (child.name == "__AutoEdgeDim") continue;
                    var wrapperImg = child.GetComponent<Image>();
                    if (wrapperImg != null && wrapperImg.sprite == null)
                    {
                        wrapperImg.enabled = false;
                    }
                }
            }
        }

        private static readonly System.Collections.Generic.Dictionary<Transform, Vector3> _cachedPopupScales
            = new System.Collections.Generic.Dictionary<Transform, Vector3>();

        private System.Collections.IEnumerator PopupSpringRoutine(Transform target)
        {
            if (target == null) yield break;

            // Preserve the designer's exact Inspector scale instead of forcing Vector3.one!
            if (!_cachedPopupScales.TryGetValue(target, out Vector3 targetScale))
            {
                targetScale = target.localScale;
                _cachedPopupScales[target] = targetScale;
            }

            float elapsed = 0f;
            const float duration = 0.22f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float c1 = 1.70158f;
                float c3 = c1 + 1f;
                float ease = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                target.localScale = targetScale * Mathf.LerpUnclamped(0.78f, 1.0f, ease);
                yield return null;
            }
            target.localScale = targetScale;
        }
    }
}
