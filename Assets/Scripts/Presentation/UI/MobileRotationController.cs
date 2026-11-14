using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Networking;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Dedicated controller for Mobile On-Screen Rotation Controls (Clockwise & Counter-Clockwise).
    /// Provides juice, tap-punch animations, and automatic turn-based dimming.
    /// In Online Multiplayer, dims and locks buttons when it is not the local player's turn.
    /// </summary>
    public class MobileRotationController : MonoBehaviour
    {
        public static MobileRotationController Instance { get; private set; }

        [Header("Button References (Auto-resolved if unassigned)")]
        [SerializeField] private Button clockwiseButton;
        [SerializeField] private Button counterClockwiseButton;
        [SerializeField] private UIButtonJuice clockwiseSpriteButton;
        [SerializeField] private UIButtonJuice counterClockwiseSpriteButton;

        [Header("Animation Juice")]
        [SerializeField] private float punchScale = 1.15f;
        [SerializeField] private float punchDuration = 0.12f;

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

            AutoLocateButtons();
            WireButtons();
        }

        private void Start()
        {
            if (GameManager.Instance != null && GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.OnTurnStarted += HandleTurnStateChanged;
                GameManager.Instance.TurnService.OnTurnEnded += HandleTurnStateChanged;
                GameManager.Instance.TurnService.OnRemainingMovesChanged += HandleRemainingMovesChanged;
            }

            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnTurnChanged += HandleTurnStateChanged;
            }

            UpdateButtonStates();
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null && GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.OnTurnStarted -= HandleTurnStateChanged;
                GameManager.Instance.TurnService.OnTurnEnded -= HandleTurnStateChanged;
                GameManager.Instance.TurnService.OnRemainingMovesChanged -= HandleRemainingMovesChanged;
            }

            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnTurnChanged -= HandleTurnStateChanged;
            }

            if (Instance == this) Instance = null;
        }

        private void AutoLocateButtons()
        {
            if (clockwiseButton == null)
            {
                var cwGo = GameObject.Find("Btn_RotateCW") ?? GameObject.Find("RotateCWBtn");
                if (cwGo != null) clockwiseButton = cwGo.GetComponent<Button>();
            }

            if (counterClockwiseButton == null)
            {
                var ccwGo = GameObject.Find("Btn_RotateCCW") ?? GameObject.Find("RotateCCWBtn");
                if (ccwGo != null) counterClockwiseButton = ccwGo.GetComponent<Button>();
            }

            if (clockwiseSpriteButton == null)
            {
                var cwSprite = GameObject.Find("Sprite_RotateCW");
                if (cwSprite != null) clockwiseSpriteButton = cwSprite.GetComponent<UIButtonJuice>();
            }

            if (counterClockwiseSpriteButton == null)
            {
                var ccwSprite = GameObject.Find("Sprite_RotateCCW");
                if (ccwSprite != null) counterClockwiseSpriteButton = ccwSprite.GetComponent<UIButtonJuice>();
            }
        }

        private void WireButtons()
        {
            if (clockwiseButton != null)
            {
                clockwiseButton.onClick.AddListener(OnClockwiseClicked);
            }

            if (counterClockwiseButton != null)
            {
                counterClockwiseButton.onClick.AddListener(OnCounterClockwiseClicked);
            }

            if (clockwiseSpriteButton != null)
            {
                clockwiseSpriteButton.onClick.AddListener(OnClockwiseClicked);
            }

            if (counterClockwiseSpriteButton != null)
            {
                counterClockwiseSpriteButton.onClick.AddListener(OnCounterClockwiseClicked);
            }
        }

        private void OnClockwiseClicked()
        {
            if (CanAct())
            {
                if (clockwiseButton != null) StartCoroutine(PunchRoutine(clockwiseButton.transform));
                if (clockwiseSpriteButton != null) StartCoroutine(PunchRoutine(clockwiseSpriteButton.transform));
                GameManager.Instance?.RotateSelectedTileClockwise();
            }
        }

        private void OnCounterClockwiseClicked()
        {
            if (CanAct())
            {
                if (counterClockwiseButton != null) StartCoroutine(PunchRoutine(counterClockwiseButton.transform));
                if (counterClockwiseSpriteButton != null) StartCoroutine(PunchRoutine(counterClockwiseSpriteButton.transform));
                GameManager.Instance?.RotateSelectedTileCounterClockwise();
            }
        }

        private bool CanAct()
        {
            if (GameManager.Instance == null) return false;

            var turn = GameManager.Instance.TurnService;
            if (turn == null || !turn.IsTurnActive || turn.RemainingMoves <= 0) return false;

            var netSession = GameManager.Instance.NetworkSession;
            if (netSession != null && netSession.IsMultiplayerOnline)
            {
                if (NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsWaitingForHostAck)
                {
                    return false;
                }
                return netSession.LocalPlayerId == turn.CurrentPlayer;
            }

            return true;
        }

        private void HandleTurnStateChanged(PlayerId player)
        {
            UpdateButtonStates();
        }

        private void HandleRemainingMovesChanged(int moves)
        {
            UpdateButtonStates();
        }

        public void UpdateButtonStates()
        {
            bool interactable = CanAct();

            SetButtonState(clockwiseButton, interactable);
            SetButtonState(counterClockwiseButton, interactable);
            SetSpriteButtonState(clockwiseSpriteButton, interactable);
            SetSpriteButtonState(counterClockwiseSpriteButton, interactable);
        }

        private void SetButtonState(Button btn, bool interactable)
        {
            if (btn != null)
            {
                btn.interactable = interactable;
                var canvasGroup = btn.GetComponent<CanvasGroup>();
                if (canvasGroup == null && btn.GetComponent<Graphic>() != null)
                {
                    canvasGroup = btn.gameObject.AddComponent<CanvasGroup>();
                }
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = interactable ? 1.0f : 0.38f;
                }
            }
        }

        private void SetSpriteButtonState(UIButtonJuice spriteBtn, bool interactable)
        {
            if (spriteBtn != null)
            {
                spriteBtn.SetInteractable(interactable);
                var sr = spriteBtn.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.color = interactable ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.38f);
                }
            }
        }

        private IEnumerator PunchRoutine(Transform target)
        {
            if (target == null) yield break;
            Vector3 originalScale = target.localScale;
            Vector3 peakScale = originalScale * punchScale;

            float elapsed = 0f;
            while (elapsed < punchDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / punchDuration);
                float punch = Mathf.Sin(t * Mathf.PI);
                target.localScale = Vector3.Lerp(originalScale, peakScale, punch);
                yield return null;
            }

            target.localScale = originalScale;
        }
    }
}
