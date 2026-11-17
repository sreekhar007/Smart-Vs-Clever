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

        [Header("Breathing Animation (Hidden ?)")]
        [SerializeField] private bool enableBreathing = true;
        [SerializeField] private float breatheAmplitude = 0.085f;
        [SerializeField] private float breatheSpeed = 2.4f;

        public int U { get; private set; }
        public int V { get; private set; }
        public VertexState CurrentState { get; private set; } = VertexState.Hidden;

        private SpriteRenderer _spriteRenderer;
        private Coroutine _popCoroutine;
        private Vector3 _originalScale;
        private float _phaseOffset;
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
                float scaleMultiplier = 1f + Mathf.Sin((Time.time * breatheSpeed) + _phaseOffset) * breatheAmplitude;
                transform.localScale = _originalScale * scaleMultiplier;
            }
        }

        public void SetSortingOrder(int order)
        {
            if (_spriteRenderer == null) _spriteRenderer = GetComponent<SpriteRenderer>();
            if (_spriteRenderer != null) _spriteRenderer.sortingOrder = order;
        }

        public void Initialize(int u, int v, Sprite customHiddenSprite = null)
        {
            U = u;
            V = v;
            _originalScale = transform.localScale;
            _phaseOffset = (u * 1.618f + v * 2.718f); // Golden ratio wave offset across board
            _isRevealing = false;

            if (customHiddenSprite != null) hiddenMysterySprite = customHiddenSprite;

            SetSprite(hiddenMysterySprite);
            CurrentState = VertexState.Hidden;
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
                SetSprite(hiddenMysterySprite);
                return;
            }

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
