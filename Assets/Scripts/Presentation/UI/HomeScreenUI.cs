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
            SetupButton(offlineButton, OnOfflineClicked, "Offline Mode");
            SetupButton(onlineButton, OnOnlineClicked, "Online Mode");
        }

        private void SetupButton(GameObject btnGo, UnityEngine.Events.UnityAction action, string label)
        {
            if (btnGo == null)
            {
                Debug.LogWarning($"[HomeScreenUI] Could not find GameObject for {label} button!");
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
    }
}
