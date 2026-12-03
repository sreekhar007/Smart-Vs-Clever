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

            // 2. Hero Center Showcase Sprite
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

            // Setup texts
            string rewardTitle = GetRewardTitle(data.TokenType, data.PointDelta);
            Color rewardColor = GetRewardColor(data.TokenType);
            string bonusTag = data.TokenType != TokenType.UsedTrap 
                ? "\n<size=75%><color=#FFE066>🔥 EXTRA MOVE GRANTED! 🔥</color></size>" 
                : "";
            string playerText = (data.ActingPlayer == PlayerId.Smart 
                ? "<color=#00E5FF>PLAYER 1 (SMART)</color>" 
                : "<color=#FF5533>PLAYER 2 (CLEVER)</color>") + bonusTag;

            _titleText.text = rewardTitle;
            _titleText.color = rewardColor;
            _titleTextObj.transform.position = centerPos + new Vector3(0f, 1.85f, -0.05f);

            _subtitleText.text = playerText;
            _subtitleTextObj.transform.position = centerPos + new Vector3(0f, -1.85f, -0.05f);

            // Setup hero sprite
            _heroRenderer.sprite = data.TokenSprite;
            _heroObj.transform.position = data.StartWorldPos;
            Vector3 startScale = Vector3.one * 0.4f;
            Vector3 targetHeroScale = Vector3.one * heroBigScale;
            _heroObj.transform.localScale = startScale;

            // Activate visuals
            _dimmerObj.SetActive(true);
            _heroObj.SetActive(true);
            _titleTextObj.SetActive(false);
            _subtitleTextObj.SetActive(false);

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
            else if (data.TokenType == TokenType.SkullTrap || data.TokenType == TokenType.UsedTrap)
            {
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlaySkullSfx();
            }

            // Phase 1: Fly to center & expand + Dimmer Fade In
            float flyElapsed = 0f;
            while (flyElapsed < flyToCenterDuration && !_skipRequested)
            {
                flyElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(flyElapsed / flyToCenterDuration);
                float ease = 1f - Mathf.Pow(1f - t, 3f); // EaseOutCubic

                _heroObj.transform.position = Vector3.Lerp(data.StartWorldPos, centerPos, ease);
                _heroObj.transform.localScale = Vector3.Lerp(startScale, targetHeroScale, ease);

                _dimmerRenderer.color = new Color(0f, 0f, 0f, Mathf.Lerp(0f, maxDimmerAlpha, ease));
                yield return null;
            }

            _heroObj.transform.position = centerPos;
            _heroObj.transform.localScale = targetHeroScale;
            _dimmerRenderer.color = new Color(0f, 0f, 0f, maxDimmerAlpha);

            _titleTextObj.SetActive(true);
            _subtitleTextObj.SetActive(true);

            // Phase 2: Center Showcase Celebration with elastic pulse bounce
            float showcaseElapsed = 0f;
            while (showcaseElapsed < centerShowcaseDuration && !_skipRequested)
            {
                showcaseElapsed += Time.deltaTime;
                float t = showcaseElapsed * 3.5f;

                // Subtle organic pulse & slight rotation tilt
                float pulse = 1f + Mathf.Sin(t) * 0.08f;
                _heroObj.transform.localScale = targetHeroScale * pulse;
                _heroObj.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.5f) * 4f);

                yield return null;
            }

            // Phase 3: Settle Back & Dimmer Fade Out
            float settleElapsed = 0f;
            while (settleElapsed < settleDuration && !_skipRequested)
            {
                settleElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(settleElapsed / settleDuration);
                float ease = t * t; // EaseInQuad

                _heroObj.transform.position = Vector3.Lerp(centerPos, data.StartWorldPos, ease);
                _heroObj.transform.localScale = Vector3.Lerp(targetHeroScale, startScale, ease);
                _heroObj.transform.rotation = Quaternion.identity;

                _dimmerRenderer.color = new Color(0f, 0f, 0f, Mathf.Lerp(maxDimmerAlpha, 0f, ease));
                _titleText.alpha = 1f - ease;
                _subtitleText.alpha = 1f - ease;

                yield return null;
            }

            // Reset and hide presentation objects
            _titleTextObj.SetActive(false);
            _subtitleTextObj.SetActive(false);
            _heroObj.SetActive(false);
            _dimmerObj.SetActive(false);
            _dimmerRenderer.color = new Color(0f, 0f, 0f, 0f);
            _heroObj.transform.rotation = Quaternion.identity;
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
