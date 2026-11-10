using UnityEngine;

namespace CleverVsSmart.Presentation
{
    /// <summary>
    /// Lightweight, zero-allocation organic foliage sway and breeze drift.
    /// Provides alive jungle breeze feel to border leaves, vine foliage, and floating leaves.
    /// </summary>
    [DisallowMultipleComponent]
    public class LeafSwayView : MonoBehaviour
    {
        [Header("Rotational Sway")]
        [Tooltip("Max angle of rotational sway in degrees.")]
        [Range(0.5f, 15f)]
        [SerializeField] private float swayAngle = 5.0f;
        [Tooltip("Speed of the sway cycle.")]
        [Range(0.2f, 4f)]
        [SerializeField] private float swaySpeed = 1.6f;

        [Header("Floating Position Drift (For Loose Floating Leaves)")]
        [Tooltip("Enable gentle position bob/drift in the air.")]
        [SerializeField] private bool enablePositionDrift = false;
        [Tooltip("Max horizontal breeze drift distance.")]
        [Range(0.01f, 0.4f)]
        [SerializeField] private float driftDistanceX = 0.08f;
        [Tooltip("Max vertical breeze bob distance.")]
        [Range(0.01f, 0.4f)]
        [SerializeField] private float driftDistanceY = 0.06f;
        [Tooltip("Speed of position drifting.")]
        [Range(0.2f, 3f)]
        [SerializeField] private float driftSpeed = 1.2f;

        [Header("Wind Gusts")]
        [Tooltip("Occasionally trigger a stronger jungle breeze gust.")]
        [SerializeField] private bool enableWindGusts = true;

        private float _baseAngle;
        private Vector3 _baseLocalPos;
        private float _timeOffset;
        private RectTransform _rectTransform;
        private Vector2 _baseAnchoredPos;

        private void Awake()
        {
            _baseAngle = transform.localEulerAngles.z;
            _baseLocalPos = transform.localPosition;
            _rectTransform = GetComponent<RectTransform>();
            if (_rectTransform != null)
            {
                _baseAnchoredPos = _rectTransform.anchoredPosition;
            }
            _timeOffset = Random.Range(0f, 50f); // Desynchronize each leaf
        }

        private void OnEnable()
        {
            transform.localEulerAngles = new Vector3(0f, 0f, _baseAngle);
            if (_rectTransform != null)
            {
                _rectTransform.anchoredPosition = _baseAnchoredPos;
            }
            else
            {
                transform.localPosition = _baseLocalPos;
            }
        }

        private void Update()
        {
            float time = (Time.unscaledTime * swaySpeed) + _timeOffset;

            // Optional organic wind gust modulation (slow sinusoidal envelope)
            float gustMultiplier = 1f;
            if (enableWindGusts)
            {
                float gustWave = Mathf.Sin(Time.unscaledTime * 0.35f + (_timeOffset * 0.1f));
                if (gustWave > 0.4f)
                {
                    gustMultiplier += (gustWave - 0.4f) * 0.8f; // Gentle 30%-50% gust surge
                }
            }

            // 1. Angular Sway
            float deltaAngle = Mathf.Sin(time) * swayAngle * gustMultiplier;
            transform.localEulerAngles = new Vector3(0f, 0f, _baseAngle + deltaAngle);

            // 2. Position Drift (Bobbing in breeze)
            if (enablePositionDrift)
            {
                float driftT = (Time.unscaledTime * driftSpeed) + _timeOffset;
                float xOffset = Mathf.Sin(driftT) * driftDistanceX;
                float yOffset = Mathf.Cos(driftT * 1.3f) * driftDistanceY;

                if (_rectTransform != null)
                {
                    // Scale for UI canvas pixels
                    _rectTransform.anchoredPosition = _baseAnchoredPos + new Vector2(xOffset * 100f, yOffset * 100f);
                }
                else
                {
                    transform.localPosition = _baseLocalPos + new Vector3(xOffset, yOffset, 0f);
                }
            }
        }
    }
}
