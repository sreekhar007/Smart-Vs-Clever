using System;
using System.Collections;
using CleverVsSmart.Containers.SecureServices.Audio;
using CleverVsSmart.Containers.SecureServices.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Handles Android Edge Swipe-to-Go-Back Gestures AND Bottom 3-Button Navigation Bar Back Presses.
    /// - Home Screen: closes any open popup first; if none are open, opens a Jungle-styled "QUIT GAME?" modal.
    /// - In-Game: safely opens LeaveMatchConfirmModal (or closes it if already open).
    /// - Automatically ignores Back while a full-screen ad is playing.
    /// </summary>
    public class AndroidBackNavigationController : MonoBehaviour
    {
        public static AndroidBackNavigationController Instance { get; private set; }
        public static bool IsQuitModalOpen => Instance != null && Instance._quitModalRoot != null && Instance._quitModalRoot.activeInHierarchy;

        // Jungle Carved-Wood & Golden Parchment Palette
        private static readonly Color ColBackdrop = new Color(0.05f, 0.02f, 0.005f, 0.76f);
        private static readonly Color ColWoodOuter = new Color(0.84f, 0.42f, 0.07f, 1f);
        private static readonly Color ColWoodInnerRim = new Color(0.46f, 0.20f, 0.04f, 1f);
        private static readonly Color ColDarkMahogany = new Color(0.28f, 0.12f, 0.04f, 1f);
        private static readonly Color ColParchment = new Color(0.97f, 0.88f, 0.68f, 1f);
        private static readonly Color ColInk = new Color(0.22f, 0.10f, 0.03f, 1f);
        private static readonly Color ColEmerald = new Color(0.14f, 0.72f, 0.26f, 1f);
        private static readonly Color ColCoralRed = new Color(0.88f, 0.20f, 0.14f, 1f);

        private GameObject _quitModalRoot;
        private RectTransform _windowRt;
        private Coroutine _popRoutine;
        private float _lastBackTime = -10f;

        private static Sprite _roundedRectSprite;
        private static Sprite _circleSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<AndroidBackNavigationController>() == null)
            {
                var go = new GameObject("[AndroidBackNavigationController]");
                go.AddComponent<AndroidBackNavigationController>();
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (Instance == this) Instance = null;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            HideQuitModal();
        }

        private void Update()
        {
            if (!WasAndroidBackPressedThisFrame()) return;

            // Debounce rapid double-gesture triggers
            if (Time.unscaledTime - _lastBackTime < 0.22f) return;
            _lastBackTime = Time.unscaledTime;

            // Never intercept Back while a full-screen ad is playing
            if (LevelPlayMediationService.IsFullScreenAdShowing) return;

            HandleBackNavigation();
        }

        /// <summary>
        /// Supports BOTH Android swipe-back gestures and 3-button bottom navigation Back button
        /// across both the New Input System and Legacy Input Manager.
        /// </summary>
        private static bool WasAndroidBackPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape))
                return true;
#endif
            return false;
        }

        private void HandleBackNavigation()
        {
            // 1. If our Quit Game modal is already open, Back closes it
            if (IsQuitModalOpen)
            {
                AudioManager.Instance?.PlayButtonClick();
                HideQuitModal();
                return;
            }

            // 2. Close any global overlay modals first
            if (FreeAdsModal.IsOpen && FreeAdsModal.Instance != null)
            {
                AudioManager.Instance?.PlayButtonClick();
                FreeAdsModal.Instance.Hide();
                return;
            }

            if (CreditsModal.Instance != null && CreditsModal.IsOpen)
            {
                AudioManager.Instance?.PlayButtonClick();
                CreditsModal.Instance.Hide();
                return;
            }

            if (PlayerProfileSideDrawer.Instance != null && PlayerProfileSideDrawer.IsOpen)
            {
                AudioManager.Instance?.PlayButtonClick();
                PlayerProfileSideDrawer.Instance.Close();
                return;
            }

            string sceneName = SceneManager.GetActiveScene().name;

            // 3. In-Game Scene: open/close LeaveMatchConfirmModal safely
            if (sceneName == "MainGameesceeen" || sceneName == "MainGameScene")
            {
                if (LeaveMatchConfirmModal.IsOpen && LeaveMatchConfirmModal.Instance != null)
                {
                    AudioManager.Instance?.PlayButtonClick();
                    LeaveMatchConfirmModal.Instance.Hide();
                    return;
                }

                if (GameManager.Instance != null)
                {
                    AudioManager.Instance?.PlayButtonClick();
                    bool isOnline = GameManager.IsOnlineMatch;
                    LeaveMatchConfirmModal.ShowConfirm(isOnline, () =>
                    {
                        SceneManager.LoadScene("HomeSceen");
                    });
                }
                return;
            }

            // 4. Home Screen: close any open Home popups first; otherwise open "QUIT GAME?" modal
            if (sceneName == "HomeSceen" || sceneName == "HomeScreen" || sceneName == "Home")
            {
                if (TryCloseActiveHomePopup())
                {
                    AudioManager.Instance?.PlayButtonClick();
                    return;
                }

                AudioManager.Instance?.PlayButtonClick();
                ShowQuitModal();
                return;
            }

            // 5. Any secondary scene (e.g. Online_Sceen / Random lobby): return cleanly to Home Screen
            AudioManager.Instance?.PlayButtonClick();
            SceneManager.LoadScene("HomeSceen");
        }

        private static bool TryCloseActiveHomePopup()
        {
            string[] knownPopupNames =
            {
                "customroomtimer",
                "StorePopup",
                "ShopPopup",
                "SettingsPopup",
                "LeaderboardPopup",
                "HowToPlayPopup",
                "DailyRewardPopup",
                "DailyLoginRewardPopup"
            };

            foreach (string popupName in knownPopupNames)
            {
                var go = GameObject.Find(popupName);
                if (go != null && go.activeInHierarchy)
                {
                    go.SetActive(false);
                    return true;
                }
            }
            return false;
        }

        public void ShowQuitModal()
        {
            if (_quitModalRoot == null) BuildQuitModalUI();
            _quitModalRoot.SetActive(true);
            if (_popRoutine != null) StopCoroutine(_popRoutine);
            _popRoutine = StartCoroutine(PopInRoutine());
        }

        public void HideQuitModal()
        {
            if (_popRoutine != null)
            {
                StopCoroutine(_popRoutine);
                _popRoutine = null;
            }
            if (_quitModalRoot != null) _quitModalRoot.SetActive(false);
        }

        private void ConfirmQuitGame()
        {
            AudioManager.Instance?.PlayButtonClick();
            try
            {
                AdManager.OnSessionEnd();
            }
            catch { }

            Debug.Log("[AndroidBackNavigationController] Player confirmed Quit Game.");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private IEnumerator PopInRoutine()
        {
            if (_windowRt == null) yield break;
            float dur = 0.24f;
            float el = 0f;
            while (el < dur)
            {
                el += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(el / dur);
                const float c1 = 1.65f;
                const float c3 = c1 + 1f;
                float ease = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);
                _windowRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.70f, 1.0f, ease);
                yield return null;
            }
            _windowRt.localScale = Vector3.one;
            _popRoutine = null;
        }

        #region Jungle Carved-Wood Quit Modal UI

        private void BuildQuitModalUI()
        {
            var canvasGo = new GameObject("QuitGameModalCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 290;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            _quitModalRoot = canvasGo;

            // Backdrop dim (tap outside to cancel)
            var dimGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            dimGo.transform.SetParent(canvasGo.transform, false);
            StretchFill(dimGo.GetComponent<RectTransform>(), 0f, 0f);
            dimGo.GetComponent<Image>().color = ColBackdrop;
            dimGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                HideQuitModal();
            });

            // Carved Jungle Wood Frame
            var winGo = new GameObject("QuitWoodWindow", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(canvasGo.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(640f, 360f);
            _windowRt.anchoredPosition = Vector2.zero;

            var winImg = winGo.GetComponent<Image>();
            winImg.sprite = GetRoundedRectSprite();
            winImg.type = Image.Type.Sliced;
            winImg.color = ColWoodOuter;
            var winOut = winGo.AddComponent<Outline>();
            winOut.effectColor = new Color(0.18f, 0.07f, 0.01f, 1f);
            winOut.effectDistance = new Vector2(4f, -4f);

            var rimGo = new GameObject("BevelRim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(winGo.transform, false);
            StretchFill(rimGo.GetComponent<RectTransform>(), 12f, 12f);
            var rimImg = rimGo.GetComponent<Image>();
            rimImg.sprite = GetRoundedRectSprite();
            rimImg.type = Image.Type.Sliced;
            rimImg.color = ColWoodInnerRim;

            var innerGo = new GameObject("ParchmentInterior", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(rimGo.transform, false);
            StretchFill(innerGo.GetComponent<RectTransform>(), 5f, 5f);
            var inImg = innerGo.GetComponent<Image>();
            inImg.sprite = GetRoundedRectSprite();
            inImg.type = Image.Type.Sliced;
            inImg.color = ColParchment;

            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;

            // Message
            var msgTxt = CreateLabel(innerGo.transform, "Msg", "Are you sure you want to quit\nSMART VS CLEVER?", 28f, font, ColInk);
            var msgRt = msgTxt.rectTransform;
            msgRt.anchorMin = new Vector2(0.08f, 0.42f);
            msgRt.anchorMax = new Vector2(0.92f, 0.84f);
            msgRt.offsetMin = Vector2.zero;
            msgRt.offsetMax = Vector2.zero;

            // Buttons Row: STAY (Emerald) + QUIT (Coral Red)
            var btnRow = new GameObject("ButtonsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRow.transform.SetParent(innerGo.transform, false);
            var rowRt = btnRow.GetComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0.08f, 0.12f);
            rowRt.anchorMax = new Vector2(0.92f, 0.36f);
            rowRt.offsetMin = Vector2.zero;
            rowRt.offsetMax = Vector2.zero;
            var hlg = btnRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 24f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            CreateActionButton(btnRow.transform, "STAY", ColEmerald, new Color(0.04f, 0.30f, 0.08f, 1f), font, () =>
            {
                AudioManager.Instance?.PlayButtonClick();
                HideQuitModal();
            });
            CreateActionButton(btnRow.transform, "QUIT", ColCoralRed, new Color(0.38f, 0.06f, 0.04f, 1f), font, ConfirmQuitGame);

            // Top Overlapping Header Ribbon
            var ribGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            ribGo.transform.SetParent(winGo.transform, false);
            var ribRt = ribGo.GetComponent<RectTransform>();
            ribRt.anchorMin = new Vector2(0.5f, 1f);
            ribRt.anchorMax = new Vector2(0.5f, 1f);
            ribRt.pivot = new Vector2(0.5f, 0.5f);
            ribRt.anchoredPosition = new Vector2(0f, -4f);
            ribRt.sizeDelta = new Vector2(360f, 62f);
            var ribImg = ribGo.GetComponent<Image>();
            ribImg.sprite = GetRoundedRectSprite();
            ribImg.type = Image.Type.Sliced;
            ribImg.color = new Color(0.80f, 0.34f, 0.05f, 1f);
            var ribOut = ribGo.AddComponent<Outline>();
            ribOut.effectColor = ColDarkMahogany;
            ribOut.effectDistance = new Vector2(3f, -3f);

            var titleTxt = CreateLabel(ribGo.transform, "Title", "QUIT GAME?", 28f, font, Color.white);
            titleTxt.outlineWidth = 0.22f;
            titleTxt.outlineColor = new Color32(42, 16, 4, 255);
            StretchFill(titleTxt.rectTransform, 10f, 4f);

            // Red Circular 'X' Close Button
            var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(winGo.transform, false);
            var closeRt = closeGo.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 1f);
            closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(0.5f, 0.5f);
            closeRt.anchoredPosition = new Vector2(-10f, -10f);
            closeRt.sizeDelta = new Vector2(54f, 54f);
            var closeImg = closeGo.GetComponent<Image>();
            closeImg.sprite = GetCircleSprite();
            closeImg.color = ColCoralRed;
            var closeOut = closeGo.AddComponent<Outline>();
            closeOut.effectColor = ColDarkMahogany;
            closeOut.effectDistance = new Vector2(3f, -3f);
            closeGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                HideQuitModal();
            });

            var xTxt = CreateLabel(closeGo.transform, "X", "X", 26f, font, Color.white);
            xTxt.outlineWidth = 0.22f;
            xTxt.outlineColor = new Color32(42, 8, 4, 255);
            StretchFill(xTxt.rectTransform, 0f, 0f);

            _quitModalRoot.SetActive(false);
        }

        private static void CreateActionButton(Transform parent, string label, Color bgColor, Color outlineColor, TMP_FontAsset font, Action onClick)
        {
            var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = GetRoundedRectSprite();
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = outlineColor;
            outline.effectDistance = new Vector2(3f, -3f);

            go.GetComponent<Button>().onClick.AddListener(() => onClick?.Invoke());

            var txt = CreateLabel(go.transform, "Lbl", label, 26f, font, Color.white);
            txt.outlineWidth = 0.20f;
            txt.outlineColor = new Color32(28, 12, 4, 255);
            StretchFill(txt.rectTransform, 8f, 4f);
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float fontSize, TMP_FontAsset font, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void StretchFill(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        private static Sprite GetRoundedRectSprite()
        {
            if (_roundedRectSprite != null) return _roundedRectSprite;
            const int size = 48;
            const int rad = 12;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Max(0, Mathf.Max(rad - x, x - (size - 1 - rad)));
                    int dy = Mathf.Max(0, Mathf.Max(rad - y, y - (size - 1 - rad)));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(rad + 0.5f - dist);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _roundedRectSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(rad, rad, rad, rad));
            return _roundedRectSprite;
        }

        private static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;
            const int size = 48;
            float half = (size - 1) * 0.5f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float a = Mathf.Clamp01(half + 0.5f - dist);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _circleSprite;
        }

        #endregion
    }
}
