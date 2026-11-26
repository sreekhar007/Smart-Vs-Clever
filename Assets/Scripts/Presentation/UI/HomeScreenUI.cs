using UnityEngine;
using UnityEngine.SceneManagement;
using CleverVsSmart.Networking;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Master UI Controller for the Home screen (HomeSceen.unity).
    /// Automatically wires:
    /// - Offline 2v2 Play Button -> loads MainGameesceeen (Local Pass & Play)
    /// - Online 2v2 Play Button -> loads Online_Sceen (Multiplayer Hub)
    /// </summary>
    public class HomeScreenUI : MonoBehaviour
    {
        [Header("Button References (Auto-resolved if unassigned)")]
        [SerializeField] private GameObject offlineButton;
        [SerializeField] private GameObject onlineButton;
        [SerializeField] private GameObject leaderboardButton;
        [SerializeField] private GameObject cartButton;
        [SerializeField] private GameObject rulesButton;
        [SerializeField] private GameObject settingsButton;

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
            if (scene.name == "HomeSceen" || scene.name == "HomeScreen" || scene.name == "Home")
            {
                if (FindFirstObjectByType<HomeScreenUI>() == null)
                {
                    var go = new GameObject("[HomeScreenManager]");
                    go.AddComponent<HomeScreenUI>();
                    Debug.Log("[HomeScreenUI] Auto-bootstrapped in HomeSceen!");
                }
            }
        }

        private void Awake()
        {
            EnsureEventSystemAndRaycaster();
            AutoLocateButtons();
            WireButtonBehaviors();
        }

        private void EnsureEventSystemAndRaycaster()
        {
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
            if (offlineButton == null)
            {
                offlineButton = GameObject.Find("offline_button") ??
                                GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_13") ??
                                FindButtonByPosition(-2.58f, -0.01f);
            }

            if (onlineButton == null)
            {
                onlineButton = GameObject.Find("online_button") ??
                               GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_14 (1)") ??
                               FindButtonByPosition(3.51f, 0.11f);
            }

            if (leaderboardButton == null)
            {
                leaderboardButton = GameObject.Find("leaderboard_button") ??
                                    GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_8") ??
                                    GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3 (2)") ??
                                    FindButtonByPosition(-1.36f, -3.98f);
            }

            if (cartButton == null)
            {
                cartButton = GameObject.Find("cart_button") ??
                             GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_7") ??
                             GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3 (3)") ??
                             FindButtonByPosition(-7.018f, -3.946f);
            }

            if (rulesButton == null)
            {
                rulesButton = GameObject.Find("rules_button") ??
                              GameObject.Find("book_button") ??
                              GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_9") ??
                              GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3 (4)") ??
                              FindButtonByPosition(4.63f, -3.89f);
            }

            if (settingsButton == null)
            {
                settingsButton = GameObject.Find("settings_button") ??
                                 GameObject.Find("gear_button") ??
                                 GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_6") ??
                                 FindButtonByPosition(8.01f, 4.15f);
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
            // If the scene uses the unified HomeButtonAction enum system, do NOT auto-wire
            // or grab child icons by position (prevents legacy modals from colliding with custom popups!).
            if (FindFirstObjectByType<HomeButtonAction>() != null)
            {
                Debug.Log("[HomeScreenUI] Detected HomeButtonAction in scene -> yielding all button wiring to HomeButtonAction.");
                return;
            }

            SetupButton(offlineButton, OnOfflineClicked, "Offline Mode");
            SetupButton(onlineButton, OnOnlineClicked, "Online Mode");
            SetupButton(leaderboardButton, OnLeaderboardClicked, "Leaderboard");
            SetupButton(cartButton, OnCartClicked, "Cart / Store");
            SetupButton(rulesButton, OnRulesClicked, "Rules / Book");
            SetupButton(settingsButton, OnSettingsClicked, "Settings / Gear");
        }

        private void SetupButton(GameObject btnGo, UnityEngine.Events.UnityAction action, string label)
        {
            if (btnGo == null)
            {
                Debug.LogWarning($"[HomeScreenUI] Could not find GameObject for {label} button!");
                return;
            }

            // Yield cleanly to HomeButtonAction enum mapper to prevent colliding / duplicate OnClick listeners
            if (btnGo.GetComponent<HomeButtonAction>() != null)
            {
                return;
            }

            var col = btnGo.GetComponent<BoxCollider2D>();
            if (col == null)
            {
                col = btnGo.AddComponent<BoxCollider2D>();
            }
            col.enabled = true;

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
            Debug.Log($"[HomeScreenUI] Wired {label} button ({btnGo.name}) successfully.");
        }

        public void OnOfflineClicked()
        {
            Debug.Log("[HomeScreenUI] Starting Offline 2v2 Match -> Loading MainGameesceeen.");
            CleverVsSmart.Presentation.GameManager.IsOnlineMatch = false;
            // Reset network session to offline
            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.Disconnect();
            }
            SceneManager.LoadScene("MainGameesceeen");
        }

        public void OnOnlineClicked()
        {
            Debug.Log("[HomeScreenUI] Opening Online Multiplayer Lobby -> Loading Online_Sceen.");
            CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
            SceneManager.LoadScene("Online_Sceen");
        }

        public void OnLeaderboardClicked()
        {
            Debug.Log("[HomeScreenUI] Opening Daily Leaderboard Modal.");
            if (CleverVsSmart.Containers.SecureServices.Leaderboard.DailyLeaderboardManager.Instance == null)
            {
                var mgrGo = new GameObject("[DailyLeaderboardManager]");
                mgrGo.AddComponent<CleverVsSmart.Containers.SecureServices.Leaderboard.DailyLeaderboardManager>();
            }
            if (CleverVsSmart.Containers.SecureServices.Leaderboard.LeaderboardModal.Instance == null)
            {
                var modalGo = new GameObject("[LeaderboardModal]");
                modalGo.AddComponent<CleverVsSmart.Containers.SecureServices.Leaderboard.LeaderboardModal>();
            }
            CleverVsSmart.Containers.SecureServices.Leaderboard.LeaderboardModal.Instance.Show();
        }

        public void OnCartClicked()
        {
            Debug.Log("[HomeScreenUI] Opening Coin Shop Modal.");
            if (CleverVsSmart.Containers.SecureServices.Shop.CoinShopModal.Instance == null)
            {
                var shopGo = new GameObject("[CoinShopModal]");
                shopGo.AddComponent<CleverVsSmart.Containers.SecureServices.Shop.CoinShopModal>();
            }
            CleverVsSmart.Containers.SecureServices.Shop.CoinShopModal.Instance.Show();
        }

        public void OnRulesClicked()
        {
            Debug.Log("[HomeScreenUI] Opening Game Rules Modal.");
            if (GameRulesModal.Instance == null)
            {
                var rulesGo = new GameObject("[GameRulesModal]");
                rulesGo.AddComponent<GameRulesModal>();
            }
            GameRulesModal.Instance.Show();
        }

        public void OnSettingsClicked()
        {
            Debug.Log("[HomeScreenUI] Opening Settings Modal.");
            if (SettingsModal.Instance == null)
            {
                var settingsGo = new GameObject("[SettingsModal]");
                settingsGo.AddComponent<SettingsModal>();
            }
            SettingsModal.Instance.Show();
        }
    }
}
