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
                               GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_8") ??
                               GameObject.Find("Online_Button");
            }

            if (offlineButton == null)
            {
                offlineButton = GameObject.Find("offline_button") ?? 
                                GameObject.Find("Smart vs Clever Game UI Sprite Sheet (1)_13") ??
                                GameObject.Find("Offline_Button");
            }
        }

        private void WireButtons()
        {
            SetupButton(onlineButton, OnOnlineClicked, "Online Button");
            SetupButton(offlineButton, OnOfflineClicked, "Offline Button");
        }

        private void SetupButton(GameObject btnGo, UnityEngine.Events.UnityAction action, string label)
        {
            if (btnGo == null) return;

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
    }
}
