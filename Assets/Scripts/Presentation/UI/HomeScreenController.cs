using UnityEngine;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// UI Controller for HomeSceen.unity.
    /// Wires online_button and offline_button to transition between Online Mode and Offline Pass & Play.
    /// </summary>
    public class HomeScreenController : MonoBehaviour
    {
        [Header("Button References (Auto-located if unassigned)")]
        [SerializeField] private GameObject onlineButton;
        [SerializeField] private GameObject offlineButton;
        [SerializeField] private GameObject leaderboardButton;
        [SerializeField] private GameObject cartButton;
        [SerializeField] private GameObject plusCoinButton;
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
            var es = FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>();
            if (es != null)
            {
                MultiplayerRoomModals.FixEventSystemInputModule(es);
            }

            if (scene.name == "HomeSceen" || scene.name == "HomeScreen")
            {
                if (FindFirstObjectByType<HomeScreenController>() == null)
                {
                    var go = new GameObject("[HomeScreenController]");
                    go.AddComponent<HomeScreenController>();
                    Debug.Log("[HomeScreenController] Auto-bootstrapped in HomeSceen!");
                }
            }
        }

        private void Awake()
        {
            AutoLocateButtons();
            WireButtons();
        }

        private void AutoLocateButtons()
        {
            if (onlineButton == null)
            {
                onlineButton = GameObject.Find("online_button") ?? 
                               GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_14 (1)") ??
                               GameObject.Find("Online_Button");
            }

            if (offlineButton == null)
            {
                offlineButton = GameObject.Find("offline_button") ?? 
                                GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_13") ??
                                GameObject.Find("Offline_Button");
            }

            if (leaderboardButton == null)
            {
                leaderboardButton = GameObject.Find("leaderboard_button") ??
                                    GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_8") ??
                                    GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3 (2)") ??
                                    GameObject.Find("LeaderboardButton");
            }

            if (cartButton == null)
            {
                cartButton = GameObject.Find("cart_button") ??
                             GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_7") ??
                             GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3 (3)") ??
                             GameObject.Find("StoreButton");
            }

            if (plusCoinButton == null)
            {
                plusCoinButton = GameObject.Find("plus_button") ??
                                 GameObject.Find("PlusButton") ??
                                 GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_19 (10)");
            }

            if (rulesButton == null)
            {
                rulesButton = GameObject.Find("rules_button") ??
                              GameObject.Find("book_button") ??
                              GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_9") ??
                              GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_3 (4)") ??
                              GameObject.Find("RulesButton");
            }

            if (settingsButton == null)
            {
                settingsButton = GameObject.Find("settings_button") ??
                                 GameObject.Find("gear_button") ??
                                 GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_6") ??
                                 GameObject.Find("SettingsButton");
            }
        }

        private void WireButtons()
        {
            // Yield completely when the unified HomeButtonAction enum system is active in the scene
            if (FindFirstObjectByType<HomeButtonAction>() != null)
            {
                Debug.Log("[HomeScreenController] Detected HomeButtonAction in scene -> yielding all button wiring to HomeButtonAction.");
                return;
            }

            SetupButton(onlineButton, OnOnlineClicked, "Online Button");
            SetupButton(offlineButton, OnOfflineClicked, "Offline Button");
            SetupButton(leaderboardButton, OnLeaderboardClicked, "Leaderboard Button");
            SetupButton(cartButton, OnCartClicked, "Cart / Store Button");
            SetupButton(plusCoinButton, OnCartClicked, "Plus Coin Button");
            SetupButton(rulesButton, OnRulesClicked, "Rules / Book Button");
            SetupButton(settingsButton, OnSettingsClicked, "Settings Button");
        }

        private void SetupButton(GameObject btnGo, UnityEngine.Events.UnityAction action, string label)
        {
            if (btnGo == null) return;

            // Yield cleanly to HomeButtonAction enum mapper to prevent RemoveAllListeners() wipeout or double clicks
            if (btnGo.GetComponent<HomeButtonAction>() != null) return;

            if (btnGo.GetComponent<Collider2D>() == null && btnGo.GetComponent<SpriteRenderer>() != null)
            {
                btnGo.AddComponent<BoxCollider2D>();
            }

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
            Debug.Log($"[HomeScreenController] Wired {label} successfully.");
        }

        public void OnOnlineClicked()
        {
            Debug.Log("[HomeScreenController] Online Mode selected -> Loading Online_Sceen");
            SceneManager.LoadScene("Online_Sceen");
        }

        public void OnOfflineClicked()
        {
            Debug.Log("[HomeScreenController] Offline Mode selected -> Loading MainGameesceeen");
            SceneManager.LoadScene("MainGameesceeen");
        }

        public void OnLeaderboardClicked()
        {
            Debug.Log("[HomeScreenController] Leaderboard Button clicked -> Opening Daily Leaderboard");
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
            Debug.Log("[HomeScreenController] Cart Button clicked -> Opening Coin Shop");
            if (CleverVsSmart.Containers.SecureServices.Shop.CoinShopModal.Instance == null)
            {
                var shopGo = new GameObject("[CoinShopModal]");
                shopGo.AddComponent<CleverVsSmart.Containers.SecureServices.Shop.CoinShopModal>();
            }
            CleverVsSmart.Containers.SecureServices.Shop.CoinShopModal.Instance.Show();
        }

        public void OnRulesClicked()
        {
            Debug.Log("[HomeScreenController] Rules Button clicked -> Opening Game Rules Modal");
            if (GameRulesModal.Instance == null)
            {
                var rulesGo = new GameObject("[GameRulesModal]");
                rulesGo.AddComponent<GameRulesModal>();
            }
            GameRulesModal.Instance.Show();
        }

        public void OnSettingsClicked()
        {
            Debug.Log("[HomeScreenController] Settings Button clicked -> Opening Settings Modal");
            if (SettingsModal.Instance == null)
            {
                var settingsGo = new GameObject("[SettingsModal]");
                settingsGo.AddComponent<SettingsModal>();
            }
            SettingsModal.Instance.Show();
        }
    }
}
