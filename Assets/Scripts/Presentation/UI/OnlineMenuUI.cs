using UnityEngine;
using UnityEngine.SceneManagement;
using CleverVsSmart.Networking;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Master UI Controller for the Online Mode screen (Online_Sceen.unity).
    /// Wires the 4 interactive buttons:
    /// - Back Button (top left)
    /// - Random Match Button (left card)
    /// - Join Room Button (right card - yellow)
    /// - Create Room Button (right card - green)
    /// </summary>
    public class OnlineMenuUI : MonoBehaviour
    {
        [Header("Button References (Auto-resolved if unassigned)")]
        [SerializeField] private GameObject backButton;
        [SerializeField] private GameObject randomMatchButton;
        [SerializeField] private GameObject joinRoomButton;
        [SerializeField] private GameObject createRoomButton;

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
            if (scene.name == "Online_Sceen" || scene.name == "Online_Scene")
            {
                if (FindFirstObjectByType<OnlineMenuUI>() == null)
                {
                    var go = new GameObject("[OnlineMenuManager]");
                    go.AddComponent<OnlineMenuUI>();
                    Debug.Log("[OnlineMenuUI] Auto-bootstrapped in Online_Sceen!");
                }
            }
        }

        private void Awake()
        {
            SanitizeDisabledCanvasPopups();
            EnsureDependencies();
            AutoLocateButtons();
            WireButtonBehaviors();
        }

        /// <summary>
        /// If a Canvas popup (like customroomtimer) was hidden by unchecking the Canvas component
        /// instead of deactivating the GameObject, its GraphicRaycaster still silently blocks ALL clicks!
        /// Convert it cleanly to GameObject.SetActive(false) with Canvas.enabled = true.
        /// </summary>
        private void SanitizeDisabledCanvasPopups()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                var canvas = root.GetComponent<Canvas>();
                if (canvas != null && root.activeSelf && !canvas.enabled)
                {
                    canvas.enabled = true;
                    root.SetActive(false);
                    Debug.Log($"[OnlineMenuUI] Converted hidden Canvas '{root.name}' to inactive GameObject so it does not block clicks.");
                }
            }
        }

        private void EnsureDependencies()
        {
            // Ensure ConnectionManager
            if (ConnectionManager.Instance == null)
            {
                var connGo = new GameObject("[ConnectionManager]");
                connGo.AddComponent<ConnectionManager>();
            }

            // Ensure LobbyManager
            if (LobbyManager.Instance == null)
            {
                var lobbyGo = new GameObject("[LobbyManager]");
                lobbyGo.AddComponent<LobbyManager>();
            }

            // Ensure Modals System
            if (MultiplayerRoomModals.Instance == null)
            {
                var modalGo = new GameObject("[MultiplayerModals]");
                modalGo.AddComponent<MultiplayerRoomModals>();
            }

            // Ensure NetworkMatchController exists so packets are handled in all scenes
            if (NetworkMatchController.Instance == null)
            {
                var netGo = new GameObject("[NetworkMatchController]");
                netGo.AddComponent<NetworkMatchController>();
            }

            // Ensure MatchmakingCoordinator exists
            if (MatchmakingCoordinator.Instance == null)
            {
                var coordGo = new GameObject("[MatchmakingCoordinator]");
                coordGo.AddComponent<MatchmakingCoordinator>();
            }

            // Fix EventSystem for Unity New Input System
            var es = FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>();
            if (es == null)
            {
                var esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
            }
            MultiplayerRoomModals.FixEventSystemInputModule(es);
        }

        private void AutoLocateButtons()
        {
            // Match GameObject names from Online_Sceen.unity with coordinate fallbacks
            if (backButton == null)
            {
                backButton = GameObject.Find("Smart vs Clever UI Sprite Sheet_18") ??
                             GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3") ??
                             GameObject.Find("Back_Button") ??
                             FindButtonByPosition(0.4f, -4.2f);
            }

            if (randomMatchButton == null)
            {
                var rmb = FindFirstObjectByType<RandomMatchButton>();
                if (rmb != null) randomMatchButton = rmb.gameObject;
            }

            if (randomMatchButton == null)
            {
                randomMatchButton = GameObject.Find("Smart vs Clever UI Sprite Sheet_12") ??
                                    GameObject.Find("Smart vs Clever UI Sprite Sheet_25") ??
                                    GameObject.Find("Smart vs Clever UI Sprite Sheet_23") ??
                                    FindButtonByPosition(-3.8f, -2.45f);
            }

            if (createRoomButton == null)
            {
                createRoomButton = GameObject.Find("Smart vs Clever UI Sprite Sheet_21") ??
                                   GameObject.Find("Smart vs Clever UI Sprite Sheet_13") ??
                                   GameObject.Find("Smart vs Clever UI Sprite Sheet_15 (1)") ??
                                   GameObject.Find("Smart vs Clever UI Sprite Sheet_15") ??
                                   FindButtonByPosition(3.75f, 0.12f);
            }

            if (joinRoomButton == null)
            {
                joinRoomButton = GameObject.Find("Smart vs Clever UI Sprite Sheet_24") ??
                                 GameObject.Find("Smart vs Clever UI Sprite Sheet_14") ??
                                 GameObject.Find("Smart vs Clever UI Sprite Sheet_20") ??
                                 FindButtonByPosition(3.2f, -2.8f);
            }
        }

        private GameObject FindButtonByPosition(float targetX, float targetY, float tolerance = 1.8f)
        {
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (sr.gameObject == gameObject) continue;
                var pos = sr.transform.position;
                if (Mathf.Abs(pos.x - targetX) < tolerance && Mathf.Abs(pos.y - targetY) < tolerance)
                {
                    return sr.gameObject;
                }
            }
            return null;
        }

        private void WireButtonBehaviors()
        {
            SetupButton(backButton, OnBackClicked, "Back");
            SetupButton(randomMatchButton, OnRandomMatchClicked, "Random Match");
            SetupButton(joinRoomButton, OnJoinRoomClicked, "Join Room");
            SetupButton(createRoomButton, OnCreateRoomClicked, "Create Room");
        }

        private void SetupButton(GameObject btnGo, UnityEngine.Events.UnityAction action, string label)
        {
            if (btnGo == null)
            {
                Debug.LogWarning($"[OnlineMenuUI] Could not find GameObject for {label} button!");
                return;
            }

            // Yield per-button ONLY if this specific button is already managed by HomeButtonAction
            if (btnGo.GetComponent<HomeButtonAction>() != null)
            {
                Debug.Log($"[OnlineMenuUI] Skipping {label} ({btnGo.name}) -> handled by HomeButtonAction.");
                return;
            }

            // Add BoxCollider2D if missing
            if (btnGo.GetComponent<Collider2D>() == null && btnGo.GetComponent<SpriteRenderer>() != null)
            {
                btnGo.AddComponent<BoxCollider2D>();
            }

            // Add UIButtonJuice if missing
            var juice = btnGo.GetComponent<UIButtonJuice>();
            if (juice == null)
            {
                juice = btnGo.AddComponent<UIButtonJuice>();
            }

            if (juice.onClick == null)
            {
                juice.onClick = new UnityEngine.Events.UnityEvent();
            }

            juice.onClick.RemoveAllListeners();
            juice.onClick.AddListener(action);
            Debug.Log($"[OnlineMenuUI] Wired {label} button ({btnGo.name}) successfully.");
        }

        #region Button Handlers

        public void OnBackClicked()
        {
            Debug.Log("[OnlineMenuUI] Back button clicked -> Returning to Home Screen.");
            CleverVsSmart.Presentation.GameManager.IsOnlineMatch = false;
            CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = 300f;
            if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
            if (LobbyManager.Instance != null) LobbyManager.Instance.LeaveOrDeleteLobby();
            SceneTransitionManager.LoadScene("HomeSceen", SceneTransitionType.BlindsWave, 0.30f);
        }

        public void OnRandomMatchClicked()
        {
            if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Random Match")) return;
            Debug.Log("[OnlineMenuUI] Random Match clicked -> Handing off to MatchmakingCoordinator");
            CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = 300f;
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

        public void OnJoinRoomClicked()
        {
            if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Join Room")) return;
            Debug.Log("[OnlineMenuUI] Join Room clicked!");
            CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;

            if (HomeButtonAction.TryOpenCustomJoinRoomPopup())
            {
                return;
            }

            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowJoinRoomModal();
            }
        }

        public void OnCreateRoomClicked()
        {
            if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Create Room")) return;
            Debug.Log("[OnlineMenuUI] Create Room clicked -> Opening match duration selector!");
            CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;

            if (HomeButtonAction.TryOpenCustomRoomTimerPopup())
            {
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

        private async void CreateRoomWithDuration(int durationSeconds)
        {
            CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = durationSeconds;
            int mins = Mathf.RoundToInt(durationSeconds / 60f);

            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowToast($"Creating {mins}-min room...");
            }

            if (ConnectionManager.Instance == null || LobbyManager.Instance == null)
            {
                Debug.LogError("[OnlineMenuUI] Networking managers not initialized!");
                return;
            }

            // 1. Create Relay Host Allocation
            string relayCode = await ConnectionManager.Instance.StartHostWithRelay();
            if (string.IsNullOrEmpty(relayCode))
            {
                MultiplayerRoomModals.Instance?.ShowToast("Failed to create Relay host.");
                return;
            }

            // 2. Create Private Lobby with Relay & Match Duration metadata (joinable by 6-char room code,
            //    kept invisible to Random Match QuickJoinLobbyAsync so random players never hijack friend rooms)
            string lobbyCode = await LobbyManager.Instance.CreateLobby(relayCode, isPrivate: true, matchDurationSeconds: durationSeconds);
            string roomCode = !string.IsNullOrEmpty(lobbyCode) ? lobbyCode : relayCode;
            MultiplayerRoomModals.Instance?.ShowWaitingRoomModal(roomCode);
        }

        #endregion
    }
}
