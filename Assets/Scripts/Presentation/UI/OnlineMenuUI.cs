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
            EnsureDependencies();
            AutoLocateButtons();
            WireButtonBehaviors();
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
        }

        private void AutoLocateButtons()
        {
            // Match GameObject names from Online_Sceen.unity
            if (backButton == null)
                backButton = GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3");

            if (randomMatchButton == null)
                randomMatchButton = GameObject.Find("Smart vs Clever UI Sprite Sheet_25");

            if (joinRoomButton == null)
                joinRoomButton = GameObject.Find("Smart vs Clever UI Sprite Sheet_14");

            if (createRoomButton == null)
                createRoomButton = GameObject.Find("Smart vs Clever UI Sprite Sheet_15 (1)");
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

            juice.onClick.RemoveAllListeners();
            juice.onClick.AddListener(action);
            Debug.Log($"[OnlineMenuUI] Wired {label} button ({btnGo.name}) successfully.");
        }

        #region Button Handlers

        public void OnBackClicked()
        {
            Debug.Log("[OnlineMenuUI] Back button clicked -> Returning to Home Screen.");
            SceneManager.LoadScene("HomeSceen");
        }

        public async void OnRandomMatchClicked()
        {
            Debug.Log("[OnlineMenuUI] Random Match clicked!");
            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowMatchmakingOverlay();
            }

            if (LobbyManager.Instance != null)
            {
                bool success = await LobbyManager.Instance.QuickMatch();
                if (!success)
                {
                    MultiplayerRoomModals.Instance?.HideMatchmakingOverlay();
                }
            }
        }

        public void OnJoinRoomClicked()
        {
            Debug.Log("[OnlineMenuUI] Join Room clicked!");
            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowJoinRoomModal();
            }
        }

        public async void OnCreateRoomClicked()
        {
            Debug.Log("[OnlineMenuUI] Create Room clicked!");
            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowToast("Allocating Relay server...");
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

            // 2. Create Lobby with Relay metadata
            string lobbyCode = await LobbyManager.Instance.CreateLobby(relayCode, isPrivate: false);
            if (!string.IsNullOrEmpty(lobbyCode))
            {
                MultiplayerRoomModals.Instance?.ShowWaitingRoomModal(lobbyCode);
            }
            else
            {
                MultiplayerRoomModals.Instance?.ShowToast("Failed to create lobby.");
            }
        }

        #endregion
    }
}
