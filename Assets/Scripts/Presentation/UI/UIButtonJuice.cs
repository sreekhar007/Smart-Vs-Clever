using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Adds juicy touch feedback (squash, stretch, bounce) and periodic attention pulses
    /// to make buttons feel alive and responsive.
    /// Implements standard Unity EventSystem interfaces for touch & mouse compatibility.
    /// </summary>
    [DisallowMultipleComponent]
    public class UIButtonJuice : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        [Header("Touch Punch (Press Effect)")]
        [Tooltip("Scale multiplier when button is pressed down.")]
        [SerializeField] private float pressedScale = 0.92f;
        [Tooltip("Scale overshoot when button is released.")]
        [SerializeField] private float releaseOvershootScale = 1.08f;
        [Tooltip("Speed of the bounce back animation.")]
        [SerializeField] private float bounceSpeed = 16f;

        [Header("Periodic Attention Pulse (Call to Action)")]
        [Tooltip("Periodically pulse this button to draw the player's attention (great for Play buttons).")]
        [SerializeField] private bool enableHeartbeat = true;
        [Tooltip("Interval between heartbeat pulses in seconds.")]
        [SerializeField] private float heartbeatInterval = 4.0f;
        [Tooltip("Strength of the heartbeat pulse.")]
        [Range(0.02f, 0.15f)]
        [SerializeField] private float heartbeatStrength = 0.08f;

        [Header("Click / Tap Action")]
        [Tooltip("When disabled, clicks are ignored and button visual is dimmed.")]
        [SerializeField] private bool interactable = true;
        [Tooltip("Optional event invoked when button is tapped/clicked.")]
        public UnityEngine.Events.UnityEvent onClick;

        public bool Interactable => interactable;

        public void SetInteractable(bool state)
        {
            interactable = state;
            var sr = GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.color = state ? Color.white : new Color(0.6f, 0.6f, 0.6f, 0.45f);
            }
            var col = GetComponent<Collider2D>();
            if (col != null)
            {
                col.enabled = state;
            }
        }

        private Vector3 _originalScale;
        private Coroutine _scaleCoroutine;
        private float _heartbeatTimer;
        private bool _isPressed = false;

        private void Awake()
        {
            _originalScale = transform.localScale;
            _heartbeatTimer = Random.Range(1f, heartbeatInterval); // Stagger timing

            // If this is a 2D Sprite in World Space without a collider, add one so touch/clicks register
            if (GetComponent<RectTransform>() == null && GetComponent<Collider2D>() == null && GetComponent<SpriteRenderer>() != null)
            {
                gameObject.AddComponent<BoxCollider2D>();
            }
        }

        private void OnEnable()
        {
            transform.localScale = _originalScale;
            _isPressed = false;
        }

        private void Update()
        {
            if (!interactable || !enableHeartbeat || _isPressed) return;

            _heartbeatTimer -= Time.unscaledDeltaTime;
            if (_heartbeatTimer <= 0f)
            {
                _heartbeatTimer = heartbeatInterval;
                TriggerHeartbeat();
            }
        }

        #region EventSystem Handlers (uGUI Canvas)
        public void OnPointerDown(PointerEventData eventData)
        {
            if (!interactable) return;
            HandlePressDown();
        }
        public void OnPointerUp(PointerEventData eventData)
        {
            if (!interactable) return;
            HandleRelease();
        }
        public void OnPointerEnter(PointerEventData eventData) => HandleHoverEnter();
        public void OnPointerExit(PointerEventData eventData) => HandleHoverExit();
        #endregion

        #region Standard 2D Physics Handlers (2D Sprites with Collider2D)
        private void OnMouseDown()
        {
            if (!interactable) return;
            HandlePressDown();
        }
        private void OnMouseUpAsButton()
        {
            if (!interactable) return;
            HandleRelease();
            onClick?.Invoke();
        }
        private void OnMouseEnter() => HandleHoverEnter();
        private void OnMouseExit() => HandleHoverExit();
        #endregion

        private void HandlePressDown()
        {
            _isPressed = true;
            AnimateScaleTo(_originalScale * pressedScale, 24f);
        }

        private void HandleRelease()
        {
            _isPressed = false;
            StartCoroutine(BounceBackRoutine());
        }

        private void HandleHoverEnter()
        {
            if (!_isPressed)
            {
                AnimateScaleTo(_originalScale * 1.04f, 16f);
            }
        }

        private void HandleHoverExit()
        {
            if (!_isPressed)
            {
                AnimateScaleTo(_originalScale, 16f);
            }
        }

        private void TriggerHeartbeat()
        {
            if (gameObject.activeInHierarchy && !_isPressed)
            {
                StartCoroutine(HeartbeatRoutine());
            }
        }

        private IEnumerator HeartbeatRoutine()
        {
            Vector3 peakScale = _originalScale * (1f + heartbeatStrength);
            
            // First beat
            yield return ScaleOverTime(peakScale, 0.08f);
            yield return ScaleOverTime(_originalScale, 0.08f);
            
            // Small pause
            yield return new WaitForSecondsRealtime(0.05f);
            
            // Second smaller beat
            yield return ScaleOverTime(_originalScale * (1f + heartbeatStrength * 0.6f), 0.06f);
            yield return ScaleOverTime(_originalScale, 0.1f);
        }

        private IEnumerator BounceBackRoutine()
        {
            yield return ScaleOverTime(_originalScale * releaseOvershootScale, 0.08f);
            yield return ScaleOverTime(_originalScale, 0.12f);
        }

        private void AnimateScaleTo(Vector3 target, float speed)
        {
            if (_scaleCoroutine != null) StopCoroutine(_scaleCoroutine);
            _scaleCoroutine = StartCoroutine(SmoothScaleRoutine(target, speed));
        }

        private IEnumerator SmoothScaleRoutine(Vector3 target, float speed)
        {
            while (Vector3.Distance(transform.localScale, target) > 0.005f)
            {
                transform.localScale = Vector3.Lerp(transform.localScale, target, Time.unscaledDeltaTime * speed);
                yield return null;
            }
            transform.localScale = target;
            _scaleCoroutine = null;
        }

        private IEnumerator ScaleOverTime(Vector3 target, float duration)
        {
            Vector3 start = transform.localScale;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                transform.localScale = Vector3.Lerp(start, target, elapsed / duration);
                yield return null;
            }
            transform.localScale = target;
        }
    }
}
