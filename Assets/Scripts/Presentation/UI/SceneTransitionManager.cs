using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    public enum SceneTransitionType
    {
        WarmSandFade = 0, // Smooth jungle/parchment themed fade
        FadeBlack,        // Classic crisp dark fade
        SwipeLeft,        // Forward slide
        SwipeRight,       // Back slide
        Instant,          // Immediate switch
        IrisCircleWipe,   // AAA Circular Iris Zoom with golden ring (Mario / Clash Royale style!)
        DiagonalShutter,  // Stylish diagonal twin-panel slam (Brawl Stars style!)
        CurtainSplit,     // Left/Right doors slam shut with bounce + logo emblem (Royal Match style!)
        BlindsWave,       // Staggered 6-bar cascading wave wipe (Modern arcade style!)
        SpinDiamondWipe   // Rotating golden-edged diamond portal wipe!
    }

    /// <summary>
    /// Stylish, AAA-feel procedural Scene Transition Manager for Clever vs Smart.
    /// Zero external assets required — generates crisp procedural circle/shutter/wave overlays
    /// with smooth easing, overshoot bounces, and a centered emblem pulse during scene loads.
    /// </summary>
    public class SceneTransitionManager : MonoBehaviour
    {
        public static SceneTransitionManager Instance { get; private set; }

        private Canvas _canvas;
        private CanvasGroup _rootGroup;

        // Shared fullscreen overlay (Fade / Swipe)
        private Image _flatOverlay;
        private RectTransform _flatRect;

        // Twin panels (CurtainSplit & DiagonalShutter)
        private RectTransform _panelA;
        private Image _panelAImg;
        private Outline _panelAOutline;
        private RectTransform _panelB;
        private Image _panelBImg;
        private Outline _panelBOutline;

        // Iris Circle & Spin Diamond
        private RectTransform _shapeOverlay;
        private Image _shapeImg;
        private RectTransform _shapeRing;
        private Image _shapeRingImg;
        private Sprite _circleSprite;

        // 6-Bar Blinds Wave
        private const int BlindsCount = 6;
        private RectTransform[] _blindBars;
        private Image[] _blindImgs;
        private Image[] _blindEdgeImgs;

        // Captured real "Smartlogo" (on Left Curtain) & "clever" (on Right Curtain)
        private Image _curtainSmartImg;
        private RectTransform _curtainSmartRect;
        private Image _curtainCleverImg;
        private RectTransform _curtainCleverRect;

        // Center Stylish Emblem Badge (for non-curtain transitions)
        private CanvasGroup _emblemGroup;
        private RectTransform _emblemRect;
        private RectTransform _emblemGlowRect;
        private RectTransform _capturedLogoContainer;
        private GameObject _fallbackTextGo;
        private bool _hasCapturedRealLogo = false;
        private Sprite _radialGlowSprite;

        private bool _isTransitioning = false;

        public static void LoadScene(
            string sceneName,
            SceneTransitionType style = SceneTransitionType.CurtainSplit,
            float duration = 0.35f,
            Color? fillColor = null,
            Color? borderColor = null)
        {
            if (style == SceneTransitionType.Instant)
            {
                SceneManager.LoadScene(sceneName);
                return;
            }

            EnsureInstance();
            if (Instance != null)
            {
                Instance.ApplyCustomColors(fillColor, borderColor);
                Instance.StartTransition(sceneName, style, duration);
            }
            else
            {
                SceneManager.LoadScene(sceneName);
            }
        }

        private void ApplyCustomColors(Color? fillColor, Color? borderColor)
        {
            if (fillColor.HasValue)
            {
                Color c = fillColor.Value;
                c.a = 1f;
                if (_panelAImg != null) _panelAImg.color = c;
                if (_panelBImg != null) _panelBImg.color = c;
                if (_shapeImg != null) _shapeImg.color = c;
                if (_blindImgs != null)
                {
                    for (int i = 0; i < _blindImgs.Length; i++)
                    {
                        if (_blindImgs[i] != null)
                            _blindImgs[i].color = (i % 2 == 0) ? c : Color.Lerp(c, Color.black, 0.14f);
                    }
                }
            }

            if (borderColor.HasValue)
            {
                Color b = borderColor.Value;
                if (_panelAOutline != null) _panelAOutline.effectColor = b;
                if (_panelBOutline != null) _panelBOutline.effectColor = b;
                if (_shapeRingImg != null) _shapeRingImg.color = b;
                if (_blindEdgeImgs != null)
                {
                    for (int i = 0; i < _blindEdgeImgs.Length; i++)
                    {
                        if (_blindEdgeImgs[i] != null) _blindEdgeImgs[i].color = b;
                    }
                }
            }
        }

        private static void EnsureInstance()
        {
            if (Instance == null)
            {
                var existing = FindFirstObjectByType<SceneTransitionManager>();
                if (existing != null)
                {
                    Instance = existing;
                }
                else
                {
                    var go = new GameObject("[SceneTransitionManager]");
                    Instance = go.AddComponent<SceneTransitionManager>();
                }
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                _circleSprite = CreateCrispCircleSprite(256);
                _radialGlowSprite = CreateRadialGlowSprite(256);
                BuildTransitionCanvas();
                TryCaptureHomeScreenLogo();
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void BuildTransitionCanvas()
        {
            var canvasGo = new GameObject("TransitionCanvas");
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10000;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            _rootGroup = canvasGo.AddComponent<CanvasGroup>();
            _rootGroup.alpha = 1f;
            _rootGroup.blocksRaycasts = false;
            _rootGroup.interactable = false;

            // 1. Flat Overlay (Fade / Swipe)
            var flatGo = new GameObject("FlatOverlay", typeof(RectTransform), typeof(Image));
            flatGo.transform.SetParent(canvasGo.transform, false);
            _flatRect = flatGo.GetComponent<RectTransform>();
            _flatRect.anchorMin = Vector2.zero;
            _flatRect.anchorMax = Vector2.one;
            _flatRect.offsetMin = Vector2.zero;
            _flatRect.offsetMax = Vector2.zero;
            _flatOverlay = flatGo.GetComponent<Image>();
            flatGo.SetActive(false);

            // 2. Twin Panels (CurtainSplit / DiagonalShutter)
            _panelA = CreateStyledPanel(canvasGo.transform, "PanelA", new Color(0.36f, 0.20f, 0.09f, 1f), new Color(1f, 0.78f, 0.22f, 1f), out _panelAImg, out _panelAOutline);
            _panelB = CreateStyledPanel(canvasGo.transform, "PanelB", new Color(0.36f, 0.20f, 0.09f, 1f), new Color(1f, 0.78f, 0.22f, 1f), out _panelBImg, out _panelBOutline);

            // Attach "Smartlogo" directly to Left Curtain (_panelA) and "clever" directly to Right Curtain (_panelB)
            // so the two words split & slam together cleanly with NO background box!
            var smartGo = new GameObject("CurtainSmartLogo", typeof(RectTransform), typeof(Image));
            smartGo.transform.SetParent(_panelA, false);
            _curtainSmartRect = smartGo.GetComponent<RectTransform>();
            _curtainSmartRect.anchorMin = new Vector2(1f, 0.5f);
            _curtainSmartRect.anchorMax = new Vector2(1f, 0.5f);
            _curtainSmartRect.pivot = new Vector2(1f, 0.5f);
            _curtainSmartRect.anchoredPosition = new Vector2(-95f, 0f);
            _curtainSmartRect.sizeDelta = new Vector2(420f, 160f);
            _curtainSmartImg = smartGo.GetComponent<Image>();
            _curtainSmartImg.preserveAspect = true;
            _curtainSmartImg.raycastTarget = false;
            smartGo.SetActive(false);

            var cleverGo = new GameObject("CurtainCleverLogo", typeof(RectTransform), typeof(Image));
            cleverGo.transform.SetParent(_panelB, false);
            _curtainCleverRect = cleverGo.GetComponent<RectTransform>();
            _curtainCleverRect.anchorMin = new Vector2(0f, 0.5f);
            _curtainCleverRect.anchorMax = new Vector2(0f, 0.5f);
            _curtainCleverRect.pivot = new Vector2(0f, 0.5f);
            _curtainCleverRect.anchoredPosition = new Vector2(95f, 0f);
            _curtainCleverRect.sizeDelta = new Vector2(420f, 160f);
            _curtainCleverImg = cleverGo.GetComponent<Image>();
            _curtainCleverImg.preserveAspect = true;
            _curtainCleverImg.raycastTarget = false;
            cleverGo.SetActive(false);

            _panelA.gameObject.SetActive(false);
            _panelB.gameObject.SetActive(false);

            // 3. Shape Overlay (IrisCircleWipe & SpinDiamondWipe)
            var ringGo = new GameObject("ShapeRing", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(canvasGo.transform, false);
            _shapeRing = ringGo.GetComponent<RectTransform>();
            _shapeRing.anchorMin = new Vector2(0.5f, 0.5f);
            _shapeRing.anchorMax = new Vector2(0.5f, 0.5f);
            _shapeRing.sizeDelta = new Vector2(2800, 2800);
            _shapeRingImg = ringGo.GetComponent<Image>();
            _shapeRingImg.color = new Color(1f, 0.78f, 0.22f, 1f); // Gold accent border
            ringGo.SetActive(false);

            var shapeGo = new GameObject("ShapeFill", typeof(RectTransform), typeof(Image));
            shapeGo.transform.SetParent(canvasGo.transform, false);
            _shapeOverlay = shapeGo.GetComponent<RectTransform>();
            _shapeOverlay.anchorMin = new Vector2(0.5f, 0.5f);
            _shapeOverlay.anchorMax = new Vector2(0.5f, 0.5f);
            _shapeOverlay.sizeDelta = new Vector2(2720, 2720);
            _shapeImg = shapeGo.GetComponent<Image>();
            _shapeImg.color = new Color(0.07f, 0.14f, 0.11f, 1f); // Deep jungle emerald-slate
            shapeGo.SetActive(false);

            // 4. 6-Bar Blinds Wave (with overscan so zero black gaps appear on any phone aspect ratio)
            _blindBars = new RectTransform[BlindsCount];
            _blindImgs = new Image[BlindsCount];
            _blindEdgeImgs = new Image[BlindsCount];
            for (int i = 0; i < BlindsCount; i++)
            {
                var barGo = new GameObject("BlindBar_" + i, typeof(RectTransform), typeof(Image));
                barGo.transform.SetParent(canvasGo.transform, false);
                var rt = barGo.GetComponent<RectTransform>();
                float xMin = (float)i / BlindsCount;
                float xMax = (float)(i + 1) / BlindsCount;
                rt.anchorMin = new Vector2(xMin, 0f);
                rt.anchorMax = new Vector2(xMax, 1f);
                rt.offsetMin = new Vector2(-4f, -60f);
                rt.offsetMax = new Vector2(4f, 60f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                var img = barGo.GetComponent<Image>();
                // Alternating rich warm tones (overridden live by your Inspector Color Picker!)
                img.color = (i % 2 == 0)
                    ? new Color(0.36f, 0.20f, 0.09f, 1f)
                    : new Color(0.30f, 0.16f, 0.07f, 1f);

                var goldEdge = new GameObject("GoldEdge", typeof(RectTransform), typeof(Image));
                goldEdge.transform.SetParent(barGo.transform, false);
                var geRect = goldEdge.GetComponent<RectTransform>();
                geRect.anchorMin = new Vector2(0f, 0f);
                geRect.anchorMax = new Vector2(1f, 0f);
                geRect.pivot = new Vector2(0.5f, 0f);
                geRect.sizeDelta = new Vector2(0f, 14f);
                geRect.anchoredPosition = new Vector2(0f, 60f);
                var edgeImg = goldEdge.GetComponent<Image>();
                edgeImg.color = new Color(1f, 0.78f, 0.22f, 1f);

                barGo.SetActive(false);
                _blindBars[i] = rt;
                _blindImgs[i] = img;
                _blindEdgeImgs[i] = edgeImg;
            }

            // 5. Center Premium Emblem: Soft Golden Radial Glow + Real Hand-Illustrated SMART VS CLEVER Logo
            var embGo = new GameObject("EmblemBadge", typeof(RectTransform), typeof(CanvasGroup));
            embGo.transform.SetParent(canvasGo.transform, false);
            _emblemRect = embGo.GetComponent<RectTransform>();
            _emblemRect.anchorMin = new Vector2(0.5f, 0.5f);
            _emblemRect.anchorMax = new Vector2(0.5f, 0.5f);
            _emblemRect.sizeDelta = new Vector2(820, 320);

            // Soft golden sunlight halo behind the real logo
            var glowGo = new GameObject("GoldenHalo", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(embGo.transform, false);
            _emblemGlowRect = glowGo.GetComponent<RectTransform>();
            _emblemGlowRect.anchorMin = new Vector2(0.5f, 0.5f);
            _emblemGlowRect.anchorMax = new Vector2(0.5f, 0.5f);
            _emblemGlowRect.sizeDelta = new Vector2(880, 460);
            var glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = _radialGlowSprite;
            glowImg.color = new Color(1f, 0.78f, 0.25f, 0.55f);

            // Container where the real Home Screen Logo sprite(s) are mirrored cleanly
            var logoContainerGo = new GameObject("CapturedLogo", typeof(RectTransform));
            logoContainerGo.transform.SetParent(embGo.transform, false);
            _capturedLogoContainer = logoContainerGo.GetComponent<RectTransform>();
            _capturedLogoContainer.anchorMin = new Vector2(0.5f, 0.5f);
            _capturedLogoContainer.anchorMax = new Vector2(0.5f, 0.5f);
            _capturedLogoContainer.sizeDelta = new Vector2(760, 260);

            // Clean fallback if scene started directly outside HomeSceen (crisp, zero blurry SDF outline)
            _fallbackTextGo = new GameObject("FallbackTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            _fallbackTextGo.transform.SetParent(embGo.transform, false);
            var fRect = _fallbackTextGo.GetComponent<RectTransform>();
            fRect.anchorMin = Vector2.zero;
            fRect.anchorMax = Vector2.one;
            fRect.sizeDelta = Vector2.zero;
            var fTmp = _fallbackTextGo.GetComponent<TextMeshProUGUI>();
            fTmp.text = "<color=#64D2FF>SMART</color> <color=#FFD54F>VS</color> <color=#FF6B4A>CLEVER</color>";
            fTmp.fontSize = 56;
            fTmp.fontStyle = FontStyles.Bold;
            fTmp.alignment = TextAlignmentOptions.Center;
            fTmp.characterSpacing = 4f;

            _emblemGroup = embGo.GetComponent<CanvasGroup>();
            _emblemGroup.alpha = 0f;
            embGo.SetActive(false);
        }

        /// <summary>
        /// Captures ONLY the "Smartlogo" and "clever" word sprites (skipping any Logo_panel background)
        /// and attaches them directly to the Left and Right CurtainSplit doors!
        /// </summary>
        private void TryCaptureHomeScreenLogo()
        {
            if (_hasCapturedRealLogo) return;

            GameObject smartObj = GameObject.Find("Smartlogo");
            GameObject cleverObj = GameObject.Find("clever");

            // Fallback: search under Logo_panel / Logo_bg children if names differ in case
            if (smartObj == null || cleverObj == null)
            {
                GameObject logoRoot = GameObject.Find("Logo_panel") ?? GameObject.Find("Logo_bg");
                if (logoRoot != null)
                {
                    foreach (Transform child in logoRoot.transform)
                    {
                        string n = child.name.ToLowerInvariant();
                        if (smartObj == null && n.Contains("smart")) smartObj = child.gameObject;
                        if (cleverObj == null && n.Contains("clever")) cleverObj = child.gameObject;
                    }
                }
            }

            var smartSr = smartObj != null ? smartObj.GetComponent<SpriteRenderer>() : null;
            var cleverSr = cleverObj != null ? cleverObj.GetComponent<SpriteRenderer>() : null;

            if (smartSr != null && smartSr.sprite != null && _curtainSmartImg != null)
            {
                _curtainSmartImg.sprite = smartSr.sprite;
                _curtainSmartImg.color = smartSr.color;
                _curtainSmartRect.gameObject.SetActive(true);
            }

            if (cleverSr != null && cleverSr.sprite != null && _curtainCleverImg != null)
            {
                _curtainCleverImg.sprite = cleverSr.sprite;
                _curtainCleverImg.color = cleverSr.color;
                _curtainCleverRect.gameObject.SetActive(true);
            }

            if ((smartSr != null && smartSr.sprite != null) || (cleverSr != null && cleverSr.sprite != null))
            {
                _hasCapturedRealLogo = true;
                if (_fallbackTextGo != null) _fallbackTextGo.SetActive(false);
            }
        }

        private RectTransform CreateStyledPanel(Transform parent, string name, Color fillColor, Color borderColor, out Image imgOut, out Outline outlineOut)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1800, 1800);

            imgOut = go.GetComponent<Image>();
            imgOut.color = fillColor;

            outlineOut = go.AddComponent<Outline>();
            outlineOut.effectColor = borderColor;
            outlineOut.effectDistance = new Vector2(6f, -6f);

            return rt;
        }

        private void HideAllVisuals()
        {
            if (_flatRect != null) _flatRect.gameObject.SetActive(false);
            if (_panelA != null) _panelA.gameObject.SetActive(false);
            if (_panelB != null) _panelB.gameObject.SetActive(false);
            if (_shapeOverlay != null) _shapeOverlay.gameObject.SetActive(false);
            if (_shapeRing != null) _shapeRing.gameObject.SetActive(false);
            if (_emblemRect != null) _emblemRect.gameObject.SetActive(false);
            if (_blindBars != null)
            {
                for (int i = 0; i < _blindBars.Length; i++)
                {
                    if (_blindBars[i] != null) _blindBars[i].gameObject.SetActive(false);
                }
            }
        }

        private void StartTransition(string sceneName, SceneTransitionType style, float duration)
        {
            if (_isTransitioning) return;
            TryCaptureHomeScreenLogo();
            StartCoroutine(TransitionRoutine(sceneName, style, Mathf.Max(0.15f, duration)));
        }

        private IEnumerator TransitionRoutine(string sceneName, SceneTransitionType style, float halfDuration)
        {
            _isTransitioning = true;
            _rootGroup.blocksRaycasts = true;
            HideAllVisuals();

            // 1. Animate IN (Cover old scene)
            switch (style)
            {
                case SceneTransitionType.IrisCircleWipe:
                    yield return AnimateShapeWipe(closing: true, isCircle: true, duration: halfDuration);
                    break;
                case SceneTransitionType.SpinDiamondWipe:
                    yield return AnimateShapeWipe(closing: true, isCircle: false, duration: halfDuration);
                    break;
                case SceneTransitionType.CurtainSplit:
                    yield return AnimateCurtain(closing: true, diagonal: false, duration: halfDuration);
                    break;
                case SceneTransitionType.DiagonalShutter:
                    yield return AnimateCurtain(closing: true, diagonal: true, duration: halfDuration);
                    break;
                case SceneTransitionType.BlindsWave:
                    yield return AnimateBlindsWave(closing: true, duration: halfDuration);
                    break;
                default:
                    yield return AnimateFlat(closing: true, style: style, duration: halfDuration);
                    break;
            }

            // Keep CurtainSplit & BlindsWave pure and clean (no extra center emblem/glow spot!)
            bool showEmblem = (style == SceneTransitionType.IrisCircleWipe ||
                               style == SceneTransitionType.DiagonalShutter ||
                               style == SceneTransitionType.SpinDiamondWipe);
            if (showEmblem && _emblemRect != null)
            {
                _emblemRect.gameObject.SetActive(true);
                _emblemGroup.alpha = 1f;
                float popT = 0f;
                float popDur = 0.22f;
                while (popT < popDur)
                {
                    popT += Time.unscaledDeltaTime;
                    float k = Mathf.Clamp01(popT / popDur);
                    float s = Mathf.LerpUnclamped(0.45f, 1.0f, EaseOutBack(k, 1.15f));
                    _emblemRect.localScale = Vector3.one * s;
                    yield return null;
                }
                _emblemRect.localScale = Vector3.one;
            }

            // 2. Load Target Scene
            var asyncOp = SceneManager.LoadSceneAsync(sceneName);
            while (asyncOp != null && !asyncOp.isDone)
            {
                yield return null;
            }
            yield return null; // Let 1 frame settle

            // Hide emblem smoothly
            if (showEmblem && _emblemRect != null)
            {
                float fadeT = 0f;
                while (fadeT < 0.10f)
                {
                    fadeT += Time.unscaledDeltaTime;
                    float k = Mathf.Clamp01(fadeT / 0.10f);
                    _emblemGroup.alpha = 1f - k;
                    _emblemRect.localScale = Vector3.one * Mathf.Lerp(1f, 0.85f, k);
                    yield return null;
                }
                _emblemRect.gameObject.SetActive(false);
            }

            // 3. Animate OUT (Reveal new scene)
            switch (style)
            {
                case SceneTransitionType.IrisCircleWipe:
                    yield return AnimateShapeWipe(closing: false, isCircle: true, duration: halfDuration);
                    break;
                case SceneTransitionType.SpinDiamondWipe:
                    yield return AnimateShapeWipe(closing: false, isCircle: false, duration: halfDuration);
                    break;
                case SceneTransitionType.CurtainSplit:
                    yield return AnimateCurtain(closing: false, diagonal: false, duration: halfDuration);
                    break;
                case SceneTransitionType.DiagonalShutter:
                    yield return AnimateCurtain(closing: false, diagonal: true, duration: halfDuration);
                    break;
                case SceneTransitionType.BlindsWave:
                    yield return AnimateBlindsWave(closing: false, duration: halfDuration);
                    break;
                default:
                    yield return AnimateFlat(closing: false, style: style, duration: halfDuration);
                    break;
            }

            HideAllVisuals();
            _rootGroup.blocksRaycasts = false;
            _isTransitioning = false;
        }

        private IEnumerator AnimateShapeWipe(bool closing, bool isCircle, float duration)
        {
            _shapeRing.gameObject.SetActive(true);
            _shapeOverlay.gameObject.SetActive(true);
            _shapeRingImg.sprite = isCircle ? _circleSprite : null;
            _shapeImg.sprite = isCircle ? _circleSprite : null;

            float startScale = closing ? 0.01f : 1.15f;
            float endScale = closing ? 1.15f : 0.01f;
            float startRot = isCircle ? 0f : (closing ? -135f : 45f);
            float endRot = isCircle ? 0f : (closing ? 45f : 225f);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float ease = closing ? EaseOutBack(t, 0.6f) : EaseInCubic(t);

                float s = Mathf.LerpUnclamped(startScale, endScale, ease);
                float rot = Mathf.Lerp(startRot, endRot, t);

                _shapeRing.localScale = Vector3.one * Mathf.Max(0.001f, s * 1.035f);
                _shapeOverlay.localScale = Vector3.one * Mathf.Max(0.001f, s);
                _shapeRing.localEulerAngles = new Vector3(0f, 0f, rot);
                _shapeOverlay.localEulerAngles = new Vector3(0f, 0f, rot);
                yield return null;
            }
        }

        private IEnumerator AnimateCurtain(bool closing, bool diagonal, float duration)
        {
            _panelA.gameObject.SetActive(true);
            _panelB.gameObject.SetActive(true);

            if (diagonal)
            {
                _panelA.sizeDelta = new Vector2(2600, 1800);
                _panelB.sizeDelta = new Vector2(2600, 1800);
                _panelA.localEulerAngles = new Vector3(0f, 0f, -22f);
                _panelB.localEulerAngles = new Vector3(0f, 0f, -22f);
                if (_curtainSmartRect != null) _curtainSmartRect.gameObject.SetActive(false);
                if (_curtainCleverRect != null) _curtainCleverRect.gameObject.SetActive(false);
            }
            else
            {
                _panelA.sizeDelta = new Vector2(1400, 1600);
                _panelB.sizeDelta = new Vector2(1400, 1600);
                _panelA.localEulerAngles = Vector3.zero;
                _panelB.localEulerAngles = Vector3.zero;
                if (_curtainSmartRect != null && _curtainSmartImg != null && _curtainSmartImg.sprite != null)
                    _curtainSmartRect.gameObject.SetActive(true);
                if (_curtainCleverRect != null && _curtainCleverImg != null && _curtainCleverImg.sprite != null)
                    _curtainCleverRect.gameObject.SetActive(true);
            }

            Vector2 aOpen = diagonal ? new Vector2(-1200f, 1550f) : new Vector2(-1800f, 0f);
            Vector2 aClosed = diagonal ? new Vector2(-150f, 450f) : new Vector2(-700f, 0f);
            Vector2 bOpen = diagonal ? new Vector2(1200f, -1550f) : new Vector2(1800f, 0f);
            Vector2 bClosed = diagonal ? new Vector2(150f, -450f) : new Vector2(700f, 0f);

            Vector2 aStart = closing ? aOpen : aClosed;
            Vector2 aEnd = closing ? aClosed : aOpen;
            Vector2 bStart = closing ? bOpen : bClosed;
            Vector2 bEnd = closing ? bClosed : bOpen;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float ease = closing ? EaseOutBack(t, 0.55f) : EaseInCubic(t);

                _panelA.anchoredPosition = Vector2.LerpUnclamped(aStart, aEnd, ease);
                _panelB.anchoredPosition = Vector2.LerpUnclamped(bStart, bEnd, ease);
                yield return null;
            }

            _panelA.anchoredPosition = aEnd;
            _panelB.anchoredPosition = bEnd;
        }

        private IEnumerator AnimateBlindsWave(bool closing, float duration)
        {
            for (int i = 0; i < BlindsCount; i++)
            {
                _blindBars[i].gameObject.SetActive(true);
            }

            float totalDuration = duration * 1.15f;
            float elapsed = 0f;
            while (elapsed < totalDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                for (int i = 0; i < BlindsCount; i++)
                {
                    float delay = (i / (float)BlindsCount) * (totalDuration * 0.36f);
                    float localT = Mathf.Clamp01((elapsed - delay) / (totalDuration * 0.64f));
                    float ease = closing ? EaseOutCubic(localT) : EaseInCubic(localT);

                    float startY = closing ? 1450f : 0f;
                    float endY = closing ? 0f : -1450f;
                    _blindBars[i].anchoredPosition = new Vector2(0f, Mathf.Lerp(startY, endY, ease));
                }
                yield return null;
            }

            for (int i = 0; i < BlindsCount; i++)
            {
                _blindBars[i].anchoredPosition = new Vector2(0f, closing ? 0f : -1450f);
            }
        }

        private IEnumerator AnimateFlat(bool closing, SceneTransitionType style, float duration)
        {
            _flatRect.gameObject.SetActive(true);
            bool isSwipe = (style == SceneTransitionType.SwipeLeft || style == SceneTransitionType.SwipeRight);
            float dir = (style == SceneTransitionType.SwipeLeft) ? 1f : -1f;

            Color baseColor = (style == SceneTransitionType.WarmSandFade)
                ? new Color(0.88f, 0.62f, 0.25f, 1f)
                : new Color(0.06f, 0.08f, 0.12f, 1f);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float ease = t * t * (3f - 2f * t);

                if (isSwipe)
                {
                    _flatOverlay.color = baseColor;
                    float startX = closing ? 2400f * dir : 0f;
                    float endX = closing ? 0f : -2400f * dir;
                    _flatRect.anchoredPosition = new Vector2(Mathf.Lerp(startX, endX, ease), 0f);
                }
                else
                {
                    _flatRect.anchoredPosition = Vector2.zero;
                    baseColor.a = closing ? ease : (1f - ease);
                    _flatOverlay.color = baseColor;
                }
                yield return null;
            }
        }

        private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
        private static float EaseInCubic(float t) => t * t * t;
        private static float EaseOutBack(float t, float overshoot)
        {
            float c1 = 1.70158f * overshoot;
            float c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        private static Sprite CreateCrispCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            float r = size * 0.5f;
            float rSq = (r - 2f) * (r - 2f);
            float aaRange = 2.5f;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - r;
                    float dy = (y + 0.5f) - r;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((r - 2f - dist) / aaRange + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateRadialGlowSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            float r = size * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) - r) / r;
                    float dy = ((y + 0.5f) - r) / r;
                    float dist = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float falloff = Mathf.Pow(1f - dist, 2.2f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(falloff * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
