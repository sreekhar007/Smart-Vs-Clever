using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Networking;
using CleverVsSmart.Containers.SecureServices.Audio;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// AAA Jungle-themed Victory & Match Over Celebration Modal for Smart vs Clever.
    /// - Crisp 9-slice rounded carved-wood frame with 4 metallic corner rivets & golden parchment interior.
    /// - Multi-stage showstopper choreography: impact flash + expanding shockwave ring + dual counter-rotating sunbursts,
    ///   elastic frame pop, ribbon slam with animated sheen sweep, Golden Victory Star Crest,
    ///   twin side confetti cannons (3D-fluttering ribbons & stars), animated score count-up,
    ///   winner card slam + golden WINNER stamp, and continuous ambient rising sparkles.
    /// - Uses zero raw emojis to prevent missing-glyph squares on mobile.
    /// </summary>
    public class MatchGameOverModal : MonoBehaviour
    {
        public static MatchGameOverModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalContainer;
        private Image _backdropImg;
        private Image _impactFlashImg;
        private RectTransform _sunburstRt;
        private Image _sunburstImg;
        private RectTransform _sunburstInnerRt;
        private Image _sunburstInnerImg;
        private RectTransform _shockwaveRt;
        private Image _shockwaveImg;

        private RectTransform _windowRt;
        private RectTransform _ribbonRt;
        private Image _ribbonImg;
        private RectTransform _ribbonSheenRt;
        private RectTransform _crestRt;
        private Image _crestImg;

        private RectTransform _p1CardRt;
        private Outline _p1CardOutline;
        private RectTransform _p1WinnerBadgeRt;
        private RectTransform _p2CardRt;
        private Outline _p2CardOutline;
        private RectTransform _p2WinnerBadgeRt;

        private CanvasGroup _statsGroup;
        private RectTransform _statsRt;
        private CanvasGroup _buttonsGroup;
        private RectTransform _confettiLayer;
        private RectTransform _ambientSparkleLayer;

        private TextMeshProUGUI _winnerTitleText;
        private TextMeshProUGUI _smartScoreText;
        private TextMeshProUGUI _cleverScoreText;
        private TextMeshProUGUI _statsSubtext;
        private Button _rematchBtn;
        private TextMeshProUGUI _rematchBtnLabel;

        private Coroutine _transitionRoutine;
        private PlayerId? _currentWinner;
        private bool _isShowing = false;
        private bool _isCelebrationWin = false;
        private float _sheenTimer = 0f;
        private float _ambientSpawnTimer = 0f;

        private readonly List<ConfettiPiece> _confettiPieces = new List<ConfettiPiece>();
        private readonly List<AmbientSparkle> _ambientSparkles = new List<AmbientSparkle>();

        private static Sprite _sunburstSprite;
        private static Sprite _roundedRectSprite;
        private static Sprite _circleSprite;
        private static Sprite _ringSprite;
        private static Sprite _starSprite;
        private static Sprite _sheenSprite;

        private class ConfettiPiece
        {
            public RectTransform Rect;
            public Image Img;
            public Vector2 Velocity;
            public float SpinSpeed;
            public float FlipSpeed;
            public float FlipPhase;
            public float Life;
            public float MaxLife;
        }

        private class AmbientSparkle
        {
            public RectTransform Rect;
            public Image Img;
            public Vector2 Velocity;
            public float BaseScale;
            public float Life;
            public float MaxLife;
        }

        // Authentic Jungle Carved-Wood & Golden Parchment Palette
        private static readonly Color ColWoodOuter = new Color(0.84f, 0.42f, 0.07f, 1f);
        private static readonly Color ColWoodBevel = new Color(0.46f, 0.20f, 0.04f, 1f);
        private static readonly Color ColParchment = new Color(0.97f, 0.88f, 0.67f, 1f);
        private static readonly Color ColDarkWood = new Color(0.28f, 0.12f, 0.04f, 1f);
        private static readonly Color ColCarvedWood = new Color(0.42f, 0.19f, 0.05f, 1f);
        private static readonly Color ColHeaderRibbon = new Color(0.82f, 0.32f, 0.05f, 1f);
        private static readonly Color ColGoldBorder = new Color(1.00f, 0.82f, 0.20f, 1f);
        private static readonly Color ColEmerald = new Color(0.14f, 0.72f, 0.26f, 1f);
        private static readonly Color ColMenuWood = new Color(0.68f, 0.30f, 0.08f, 1f);
        private static readonly Color ColSmartBlue = new Color(0.10f, 0.44f, 0.82f, 1f);
        private static readonly Color ColCleverRed = new Color(0.82f, 0.18f, 0.14f, 1f);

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
            if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
            {
                if (FindFirstObjectByType<MatchGameOverModal>() == null)
                {
                    var go = new GameObject("[MatchGameOverModal]");
                    go.AddComponent<MatchGameOverModal>();
                    Debug.Log("[MatchGameOverModal] Auto-bootstrapped in " + scene.name);
                }
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
                return;
            }

            BuildUI();
        }

        private void Start()
        {
            if (GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.OnMatchOver += HandleMatchOver;
            }
            if (CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance != null)
            {
                CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance.OnMatchSettled += HandleEconomySettled;
            }
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.OnMatchOver -= HandleMatchOver;
            }
            if (CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance != null)
            {
                CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance.OnMatchSettled -= HandleEconomySettled;
            }
            if (Instance == this) Instance = null;
        }

        private bool _recordedCoinDeltaForMatch = false;

        private void HandleEconomySettled(int coinDelta, string summary)
        {
            if (!_recordedCoinDeltaForMatch && coinDelta != 0)
            {
                _recordedCoinDeltaForMatch = true;
                CleverVsSmart.Containers.SecureServices.CloudData.PlayerProfileStatsService.Instance?.ApplySettledCoinDelta(coinDelta);
            }

            if (_statsSubtext == null || string.IsNullOrEmpty(summary)) return;
            int revealed = GameManager.Instance?.GridModel?.CountTotalRevealedVertices() ?? 0;
            string colorHex = coinDelta > 0 ? "#FFD700" : (coinDelta < 0 ? "#FF6655" : "#88EEFF");
            _statsSubtext.text = $"Squares Completed: {revealed} of 25\n<color={colorHex}><b>{summary}</b></color>";
            if (_statsRt != null && _isShowing) StartCoroutine(QuickPopRoutine(_statsRt, 1.09f, 0.22f));
        }

        private void Update()
        {
            if (!_isShowing || _modalContainer == null || !_modalContainer.activeSelf) return;

            float dt = Time.unscaledDeltaTime;
            float t = Time.unscaledTime;

            // 1. Dual Counter-Rotating Golden Sunbursts behind the popup
            if (_sunburstRt != null)
            {
                _sunburstRt.Rotate(0f, 0f, -16f * dt);
                float sunScale = 1f + Mathf.Sin(t * 2.2f) * 0.045f;
                _sunburstRt.localScale = new Vector3(sunScale, sunScale, 1f);
            }
            if (_sunburstInnerRt != null)
            {
                _sunburstInnerRt.Rotate(0f, 0f, 24f * dt);
                float innerScale = 1f + Mathf.Cos(t * 2.8f) * 0.055f;
                _sunburstInnerRt.localScale = new Vector3(innerScale, innerScale, 1f);
            }

            // 2. Golden Victory Star Crest lively float & pulse
            if (_crestRt != null && _crestRt.gameObject.activeSelf && _transitionRoutine == null)
            {
                float cPulse = 1f + Mathf.Sin(t * 4.2f) * 0.07f;
                _crestRt.localScale = new Vector3(cPulse, cPulse, 1f);
                _crestRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 3.0f) * 7f);
            }

            // 3. Periodic Diagonal Light-Sheen Sweep across the Winner Ribbon
            if (_ribbonSheenRt != null)
            {
                _sheenTimer += dt;
                float cycle = _sheenTimer % 2.4f;
                if (cycle < 0.65f)
                {
                    float u = cycle / 0.65f;
                    _ribbonSheenRt.anchoredPosition = new Vector2(Mathf.Lerp(-420f, 420f, u), 0f);
                }
                else
                {
                    _ribbonSheenRt.anchoredPosition = new Vector2(-500f, 0f);
                }
            }

            // 4. Shimmer the winning player's golden card border
            float shimmer = (Mathf.Sin(t * 5.2f) + 1f) * 0.5f;
            Color glowGold = Color.Lerp(ColGoldBorder, new Color(1f, 0.98f, 0.72f, 1f), shimmer);
            if (_currentWinner == PlayerId.Smart && _p1CardOutline != null)
            {
                _p1CardOutline.effectColor = glowGold;
            }
            else if (_currentWinner == PlayerId.Clever && _p2CardOutline != null)
            {
                _p2CardOutline.effectColor = glowGold;
            }

            // 5. Breathing pulse on Play Again / Rematch button when interactable
            if (_rematchBtn != null && _rematchBtn.interactable && _buttonsGroup != null && _buttonsGroup.alpha > 0.9f)
            {
                float s = 1f + Mathf.Sin(t * 4.0f) * 0.032f;
                _rematchBtn.transform.localScale = new Vector3(s, s, 1f);
            }

            // 6. Animate 3D-fluttering celebration confetti ribbons & stars
            for (int i = _confettiPieces.Count - 1; i >= 0; i--)
            {
                var p = _confettiPieces[i];
                if (p.Rect == null) { _confettiPieces.RemoveAt(i); continue; }
                p.Life += dt;
                if (p.Life >= p.MaxLife)
                {
                    Destroy(p.Rect.gameObject);
                    _confettiPieces.RemoveAt(i);
                    continue;
                }
                p.Velocity.y -= 580f * dt; // Crisp gravity
                p.Velocity.x *= (1f - 0.95f * dt); // Air drag
                p.Rect.anchoredPosition += p.Velocity * dt;
                p.Rect.Rotate(0f, 0f, p.SpinSpeed * dt);

                // 3D paper-ribbon flutter along local X
                float flip = Mathf.Cos(p.FlipPhase + p.Life * p.FlipSpeed);
                p.Rect.localScale = new Vector3(Mathf.Sign(flip) * Mathf.Max(0.22f, Mathf.Abs(flip)), 1f, 1f);

                float fade = 1f - Mathf.Clamp01((p.Life - p.MaxLife * 0.68f) / (p.MaxLife * 0.32f));
                Color c = p.Img.color;
                c.a = fade;
                p.Img.color = c;
            }

            // 7. Continuous rising golden ambient sparkles on Victory
            if (_isCelebrationWin && _ambientSparkleLayer != null)
            {
                _ambientSpawnTimer += dt;
                if (_ambientSpawnTimer >= 0.14f && _ambientSparkles.Count < 16)
                {
                    _ambientSpawnTimer = 0f;
                    SpawnAmbientSparkle();
                }
            }

            for (int i = _ambientSparkles.Count - 1; i >= 0; i--)
            {
                var s = _ambientSparkles[i];
                if (s.Rect == null) { _ambientSparkles.RemoveAt(i); continue; }
                s.Life += dt;
                if (s.Life >= s.MaxLife)
                {
                    Destroy(s.Rect.gameObject);
                    _ambientSparkles.RemoveAt(i);
                    continue;
                }
                float u = s.Life / s.MaxLife;
                s.Rect.anchoredPosition += s.Velocity * dt;
                s.Rect.Rotate(0f, 0f, 90f * dt);
                float twinkle = Mathf.Sin(u * Mathf.PI);
                s.Rect.localScale = Vector3.one * (s.BaseScale * (0.5f + 0.7f * twinkle));
                Color c = s.Img.color;
                c.a = twinkle * 0.85f;
                s.Img.color = c;
            }
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("GameOverCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 120;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;

            // Warm Espresso Modal Backdrop
            _modalContainer = new GameObject("GameOverBackdrop", typeof(RectTransform), typeof(Image));
            _modalContainer.transform.SetParent(canvasGo.transform, false);
            StretchFill(_modalContainer.GetComponent<RectTransform>(), 0f, 0f);
            _backdropImg = _modalContainer.GetComponent<Image>();
            _backdropImg.color = new Color(0.06f, 0.03f, 0.01f, 0.80f);

            // Outer Rotating Golden Sunburst
            var sunGo = new GameObject("VictorySunburstOuter", typeof(RectTransform), typeof(Image));
            sunGo.transform.SetParent(_modalContainer.transform, false);
            _sunburstRt = sunGo.GetComponent<RectTransform>();
            _sunburstRt.sizeDelta = new Vector2(1420f, 1420f);
            _sunburstRt.anchoredPosition = Vector2.zero;
            _sunburstImg = sunGo.GetComponent<Image>();
            _sunburstImg.sprite = GetSunburstSprite();
            _sunburstImg.color = new Color(1f, 0.84f, 0.22f, 0.42f);
            _sunburstImg.raycastTarget = false;

            // Inner Counter-Rotating Bright Sunburst
            var sunInGo = new GameObject("VictorySunburstInner", typeof(RectTransform), typeof(Image));
            sunInGo.transform.SetParent(_modalContainer.transform, false);
            _sunburstInnerRt = sunInGo.GetComponent<RectTransform>();
            _sunburstInnerRt.sizeDelta = new Vector2(960f, 960f);
            _sunburstInnerRt.anchoredPosition = Vector2.zero;
            _sunburstInnerImg = sunInGo.GetComponent<Image>();
            _sunburstInnerImg.sprite = GetSunburstSprite();
            _sunburstInnerImg.color = new Color(1f, 0.96f, 0.65f, 0.24f);
            _sunburstInnerImg.raycastTarget = false;

            // Expanding Golden Shockwave Ring
            var ringGo = new GameObject("VictoryShockwaveRing", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(_modalContainer.transform, false);
            _shockwaveRt = ringGo.GetComponent<RectTransform>();
            _shockwaveRt.sizeDelta = new Vector2(460f, 460f);
            _shockwaveImg = ringGo.GetComponent<Image>();
            _shockwaveImg.sprite = GetRingSprite();
            _shockwaveImg.color = Color.clear;
            _shockwaveImg.raycastTarget = false;

            // Ambient Rising Gold Sparkles Layer (behind frame)
            var ambGo = new GameObject("AmbientSparkles", typeof(RectTransform));
            ambGo.transform.SetParent(_modalContainer.transform, false);
            _ambientSparkleLayer = ambGo.GetComponent<RectTransform>();
            StretchFill(_ambientSparkleLayer, 0f, 0f);

            // Carved Rounded Jungle Orange-Wood Outer Frame
            var winGo = new GameObject("WoodenFrame", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalContainer.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(880f, 576f);
            _windowRt.anchoredPosition = new Vector2(0f, -24f);
            var winImg = winGo.GetComponent<Image>();
            winImg.sprite = GetRoundedRectSprite();
            winImg.type = Image.Type.Sliced;
            winImg.color = ColWoodOuter;
            var winOutline = winGo.AddComponent<Outline>();
            winOutline.effectColor = new Color(0.18f, 0.07f, 0.01f, 1f);
            winOutline.effectDistance = new Vector2(5f, -5f);

            // Deep Mahogany Bevel Rim
            var bevelGo = new GameObject("BevelRim", typeof(RectTransform), typeof(Image));
            bevelGo.transform.SetParent(winGo.transform, false);
            StretchFill(bevelGo.GetComponent<RectTransform>(), 14f, 14f);
            var bevelImg = bevelGo.GetComponent<Image>();
            bevelImg.sprite = GetRoundedRectSprite();
            bevelImg.type = Image.Type.Sliced;
            bevelImg.color = ColWoodBevel;

            // Warm Golden Parchment Interior
            var innerPanel = new GameObject("ParchmentContent", typeof(RectTransform), typeof(Image));
            innerPanel.transform.SetParent(bevelGo.transform, false);
            StretchFill(innerPanel.GetComponent<RectTransform>(), 6f, 6f);
            var innerImg = innerPanel.GetComponent<Image>();
            innerImg.sprite = GetRoundedRectSprite();
            innerImg.type = Image.Type.Sliced;
            innerImg.color = ColParchment;

            var vLayout = innerPanel.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(34, 34, 64, 24);
            vLayout.spacing = 20f;
            vLayout.childAlignment = TextAnchor.MiddleCenter;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            // 4 Metallic Corner Rivets on Wooden Frame
            CreateCornerRivet(winGo.transform, new Vector2(0f, 1f), new Vector2(22f, -22f));
            CreateCornerRivet(winGo.transform, new Vector2(1f, 1f), new Vector2(-22f, -22f));
            CreateCornerRivet(winGo.transform, new Vector2(0f, 0f), new Vector2(22f, 22f));
            CreateCornerRivet(winGo.transform, new Vector2(1f, 0f), new Vector2(-22f, 22f));

            // 1. Overlapping Carved Header Ribbon with Animated Sheen Sweep
            var ribbonGo = new GameObject("WinnerRibbon", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            ribbonGo.transform.SetParent(winGo.transform, false);
            _ribbonRt = ribbonGo.GetComponent<RectTransform>();
            _ribbonRt.sizeDelta = new Vector2(660f, 94f);
            _ribbonRt.anchoredPosition = new Vector2(0f, 282f);
            _ribbonImg = ribbonGo.GetComponent<Image>();
            _ribbonImg.sprite = GetRoundedRectSprite();
            _ribbonImg.type = Image.Type.Sliced;
            _ribbonImg.color = ColHeaderRibbon;
            var hdrOutline = ribbonGo.AddComponent<Outline>();
            hdrOutline.effectColor = ColGoldBorder;
            hdrOutline.effectDistance = new Vector2(4f, -4f);

            var sheenGo = new GameObject("RibbonSheen", typeof(RectTransform), typeof(Image));
            sheenGo.transform.SetParent(ribbonGo.transform, false);
            _ribbonSheenRt = sheenGo.GetComponent<RectTransform>();
            _ribbonSheenRt.sizeDelta = new Vector2(120f, 140f);
            _ribbonSheenRt.anchoredPosition = new Vector2(-500f, 0f);
            _ribbonSheenRt.localRotation = Quaternion.Euler(0f, 0f, -20f);
            var sheenImg = sheenGo.GetComponent<Image>();
            sheenImg.sprite = GetSheenSprite();
            sheenImg.color = new Color(1f, 0.98f, 0.85f, 0.34f);
            sheenImg.raycastTarget = false;

            var titleGo = CreateFittedChildText(ribbonGo.transform, "WinnerTitle", "MATCH OVER", 44f, Color.white, FontStyles.Bold, padX: 26f, padY: 10f, font);
            _winnerTitleText = titleGo.GetComponent<TextMeshProUGUI>();
            _winnerTitleText.outlineWidth = 0.24f;
            _winnerTitleText.outlineColor = new Color32(46, 16, 4, 255);

            // Golden Victory Star Crest perched above Header Ribbon
            var crestGo = new GameObject("VictoryStarCrest", typeof(RectTransform), typeof(Image));
            crestGo.transform.SetParent(winGo.transform, false);
            _crestRt = crestGo.GetComponent<RectTransform>();
            _crestRt.sizeDelta = new Vector2(96f, 96f);
            _crestRt.anchoredPosition = new Vector2(0f, 354f);
            _crestImg = crestGo.GetComponent<Image>();
            _crestImg.sprite = GetStarSprite();
            _crestImg.color = ColGoldBorder;
            _crestImg.raycastTarget = false;
            var crestOut = crestGo.AddComponent<Outline>();
            crestOut.effectColor = ColDarkWood;
            crestOut.effectDistance = new Vector2(3f, -3f);

            // 2. Scores Row Container (Rounded Mahogany Plaque with Smart vs Clever Shields)
            var scoreRow = new GameObject("ScoreRow", typeof(RectTransform), typeof(Image));
            scoreRow.transform.SetParent(innerPanel.transform, false);
            scoreRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 174f);
            var srImg = scoreRow.GetComponent<Image>();
            srImg.sprite = GetRoundedRectSprite();
            srImg.type = Image.Type.Sliced;
            srImg.color = ColDarkWood;
            var scOutline = scoreRow.AddComponent<Outline>();
            scOutline.effectColor = ColGoldBorder;
            scOutline.effectDistance = new Vector2(3f, -3f);

            var scLayout = scoreRow.AddComponent<HorizontalLayoutGroup>();
            scLayout.padding = new RectOffset(22, 22, 18, 18);
            scLayout.spacing = 18f;
            scLayout.childAlignment = TextAnchor.MiddleCenter;
            scLayout.childControlWidth = true;
            scLayout.childControlHeight = true;
            scLayout.childForceExpandWidth = true;
            scLayout.childForceExpandHeight = true;

            var p1Card = new GameObject("SmartScoreCard", typeof(RectTransform), typeof(Image));
            p1Card.transform.SetParent(scoreRow.transform, false);
            _p1CardRt = p1Card.GetComponent<RectTransform>();
            var p1Img = p1Card.GetComponent<Image>();
            p1Img.sprite = GetRoundedRectSprite();
            p1Img.type = Image.Type.Sliced;
            p1Img.color = ColSmartBlue;
            _p1CardOutline = p1Card.AddComponent<Outline>();
            _p1CardOutline.effectColor = new Color(0.45f, 0.82f, 1f, 0.85f);
            _p1CardOutline.effectDistance = new Vector2(3.5f, -3.5f);
            _smartScoreText = CreateFittedChildText(p1Card.transform, "SmartText", "SMART (P1)\n0", 34f, Color.white, FontStyles.Bold, padX: 12f, padY: 10f, font).GetComponent<TextMeshProUGUI>();
            _smartScoreText.outlineWidth = 0.22f;
            _smartScoreText.outlineColor = new Color32(10, 28, 58, 255);
            _p1WinnerBadgeRt = CreateWinnerStampBadge(p1Card.transform, font);

            var vsGo = new GameObject("VSBadge", typeof(RectTransform), typeof(Image));
            vsGo.transform.SetParent(scoreRow.transform, false);
            var vsLe = vsGo.AddComponent<LayoutElement>();
            vsLe.flexibleWidth = 0f;
            vsLe.preferredWidth = 72f;
            vsLe.preferredHeight = 72f;
            var vsImg = vsGo.GetComponent<Image>();
            vsImg.sprite = GetCircleSprite();
            vsImg.color = new Color(0.46f, 0.20f, 0.04f, 1f);
            var vsOut = vsGo.AddComponent<Outline>();
            vsOut.effectColor = ColGoldBorder;
            vsOut.effectDistance = new Vector2(2.5f, -2.5f);
            var vsTmp = CreateFittedChildText(vsGo.transform, "VSText", "VS", 30f, new Color(1f, 0.90f, 0.30f, 1f), FontStyles.Bold, padX: 6f, padY: 6f, font).GetComponent<TextMeshProUGUI>();
            vsTmp.outlineWidth = 0.22f;
            vsTmp.outlineColor = new Color32(48, 20, 4, 255);

            var p2Card = new GameObject("CleverScoreCard", typeof(RectTransform), typeof(Image));
            p2Card.transform.SetParent(scoreRow.transform, false);
            _p2CardRt = p2Card.GetComponent<RectTransform>();
            var p2Img = p2Card.GetComponent<Image>();
            p2Img.sprite = GetRoundedRectSprite();
            p2Img.type = Image.Type.Sliced;
            p2Img.color = ColCleverRed;
            _p2CardOutline = p2Card.AddComponent<Outline>();
            _p2CardOutline.effectColor = new Color(1f, 0.65f, 0.45f, 0.85f);
            _p2CardOutline.effectDistance = new Vector2(3.5f, -3.5f);
            _cleverScoreText = CreateFittedChildText(p2Card.transform, "CleverText", "CLEVER (P2)\n0", 34f, Color.white, FontStyles.Bold, padX: 12f, padY: 10f, font).GetComponent<TextMeshProUGUI>();
            _cleverScoreText.outlineWidth = 0.22f;
            _cleverScoreText.outlineColor = new Color32(62, 12, 8, 255);
            _p2WinnerBadgeRt = CreateWinnerStampBadge(p2Card.transform, font);

            // 3. Stats & Coin Payout Plaque (Rounded Carved Wood)
            var statsCard = new GameObject("StatsAndPayoutCard", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            statsCard.transform.SetParent(innerPanel.transform, false);
            _statsRt = statsCard.GetComponent<RectTransform>();
            _statsRt.sizeDelta = new Vector2(0f, 102f);
            var stImg = statsCard.GetComponent<Image>();
            stImg.sprite = GetRoundedRectSprite();
            stImg.type = Image.Type.Sliced;
            stImg.color = ColCarvedWood;
            var stOutline = statsCard.AddComponent<Outline>();
            stOutline.effectColor = ColDarkWood;
            stOutline.effectDistance = new Vector2(2.5f, -2.5f);
            _statsGroup = statsCard.GetComponent<CanvasGroup>();

            var statsGo = CreateFittedChildText(statsCard.transform, "StatsText", "Squares Completed: 0 of 25", 25f, new Color(1f, 0.96f, 0.84f, 1f), FontStyles.Bold, padX: 20f, padY: 10f, font);
            _statsSubtext = statsGo.GetComponent<TextMeshProUGUI>();

            // 4. Action Buttons Row (Rounded Glossy Emerald & Carved Wood Buttons)
            var btnRow = new GameObject("ActionButtonsRow", typeof(RectTransform), typeof(CanvasGroup));
            btnRow.transform.SetParent(innerPanel.transform, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 84f);
            _buttonsGroup = btnRow.GetComponent<CanvasGroup>();

            var btnLayout = btnRow.AddComponent<HorizontalLayoutGroup>();
            btnLayout.padding = new RectOffset(26, 26, 0, 0);
            btnLayout.spacing = 28f;
            btnLayout.childAlignment = TextAnchor.MiddleCenter;
            btnLayout.childControlWidth = true;
            btnLayout.childControlHeight = true;
            btnLayout.childForceExpandWidth = true;
            btnLayout.childForceExpandHeight = true;

            var rematchGo = CreateActionButton(btnRow.transform, "PLAY AGAIN", ColEmerald, new Color(0.04f, 0.32f, 0.08f, 1f), font, OnRematchClicked);
            _rematchBtn = rematchGo.GetComponent<Button>();
            _rematchBtnLabel = rematchGo.GetComponentInChildren<TextMeshProUGUI>();

            CreateActionButton(btnRow.transform, "MAIN MENU", ColMenuWood, ColDarkWood, font, OnMainMenuClicked);

            // Confetti Foreground Layer (fires across the entire screen in front of the modal!)
            var confettiGo = new GameObject("ConfettiLayer", typeof(RectTransform));
            confettiGo.transform.SetParent(_modalContainer.transform, false);
            _confettiLayer = confettiGo.GetComponent<RectTransform>();
            StretchFill(_confettiLayer, 0f, 0f);

            // Brief Golden Impact Flash Overlay
            var flashGo = new GameObject("ImpactFlash", typeof(RectTransform), typeof(Image));
            flashGo.transform.SetParent(_modalContainer.transform, false);
            StretchFill(flashGo.GetComponent<RectTransform>(), 0f, 0f);
            _impactFlashImg = flashGo.GetComponent<Image>();
            _impactFlashImg.color = Color.clear;
            _impactFlashImg.raycastTarget = false;

            _modalContainer.SetActive(false);
        }

        private static RectTransform CreateWinnerStampBadge(Transform cardParent, TMP_FontAsset font)
        {
            var badgeGo = new GameObject("WinnerStamp", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(cardParent, false);
            var rt = badgeGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(138f, 34f);
            rt.anchoredPosition = new Vector2(0f, 6f);
            var img = badgeGo.GetComponent<Image>();
            img.sprite = GetRoundedRectSprite();
            img.type = Image.Type.Sliced;
            img.color = ColGoldBorder;
            img.raycastTarget = false;
            var o = badgeGo.AddComponent<Outline>();
            o.effectColor = ColDarkWood;
            o.effectDistance = new Vector2(2f, -2f);

            var lbl = CreateFittedChildText(badgeGo.transform, "WinnerLbl", "WINNER", 18f, ColDarkWood, FontStyles.Bold, 8f, 2f, font);
            lbl.GetComponent<TextMeshProUGUI>().characterSpacing = 3f;
            badgeGo.SetActive(false);
            return rt;
        }

        private static void CreateCornerRivet(Transform parent, Vector2 anchor, Vector2 offset)
        {
            var go = new GameObject("Rivet", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(18f, 18f);
            var img = go.GetComponent<Image>();
            img.sprite = GetCircleSprite();
            img.color = new Color(0.84f, 0.86f, 0.90f, 1f);
            img.raycastTarget = false;
            var o = go.AddComponent<Outline>();
            o.effectColor = ColDarkWood;
            o.effectDistance = new Vector2(2f, -2f);
        }

        private void SpawnTwinConfettiCannons(bool isBigWin, int countPerSide = 28)
        {
            if (_confettiLayer == null) return;

            Color[] palette = isBigWin
                ? new[]
                {
                    new Color(1.00f, 0.86f, 0.14f), // Gold
                    new Color(0.18f, 0.90f, 1.00f), // Cyan
                    new Color(1.00f, 0.30f, 0.44f), // Coral Red
                    new Color(0.28f, 1.00f, 0.46f), // Emerald
                    new Color(0.86f, 0.42f, 1.00f), // Royal Purple
                    Color.white
                }
                : new[] { new Color(1f, 0.82f, 0.30f), new Color(0.85f, 0.72f, 0.52f) };

            int perSide = isBigWin ? countPerSide : 6;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < perSide; i++)
                {
                    bool isStar = (i % 4 == 0);
                    var go = new GameObject("Confetti_" + side + "_" + i, typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(_confettiLayer, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchoredPosition = new Vector2(side * UnityEngine.Random.Range(420f, 760f), UnityEngine.Random.Range(-220f, 40f));
                    rt.sizeDelta = isStar
                        ? new Vector2(24f, 24f)
                        : new Vector2(UnityEngine.Random.Range(12f, 20f), UnityEngine.Random.Range(22f, 34f));

                    var img = go.GetComponent<Image>();
                    img.sprite = isStar ? GetStarSprite() : GetRoundedRectSprite();
                    img.color = palette[UnityEngine.Random.Range(0, palette.Length)];
                    img.raycastTarget = false;

                    // Shoot inward & upward from both left & right edges like stadium cannons!
                    float angleDeg = side < 0
                        ? UnityEngine.Random.Range(42f, 80f)
                        : UnityEngine.Random.Range(100f, 138f);
                    float rad = angleDeg * Mathf.Deg2Rad;
                    float speed = UnityEngine.Random.Range(620f, 1180f);

                    _confettiPieces.Add(new ConfettiPiece
                    {
                        Rect = rt,
                        Img = img,
                        Velocity = new Vector2(Mathf.Cos(rad) * speed, Mathf.Sin(rad) * speed),
                        SpinSpeed = UnityEngine.Random.Range(-420f, 420f),
                        FlipSpeed = UnityEngine.Random.Range(7f, 14f),
                        FlipPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                        Life = 0f,
                        MaxLife = UnityEngine.Random.Range(1.6f, 2.5f)
                    });
                }
            }
        }

        private void SpawnAmbientSparkle()
        {
            var go = new GameObject("AmbSparkle", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_ambientSparkleLayer, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(-540f, 540f), UnityEngine.Random.Range(-300f, 120f));
            rt.sizeDelta = new Vector2(26f, 26f);
            var img = go.GetComponent<Image>();
            img.sprite = GetStarSprite();
            img.color = UnityEngine.Random.value > 0.35f ? ColGoldBorder : new Color(1f, 0.98f, 0.85f, 1f);
            img.raycastTarget = false;

            _ambientSparkles.Add(new AmbientSparkle
            {
                Rect = rt,
                Img = img,
                Velocity = new Vector2(UnityEngine.Random.Range(-24f, 24f), UnityEngine.Random.Range(55f, 115f)),
                BaseScale = UnityEngine.Random.Range(0.55f, 1.15f),
                Life = 0f,
                MaxLife = UnityEngine.Random.Range(1.1f, 1.9f)
            });
        }

        private void ClearParticles()
        {
            if (_confettiLayer != null)
            {
                for (int i = _confettiLayer.childCount - 1; i >= 0; i--) Destroy(_confettiLayer.GetChild(i).gameObject);
            }
            if (_ambientSparkleLayer != null)
            {
                for (int i = _ambientSparkleLayer.childCount - 1; i >= 0; i--) Destroy(_ambientSparkleLayer.GetChild(i).gameObject);
            }
            _confettiPieces.Clear();
            _ambientSparkles.Clear();
        }

        private static GameObject CreateFittedChildText(Transform parent, string name, string text, float maxFontSize, Color color, FontStyles style, float padX, float padY, TMP_FontAsset font = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            StretchFill(go.GetComponent<RectTransform>(), padX, padY);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = maxFontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 14f;
            tmp.fontSizeMax = maxFontSize;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Midline;
            tmp.color = color;
            tmp.raycastTarget = false;
            return go;
        }

        private static GameObject CreateActionButton(Transform parent, string label, Color bgColor, Color outlineColor, TMP_FontAsset font, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);

            var img = btnGo.GetComponent<Image>();
            img.sprite = GetRoundedRectSprite();
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            var btnOutline = btnGo.AddComponent<Outline>();
            btnOutline.effectColor = outlineColor;
            btnOutline.effectDistance = new Vector2(3.5f, -3.5f);

            var btn = btnGo.GetComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                onClick?.Invoke();
            });

            var lblGo = CreateFittedChildText(btnGo.transform, "Label", label, 27f, Color.white, FontStyles.Bold, 10f, 6f, font);
            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.outlineWidth = 0.22f;
            tmp.outlineColor = new Color32(34, 14, 4, 255);

            return btnGo;
        }

        public void HandleMatchOver(PlayerId? winner)
        {
            if (_modalContainer == null) return;

            _currentWinner = winner;
            var gm = GameManager.Instance;
            int p1Score = gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Smart) : 0;
            int p2Score = gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Clever) : 0;

            PlayerId localPlayerId = gm != null ? gm.LocalPlayerId : PlayerId.Smart;
            bool isLocalWinner = winner.HasValue && winner.Value == localPlayerId;
            bool isDraw = !winner.HasValue;
            bool isOnline = gm?.NetworkSession != null && gm.NetworkSession.IsMultiplayerOnline;
            _isCelebrationWin = isLocalWinner || (!isOnline && winner.HasValue);

            // Record Online / Random match outcome into Player Profile Stats (Last 5 Form, W/L, Streaks, Coins)
            _recordedCoinDeltaForMatch = false;
            if (GameManager.IsOnlineMatch || CleverVsSmart.AI.CleverBotEngine.IsBotMatch)
            {
                var econNow = CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance;
                int immediateDelta = (econNow != null && !string.IsNullOrEmpty(econNow.LastMatchSettlementSummary)) ? econNow.LastMatchCoinDelta : 0;
                if (immediateDelta != 0) _recordedCoinDeltaForMatch = true;
                CleverVsSmart.Containers.SecureServices.CloudData.PlayerProfileStatsService.Instance?.RecordMatchResult(isLocalWinner, isDraw, immediateDelta);
            }

            // Theme ribbon, crest & dual sunbursts based on outcome
            if (_ribbonImg != null)
            {
                if (isDraw) _ribbonImg.color = new Color(0.55f, 0.36f, 0.10f, 1f);
                else if (winner.Value == PlayerId.Smart) _ribbonImg.color = new Color(0.10f, 0.46f, 0.84f, 1f);
                else _ribbonImg.color = ColHeaderRibbon;
            }
            if (_sunburstImg != null)
            {
                _sunburstImg.color = _isCelebrationWin
                    ? new Color(1f, 0.84f, 0.20f, 0.46f)
                    : (isDraw ? new Color(0.85f, 0.90f, 1f, 0.26f) : new Color(0.95f, 0.50f, 0.22f, 0.18f));
            }
            if (_sunburstInnerImg != null)
            {
                _sunburstInnerImg.color = _isCelebrationWin
                    ? new Color(1f, 0.96f, 0.65f, 0.30f)
                    : new Color(1f, 0.90f, 0.70f, 0.10f);
            }
            if (_crestRt != null)
            {
                _crestRt.gameObject.SetActive(!isDraw);
                if (_crestImg != null) _crestImg.color = _isCelebrationWin ? ColGoldBorder : new Color(0.75f, 0.72f, 0.68f, 0.85f);
            }

            // Resolve crisp player labels
            string p1Label = "SMART (P1)";
            string p2Label = "CLEVER (P2)";
            if (CleverVsSmart.AI.CleverBotEngine.IsBotMatch)
            {
                p1Label = "YOU";
                p2Label = CleverVsSmart.AI.CleverBotEngine.CurrentPersona != null
                    ? CleverVsSmart.AI.CleverBotEngine.CurrentPersona.DisplayName.ToUpper()
                    : "CLEVER";
            }
            else if (isOnline && NetworkMatchController.Instance != null)
            {
                if (!string.IsNullOrWhiteSpace(NetworkMatchController.Instance.SmartPlayerName))
                    p1Label = NetworkMatchController.Instance.SmartPlayerName.ToUpper();
                if (!string.IsNullOrWhiteSpace(NetworkMatchController.Instance.CleverPlayerName))
                    p2Label = NetworkMatchController.Instance.CleverPlayerName.ToUpper();
            }

            if (_winnerTitleText != null)
            {
                if (winner.HasValue)
                {
                    bool isForfeit = NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsForfeitWin;
                    string suffix = isForfeit ? "\n<size=20><color=#FFE566>(Opponent Disconnected)</color></size>" : "";

                    if (isOnline || CleverVsSmart.AI.CleverBotEngine.IsBotMatch)
                    {
                        string headline = isLocalWinner
                            ? "VICTORY!"
                            : $"{(winner.Value == PlayerId.Smart ? p1Label : p2Label)} WINS!";
                        _winnerTitleText.text = $"{headline}{suffix}";
                    }
                    else
                    {
                        string headline = winner.Value == PlayerId.Smart ? "SMART WINS!" : "CLEVER WINS!";
                        _winnerTitleText.text = $"{headline}{suffix}";
                    }
                    _winnerTitleText.color = Color.white;
                }
                else
                {
                    _winnerTitleText.text = "IT'S A DRAW!";
                    _winnerTitleText.color = new Color(1f, 0.95f, 0.78f, 1f);
                }
            }

            if (_smartScoreText != null) _smartScoreText.text = $"{p1Label}\n<size=48>0</size>";
            if (_cleverScoreText != null) _cleverScoreText.text = $"{p2Label}\n<size=48>0</size>";
            if (_p1WinnerBadgeRt != null) _p1WinnerBadgeRt.gameObject.SetActive(false);
            if (_p2WinnerBadgeRt != null) _p2WinnerBadgeRt.gameObject.SetActive(false);

            if (_p1CardOutline != null) _p1CardOutline.effectColor = new Color(0.45f, 0.82f, 1f, 0.75f);
            if (_p2CardOutline != null) _p2CardOutline.effectColor = new Color(1f, 0.60f, 0.40f, 0.75f);

            if (_statsSubtext != null && gm?.GridModel != null)
            {
                int revealed = gm.GridModel.CountTotalRevealedVertices();
                var econ = CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance;
                if (econ != null && !string.IsNullOrEmpty(econ.LastMatchSettlementSummary))
                {
                    string colorHex = econ.LastMatchCoinDelta > 0 ? "#FFD700" : (econ.LastMatchCoinDelta < 0 ? "#FF7766" : "#88EEFF");
                    _statsSubtext.text = $"Squares Completed: {revealed} of 25\n<color={colorHex}><b>{econ.LastMatchSettlementSummary}</b></color>";
                }
                else
                {
                    _statsSubtext.text = $"Squares Completed: {revealed} of 25";
                }
            }

            if (isOnline)
            {
                bool isConnected = ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected;
                bool isHost = ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost;
                if (!isConnected)
                {
                    if (_rematchBtn != null) _rematchBtn.interactable = false;
                    if (_rematchBtnLabel != null) _rematchBtnLabel.text = "DISCONNECTED";
                }
                else if (!isHost)
                {
                    if (_rematchBtn != null) _rematchBtn.interactable = false;
                    if (_rematchBtnLabel != null) _rematchBtnLabel.text = "WAITING FOR HOST...";
                }
                else
                {
                    if (_rematchBtn != null) _rematchBtn.interactable = true;
                    if (_rematchBtnLabel != null) _rematchBtnLabel.text = "REMATCH";
                }
            }
            else
            {
                if (_rematchBtn != null) _rematchBtn.interactable = true;
                if (_rematchBtnLabel != null) _rematchBtnLabel.text = "PLAY AGAIN";
            }

            ClearParticles();
            _modalContainer.SetActive(true);
            _isShowing = true;
            _sheenTimer = 0f;

            if (_transitionRoutine != null) StopCoroutine(_transitionRoutine);
            _transitionRoutine = StartCoroutine(PlayVictoryTransitionRoutine(p1Label, p1Score, p2Label, p2Score, winner, _isCelebrationWin));

            // Record match outcome for Behavior-Adaptive Ad Engine & Firebase Telemetry
            bool wasForfeit = NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsForfeitWin && !isLocalWinner;
            CleverVsSmart.Containers.SecureServices.Shop.AdManager.RecordMatchFinished(isLocalWinner, isOnline, wasForfeit);
        }

        private IEnumerator PlayVictoryTransitionRoutine(string p1Label, int p1Final, string p2Label, int p2Final, PlayerId? winner, bool celebrateConfetti)
        {
            // Reset pre-transition states
            if (_backdropImg != null) _backdropImg.color = new Color(0.06f, 0.03f, 0.01f, 0f);
            if (_sunburstRt != null) _sunburstRt.localScale = Vector3.zero;
            if (_sunburstInnerRt != null) _sunburstInnerRt.localScale = Vector3.zero;
            if (_shockwaveRt != null) _shockwaveRt.localScale = Vector3.one * 0.25f;
            if (_shockwaveImg != null) _shockwaveImg.color = Color.clear;
            if (_windowRt != null) _windowRt.localScale = Vector3.one * 0.55f;
            if (_ribbonRt != null) _ribbonRt.localScale = Vector3.zero;
            if (_crestRt != null) _crestRt.localScale = Vector3.zero;
            if (_p1CardRt != null) _p1CardRt.localScale = Vector3.one;
            if (_p2CardRt != null) _p2CardRt.localScale = Vector3.one;
            if (_statsGroup != null) _statsGroup.alpha = 0f;
            if (_buttonsGroup != null)
            {
                _buttonsGroup.alpha = 0f;
                _buttonsGroup.interactable = false;
            }

            // STAGE 1: Golden Impact Flash + Shockwave Ring + Elastic Carved-Wood Frame Pop-In (0.34s)
            float elapsed = 0f;
            const float frameDur = 0.34f;
            while (elapsed < frameDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / frameDur);
                float easeOut = 1f - Mathf.Pow(1f - t, 3f);
                float easedBack = EaseOutBack(t);

                if (_backdropImg != null)
                    _backdropImg.color = new Color(0.06f, 0.03f, 0.01f, Mathf.Lerp(0f, 0.80f, Mathf.Clamp01(t * 1.5f)));

                if (_impactFlashImg != null && celebrateConfetti)
                {
                    float flashAlpha = t < 0.35f ? Mathf.Lerp(0.32f, 0f, t / 0.35f) : 0f;
                    _impactFlashImg.color = new Color(1f, 0.94f, 0.65f, flashAlpha);
                }

                if (_shockwaveRt != null && _shockwaveImg != null && celebrateConfetti)
                {
                    _shockwaveRt.localScale = Vector3.one * Mathf.Lerp(0.35f, 3.2f, easeOut);
                    _shockwaveImg.color = new Color(1f, 0.88f, 0.30f, (1f - t) * 0.72f);
                }

                if (_sunburstRt != null) _sunburstRt.localScale = Vector3.one * easeOut;
                if (_sunburstInnerRt != null) _sunburstInnerRt.localScale = Vector3.one * easeOut;

                if (_windowRt != null)
                {
                    float sx = Mathf.LerpUnclamped(0.58f, 1.0f, easedBack);
                    float sy = Mathf.LerpUnclamped(0.50f, 1.0f, easedBack);
                    _windowRt.localScale = new Vector3(sx, sy, 1f);
                }
                yield return null;
            }
            if (_windowRt != null) _windowRt.localScale = Vector3.one;
            if (_impactFlashImg != null) _impactFlashImg.color = Color.clear;
            if (_shockwaveImg != null) _shockwaveImg.color = Color.clear;

            // STAGE 2: Winner Header Ribbon Slams In + Golden Star Crest Pop + Twin Confetti Cannons! (0.28s)
            SpawnTwinConfettiCannons(celebrateConfetti, countPerSide: 28);
            elapsed = 0f;
            const float ribbonDur = 0.28f;
            while (elapsed < ribbonDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / ribbonDur);
                float eased = EaseOutBack(t);
                if (_ribbonRt != null)
                {
                    _ribbonRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.35f, 1f, eased);
                }
                if (_crestRt != null && _crestRt.gameObject.activeSelf)
                {
                    float ct = Mathf.Clamp01((t - 0.20f) / 0.80f);
                    float ce = EaseOutBack(ct);
                    _crestRt.localScale = Vector3.one * Mathf.LerpUnclamped(0f, 1f, ce);
                    _crestRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-45f, 0f, ct));
                }
                yield return null;
            }
            if (_ribbonRt != null) _ribbonRt.localScale = Vector3.one;
            if (_crestRt != null && _crestRt.gameObject.activeSelf)
            {
                _crestRt.localScale = Vector3.one;
                _crestRt.localRotation = Quaternion.identity;
            }

            // STAGE 3: Crisp Animated Score Count-Up + Stats & Buttons Reveal (0.48s)
            elapsed = 0f;
            const float countDur = 0.48f;
            while (elapsed < countDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / countDur);
                float easeOut = 1f - Mathf.Pow(1f - t, 3f);

                int curP1 = Mathf.RoundToInt(Mathf.Lerp(0, p1Final, easeOut));
                int curP2 = Mathf.RoundToInt(Mathf.Lerp(0, p2Final, easeOut));
                if (_smartScoreText != null) _smartScoreText.text = $"{p1Label}\n<size=48>{curP1}</size>";
                if (_cleverScoreText != null) _cleverScoreText.text = $"{p2Label}\n<size=48>{curP2}</size>";

                if (_statsGroup != null) _statsGroup.alpha = Mathf.Clamp01(t * 1.6f);
                if (_buttonsGroup != null) _buttonsGroup.alpha = Mathf.Clamp01((t - 0.22f) / 0.78f);
                yield return null;
            }

            if (_smartScoreText != null) _smartScoreText.text = $"{p1Label}\n<size=48>{p1Final}</size>";
            if (_cleverScoreText != null) _cleverScoreText.text = $"{p2Label}\n<size=48>{p2Final}</size>";
            if (_statsGroup != null) _statsGroup.alpha = 1f;
            if (_buttonsGroup != null)
            {
                _buttonsGroup.alpha = 1f;
                _buttonsGroup.interactable = true;
            }

            // STAGE 4: Winner Card Slam + Golden WINNER Stamp + Encore Confetti Burst!
            RectTransform winCard = winner == PlayerId.Smart ? _p1CardRt : (winner == PlayerId.Clever ? _p2CardRt : null);
            RectTransform winBadge = winner == PlayerId.Smart ? _p1WinnerBadgeRt : (winner == PlayerId.Clever ? _p2WinnerBadgeRt : null);
            if (winCard != null)
            {
                if (celebrateConfetti) SpawnTwinConfettiCannons(true, countPerSide: 14);
                if (winBadge != null)
                {
                    winBadge.gameObject.SetActive(true);
                    winBadge.localScale = Vector3.zero;
                }

                elapsed = 0f;
                const float punchDur = 0.30f;
                while (elapsed < punchDur)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / punchDur);
                    float cardS = 1f + Mathf.Sin(t * Mathf.PI) * 0.14f;
                    winCard.localScale = new Vector3(cardS, cardS, 1f);
                    if (winBadge != null)
                    {
                        float be = EaseOutBack(t);
                        winBadge.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1f, be);
                    }
                    yield return null;
                }
                winCard.localScale = new Vector3(1.03f, 1.03f, 1f);
                if (winBadge != null) winBadge.localScale = Vector3.one;
            }

            _transitionRoutine = null;
        }

        private static IEnumerator QuickPopRoutine(RectTransform rt, float peakScale, float dur)
        {
            if (rt == null) yield break;
            float t = 0f;
            while (t < dur)
            {
                if (rt == null) yield break;
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = 1f + Mathf.Sin(u * Mathf.PI) * (peakScale - 1f);
                rt.localScale = Vector3.one * s;
                yield return null;
            }
            if (rt != null) rt.localScale = Vector3.one;
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        private static void StretchFill(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        #region Procedural Crisp Sprites

        private static Sprite GetSunburstSprite()
        {
            if (_sunburstSprite != null) return _sunburstSprite;
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Color[] px = new Color[sz * sz];
            float half = sz * 0.5f;
            const int rays = 14;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float radialFade = Mathf.Clamp01(1f - dist);
                    radialFade = radialFade * radialFade;
                    float angle = Mathf.Atan2(dy, dx);
                    float rayWave = (Mathf.Sin(angle * rays) + 1f) * 0.5f;
                    float alpha = radialFade * Mathf.Lerp(0.14f, 1.0f, rayWave * rayWave);
                    px[y * sz + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _sunburstSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _sunburstSprite;
        }

        private static Sprite GetRoundedRectSprite()
        {
            if (_roundedRectSprite != null) return _roundedRectSprite;
            const int size = 48;
            const int rad = 14;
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

        private static Sprite GetRingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            const int size = 96;
            float half = (size - 1) * 0.5f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = 1f - Mathf.Clamp01(Mathf.Abs(dist - 0.86f) / 0.12f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, ring * ring));
                }
            }
            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _ringSprite;
        }

        private static Sprite GetStarSprite()
        {
            if (_starSprite != null) return _starSprite;
            const int size = 64;
            float half = (size - 1) * 0.5f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx) + Mathf.PI * 0.5f;
                    // Crisp 5-point victory star silhouette
                    float starRad = 0.62f + 0.34f * Mathf.Cos(5f * a);
                    float alpha = Mathf.Clamp01((starRad - r) * 18f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            _starSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _starSprite;
        }

        private static Sprite GetSheenSprite()
        {
            if (_sheenSprite != null) return _sheenSprite;
            const int w = 32;
            var tex = new Texture2D(w, 4, TextureFormat.RGBA32, false);
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1);
                float a = Mathf.Sin(u * Mathf.PI);
                a *= a;
                for (int y = 0; y < 4; y++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            _sheenSprite = Sprite.Create(tex, new Rect(0, 0, w, 4), new Vector2(0.5f, 0.5f));
            return _sheenSprite;
        }

        #endregion

        public void Hide()
        {
            _isShowing = false;
            _isCelebrationWin = false;
            if (_transitionRoutine != null)
            {
                StopCoroutine(_transitionRoutine);
                _transitionRoutine = null;
            }
            ClearParticles();
            if (_modalContainer != null)
            {
                _modalContainer.SetActive(false);
            }
        }

        private void OnRematchClicked()
        {
            Hide();

            bool isOnline = GameManager.Instance != null &&
                            GameManager.Instance.NetworkSession != null &&
                            GameManager.Instance.NetworkSession.IsMultiplayerOnline;

            if (isOnline)
            {
                // Skip full-screen interstitial ad on live online Rematch so Unity's Update() loop
                // does not pause and drop the Unity Relay keepalive while the opponent is waiting.
                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    int newSeed = UnityEngine.Random.Range(10000, 999999);
                    NetworkMatchController.Instance?.TriggerRematch(newSeed);
                }
                return;
            }

            CleverVsSmart.Containers.SecureServices.Shop.AdManager.TryShowPostMatchAd(() =>
            {
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.StartNewMatch();
                }
            });
        }

        private void OnMainMenuClicked()
        {
            Hide();

            CleverVsSmart.Containers.SecureServices.Shop.AdManager.TryShowPostMatchAd(() =>
            {
                if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
                if (LobbyManager.Instance != null) LobbyManager.Instance.LeaveOrDeleteLobby();
                SceneManager.LoadScene("HomeSceen");
            });
        }
    }
}
