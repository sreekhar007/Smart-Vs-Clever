using CleverVsSmart.Core.Enums;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Non-blocking 3-step interactive First-Time User Experience (FTUE) tutorial.
    /// Auto-runs once for brand-new players across ALL modes (Offline, Random Lobby/Bot, and Online Custom Room).
    /// Waits for PreMatchBiddingModal to close before showing, monitors live player moves:
    /// Step 1: Select a tile -> Step 2: Rotate a tile -> Step 3: Form a square to unlock tokens!
    /// Press F9 anytime (or Tools -> CleverVsSmart -> Reset Tutorial) to reset & test the live tutorial as an existing user.
    /// </summary>
    public class FirstTimeTutorialOverlay : MonoBehaviour
    {
        public const string TutorialCompletedKey = "CvS_FTUE_Completed";
        public static FirstTimeTutorialOverlay Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;

            // Persistent F9 dev hotkey listener so existing users can reset & test tutorials in any mode
            if (FindFirstObjectByType<TutorialHotkeyListener>() == null)
            {
                var keyGo = new GameObject("[TutorialHotkeyListener]");
                DontDestroyOnLoad(keyGo);
                keyGo.AddComponent<TutorialHotkeyListener>();
            }

            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (scene.name != "MainGameesceeen" && scene.name != "MainGameScene") return;
            if (PlayerPrefs.GetInt(TutorialCompletedKey, 0) == 1) return;

            SpawnOverlay();
        }

        /// <summary>
        /// Resets tutorial completion and immediately launches the live tutorial if currently in a match.
        /// Triggered via F9 key or Tools -> CleverVsSmart -> Reset Tutorial (FTUE).
        /// </summary>
        public static void ResetAndTriggerForTesting()
        {
            PlayerPrefs.SetInt(TutorialCompletedKey, 0);
            PlayerPrefs.Save();
            Debug.Log("<color=#33FF99><b>[FirstTimeTutorialOverlay] Tutorial RESET via F9! Will monitor moves in any mode.</b></color>");

            string activeScene = SceneManager.GetActiveScene().name;
            if (activeScene == "MainGameesceeen" || activeScene == "MainGameScene")
            {
                if (Instance != null)
                {
                    Instance.RestartSteps();
                }
                else
                {
                    SpawnOverlay();
                }
            }
        }

#if UNITY_EDITOR
        [MenuItem("Tools/CleverVsSmart/Reset Tutorial (FTUE)")]
        public static void ResetTutorialMenu()
        {
            ResetAndTriggerForTesting();
        }
#endif

        private static void SpawnOverlay()
        {
            if (FindFirstObjectByType<FirstTimeTutorialOverlay>() == null)
            {
                var go = new GameObject("[FirstTimeTutorialOverlay]");
                go.AddComponent<FirstTimeTutorialOverlay>();
            }
        }

        private GameObject _bannerGo;
        private TextMeshProUGUI _stepTitleText;
        private TextMeshProUGUI _stepDescText;
        private GameObject _gotItBtnGo;

        private int _currentStep = 1;
        private TilePieceView _initialSelectedTile;
        private bool _subscribedToGrid = false;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else { Destroy(gameObject); return; }

            BuildOverlayUI();
        }

        private void Start()
        {
            RestartSteps();
        }

        public void RestartSteps()
        {
            if (GameManager.Instance != null && GameManager.Instance.BoardGridView != null)
            {
                _initialSelectedTile = GameManager.Instance.BoardGridView.SelectedTile;
            }
            TrySubscribeToGrid();
            SetStep(1);
            UpdateVisibilityForBidding();
        }

        private void Update()
        {
            if (_bannerGo == null) return;

            UpdateVisibilityForBidding();
            if (!_bannerGo.activeSelf) return;

            TrySubscribeToGrid();

            if (_currentStep == 1 && GameManager.Instance != null && GameManager.Instance.BoardGridView != null)
            {
                var currentSelected = GameManager.Instance.BoardGridView.SelectedTile;
                if (currentSelected != null && currentSelected != _initialSelectedTile)
                {
                    SetStep(2);
                }
            }
        }

        private void UpdateVisibilityForBidding()
        {
            if (_bannerGo == null) return;
            bool shouldShow = !PreMatchBiddingModal.IsBiddingActive;
            if (_bannerGo.activeSelf != shouldShow)
            {
                _bannerGo.SetActive(shouldShow);
                if (shouldShow && GameManager.Instance?.BoardGridView != null && _currentStep == 1)
                {
                    _initialSelectedTile = GameManager.Instance.BoardGridView.SelectedTile;
                }
            }
        }

        private void OnDestroy()
        {
            if (_subscribedToGrid && GameManager.Instance != null && GameManager.Instance.GridModel != null)
            {
                GameManager.Instance.GridModel.OnTileRotated -= HandleTileRotated;
                GameManager.Instance.GridModel.OnVertexStateChanged -= HandleVertexRevealed;
                _subscribedToGrid = false;
            }
            if (Instance == this) Instance = null;
        }

        private void TrySubscribeToGrid()
        {
            if (_subscribedToGrid) return;
            if (GameManager.Instance != null && GameManager.Instance.GridModel != null)
            {
                GameManager.Instance.GridModel.OnTileRotated -= HandleTileRotated;
                GameManager.Instance.GridModel.OnTileRotated += HandleTileRotated;
                GameManager.Instance.GridModel.OnVertexStateChanged -= HandleVertexRevealed;
                GameManager.Instance.GridModel.OnVertexStateChanged += HandleVertexRevealed;
                _subscribedToGrid = true;
            }
        }

        private void HandleTileRotated(int x, int y, TileOrientation newOrientation, RotationDirection direction)
        {
            if (PreMatchBiddingModal.IsBiddingActive) return;
            if (_currentStep == 1 || _currentStep == 2)
            {
                SetStep(3);
            }
        }

        private void HandleVertexRevealed(int u, int v, TokenType token, VertexState state, int pointDelta)
        {
            if (state == VertexState.Hidden) return;
            if (_currentStep == 3 && _stepDescText != null)
            {
                _stepTitleText.text = "NICE SQUARE!";
                _stepDescText.text = "You unlocked a hidden reward! Keep making squares to score and win.";
            }
        }

        private void SetStep(int step)
        {
            _currentStep = step;
            if (_stepTitleText == null || _stepDescText == null) return;

            if (step == 1)
            {
                _stepTitleText.text = "STEP 1 / 3  •  SELECT A TILE";
                _stepDescText.text = "Tap any tile on the board to select it.";
                if (_gotItBtnGo != null) _gotItBtnGo.SetActive(false);
            }
            else if (step == 2)
            {
                _stepTitleText.text = "STEP 2 / 3  •  ROTATE THE TILE";
                _stepDescText.text = "Tap a Rotate button to rotate the tile and try to make a square!";
                if (_gotItBtnGo != null) _gotItBtnGo.SetActive(false);
            }
            else
            {
                _stepTitleText.text = "STEP 3 / 3  •  MAKE A SQUARE";
                _stepDescText.text = "Connect 4 blue lines around a '?' to make a square & win Coins, Gems or 2x!";
                if (_gotItBtnGo != null) _gotItBtnGo.SetActive(true);
            }
        }

        private void DismissAndSave(bool markCompleted)
        {
            if (markCompleted)
            {
                PlayerPrefs.SetInt(TutorialCompletedKey, 1);
                PlayerPrefs.Save();
            }
            if (_bannerGo != null) _bannerGo.SetActive(false);
            Destroy(gameObject);
        }

        private void BuildOverlayUI()
        {
            var canvasGo = new GameObject("FTUE_Canvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Slim Semi-Transparent Non-Blocking Bottom-Center Tutorial Card (lets players see & tap bottom tiles through it!)
            _bannerGo = new GameObject("TutorialBanner", typeof(RectTransform), typeof(Image));
            _bannerGo.transform.SetParent(canvasGo.transform, false);
            var rect = _bannerGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(820, 84);
            rect.anchoredPosition = new Vector2(0, 8);
            var bgImg = _bannerGo.GetComponent<Image>();
            bgImg.color = new Color(0.14f, 0.07f, 0.02f, 0.62f);
            bgImg.raycastTarget = false; // Never block tile taps behind the banner!

            var outline = _bannerGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.98f, 0.78f, 0.22f, 0.80f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Title
            var titleGo = new GameObject("StepTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(_bannerGo.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 1f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.pivot = new Vector2(0.5f, 1f);
            tRect.sizeDelta = new Vector2(-180, 28);
            tRect.anchoredPosition = new Vector2(-65, -6);
            _stepTitleText = titleGo.GetComponent<TextMeshProUGUI>();
            _stepTitleText.fontSize = 18;
            _stepTitleText.fontStyle = FontStyles.Bold;
            _stepTitleText.color = new Color(1f, 0.88f, 0.30f);
            _stepTitleText.alignment = TextAlignmentOptions.Left;
            _stepTitleText.raycastTarget = false;
            _stepTitleText.outlineWidth = 0.22f;
            _stepTitleText.outlineColor = new Color32(20, 10, 4, 255);

            // Description
            var descGo = new GameObject("StepDesc", typeof(RectTransform), typeof(TextMeshProUGUI));
            descGo.transform.SetParent(_bannerGo.transform, false);
            var dRect = descGo.GetComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0f, 0f);
            dRect.anchorMax = new Vector2(1f, 1f);
            dRect.offsetMin = new Vector2(22, 8);
            dRect.offsetMax = new Vector2(-190, -32);
            _stepDescText = descGo.GetComponent<TextMeshProUGUI>();
            _stepDescText.fontSize = 20;
            _stepDescText.enableAutoSizing = true;
            _stepDescText.fontSizeMin = 14;
            _stepDescText.fontSizeMax = 20;
            _stepDescText.fontStyle = FontStyles.Bold;
            _stepDescText.color = Color.white;
            _stepDescText.alignment = TextAlignmentOptions.MidlineLeft;
            _stepDescText.raycastTarget = false;
            _stepDescText.outlineWidth = 0.22f;
            _stepDescText.outlineColor = new Color32(20, 10, 4, 255);

            // Skip Button (Top-Right of card)
            var skipGo = CreateButton(_bannerGo.transform, "SKIP", new Vector2(352, 18), new Vector2(86, 30), new Color(0.45f, 0.25f, 0.14f, 0.88f), () => DismissAndSave(true));
            skipGo.GetComponentInChildren<TextMeshProUGUI>().fontSize = 15;

            // Got It Button (Shown on Step 3)
            _gotItBtnGo = CreateButton(_bannerGo.transform, "GOT IT!", new Vector2(325, -18), new Vector2(142, 38), new Color(0.18f, 0.72f, 0.28f, 0.94f), () => DismissAndSave(true));
            _gotItBtnGo.GetComponentInChildren<TextMeshProUGUI>().fontSize = 18;
            _gotItBtnGo.SetActive(false);
        }

        private GameObject CreateButton(Transform parent, string label, Vector2 pos, Vector2 size, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var rt = btnGo.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            btnGo.GetComponent<Image>().color = bgColor;
            btnGo.GetComponent<Button>().onClick.AddListener(onClick);

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblGo.transform.SetParent(btnGo.transform, false);
            var lrt = lblGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.sizeDelta = Vector2.zero;

            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 20;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            return btnGo;
        }
    }

    /// <summary>
    /// Persistent hotkey listener (F9) so developers/existing users can reset & test the live tutorial in any mode.
    /// </summary>
    public class TutorialHotkeyListener : MonoBehaviour
    {
        private void Update()
        {
            bool pressed = false;
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.f9Key.wasPressedThisFrame)
            {
                pressed = true;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F9))
            {
                pressed = true;
            }
#endif
            if (pressed)
            {
                FirstTimeTutorialOverlay.ResetAndTriggerForTesting();
            }
        }
    }
}
