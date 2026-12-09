using System;
using System.Collections;
using CleverVsSmart.Core.Enums;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    [RequireComponent(typeof(SpriteRenderer))]
    public class VertexNodeView : MonoBehaviour
    {
        [Header("Sprites")]
        [SerializeField] private Sprite hiddenMysterySprite;
        [SerializeField] private Sprite coinPlusOneSprite;
        [SerializeField] private Sprite gemPlusTwoSprite;
        [SerializeField] private Sprite starDoubleBonusSprite;
        [SerializeField] private Sprite skullMinusTwoSprite;
        [SerializeField] private Sprite usedTrapMinusOneSprite;

        [Header("Animation")]
        [SerializeField] private float revealPopDuration = 0.25f;

        [Header("Breathing & Engagement Animation (Hidden ?)")]
        [SerializeField] private bool enableBreathing = true;
        [SerializeField] private float breatheAmplitude = 0.11f;
        [SerializeField] private float breatheSpeed = 2.8f;
        [SerializeField] private float tiltAmplitudeDegrees = 7.5f;

        public int U { get; private set; }
        public int V { get; private set; }
        public VertexState CurrentState { get; private set; } = VertexState.Hidden;

        private SpriteRenderer _spriteRenderer;
        private GameObject _mysteryGlowObj;
        private SpriteRenderer _mysteryGlowSr;
        private static Sprite _radialGlowSprite;

        private Coroutine _popCoroutine;
        private Vector3 _originalScale;
        private float _phaseOffset;
        private float _waveOffset;
        private float _nextWiggleTime;
        private float _wiggleStartTime = -10f;
        private const float WiggleDuration = 0.48f;
        private bool _isRevealing = false;

        private void Awake()
        {
            _spriteRenderer = GetComponent<SpriteRenderer>();
            _originalScale = transform.localScale;
        }

        private void Update()
        {
            if (CurrentState == VertexState.Hidden && enableBreathing && !_isRevealing && _popCoroutine == null)
            {
                float t = Time.time;

                // 1. Sweeping diagonal shimmer wave across the 5x5 board + gentle breathing
                float wave = (Mathf.Sin((t * breatheSpeed) - _waveOffset) + 1f) * 0.5f; // 0..1
                float scaleMult = 1f + (wave - 0.35f) * breatheAmplitude * 1.4f;
                float rotZ = Mathf.Sin((t * 2.1f) + _phaseOffset) * tiltAmplitudeDegrees;

                // 2. Periodic playful "curiosity wiggle" (1-2 random pins tease the player every few seconds)
                if (t >= _nextWiggleTime)
                {
                    _wiggleStartTime = t;
                    _nextWiggleTime = t + UnityEngine.Random.Range(4.5f, 11.0f);
                }

                float wiggleBoost = 0f;
                float wiggleElapsed = t - _wiggleStartTime;
                if (wiggleElapsed >= 0f && wiggleElapsed < WiggleDuration)
                {
                    float wt = wiggleElapsed / WiggleDuration;
                    float env = Mathf.Sin(wt * Mathf.PI);
                    rotZ += Mathf.Sin(wt * Mathf.PI * 4f) * 16f * env;
                    scaleMult += 0.16f * env;
                    wiggleBoost = env;
                }

                transform.localScale = _originalScale * scaleMult;
                transform.localEulerAngles = new Vector3(0f, 0f, rotZ);

                // 3. Soft warm golden mystery halo behind the ? pin (scaled relative to sprite bounds)
                if (_mysteryGlowSr != null)
                {
                    if (!_mysteryGlowObj.activeSelf) _mysteryGlowObj.SetActive(true);
                    float glowAlpha = Mathf.Lerp(0.22f, 0.58f, wave) + wiggleBoost * 0.40f;
                    _mysteryGlowSr.color = new Color(1.0f, 0.84f, 0.22f, Mathf.Clamp01(glowAlpha));
                    float baseDim = (_spriteRenderer != null && _spriteRenderer.sprite != null)
                        ? Mathf.Max(_spriteRenderer.sprite.bounds.size.x, _spriteRenderer.sprite.bounds.size.y)
                        : 1f;
                    float glowScale = baseDim * (Mathf.Lerp(1.55f, 1.95f, wave) + wiggleBoost * 0.35f);
                    _mysteryGlowObj.transform.localScale = new Vector3(glowScale, glowScale, 1f);
                }

                // Subtle warm brightness glint on the ? sprite itself during wiggle peak
                if (_spriteRenderer != null)
                {
                    _spriteRenderer.color = Color.Lerp(Color.white, new Color(1f, 0.96f, 0.72f, 1f), wiggleBoost * 0.6f);
                }
            }
        }

        public void SetSortingOrder(int order)
        {
            if (_spriteRenderer == null) _spriteRenderer = GetComponent<SpriteRenderer>();
            if (_spriteRenderer != null) _spriteRenderer.sortingOrder = order;
            if (_mysteryGlowSr != null) _mysteryGlowSr.sortingOrder = order - 1;
        }

        public void Initialize(int u, int v, Sprite customHiddenSprite = null)
        {
            U = u;
            V = v;
            _originalScale = transform.localScale;
            _phaseOffset = (u * 1.618f + v * 2.718f); // Golden ratio offset
            _waveOffset = (u + v) * 0.65f;           // Smooth diagonal shimmer wave
            _nextWiggleTime = Time.time + UnityEngine.Random.Range(1.2f, 9.5f);
            _wiggleStartTime = -10f;
            _isRevealing = false;

            if (customHiddenSprite != null) hiddenMysterySprite = customHiddenSprite;

            SetSprite(hiddenMysterySprite);
            EnsureMysteryGlow();
            CurrentState = VertexState.Hidden;
            transform.localEulerAngles = Vector3.zero;
        }

        private void EnsureMysteryGlow()
        {
            if (_mysteryGlowObj == null)
            {
                _mysteryGlowObj = new GameObject("MysteryHalo");
                _mysteryGlowObj.transform.SetParent(transform, false);
                _mysteryGlowObj.transform.localPosition = Vector3.zero;
                _mysteryGlowObj.transform.localRotation = Quaternion.identity;
                _mysteryGlowObj.transform.localScale = new Vector3(1.75f, 1.75f, 1f);

                _mysteryGlowSr = _mysteryGlowObj.AddComponent<SpriteRenderer>();
                _mysteryGlowSr.sprite = GetRadialGlowSprite();
                _mysteryGlowSr.color = new Color(1f, 0.84f, 0.22f, 0.32f);
                if (_spriteRenderer != null)
                {
                    _mysteryGlowSr.sortingOrder = _spriteRenderer.sortingOrder - 1;
                }
            }

            if (_mysteryGlowObj != null)
            {
                _mysteryGlowObj.SetActive(true);
            }
        }

        private static Sprite GetRadialGlowSprite()
        {
            if (_radialGlowSprite != null) return _radialGlowSprite;

            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] px = new Color[sz * sz];
            float half = sz * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a * a; // Soft silky radial falloff
                    px[y * sz + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();

            _radialGlowSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), sz);
            return _radialGlowSprite;
        }

        public void SetSprites(Sprite mystery, Sprite coin, Sprite gem, Sprite star, Sprite skull, Sprite usedTrap)
        {
            hiddenMysterySprite = mystery;
            coinPlusOneSprite = coin;
            gemPlusTwoSprite = gem;
            starDoubleBonusSprite = star;
            skullMinusTwoSprite = skull;
            usedTrapMinusOneSprite = usedTrap;
        }

        public Sprite GetSpriteForToken(TokenType tokenType, VertexState state)
        {
            if (state == VertexState.Hidden)
            {
                return hiddenMysterySprite;
            }

            if (state == VertexState.UsedHazard || tokenType == TokenType.UsedTrap)
            {
                return usedTrapMinusOneSprite != null ? usedTrapMinusOneSprite : skullMinusTwoSprite;
            }

            switch (tokenType)
            {
                case TokenType.PlusOne:
                    return coinPlusOneSprite;
                case TokenType.PlusTwo:
                    return gemPlusTwoSprite;
                case TokenType.DoubleBonus:
                    return starDoubleBonusSprite;
                case TokenType.SkullTrap:
                    return skullMinusTwoSprite;
                default:
                    return hiddenMysterySprite;
            }
        }

        public void RefreshState(TokenType tokenType, VertexState state)
        {
            CurrentState = state;
            if (state == VertexState.Hidden)
            {
                _isRevealing = false;
                if (_popCoroutine != null)
                {
                    StopCoroutine(_popCoroutine);
                    _popCoroutine = null;
                }
                if (_originalScale.sqrMagnitude > 0.0001f)
                {
                    transform.localScale = _originalScale;
                }
                transform.localEulerAngles = Vector3.zero;
                if (_spriteRenderer != null) _spriteRenderer.color = Color.white;
                EnsureMysteryGlow();
                SetSprite(hiddenMysterySprite);
                return;
            }

            if (_mysteryGlowObj != null) _mysteryGlowObj.SetActive(false);
            transform.localEulerAngles = Vector3.zero;
            if (_spriteRenderer != null) _spriteRenderer.color = Color.white;
            Sprite spr = GetSpriteForToken(tokenType, state);
            SetSprite(spr);
        }

        public void RevealToken(TokenType tokenType, VertexState newState, Action onAnimationFinished = null)
        {
            CurrentState = newState;
            if (newState == VertexState.Hidden)
            {
                RefreshState(tokenType, newState);
                onAnimationFinished?.Invoke();
                return;
            }

            _isRevealing = true;
            transform.localEulerAngles = Vector3.zero;
            if (_spriteRenderer != null) _spriteRenderer.color = Color.white;
            if (_mysteryGlowObj != null) _mysteryGlowObj.SetActive(false);

            Sprite targetSprite = GetSpriteForToken(tokenType, newState);
            SetSprite(targetSprite);

            if (_popCoroutine != null) StopCoroutine(_popCoroutine);
            _popCoroutine = StartCoroutine(PopBounceRoutine(onAnimationFinished));
        }

        private void SetSprite(Sprite spr)
        {
            if (_spriteRenderer == null) _spriteRenderer = GetComponent<SpriteRenderer>();
            if (_spriteRenderer != null && spr != null)
            {
                _spriteRenderer.sprite = spr;
            }
        }

        private IEnumerator PopBounceRoutine(Action onComplete)
        {
            float duration = 0.38f;
            float elapsed = 0f;

            if (_originalScale.sqrMagnitude < 0.0001f)
            {
                _originalScale = transform.localScale;
            }

            Vector3 startScale = _originalScale * 0.3f;
            transform.localScale = startScale;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                // Juicy explosive spring overshoot: bursts up to ~1.45x then settles
                float curve = 1f + Mathf.Sin(t * Mathf.PI) * 0.48f;
                transform.localScale = _originalScale * curve;
                yield return null;
            }

            transform.localScale = _originalScale;
            _popCoroutine = null;
            _isRevealing = false;
            onComplete?.Invoke();
        }
    }
}
