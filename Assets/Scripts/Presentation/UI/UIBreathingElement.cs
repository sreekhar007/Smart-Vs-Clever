using UnityEngine;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Adds natural organic 'breathing' animation to UI logos, signboards, and badges.
    /// Combines smooth sinusoidal scale pulsing, vertical floating bob, and subtle tilt wobble.
    /// Zero allocations in Update for maximum mobile performance.
    /// </summary>
    [DisallowMultipleComponent]
    public class UIBreathingElement : MonoBehaviour
    {
        [Header("Scale Breathing")]
        [Tooltip("Enable smooth scale pulsing.")]
        [SerializeField] private bool enableBreathing = true;
        [Tooltip("How much the element expands/contracts (e.g. 0.04 = ±4% scale).")]
        [Range(0.005f, 0.2f)]
        [SerializeField] private float breatheAmplitude = 0.035f;
        [Tooltip("Speed of the breathing pulse cycle.")]
        [Range(0.5f, 5f)]
        [SerializeField] private float breatheSpeed = 2.0f;

        [Header("Floating Bob (Y Position)")]
        [Tooltip("Enable vertical floating motion.")]
        [SerializeField] private bool enableFloating = true;
        [Tooltip("Max vertical displacement for UI Canvas RectTransform (in pixels).")]
        [Range(1f, 30f)]
        [SerializeField] private float floatDistance = 8f;
        [Tooltip("Max vertical displacement for 2D Sprite Transform (in world units).")]
        [Range(0.01f, 0.5f)]
        [SerializeField] private float worldFloatDistance = 0.12f;
        [Tooltip("Speed of the vertical floating bob cycle.")]
        [Range(0.5f, 4f)]
        [SerializeField] private float floatSpeed = 1.6f;

        [Header("Tilt Wobble (Z Rotation)")]
        [Tooltip("Enable subtle pendulum tilt wobble.")]
        [SerializeField] private bool enableTilting = true;
        [Tooltip("Max tilt angle in degrees.")]
        [Range(0.2f, 6f)]
        [SerializeField] private float tiltAngle = 1.5f;
        [Tooltip("Speed of the tilting motion.")]
        [Range(0.2f, 3f)]
        [SerializeField] private float tiltSpeed = 1.2f;

        [Header("Timing Variety")]
        [Tooltip("Randomize start phase offset so multiple elements do not sync up robotically.")]
        [SerializeField] private bool randomizePhase = true;

        private RectTransform _rectTransform;
        private Vector3 _initialScale;
        private Vector2 _initialAnchoredPos;
        private Vector3 _initialLocalPos;
        private float _initialZRotation;
        private float _phaseOffset;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            _initialScale = transform.localScale;
            _initialLocalPos = transform.localPosition;

            if (_rectTransform != null)
            {
                _initialAnchoredPos = _rectTransform.anchoredPosition;
            }

            _initialZRotation = transform.localEulerAngles.z;
            _phaseOffset = randomizePhase ? Random.Range(0f, 100f) : 0f;
        }

        private void OnEnable()
        {
            // Reset to clean initial state whenever UI is re-enabled
            if (_rectTransform != null)
            {
                _rectTransform.anchoredPosition = _initialAnchoredPos;
            }
            else
            {
                transform.localPosition = _initialLocalPos;
            }
            transform.localScale = _initialScale;
            transform.localEulerAngles = new Vector3(0f, 0f, _initialZRotation);
        }

        private void Update()
        {
            float t = Time.unscaledTime + _phaseOffset;

            // 1. Scale Breathing
            if (enableBreathing)
            {
                float scaleFactor = 1f + Mathf.Sin(t * breatheSpeed) * breatheAmplitude;
                transform.localScale = _initialScale * scaleFactor;
            }

            // 2. Vertical Floating Bob (Supports both UI Canvas and 2D World Sprites)
            if (enableFloating)
            {
                if (_rectTransform != null)
                {
                    float yOffset = Mathf.Sin(t * floatSpeed) * floatDistance;
                    _rectTransform.anchoredPosition = new Vector2(_initialAnchoredPos.x, _initialAnchoredPos.y + yOffset);
                }
                else
                {
                    float yOffset = Mathf.Sin(t * floatSpeed) * worldFloatDistance;
                    transform.localPosition = new Vector3(_initialLocalPos.x, _initialLocalPos.y + yOffset, _initialLocalPos.z);
                }
            }

            // 3. Subtle Tilt Wobble
            if (enableTilting)
            {
                float zTilt = Mathf.Sin(t * tiltSpeed) * tiltAngle;
                transform.localEulerAngles = new Vector3(0f, 0f, _initialZRotation + zTilt);
            }
        }
    }
}
