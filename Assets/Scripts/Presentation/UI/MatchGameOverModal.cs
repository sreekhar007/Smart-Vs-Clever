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
    /// AAA Jungle-themed Game Over & Victory Celebration Modal for Smart vs Clever.
    /// Features warm carved-wood & parchment styling, rotating golden sunburst rays,
    /// celebration confetti sparks, staged elastic entrance transition, and animated score count-up.
    /// Uses zero raw emojis to prevent square missing-glyph boxes.
    /// </summary>
    public class MatchGameOverModal : MonoBehaviour
    {
        public static MatchGameOverModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalContainer;
        private Image _backdropImg;
        private RectTransform _sunburstRt;
        private Image _sunburstImg;
        private RectTransform _windowRt;
        private RectTransform _ribbonRt;
        private Image _ribbonImg;
        private RectTransform _p1CardRt;
        private Outline _p1CardOutline;
        private RectTransform _p2CardRt;
        private Outline _p2CardOutline;
        private CanvasGroup _statsGroup;
        private CanvasGroup _buttonsGroup;
        private RectTransform _confettiLayer;

        private TextMeshProUGUI _winnerTitleText;
        private TextMeshProUGUI _smartScoreText;
        private TextMeshProUGUI _cleverScoreText;
        private TextMeshProUGUI _statsSubtext;
        private Button _rematchBtn;
        private TextMeshProUGUI _rematchBtnLabel;

        private Coroutine _transitionRoutine;
        private PlayerId? _currentWinner;
        private bool _isShowing = false;

        private readonly List<ConfettiPiece> _confettiPieces = new List<ConfettiPiece>();
        private static Sprite _sunburstSprite;

        private class ConfettiPiece
        {
            public RectTransform Rect;
            public Image Img;
            public Vector2 Velocity;
            public float SpinSpeed;
            public float Life;
            public float MaxLife;
        }

        // Warm Jungle Wood & Parchment Palette (matches DailyLoginRewardModal & MultiplayerRoomModals)
        private static readonly Color ColParchment = new Color(0.96f, 0.85f, 0.62f, 1f);
        private static readonly Color ColDarkWood = new Color(0.30f, 0.14f, 0.04f, 1f);
        private static readonly Color ColCarvedWood = new Color(0.44f, 0.21f, 0.06f, 1f);
        private static readonly Color ColHeaderRibbon = new Color(0.79f, 0.31f, 0.05f, 1f);
        private static readonly Color ColGoldBorder = new Color(0.98f, 0.76f, 0.18f, 1f);
        private static readonly Color ColEmerald = new Color(0.16f, 0.68f, 0.26f, 1f);
        private static readonly Color ColMenuWood = new Color(0.66f, 0.30f, 0.08f, 1f);
        private static readonly Color ColSmartBlue = new Color(0.10f, 0.42f, 0.78f, 1f);
        private static readonly Color ColCleverRed = new Color(0.80f, 0.18f, 0.14f, 1f);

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
        }

        private void Update()
        {
            if (!_isShowing || _modalContainer == null || !_modalContainer.activeSelf) return;

            float dt = Time.unscaledDeltaTime;
            float t = Time.unscaledTime;

            // 1. Slow celebratory rotation of golden sunburst rays behind the popup
            if (_sunburstRt != null)
            {
                _sunburstRt.Rotate(0f, 0f, -18f * dt);
                float sunScale = 1f + Mathf.Sin(t * 2.2f) * 0.04f;
                _sunburstRt.localScale = new Vector3(sunScale, sunScale, 1f);
            }

            // 2. Shimmer the winning player's golden card border
            float shimmer = (Mathf.Sin(t * 4.5f) + 1f) * 0.5f;
            Color glowGold = Color.Lerp(ColGoldBorder, new Color(1f, 0.96f, 0.65f, 1f), shimmer);
            if (_currentWinner == PlayerId.Smart && _p1CardOutline != null)
            {
                _p1CardOutline.effectColor = glowGold;
            }
            else if (_currentWinner == PlayerId.Clever && _p2CardOutline != null)
            {
                _p2CardOutline.effectColor = glowGold;
            }

            // 3. Gentle breathing pulse on Play Again / Rematch button when interactable
            if (_rematchBtn != null && _rematchBtn.interactable && _buttonsGroup != null && _buttonsGroup.alpha > 0.9f)
            {
                float s = 1f + Mathf.Sin(t * 3.8f) * 0.028f;
                _rematchBtn.transform.localScale = new Vector3(s, s, 1f);
            }

            // 4. Animate celebration confetti sparks
            for (int i = _confettiPieces.Count - 1; i >= 0; i--)
            {
                var p = _confettiPieces[i];
                if (p.Rect == null) { _confettiPieces.RemoveAt(i); continue; }
                p.Life += dt;
                if (p.Life >= p.MaxLife)
                {
                    p.Rect.gameObject.SetActive(false);
                    _confettiPieces.RemoveAt(i);
                    continue;
                }
                p.Velocity.y -= 520f * dt; // Soft gravity
                p.Velocity.x *= (1f - 0.8f * dt);
                p.Rect.anchoredPosition += p.Velocity * dt;
                p.Rect.Rotate(0f, 0f, p.SpinSpeed * dt);
                float fade = 1f - Mathf.Clamp01((p.Life - p.MaxLife * 0.65f) / (p.MaxLife * 0.35f));
                Color c = p.Img.color;
                c.a = fade;
                p.Img.color = c;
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

            // Warm Sepia Modal Backdrop
            _modalContainer = new GameObject("GameOverBackdrop", typeof(RectTransform), typeof(Image));
            _modalContainer.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalContainer.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            _backdropImg = _modalContainer.GetComponent<Image>();
            _backdropImg.color = new Color(0.08f, 0.04f, 0.01f, 0.78f);

            // Rotating Golden Victory Sunburst behind the wooden frame
            var sunGo = new GameObject("VictorySunburst", typeof(RectTransform), typeof(Image));
            sunGo.transform.SetParent(_modalContainer.transform, false);
            _sunburstRt = sunGo.GetComponent<RectTransform>();
            _sunburstRt.sizeDelta = new Vector2(1280f, 1280f);
            _sunburstRt.anchoredPosition = Vector2.zero;
            _sunburstImg = sunGo.GetComponent<Image>();
            _sunburstImg.sprite = GetSunburstSprite();
            _sunburstImg.color = new Color(1f, 0.84f, 0.24f, 0.38f);
            _sunburstImg.raycastTarget = false;

            // Confetti Celebration Layer
            var confettiGo = new GameObject("ConfettiLayer", typeof(RectTransform));
            confettiGo.transform.SetParent(_modalContainer.transform, false);
            _confettiLayer = confettiGo.GetComponent<RectTransform>();
            _confettiLayer.anchorMin = Vector2.zero;
            _confettiLayer.anchorMax = Vector2.one;
            _confettiLayer.offsetMin = Vector2.zero;
            _confettiLayer.offsetMax = Vector2.zero;

            // Carved Wooden Outer Frame
            var winGo = new GameObject("WoodenFrame", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalContainer.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(860f, 560f);
            _windowRt.anchoredPosition = new Vector2(0f, -18f);
            winGo.GetComponent<Image>().color = ColCarvedWood;
            var winOutline = winGo.AddComponent<Outline>();
            winOutline.effectColor = ColGoldBorder;
            winOutline.effectDistance = new Vector2(5f, -5f);

            // Warm Cream Parchment Inner Panel with clean VerticalLayoutGroup
            var innerPanel = new GameObject("ParchmentContent", typeof(RectTransform), typeof(Image));
            innerPanel.transform.SetParent(winGo.transform, false);
            var innerRt = innerPanel.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(16f, 16f);
            innerRt.offsetMax = new Vector2(-16f, -16f);
            innerPanel.GetComponent<Image>().color = ColParchment;

            var innerOutline = innerPanel.AddComponent<Outline>();
            innerOutline.effectColor = ColDarkWood;
            innerOutline.effectDistance = new Vector2(3f, -3f);

            var vLayout = innerPanel.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(36, 36, 62, 28); // Top padding leaves breathing room for overlapping Header Ribbon
            vLayout.spacing = 22f;
            vLayout.childAlignment = TextAnchor.MiddleCenter;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            // 1. Overlapping Burnt-Orange & Gold Jungle Header Ribbon (matches DailyLoginRewardModal & Room Modals!)
            var ribbonGo = new GameObject("WinnerRibbon", typeof(RectTransform), typeof(Image));
            ribbonGo.transform.SetParent(winGo.transform, false);
            _ribbonRt = ribbonGo.GetComponent<RectTransform>();
            _ribbonRt.sizeDelta = new Vector2(640f, 92f);
            _ribbonRt.anchoredPosition = new Vector2(0f, 276f);
            _ribbonImg = ribbonGo.GetComponent<Image>();
            _ribbonImg.color = ColHeaderRibbon;
            var hdrOutline = ribbonGo.AddComponent<Outline>();
            hdrOutline.effectColor = ColGoldBorder;
            hdrOutline.effectDistance = new Vector2(4f, -4f);

            var titleGo = CreateFittedChildText(ribbonGo.transform, "WinnerTitle", "MATCH OVER", 44f, Color.white, FontStyles.Bold, padX: 24f, padY: 10f);
            _winnerTitleText = titleGo.GetComponent<TextMeshProUGUI>();
            _winnerTitleText.outlineWidth = 0.22f;
            _winnerTitleText.outlineColor = new Color32(52, 20, 4, 255);

            // 2. Scores Row Container (Carved Mahogany Plaque with Smart vs Clever Shields)
            var scoreRow = new GameObject("ScoreRow", typeof(RectTransform), typeof(Image));
            scoreRow.transform.SetParent(innerPanel.transform, false);
            scoreRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 168f);
            scoreRow.GetComponent<Image>().color = ColDarkWood;
            var scOutline = scoreRow.AddComponent<Outline>();
            scOutline.effectColor = ColGoldBorder;
            scOutline.effectDistance = new Vector2(3f, -3f);

            var scLayout = scoreRow.AddComponent<HorizontalLayoutGroup>();
            scLayout.padding = new RectOffset(24, 24, 18, 18);
            scLayout.spacing = 18f;
            scLayout.childAlignment = TextAnchor.MiddleCenter;
            scLayout.childControlWidth = true;
            scLayout.childControlHeight = true;
            scLayout.childForceExpandWidth = true;
            scLayout.childForceExpandHeight = true;

            var p1Card = new GameObject("SmartScoreCard", typeof(RectTransform), typeof(Image));
            p1Card.transform.SetParent(scoreRow.transform, false);
            _p1CardRt = p1Card.GetComponent<RectTransform>();
            p1Card.GetComponent<Image>().color = ColSmartBlue;
            _p1CardOutline = p1Card.AddComponent<Outline>();
            _p1CardOutline.effectColor = new Color(0.45f, 0.82f, 1f, 0.85f);
            _p1CardOutline.effectDistance = new Vector2(3f, -3f);
            _smartScoreText = CreateFittedChildText(p1Card.transform, "SmartText", "SMART (P1)\n0", 34f, Color.white, FontStyles.Bold, padX: 12f, padY: 8f).GetComponent<TextMeshProUGUI>();
            _smartScoreText.outlineWidth = 0.20f;
            _smartScoreText.outlineColor = new Color32(12, 32, 64, 255);

            var vsGo = new GameObject("VSBadge", typeof(RectTransform));
            vsGo.transform.SetParent(scoreRow.transform, false);
            var vsLe = vsGo.AddComponent<LayoutElement>();
            vsLe.flexibleWidth = 0f;
            vsLe.preferredWidth = 74f;
            var vsTmp = CreateFittedChildText(vsGo.transform, "VSText", "VS", 34f, new Color(1f, 0.88f, 0.28f, 1f), FontStyles.Bold, padX: 4f, padY: 4f).GetComponent<TextMeshProUGUI>();
            vsTmp.outlineWidth = 0.22f;
            vsTmp.outlineColor = new Color32(48, 20, 4, 255);

            var p2Card = new GameObject("CleverScoreCard", typeof(RectTransform), typeof(Image));
            p2Card.transform.SetParent(scoreRow.transform, false);
            _p2CardRt = p2Card.GetComponent<RectTransform>();
            p2Card.GetComponent<Image>().color = ColCleverRed;
            _p2CardOutline = p2Card.AddComponent<Outline>();
            _p2CardOutline.effectColor = new Color(1f, 0.65f, 0.45f, 0.85f);
            _p2CardOutline.effectDistance = new Vector2(3f, -3f);
            _cleverScoreText = CreateFittedChildText(p2Card.transform, "CleverText", "CLEVER (P2)\n0", 34f, Color.white, FontStyles.Bold, padX: 12f, padY: 8f).GetComponent<TextMeshProUGUI>();
            _cleverScoreText.outlineWidth = 0.20f;
            _cleverScoreText.outlineColor = new Color32(64, 14, 10, 255);

            // 3. Stats & Coin Payout Plaque
            var statsCard = new GameObject("StatsAndPayoutCard", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            statsCard.transform.SetParent(innerPanel.transform, false);
            statsCard.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 104f);
            statsCard.GetComponent<Image>().color = ColCarvedWood;
            var stOutline = statsCard.AddComponent<Outline>();
            stOutline.effectColor = ColDarkWood;
            stOutline.effectDistance = new Vector2(2f, -2f);
            _statsGroup = statsCard.GetComponent<CanvasGroup>();

            var statsGo = CreateFittedChildText(statsCard.transform, "StatsText", "Squares Completed: 0 of 25", 25f, new Color(1f, 0.96f, 0.84f, 1f), FontStyles.Bold, padX: 20f, padY: 10f);
            _statsSubtext = statsGo.GetComponent<TextMeshProUGUI>();

            // 4. Action Buttons Row (HorizontalLayoutGroup with crisp wood outlines)
            var btnRow = new GameObject("ActionButtonsRow", typeof(RectTransform), typeof(CanvasGroup));
            btnRow.transform.SetParent(innerPanel.transform, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 82f);
            _buttonsGroup = btnRow.GetComponent<CanvasGroup>();

            var btnLayout = btnRow.AddComponent<HorizontalLayoutGroup>();
            btnLayout.padding = new RectOffset(28, 28, 0, 0);
            btnLayout.spacing = 28f;
            btnLayout.childAlignment = TextAnchor.MiddleCenter;
            btnLayout.childControlWidth = true;
            btnLayout.childControlHeight = true;
            btnLayout.childForceExpandWidth = true;
            btnLayout.childForceExpandHeight = true;

            var rematchGo = CreateActionButton(btnRow.transform, "PLAY AGAIN", Vector2.zero, new Vector2(280, 76), ColEmerald, OnRematchClicked);
            _rematchBtn = rematchGo.GetComponent<Button>();
            _rematchBtnLabel = rematchGo.GetComponentInChildren<TextMeshProUGUI>();

            CreateActionButton(btnRow.transform, "MAIN MENU", Vector2.zero, new Vector2(280, 76), ColMenuWood, OnMainMenuClicked);

            _modalContainer.SetActive(false);
        }

        private static Sprite GetSunburstSprite()
        {
            if (_sunburstSprite != null) return _sunburstSprite;
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[sz * sz];
            float half = sz * 0.5f;
            const int rays = 12;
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
                    float alpha = radialFade * Mathf.Lerp(0.18f, 1.0f, rayWave * rayWave);
                    px[y * sz + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _sunburstSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _sunburstSprite;
        }

        private void SpawnVictoryConfetti(bool isWin)
        {
            if (_confettiLayer == null) return;
            // Clear any old sparks
            for (int i = _confettiLayer.childCount - 1; i >= 0; i--)
            {
                Destroy(_confettiLayer.GetChild(i).gameObject);
            }
            _confettiPieces.Clear();

            Color[] palette = isWin
                ? new[] { new Color(1f, 0.86f, 0.14f), new Color(0.22f, 0.92f, 1f), new Color(1f, 0.32f, 0.45f), new Color(0.32f, 1f, 0.48f), Color.white }
                : new[] { new Color(1f, 0.82f, 0.30f), new Color(0.85f, 0.72f, 0.52f) };

            int count = isWin ? 24 : 8;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Spark_" + i, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_confettiLayer, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(-180f, 180f), UnityEngine.Random.Range(40f, 180f));
                rt.sizeDelta = new Vector2(UnityEngine.Random.Range(12f, 22f), UnityEngine.Random.Range(12f, 26f));
                var img = go.GetComponent<Image>();
                img.color = palette[i % palette.Length];
                img.raycastTarget = false;

                float angle = UnityEngine.Random.Range(25f, 155f) * Mathf.Deg2Rad;
                float speed = UnityEngine.Random.Range(280f, 680f);
                _confettiPieces.Add(new ConfettiPiece
                {
                    Rect = rt,
                    Img = img,
                    Velocity = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed),
                    SpinSpeed = UnityEngine.Random.Range(-360f, 360f),
                    Life = 0f,
                    MaxLife = UnityEngine.Random.Range(1.3f, 2.2f)
                });
            }
        }

        private GameObject CreateFittedChildText(Transform parent, string name, string text, float maxFontSize, Color color, FontStyles style, float padX, float padY)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);

            var tmp = go.GetComponent<TextMeshProUGUI>();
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

        private GameObject CreateTextElement(Transform parent, string text, float fontSize, Vector2 pos, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(760, 90);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;

            return go;
        }

        private GameObject CreateActionButton(Transform parent, string label, Vector2 pos, Vector2 size, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);

            var rt = btnGo.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            btnGo.GetComponent<Image>().color = bgColor;
            var btnOutline = btnGo.AddComponent<Outline>();
            btnOutline.effectColor = ColDarkWood;
            btnOutline.effectDistance = new Vector2(3f, -3f);

            var btn = btnGo.GetComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                onClick?.Invoke();
            });

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblGo.transform.SetParent(btnGo.transform, false);
            var lrt = lblGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(8f, 4f);
            lrt.offsetMax = new Vector2(-8f, -4f);

            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 26;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.outlineWidth = 0.18f;
            tmp.outlineColor = new Color32(42, 18, 4, 255);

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

            // Record Online / Random match outcome into Player Profile Stats (Last 5 Form, W/L, Streaks, Coins)
            _recordedCoinDeltaForMatch = false;
            if (GameManager.IsOnlineMatch || CleverVsSmart.AI.CleverBotEngine.IsBotMatch)
            {
                var econNow = CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance;
                int immediateDelta = (econNow != null && !string.IsNullOrEmpty(econNow.LastMatchSettlementSummary)) ? econNow.LastMatchCoinDelta : 0;
                if (immediateDelta != 0) _recordedCoinDeltaForMatch = true;
                CleverVsSmart.Containers.SecureServices.CloudData.PlayerProfileStatsService.Instance?.RecordMatchResult(isLocalWinner, isDraw, immediateDelta);
            }

            // Theme ribbon & sunburst color based on outcome
            if (_ribbonImg != null)
            {
                if (isDraw) _ribbonImg.color = new Color(0.55f, 0.36f, 0.10f, 1f);
                else if (winner.Value == PlayerId.Smart) _ribbonImg.color = new Color(0.10f, 0.45f, 0.80f, 1f);
                else _ribbonImg.color = ColHeaderRibbon;
            }
            if (_sunburstImg != null)
            {
                _sunburstImg.color = isLocalWinner || !GameManager.IsOnlineMatch
                    ? new Color(1f, 0.84f, 0.22f, 0.42f)
                    : (isDraw ? new Color(0.85f, 0.90f, 1f, 0.26f) : new Color(0.95f, 0.55f, 0.25f, 0.20f));
            }

            if (_winnerTitleText != null)
            {
                if (winner.HasValue)
                {
                    bool isForfeit = CleverVsSmart.Networking.NetworkMatchController.Instance != null &&
                                     CleverVsSmart.Networking.NetworkMatchController.Instance.IsForfeitWin;
                    string suffix = isForfeit ? "\n<size=20><color=#FFE566>(Opponent Disconnected)</color></size>" : "";

                    if (winner.Value == PlayerId.Smart)
                    {
                        string winLabel = CleverVsSmart.AI.CleverBotEngine.IsBotMatch ? "VICTORY! YOU WIN!" : "SMART WINS!";
                        _winnerTitleText.text = $"{winLabel}{suffix}";
                        _winnerTitleText.color = Color.white;
                    }
                    else
                    {
                        string oppName = (CleverVsSmart.AI.CleverBotEngine.IsBotMatch && CleverVsSmart.AI.CleverBotEngine.CurrentPersona != null)
                            ? CleverVsSmart.AI.CleverBotEngine.CurrentPersona.DisplayName.ToUpper()
                            : "CLEVER";
                        _winnerTitleText.text = $"{oppName} WINS!{suffix}";
                        _winnerTitleText.color = new Color(1f, 0.96f, 0.80f, 1f);
                    }
                }
                else
                {
                    _winnerTitleText.text = "IT'S A DRAW!";
                    _winnerTitleText.color = new Color(1f, 0.95f, 0.78f, 1f);
                }
            }

            string p1Label = CleverVsSmart.AI.CleverBotEngine.IsBotMatch ? "YOU" : "SMART (P1)";
            string p2Label = (CleverVsSmart.AI.CleverBotEngine.IsBotMatch && CleverVsSmart.AI.CleverBotEngine.CurrentPersona != null)
                ? CleverVsSmart.AI.CleverBotEngine.CurrentPersona.DisplayName.ToUpper()
                : "CLEVER (P2)";

            if (_smartScoreText != null) _smartScoreText.text = $"{p1Label}\n0";
            if (_cleverScoreText != null) _cleverScoreText.text = $"{p2Label}\n0";

            // Reset card outlines before shimmer takes over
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

            bool isOnline = gm?.NetworkSession != null && gm.NetworkSession.IsMultiplayerOnline;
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

            _modalContainer.SetActive(true);
            _isShowing = true;

            if (_transitionRoutine != null) StopCoroutine(_transitionRoutine);
            _transitionRoutine = StartCoroutine(PlayVictoryTransitionRoutine(p1Label, p1Score, p2Label, p2Score, winner, isLocalWinner || (!isOnline && winner.HasValue)));

            // Record match outcome for Behavior-Adaptive Ad Engine & Firebase Telemetry
            bool wasForfeit = NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsForfeitWin && !isLocalWinner;
            CleverVsSmart.Containers.SecureServices.Shop.AdManager.RecordMatchFinished(isLocalWinner, isOnline, wasForfeit);
        }

        private IEnumerator PlayVictoryTransitionRoutine(string p1Label, int p1Final, string p2Label, int p2Final, PlayerId? winner, bool celebrateConfetti)
        {
            // Initial pre-transition states
            if (_backdropImg != null) _backdropImg.color = new Color(0.08f, 0.04f, 0.01f, 0f);
            if (_sunburstRt != null) _sunburstRt.localScale = Vector3.zero;
            if (_windowRt != null) _windowRt.localScale = Vector3.one * 0.62f;
            if (_ribbonRt != null) _ribbonRt.localScale = Vector3.zero;
            if (_statsGroup != null) _statsGroup.alpha = 0f;
            if (_buttonsGroup != null)
            {
                _buttonsGroup.alpha = 0f;
                _buttonsGroup.interactable = false;
            }

            // Stage 1 + 2: Backdrop fade-in + Sunburst expand + Elastic Wooden Frame Pop-In (0.34s)
            float elapsed = 0f;
            const float frameDur = 0.34f;
            while (elapsed < frameDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / frameDur);
                float eased = EaseOutBack(t);

                if (_backdropImg != null)
                {
                    _backdropImg.color = new Color(0.08f, 0.04f, 0.01f, Mathf.Lerp(0f, 0.78f, Mathf.Clamp01(t * 1.4f)));
                }
                if (_sunburstRt != null)
                {
                    float ss = Mathf.Lerp(0f, 1f, 1f - Mathf.Pow(1f - t, 3f));
                    _sunburstRt.localScale = new Vector3(ss, ss, 1f);
                }
                if (_windowRt != null)
                {
                    _windowRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.62f, 1f, eased);
                }
                yield return null;
            }
            if (_windowRt != null) _windowRt.localScale = Vector3.one;

            // Stage 3: Winner Header Ribbon slams in + Confetti Spark Burst (0.24s)
            SpawnVictoryConfetti(celebrateConfetti);
            elapsed = 0f;
            const float ribbonDur = 0.24f;
            while (elapsed < ribbonDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / ribbonDur);
                float eased = EaseOutBack(t);
                if (_ribbonRt != null)
                {
                    _ribbonRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.45f, 1f, eased);
                }
                yield return null;
            }
            if (_ribbonRt != null) _ribbonRt.localScale = Vector3.one;

            // Stage 4: Animated Score Count-Up + Stats/Buttons Smooth Fade-In (0.45s)
            elapsed = 0f;
            const float countDur = 0.45f;
            while (elapsed < countDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / countDur);
                float easeOut = 1f - Mathf.Pow(1f - t, 3f);

                int curP1 = Mathf.RoundToInt(Mathf.Lerp(0, p1Final, easeOut));
                int curP2 = Mathf.RoundToInt(Mathf.Lerp(0, p2Final, easeOut));
                if (_smartScoreText != null) _smartScoreText.text = $"{p1Label}\n<size=46>{curP1}</size>";
                if (_cleverScoreText != null) _cleverScoreText.text = $"{p2Label}\n<size=46>{curP2}</size>";

                if (_statsGroup != null) _statsGroup.alpha = Mathf.Clamp01(t * 1.5f);
                if (_buttonsGroup != null) _buttonsGroup.alpha = Mathf.Clamp01((t - 0.25f) / 0.75f);
                yield return null;
            }

            if (_smartScoreText != null) _smartScoreText.text = $"{p1Label}\n<size=46>{p1Final}</size>";
            if (_cleverScoreText != null) _cleverScoreText.text = $"{p2Label}\n<size=46>{p2Final}</size>";
            if (_statsGroup != null) _statsGroup.alpha = 1f;
            if (_buttonsGroup != null)
            {
                _buttonsGroup.alpha = 1f;
                _buttonsGroup.interactable = true;
            }

            // Stage 5: Juicy scale punch on the Winning Player's Score Card
            RectTransform winCard = winner == PlayerId.Smart ? _p1CardRt : (winner == PlayerId.Clever ? _p2CardRt : null);
            if (winCard != null)
            {
                elapsed = 0f;
                const float punchDur = 0.24f;
                while (elapsed < punchDur)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / punchDur);
                    float s = 1f + Mathf.Sin(t * Mathf.PI) * 0.10f;
                    winCard.localScale = new Vector3(s, s, 1f);
                    yield return null;
                }
                winCard.localScale = Vector3.one;
            }

            _transitionRoutine = null;
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        public void Hide()
        {
            _isShowing = false;
            if (_transitionRoutine != null)
            {
                StopCoroutine(_transitionRoutine);
                _transitionRoutine = null;
            }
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
