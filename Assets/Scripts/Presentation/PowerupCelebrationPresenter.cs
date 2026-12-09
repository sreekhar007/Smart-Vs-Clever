using System;
using System.Collections;
using System.Collections.Generic;
using CleverVsSmart.Core.Enums;
using TMPro;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    public struct PowerupRevealData
    {
        public Vector3 StartWorldPos;
        public Sprite TokenSprite;
        public TokenType TokenType;
        public PlayerId ActingPlayer;
        public int PointDelta;
        public Action OnComplete;
    }

    /// <summary>
    /// Cinematic presenter that handles the big center-screen powerup unlock animation,
    /// complete with full-screen board dimming, hero scaling, punch bounce, and reward banners.
    /// </summary>
    public class PowerupCelebrationPresenter : MonoBehaviour
    {
        private static PowerupCelebrationPresenter _instance;
        public static PowerupCelebrationPresenter Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<PowerupCelebrationPresenter>();
                    if (_instance == null)
                    {
                        var go = new GameObject("[PowerupCelebrationPresenter]");
                        _instance = go.AddComponent<PowerupCelebrationPresenter>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Cinematic Tuning")]
        [Tooltip("Target scale multiplier for the hero powerup in the center of the screen.")]
        [SerializeField] private float heroBigScale = 4.8f;
        [Tooltip("Max opacity of the dark board dimmer overlay.")]
        [Range(0.4f, 0.95f)]
        [SerializeField] private float maxDimmerAlpha = 0.78f;
        [Tooltip("Duration of the fly-to-center phase in seconds.")]
        [SerializeField] private float flyToCenterDuration = 0.38f;
        [Tooltip("Duration of the showcase celebration in the center.")]
        [SerializeField] private float centerShowcaseDuration = 0.85f;
        [Tooltip("Duration of the settle-back phase.")]
        [SerializeField] private float settleDuration = 0.28f;

        [Header("Sorting Orders")]
        [SerializeField] private int dimmerSortingOrder = 500;
        [SerializeField] private int heroSortingOrder = 550;
        [SerializeField] private int textSortingOrder = 560;

        private Camera _mainCamera;
        private GameObject _dimmerObj;
        private SpriteRenderer _dimmerRenderer;
        private GameObject _glowRingObj;
        private SpriteRenderer _glowRingRenderer;
        private GameObject _heroObj;
        private SpriteRenderer _heroRenderer;
        private GameObject _titleTextObj;
        private TextMeshPro _titleText;
        private GameObject _subtitleTextObj;
        private TextMeshPro _subtitleText;

        private readonly Queue<PowerupRevealData> _revealQueue = new Queue<PowerupRevealData>();
        private bool _isPlayingShowcase = false;
        private bool _skipRequested = false;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            _mainCamera = Camera.main ?? FindAnyObjectByType<Camera>();
            CreatePresentationObjects();
        }

        private void Update()
        {
            // Allow tap/click to skip or speed up showcase
            if (_isPlayingShowcase)
            {
#if ENABLE_INPUT_SYSTEM
                if (UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
                {
                    _skipRequested = true;
                }
                else if (UnityEngine.InputSystem.Touchscreen.current != null &&
                         UnityEngine.InputSystem.Touchscreen.current.primaryTouch != null &&
                         UnityEngine.InputSystem.Touchscreen.current.primaryTouch.press != null &&
                         UnityEngine.InputSystem.Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
                {
                    _skipRequested = true;
                }
#elif ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetMouseButtonDown(0))
                {
                    _skipRequested = true;
                }
#endif
            }
        }

        private void CreatePresentationObjects()
        {
            if (_mainCamera == null) _mainCamera = Camera.main ?? FindAnyObjectByType<Camera>();

            // 1. Full-screen Board Dimmer Quad
            if (_dimmerObj == null)
            {
                _dimmerObj = new GameObject("Celebration_Dimmer");
                _dimmerObj.transform.SetParent(transform);
                _dimmerRenderer = _dimmerObj.AddComponent<SpriteRenderer>();
                _dimmerRenderer.sprite = CreateSolidColorSprite(Color.black);
                _dimmerRenderer.sortingOrder = dimmerSortingOrder;
                _dimmerRenderer.color = new Color(0f, 0f, 0f, 0f);
                _dimmerObj.SetActive(false);
            }

            // 2. Radial Glow Halo behind Hero Sprite (pure visual polish, zero text)
            if (_glowRingObj == null)
            {
                _glowRingObj = new GameObject("Celebration_GlowHalo");
                _glowRingObj.transform.SetParent(transform);
                _glowRingRenderer = _glowRingObj.AddComponent<SpriteRenderer>();
                _glowRingRenderer.sprite = CreateRadialGlowSprite(128);
                _glowRingRenderer.sortingOrder = heroSortingOrder - 5;
                _glowRingObj.SetActive(false);
            }

            // 3. Hero Center Showcase Sprite
            if (_heroObj == null)
            {
                _heroObj = new GameObject("Celebration_HeroPowerup");
                _heroObj.transform.SetParent(transform);
                _heroRenderer = _heroObj.AddComponent<SpriteRenderer>();
                _heroRenderer.sortingOrder = heroSortingOrder;
                _heroObj.SetActive(false);
            }

            // 3. Floating Title Banner TextMeshPro
            if (_titleTextObj == null)
            {
                _titleTextObj = new GameObject("Celebration_TitleText");
                _titleTextObj.transform.SetParent(transform);
                _titleText = _titleTextObj.AddComponent<TextMeshPro>();
                _titleText.fontSize = 5.2f;
                _titleText.alignment = TextAlignmentOptions.Center;
                _titleText.sortingOrder = textSortingOrder;
                _titleText.fontStyle = FontStyles.Bold;
                _titleTextObj.SetActive(false);
            }

            // 4. Floating Subtitle Banner TextMeshPro
            if (_subtitleTextObj == null)
            {
                _subtitleTextObj = new GameObject("Celebration_SubtitleText");
                _subtitleTextObj.transform.SetParent(transform);
                _subtitleText = _subtitleTextObj.AddComponent<TextMeshPro>();
                _subtitleText.fontSize = 3.6f;
                _subtitleText.alignment = TextAlignmentOptions.Center;
                _subtitleText.sortingOrder = textSortingOrder;
                _subtitleText.fontStyle = FontStyles.Bold;
                _subtitleTextObj.SetActive(false);
            }
        }

        public void EnqueueUnlock(Vector3 worldPos, Sprite tokenSprite, TokenType tokenType, PlayerId actingPlayer, int pointDelta, Action onComplete = null)
        {
            var data = new PowerupRevealData
            {
                StartWorldPos = worldPos,
                TokenSprite = tokenSprite,
                TokenType = tokenType,
                ActingPlayer = actingPlayer,
                PointDelta = pointDelta,
                OnComplete = onComplete
            };

            _revealQueue.Enqueue(data);

            if (!_isPlayingShowcase)
            {
                StartCoroutine(ProcessRevealQueue());
            }
        }

        private IEnumerator ProcessRevealQueue()
        {
            _isPlayingShowcase = true;

            while (_revealQueue.Count > 0)
            {
                var data = _revealQueue.Dequeue();
                yield return StartCoroutine(PlayCelebrationRoutine(data));
                data.OnComplete?.Invoke();
            }

            _isPlayingShowcase = false;
        }

        private IEnumerator PlayCelebrationRoutine(PowerupRevealData data)
        {
            CreatePresentationObjects();
            _skipRequested = false;

            if (_mainCamera == null) _mainCamera = Camera.main ?? FindAnyObjectByType<Camera>();

            // Calculate center of screen in world space
            Vector3 centerPos = Vector3.zero;
            if (_mainCamera != null)
            {
                centerPos = _mainCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, 10f));
                centerPos.z = data.StartWorldPos.z - 0.4f;

                // Adjust dimmer size to cover entire orthographic camera frustum
                float camH = _mainCamera.orthographicSize * 2f;
                float camW = camH * _mainCamera.aspect;
                _dimmerObj.transform.position = new Vector3(centerPos.x, centerPos.y, data.StartWorldPos.z - 0.1f);
                _dimmerObj.transform.localScale = new Vector3(camW * 1.5f, camH * 1.5f, 1f);
            }
            else
            {
                centerPos = new Vector3(0f, 0f, data.StartWorldPos.z - 0.4f);
            }

            // Pure visual animation — keep all text banners hidden for clean, language-free AAA polish
            Color rewardColor = GetRewardColor(data.TokenType);
            bool isSkull = data.TokenType == TokenType.SkullTrap || data.TokenType == TokenType.UsedTrap;
            if (_titleTextObj != null) _titleTextObj.SetActive(false);
            if (_subtitleTextObj != null) _subtitleTextObj.SetActive(false);

            // Setup hero sprite & radial glow halo
            _heroRenderer.sprite = data.TokenSprite;
            _heroObj.transform.position = data.StartWorldPos;
            _heroObj.transform.rotation = Quaternion.identity;
            Vector3 startScale = Vector3.one * 0.35f;
            Vector3 targetHeroScale = Vector3.one * heroBigScale;
            _heroObj.transform.localScale = startScale;

            if (_glowRingObj != null && _glowRingRenderer != null)
            {
                _glowRingObj.transform.position = new Vector3(centerPos.x, centerPos.y, centerPos.z + 0.08f);
                _glowRingObj.transform.localScale = Vector3.zero;
                _glowRingRenderer.color = new Color(rewardColor.r, rewardColor.g, rewardColor.b, 0f);
                _glowRingObj.SetActive(true);
            }

            // Activate visuals
            _dimmerObj.SetActive(true);
            _heroObj.SetActive(true);

            // Play token pickup SFX across all modes (Offline, Bot/Random Lobby, Online)
            if (data.TokenType == TokenType.PlusOne)
            {
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayCoinSfx();
            }
            else if (data.TokenType == TokenType.PlusTwo)
            {
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayDiamondSfx();
            }
            else if (data.TokenType == TokenType.DoubleBonus)
            {
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayMultiplierSfx();
            }
            else if (isSkull)
            {
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlaySkullSfx();
            }

            // Phase 1: Juicy Arc Fly-In with Elastic Overshoot (EaseOutBack) + Expanding Radial Glow Halo
            float flyDur = Mathf.Min(flyToCenterDuration, 0.32f);
            float flyElapsed = 0f;
            while (flyElapsed < flyDur && !_skipRequested)
            {
                flyElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(flyElapsed / flyDur);
                // EaseOutBack for punchy overshoot pop
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float backEase = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                float cubicEase = 1f - Mathf.Pow(1f - t, 3f);

                Vector3 pos = Vector3.Lerp(data.StartWorldPos, centerPos, cubicEase);
                pos.y += Mathf.Sin(t * Mathf.PI) * 0.55f; // Gentle upward arc
                _heroObj.transform.position = pos;
                _heroObj.transform.localScale = Vector3.LerpUnclamped(startScale, targetHeroScale, backEase);

                // Subtle entry spin
                float entryAngle = Mathf.Lerp(isSkull ? -18f : -360f, 0f, cubicEase);
                _heroObj.transform.rotation = Quaternion.Euler(0f, 0f, entryAngle);

                _dimmerRenderer.color = new Color(0f, 0f, 0f, Mathf.Lerp(0f, maxDimmerAlpha * 0.85f, cubicEase));

                if (_glowRingObj != null && _glowRingRenderer != null)
                {
                    float haloScale = Mathf.Lerp(0.5f, heroBigScale * 2.15f, cubicEase);
                    _glowRingObj.transform.localScale = new Vector3(haloScale, haloScale, 1f);
                    _glowRingRenderer.color = new Color(rewardColor.r, rewardColor.g, rewardColor.b, Mathf.Lerp(0f, 0.65f, cubicEase));
                }

                yield return null;
            }

            _heroObj.transform.position = centerPos;
            _heroObj.transform.localScale = targetHeroScale;
            _heroObj.transform.rotation = Quaternion.identity;

            // Phase 2: Per-Token Pure Visual Showcase (Zero Text!)
            float showcaseDur = Mathf.Min(centerShowcaseDuration, 0.72f);
            float showcaseElapsed = 0f;
            while (showcaseElapsed < showcaseDur && !_skipRequested)
            {
                showcaseElapsed += Time.deltaTime;
                float norm = Mathf.Clamp01(showcaseElapsed / showcaseDur);

                if (isSkull)
                {
                    // Dramatic impact shake + pulsing red danger glow
                    float shakeStrength = (1f - norm) * 0.24f;
                    float shakeX = Mathf.Sin(showcaseElapsed * 55f) * shakeStrength;
                    float shakeY = Mathf.Cos(showcaseElapsed * 48f) * shakeStrength * 0.5f;
                    _heroObj.transform.position = centerPos + new Vector3(shakeX, shakeY, 0f);
                    float pulse = 1f + Mathf.Sin(showcaseElapsed * 14f) * 0.08f;
                    _heroObj.transform.localScale = targetHeroScale * pulse;
                    _heroObj.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(showcaseElapsed * 42f) * 8f * (1f - norm));
                }
                else if (data.TokenType == TokenType.DoubleBonus)
                {
                    // Energetic celebratory 360-degree spin + strong elastic pulse
                    float spin = norm * 360f;
                    float pulse = 1f + Mathf.Sin(norm * Mathf.PI * 2f) * 0.14f;
                    _heroObj.transform.localScale = targetHeroScale * pulse;
                    _heroObj.transform.rotation = Quaternion.Euler(0f, 0f, -spin);
                }
                else if (data.TokenType == TokenType.PlusOne)
                {
                    // Classic 3D-like coin glint flip on Y axis + golden bounce
                    float flipScaleX = Mathf.Lerp(0.22f, 1f, Mathf.Abs(Mathf.Cos(norm * Mathf.PI * 2f)));
                    float pulse = 1f + Mathf.Sin(norm * Mathf.PI) * 0.12f;
                    _heroObj.transform.localScale = new Vector3(targetHeroScale.x * flipScaleX * pulse, targetHeroScale.y * pulse, 1f);
                    _heroObj.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(norm * Mathf.PI * 2f) * 5f);
                }
                else
                {
                    // Diamond / Gem: crisp sparkle pulse & gleaming tilt
                    float pulse = 1f + Mathf.Sin(norm * Mathf.PI * 3f) * 0.11f;
                    _heroObj.transform.localScale = targetHeroScale * pulse;
                    _heroObj.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(norm * Mathf.PI * 2f) * 9f);
                }

                if (_glowRingObj != null && _glowRingRenderer != null)
                {
                    float ringPulse = heroBigScale * (2.15f + Mathf.Sin(showcaseElapsed * 9f) * 0.22f);
                    _glowRingObj.transform.localScale = new Vector3(ringPulse, ringPulse, 1f);
                    _glowRingObj.transform.Rotate(0f, 0f, (isSkull ? -40f : 65f) * Time.deltaTime);
                    _glowRingRenderer.color = new Color(rewardColor.r, rewardColor.g, rewardColor.b, 0.55f + Mathf.Sin(showcaseElapsed * 10f) * 0.15f);
                }

                yield return null;
            }

            // Phase 3: Snappy Settle Back & Dimmer / Halo Fade Out
            float settleDur = Mathf.Min(settleDuration, 0.24f);
            float settleElapsed = 0f;
            Vector3 settleStartScale = _heroObj.transform.localScale;
            while (settleElapsed < settleDur && !_skipRequested)
            {
                settleElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(settleElapsed / settleDur);
                float ease = t * t; // EaseInQuad

                _heroObj.transform.position = Vector3.Lerp(centerPos, data.StartWorldPos, ease);
                _heroObj.transform.localScale = Vector3.Lerp(settleStartScale, startScale, ease);
                _heroObj.transform.rotation = Quaternion.identity;

                _dimmerRenderer.color = new Color(0f, 0f, 0f, Mathf.Lerp(maxDimmerAlpha * 0.85f, 0f, ease));
                if (_glowRingObj != null && _glowRingRenderer != null)
                {
                    float ringShrink = Mathf.Lerp(heroBigScale * 2.2f, 0.2f, ease);
                    _glowRingObj.transform.localScale = new Vector3(ringShrink, ringShrink, 1f);
                    _glowRingRenderer.color = new Color(rewardColor.r, rewardColor.g, rewardColor.b, Mathf.Lerp(0.6f, 0f, ease));
                }

                yield return null;
            }

            // Reset and hide presentation objects
            if (_titleTextObj != null) _titleTextObj.SetActive(false);
            if (_subtitleTextObj != null) _subtitleTextObj.SetActive(false);
            if (_glowRingObj != null) _glowRingObj.SetActive(false);
            _heroObj.SetActive(false);
            _dimmerObj.SetActive(false);
            _dimmerRenderer.color = new Color(0f, 0f, 0f, 0f);
            _heroObj.transform.rotation = Quaternion.identity;
        }

        private static Sprite CreateRadialGlowSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha = alpha * alpha; // Smooth radial falloff
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private string GetRewardTitle(TokenType tokenType, int pointDelta)
        {
            switch (tokenType)
            {
                case TokenType.PlusOne:
                    return pointDelta > 1 ? $"🪙 +{pointDelta} COIN! (2X BOOST)" : "🪙 +1 COIN!";
                case TokenType.PlusTwo:
                    return pointDelta > 2 ? $"💎 +{pointDelta} GEM! (2X BOOST)" : "💎 +2 GEM!";
                case TokenType.DoubleBonus:
                    return "⭐ 2X STAR MULTIPLIER!";
                case TokenType.SkullTrap:
                    return "SKULL TRAP (-1 PT)!";
                case TokenType.UsedTrap:
                    return "USED TRAP HAZARD (-1 PT)!";
                default:
                    return "🎁 POWERUP UNLOCKED!";
            }
        }

        private Color GetRewardColor(TokenType tokenType)
        {
            switch (tokenType)
            {
                case TokenType.PlusOne:
                    return new Color(1f, 0.85f, 0.15f, 1f); // Gold
                case TokenType.PlusTwo:
                    return new Color(0.2f, 0.95f, 1f, 1f); // Cyan Gem
                case TokenType.DoubleBonus:
                    return new Color(1f, 0.9f, 0.2f, 1f); // Star Glow
                case TokenType.SkullTrap:
                    return new Color(1f, 0.25f, 0.25f, 1f); // Red Skull
                case TokenType.UsedTrap:
                    return new Color(1f, 0.55f, 0.1f, 1f); // Orange Hazard
                default:
                    return Color.white;
            }
        }

        private static Sprite CreateSolidColorSprite(Color color)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[4] { color, color, color, color };
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        }

        #region Debug Context Menu Test

        [ContextMenu("Debug: Test Center Screen Gem Unlock")]
        public void TestGemUnlock()
        {
            var gemSpr = Resources.Load<Sprite>("Tokens/gem");
            EnqueueUnlock(Vector3.zero + new Vector3(-1f, -1f, 0f), gemSpr, TokenType.PlusTwo, PlayerId.Smart, 2);
        }

        [ContextMenu("Debug: Test Center Screen Star Multiplier Unlock")]
        public void TestStarUnlock()
        {
            var starSpr = Resources.Load<Sprite>("Tokens/star");
            EnqueueUnlock(Vector3.zero + new Vector3(1f, 1f, 0f), starSpr, TokenType.DoubleBonus, PlayerId.Clever, 0);
        }

        [ContextMenu("Debug: Test Center Screen Skull Trap Unlock")]
        public void TestSkullUnlock()
        {
            var skullSpr = Resources.Load<Sprite>("Tokens/skull");
            EnqueueUnlock(Vector3.zero, skullSpr, TokenType.SkullTrap, PlayerId.Smart, -2);
        }

        #endregion
    }
}
