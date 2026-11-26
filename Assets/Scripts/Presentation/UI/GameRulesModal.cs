using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Illustrated "HOW TO PLAY & RULES" Popup Modal using sliced sprites from Assets/Rules_Atlas
    /// (auto-linked via Resources/RulesModalSkin.asset).
    /// Matches the jungle wooden-frame + 4 parchment rule cards + colorful banners & icons design.
    /// </summary>
    public class GameRulesModal : MonoBehaviour
    {
        public static GameRulesModal Instance { get; private set; }

        [Header("Optional: Assign Your Own Hand-Designed Rules Popup")]
        [Tooltip("If you design your own Rules Popup in the Scene Canvas, drag its root GameObject here (or name it 'RulesPopup') and GameRulesModal will open it instead of the auto-generated UI.")]
        [SerializeField] private GameObject customPopupRoot;

        private Canvas _canvas;
        private GameObject _modalRoot;
        private RectTransform _windowRect;
        private RulesModalSkin _skin;
        private Coroutine _popCoroutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[GameRulesModal]");
                go.AddComponent<GameRulesModal>();
                Debug.Log("[GameRulesModal] Auto-bootstrapped.");
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                _skin = Resources.Load<RulesModalSkin>("RulesModalSkin");
                BuildUI();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        public void Show()
        {
            // 1. Check if the user built a custom hand-designed "RulesPopup" in the active Scene Canvas
            if (customPopupRoot == null)
            {
                foreach (var rootObj in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                {
                    var found = FindChildRecursive(rootObj.transform, "RulesPopup");
                    if (found != null)
                    {
                        customPopupRoot = found.gameObject;
                        break;
                    }
                }
            }

            if (customPopupRoot != null)
            {
                // Activate target, all parents (including Canvas), and first child if target is Canvas
                Transform p = customPopupRoot.transform;
                while (p != null)
                {
                    if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
                    p = p.parent;
                }
                if (customPopupRoot.GetComponent<Canvas>() != null && customPopupRoot.transform.childCount > 0)
                {
                    customPopupRoot.transform.GetChild(0).gameObject.SetActive(true);
                }

                HomeButtonAction.FitPopupToAnyScreen(customPopupRoot);
                var frameTransform = FindChildRecursive(customPopupRoot.transform, "Frame");
                _windowRect = (frameTransform != null ? frameTransform.GetComponent<RectTransform>() : null)
                              ?? customPopupRoot.GetComponent<RectTransform>();
                if (_popCoroutine != null) StopCoroutine(_popCoroutine);
                _popCoroutine = StartCoroutine(PopInRoutine());
                return;
            }

            // 2. Fallback: Auto-generated illustrated UI
            if (_skin == null)
            {
                _skin = Resources.Load<RulesModalSkin>("RulesModalSkin");
            }
            if (_modalRoot == null)
            {
                BuildUI();
            }

            _modalRoot.SetActive(true);
            if (_popCoroutine != null) StopCoroutine(_popCoroutine);
            _popCoroutine = StartCoroutine(PopInRoutine());
        }

        public void Hide()
        {
            if (_popCoroutine != null)
            {
                StopCoroutine(_popCoroutine);
                _popCoroutine = null;
            }
            if (customPopupRoot != null)
            {
                customPopupRoot.SetActive(false);
            }
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var result = FindChildRecursive(parent.GetChild(i), targetName);
                if (result != null) return result;
            }
            return null;
        }

        private Vector3 _cachedWindowScale = Vector3.one;
        private bool _hasCachedWindowScale = false;

        private IEnumerator PopInRoutine()
        {
            if (_windowRect == null) yield break;
            if (!_hasCachedWindowScale)
            {
                _cachedWindowScale = _windowRect.localScale;
                _hasCachedWindowScale = true;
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
                _windowRect.localScale = _cachedWindowScale * Mathf.LerpUnclamped(0.78f, 1.0f, ease);
                yield return null;
            }
            _windowRect.localScale = _cachedWindowScale;
            _popCoroutine = null;
        }

        #region UI Construction

        private void BuildUI()
        {
            var canvasGo = new GameObject("GameRulesCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 96;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // 1. Fullscreen Dimmed Backdrop (tap outside to close)
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalRoot.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.02f, 0.02f, 0.03f, 0.78f);
            _modalRoot.GetComponent<Button>().onClick.AddListener(Hide);

            // 2. Main Window Container (1480 x 920 — matches mockup aspect & scale on 1920x1080)
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            _windowRect = winGo.GetComponent<RectTransform>();
            _windowRect.sizeDelta = new Vector2(1480, 920);
            _windowRect.anchoredPosition = new Vector2(0, 0);
            winGo.GetComponent<Image>().color = Color.clear;

            // Prevent clicks inside window from closing via backdrop
            var winBlockBtn = winGo.AddComponent<Button>();
            winBlockBtn.transition = Selectable.Transition.None;

            // Illustrated Wooden Leaf Frame (includes the rounded warm sand interior!)
            if (_skin != null && _skin.windowFrame != null)
            {
                var frameGo = new GameObject("WoodenFrame", typeof(RectTransform), typeof(Image));
                frameGo.transform.SetParent(winGo.transform, false);
                var fRect = frameGo.GetComponent<RectTransform>();
                fRect.anchorMin = Vector2.zero;
                fRect.anchorMax = Vector2.one;
                fRect.offsetMin = Vector2.zero;
                fRect.offsetMax = Vector2.zero;
                var fImg = frameGo.GetComponent<Image>();
                fImg.sprite = _skin.windowFrame;
                fImg.preserveAspect = true;
                fImg.raycastTarget = false;
            }
            else
            {
                winGo.GetComponent<Image>().color = new Color(0.95f, 0.74f, 0.39f, 1f);
                var outline = winGo.AddComponent<Outline>();
                outline.effectColor = new Color(0.55f, 0.28f, 0.08f, 1f);
                outline.effectDistance = new Vector2(8f, -8f);
            }

            // 3. 4 Stacked Parchment Rule Cards (snugly inside the wooden frame interior!)
            var containerGo = new GameObject("RulesContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            containerGo.transform.SetParent(winGo.transform, false);
            var cRect = containerGo.GetComponent<RectTransform>();
            cRect.anchorMin = new Vector2(0.5f, 0.5f);
            cRect.anchorMax = new Vector2(0.5f, 0.5f);
            cRect.sizeDelta = new Vector2(1010, 620);
            cRect.anchoredPosition = new Vector2(0, 4);

            var vlg = containerGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Card 1: OBJECTIVE & TEAMS
            CreateIllustratedRuleCard(
                containerGo.transform,
                _skin != null ? _skin.icon1Teams : null,
                _skin != null ? _skin.banner1Blue : null,
                "1. OBJECTIVE & TEAMS",
                new Color(0.12f, 0.52f, 0.96f),
                "<color=#0D47A1><b>Smart (Blue)</b></color> competes against <color=#C65102><b>Clever (Orange)</b></color> on a 6x6 grid of 36 rotatable tiles.\n" +
                "The board contains <b>25 capturable vertex squares</b>. The player with the highest score when all squares are claimed wins the match!"
            );

            // Card 2: TURNS & MOVEMENT
            CreateIllustratedRuleCard(
                containerGo.transform,
                _skin != null ? _skin.icon2Turns : null,
                _skin != null ? _skin.banner2Orange : null,
                "2. TURNS & MOVEMENT",
                new Color(0.95f, 0.52f, 0.10f),
                "Players take turns with <b>2 base moves per turn</b>.\n" +
                "Tap any available tile to select it, then tap <b>Clockwise</b> or <b>Counter-Clockwise</b> to rotate lines into position."
            );

            // Card 3: CLOSING SQUARES & SCORING
            CreateIllustratedRuleCard(
                containerGo.transform,
                _skin != null ? _skin.icon3Squares : null,
                _skin != null ? _skin.banner3Green : null,
                "3. CLOSING SQUARES & SCORING",
                new Color(0.14f, 0.72f, 0.24f),
                "Connect the 4 surrounding tile edges around any center node to form a continuous closed loop. The player who completes the final 4th edge <b>captures the square</b>, revealing its hidden token and scoring points!"
            );

            // Card 4: TILE FREEZE & MYSTERY BOOSTS
            CreateIllustratedRuleCard(
                containerGo.transform,
                _skin != null ? _skin.icon4Boosts : null,
                _skin != null ? _skin.banner4Purple : null,
                "4. TILE FREEZE & MYSTERY BOOSTS",
                new Color(0.62f, 0.22f, 0.85f),
                "<b>Tile Freeze:</b> A tile rotated on your turn freezes temporarily so your opponent cannot instantly undo it.\n" +
                "<b>Mystery Boosts:</b> 15 mystery boosts are hidden beneath tiles! Uncovering one grants <b>+1, +2, or +3 bonus moves</b> immediately!"
            );

            // 4. Top Overhanging Wooden Header Ribbon ("HOW TO PLAY & RULES")
            var headerGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(winGo.transform, false);
            var hRect = headerGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0.5f, 1f);
            hRect.anchorMax = new Vector2(0.5f, 1f);
            hRect.pivot = new Vector2(0.5f, 0.5f);
            hRect.anchoredPosition = new Vector2(0, -48);
            hRect.sizeDelta = new Vector2(780, 140);
            var hImg = headerGo.GetComponent<Image>();
            if (_skin != null && _skin.headerRibbon != null)
            {
                hImg.sprite = _skin.headerRibbon;
                hImg.preserveAspect = true;
            }
            else
            {
                hImg.color = new Color(0.45f, 0.22f, 0.08f, 1f);
                CreateText(headerGo.transform, "<b>HOW TO PLAY & RULES</b>", 38, Vector2.zero, TextAlignmentOptions.Center, Color.white);
            }
            hImg.raycastTarget = false;

            // 5. Top-Right Overhanging Red X Close Button
            var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(winGo.transform, false);
            var clRect = closeGo.GetComponent<RectTransform>();
            clRect.anchorMin = new Vector2(1f, 1f);
            clRect.anchorMax = new Vector2(1f, 1f);
            clRect.pivot = new Vector2(0.5f, 0.5f);
            clRect.anchoredPosition = new Vector2(-175, -82);
            clRect.sizeDelta = new Vector2(110, 110);
            var clImg = closeGo.GetComponent<Image>();
            if (_skin != null && _skin.closeButton != null)
            {
                clImg.sprite = _skin.closeButton;
                clImg.preserveAspect = true;
            }
            else
            {
                clImg.color = new Color(0.85f, 0.16f, 0.14f, 1f);
                CreateText(closeGo.transform, "<b>X</b>", 36, Vector2.zero, TextAlignmentOptions.Center, Color.white);
            }
            closeGo.GetComponent<Button>().onClick.AddListener(Hide);

            // 6. Bottom Overhanging Green "GOT IT! LET'S PLAY >" Button
            var gotItGo = new GameObject("GotItBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            gotItGo.transform.SetParent(winGo.transform, false);
            var gRect = gotItGo.GetComponent<RectTransform>();
            gRect.anchorMin = new Vector2(0.5f, 0f);
            gRect.anchorMax = new Vector2(0.5f, 0f);
            gRect.pivot = new Vector2(0.5f, 0.5f);
            gRect.anchoredPosition = new Vector2(0, 56);
            gRect.sizeDelta = new Vector2(510, 120);
            var gImg = gotItGo.GetComponent<Image>();
            if (_skin != null && _skin.gotItButton != null)
            {
                gImg.sprite = _skin.gotItButton;
                gImg.preserveAspect = true;
            }
            else
            {
                gImg.color = new Color(0.14f, 0.72f, 0.20f, 1f);
                CreateText(gotItGo.transform, "<b>GOT IT! LET'S PLAY ></b>", 32, Vector2.zero, TextAlignmentOptions.Center, Color.white);
            }
            gotItGo.GetComponent<Button>().onClick.AddListener(Hide);

            _modalRoot.SetActive(false);
        }

        private void CreateIllustratedRuleCard(
            Transform parent,
            Sprite iconSprite,
            Sprite bannerSprite,
            string fallbackTitle,
            Color fallbackBannerColor,
            string bodyText)
        {
            var cardGo = new GameObject("RuleCard_" + fallbackTitle, typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(parent, false);

            var cardRect = cardGo.GetComponent<RectTransform>();
            cardRect.sizeDelta = new Vector2(1010f, 146f);

            var le = cardGo.AddComponent<LayoutElement>();
            le.preferredHeight = 146f;
            le.minHeight = 146f;

            var cardImg = cardGo.GetComponent<Image>();
            if (_skin != null && _skin.ruleCardBg != null)
            {
                cardImg.sprite = _skin.ruleCardBg;
                cardImg.type = Image.Type.Simple;
                cardImg.color = Color.white;
            }
            else
            {
                cardImg.color = new Color(0.99f, 0.91f, 0.74f, 1f);
            }
            cardImg.raycastTarget = false;

            // Left Icon Badge
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(cardGo.transform, false);
            var iRect = iconGo.GetComponent<RectTransform>();
            iRect.anchorMin = new Vector2(0f, 0.5f);
            iRect.anchorMax = new Vector2(0f, 0.5f);
            iRect.pivot = new Vector2(0f, 0.5f);
            iRect.anchoredPosition = new Vector2(26, 0);
            iRect.sizeDelta = new Vector2(168, 108);
            var iImg = iconGo.GetComponent<Image>();
            if (iconSprite != null)
            {
                iImg.sprite = iconSprite;
                iImg.preserveAspect = true;
            }
            else
            {
                iImg.color = fallbackBannerColor;
            }
            iImg.raycastTarget = false;

            // Top-Right Colored Title Banner Pill (left-aligned cleanly above body text)
            var bannerGo = new GameObject("Banner", typeof(RectTransform), typeof(Image));
            bannerGo.transform.SetParent(cardGo.transform, false);
            var bRect = bannerGo.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0f, 1f);
            bRect.anchorMax = new Vector2(0f, 1f);
            bRect.pivot = new Vector2(0f, 1f);
            bRect.anchoredPosition = new Vector2(214, -14);
            bRect.sizeDelta = new Vector2(460, 40);
            var bImg = bannerGo.GetComponent<Image>();
            if (bannerSprite != null)
            {
                bImg.sprite = bannerSprite;
                bImg.preserveAspect = true;
            }
            else
            {
                bImg.color = fallbackBannerColor;
                CreateText(bannerGo.transform, $"<b>{fallbackTitle}</b>", 20, Vector2.zero, TextAlignmentOptions.Left, Color.white);
            }
            bImg.raycastTarget = false;

            // Bottom-Right Crisp Dark-Brown Body Text
            var bodyGo = new GameObject("BodyText", typeof(RectTransform), typeof(TextMeshProUGUI));
            bodyGo.transform.SetParent(cardGo.transform, false);
            var tRect = bodyGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 0f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.offsetMin = new Vector2(220, 12);
            tRect.offsetMax = new Vector2(-34, -56);

            var tmp = bodyGo.GetComponent<TextMeshProUGUI>();
            tmp.text = bodyText;
            tmp.fontSize = 18;
            tmp.lineSpacing = 3f;
            tmp.color = new Color(0.18f, 0.10f, 0.04f, 1f); // Rich dark espresso ink on parchment
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
        }

        private TextMeshProUGUI CreateText(Transform parent, string text, float fontSize, Vector2 pos, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.anchoredPosition = pos;
            rt.sizeDelta = Vector2.zero;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        #endregion
    }
}
