using CleverVsSmart.Core.Enums;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Non-blocking 3-step interactive First-Time User Experience (FTUE) tutorial.
    /// Auto-runs once for brand-new players on their first offline match (never interrupts online matches).
    /// Step 1: Select a tile -> Step 2: Rotate a tile -> Step 3: Form a square to unlock tokens!
    /// Built with zero raw emojis to prevent missing-glyph boxes on mobile.
    /// </summary>
    public class FirstTimeTutorialOverlay : MonoBehaviour
    {
        public const string TutorialCompletedKey = "CvS_FTUE_Completed";
        public static FirstTimeTutorialOverlay Instance { get; private set; }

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
            if (scene.name != "MainGameesceeen" && scene.name != "MainGameScene") return;
            if (GameManager.IsOnlineMatch) return;
            if (PlayerPrefs.GetInt(TutorialCompletedKey, 0) == 1) return;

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
        private bool _subscribedToRotation = false;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else { Destroy(gameObject); return; }

            BuildOverlayUI();
        }

        private void Start()
        {
            if (GameManager.Instance != null && GameManager.Instance.BoardGridView != null)
            {
                _initialSelectedTile = GameManager.Instance.BoardGridView.SelectedTile;
            }
            TrySubscribeToRotation();
            SetStep(1);
        }

        private void Update()
        {
            if (_bannerGo == null || !_bannerGo.activeSelf) return;

            if (GameManager.IsOnlineMatch)
            {
                DismissAndSave(false);
                return;
            }

            TrySubscribeToRotation();

            if (_currentStep == 1 && GameManager.Instance != null && GameManager.Instance.BoardGridView != null)
            {
                var currentSelected = GameManager.Instance.BoardGridView.SelectedTile;
                if (currentSelected != null && currentSelected != _initialSelectedTile)
                {
                    SetStep(2);
                }
            }
        }

        private void OnDestroy()
        {
            if (_subscribedToRotation && GameManager.Instance != null && GameManager.Instance.GridModel != null)
            {
                GameManager.Instance.GridModel.OnTileRotated -= HandleTileRotated;
                _subscribedToRotation = false;
            }
            if (Instance == this) Instance = null;
        }

        private void TrySubscribeToRotation()
        {
            if (_subscribedToRotation) return;
            if (GameManager.Instance != null && GameManager.Instance.GridModel != null)
            {
                GameManager.Instance.GridModel.OnTileRotated -= HandleTileRotated;
                GameManager.Instance.GridModel.OnTileRotated += HandleTileRotated;
                _subscribedToRotation = true;
            }
        }

        private void HandleTileRotated(int x, int y, TileOrientation newOrientation, RotationDirection direction)
        {
            if (_currentStep == 1 || _currentStep == 2)
            {
                SetStep(3);
            }
        }

        private void SetStep(int step)
        {
            _currentStep = step;
            if (_stepTitleText == null || _stepDescText == null) return;

            if (step == 1)
            {
                _stepTitleText.text = "QUICK GUIDE  (1 / 3)";
                _stepDescText.text = "Tap any tile on the board to select it!";
                if (_gotItBtnGo != null) _gotItBtnGo.SetActive(false);
            }
            else if (step == 2)
            {
                _stepTitleText.text = "QUICK GUIDE  (2 / 3)";
                _stepDescText.text = "Great! Now tap a Rotate button to spin the L-pipe!";
                if (_gotItBtnGo != null) _gotItBtnGo.SetActive(false);
            }
            else
            {
                _stepTitleText.text = "QUICK GUIDE  (3 / 3)";
                _stepDescText.text = "Awesome! Connect 4 pipes into a square to unlock Coins, Gems & Bonus Moves!";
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

            // Compact Non-Blocking Bottom-Center Tutorial Card
            _bannerGo = new GameObject("TutorialBanner", typeof(RectTransform), typeof(Image));
            _bannerGo.transform.SetParent(canvasGo.transform, false);
            var rect = _bannerGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(860, 118);
            rect.anchoredPosition = new Vector2(0, 20);
            _bannerGo.GetComponent<Image>().color = new Color(0.06f, 0.11f, 0.20f, 0.94f);

            var outline = _bannerGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.20f, 0.90f, 0.55f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Title
            var titleGo = new GameObject("StepTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(_bannerGo.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 1f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.pivot = new Vector2(0.5f, 1f);
            tRect.sizeDelta = new Vector2(-180, 34);
            tRect.anchoredPosition = new Vector2(-50, -10);
            _stepTitleText = titleGo.GetComponent<TextMeshProUGUI>();
            _stepTitleText.fontSize = 20;
            _stepTitleText.fontStyle = FontStyles.Bold;
            _stepTitleText.color = new Color(0.25f, 0.95f, 0.60f);
            _stepTitleText.alignment = TextAlignmentOptions.Left;

            // Description
            var descGo = new GameObject("StepDesc", typeof(RectTransform), typeof(TextMeshProUGUI));
            descGo.transform.SetParent(_bannerGo.transform, false);
            var dRect = descGo.GetComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0f, 0f);
            dRect.anchorMax = new Vector2(1f, 1f);
            dRect.offsetMin = new Vector2(24, 14);
            dRect.offsetMax = new Vector2(-210, -44);
            _stepDescText = descGo.GetComponent<TextMeshProUGUI>();
            _stepDescText.fontSize = 22;
            _stepDescText.fontStyle = FontStyles.Bold;
            _stepDescText.color = Color.white;
            _stepDescText.alignment = TextAlignmentOptions.MidlineLeft;

            // Skip Button (Top-Right of card)
            var skipGo = CreateButton(_bannerGo.transform, "SKIP", new Vector2(365, 28), new Vector2(95, 36), new Color(0.35f, 0.40f, 0.48f), () => DismissAndSave(true));
            skipGo.GetComponentInChildren<TextMeshProUGUI>().fontSize = 16;

            // Got It Button (Shown on Step 3)
            _gotItBtnGo = CreateButton(_bannerGo.transform, "GOT IT!", new Vector2(335, -20), new Vector2(160, 48), new Color(0.15f, 0.78f, 0.38f), () => DismissAndSave(true));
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
}
