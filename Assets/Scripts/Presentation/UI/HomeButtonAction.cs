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
        OnlineJoinRoom
    }

    /// <summary>
    /// Universal Home Screen button mapper.
    /// Drop onto ANY 2D Sprite or UI Button and select the desired Action Type from the Inspector dropdown.
    /// Supports both your own hand-designed Canvas Popups (drag into Custom Popup Target) and built-in modals.
    /// Automatically handles BoxCollider2D, UIButtonJuice, Unity UI Button, and Physics2DRaycaster.
    /// </summary>
    public class HomeButtonAction : MonoBehaviour, IPointerClickHandler
    {
        [Header("Button Action")]
        [SerializeField] private HomeActionType actionType = HomeActionType.None;

        [Header("Custom Hand-Designed Popup (Optional)")]
        [Tooltip("Drag your own designed Popup Panel or Canvas here. When assigned, clicking this button opens (or closes) YOUR popup directly instead of the default code modal!")]
        [SerializeField] private GameObject customPopupTarget;
        [Tooltip("Play a smooth spring pop-in animation when opening your custom popup.")]
        [SerializeField] private bool animatePopupOpen = true;

        [Header("Scene Transition (for Offline / Online / Back)")]
        [SerializeField] private SceneTransitionType transitionStyle = SceneTransitionType.CurtainSplit;
        [Range(0.15f, 0.8f)]
        [SerializeField] private float transitionDuration = 0.32f;
        [Tooltip("Pick the curtain / transition background color in the Inspector.")]
        [SerializeField] private Color transitionBackgroundColor = new Color(0.36f, 0.20f, 0.09f, 1f);
        [Tooltip("Pick the curtain / transition border trim color in the Inspector.")]
        [SerializeField] private Color transitionBorderColor = new Color(1f, 0.78f, 0.22f, 1f);

        private static GameObject _currentlyOpenPopup;

        private float _lastTriggerTime = -1f;
        private bool _wiredToJuiceOrButton = false;
        private bool _isWorldSpriteButton = false;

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
        }

        private bool IsBlockedByOpenPopup()
        {
            // UI buttons inside a popup (like CloseCustomPopup 'X') are never blocked
            if (actionType == HomeActionType.CloseCustomPopup || !_isWorldSpriteButton)
            {
                return false;
            }

            // Block background 2D sprite buttons whenever any custom popup OR LeaveMatchConfirmModal is open
            if (LeaveMatchConfirmModal.IsOpen)
            {
                return true;
            }
            if (_currentlyOpenPopup != null && _currentlyOpenPopup.activeInHierarchy)
            {
                return true;
            }

            return false;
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
                    if (TryOpenCustomPopup()) break;
                    var shop = CoinShopModal.Instance ?? FindFirstObjectByType<CoinShopModal>();
                    if (shop == null) shop = new GameObject("[CoinShopModal]").AddComponent<CoinShopModal>();
                    shop.Show();
                    break;

                case HomeActionType.OpenFreeAds:
                    if (TryOpenCustomPopup()) break;
                    var freeAds = FreeAdsModal.Instance ?? FindFirstObjectByType<FreeAdsModal>();
                    if (freeAds == null) freeAds = new GameObject("[FreeAdsModal]").AddComponent<FreeAdsModal>();
                    freeAds.Show();
                    break;

                case HomeActionType.OpenLeaderboard:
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
                    ExecuteOnlineRandomMatch();
                    break;

                case HomeActionType.OnlineCreateRoom:
                    ExecuteOnlineCreateRoom();
                    break;

                case HomeActionType.OnlineJoinRoom:
                    ExecuteOnlineJoinRoom();
                    break;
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

        private void ExecuteOnlineRandomMatch()
        {
            EnsureOnlineNetworkingReady();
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
            GameManager.IsOnlineMatch = true;
            if (TryOpenCustomPopup()) return;
            MultiplayerRoomModals.Instance?.ShowJoinRoomModal();
        }

        private void ExecuteOnlineCreateRoom()
        {
            EnsureOnlineNetworkingReady();
            GameManager.IsOnlineMatch = true;
            if (TryOpenCustomPopup()) return;

            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowCreateRoomDurationModal(CreateRoomWithDuration);
            }
            else
            {
                CreateRoomWithDuration(300);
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
                _currentlyOpenPopup.SetActive(false);
            }
            _currentlyOpenPopup = customPopupTarget;

            // Ensure the target AND any disabled parent Canvas/container are all activated
            Transform p = customPopupTarget.transform;
            while (p != null)
            {
                if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
                p = p.parent;
            }
            // Also ensure first child backdrop is active if target is the Canvas
            if (customPopupTarget.GetComponent<Canvas>() != null && customPopupTarget.transform.childCount > 0)
            {
                customPopupTarget.transform.GetChild(0).gameObject.SetActive(true);
            }

            FitPopupToAnyScreen(customPopupTarget);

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
