using CleverVsSmart.Core.Enums;
using CleverVsSmart.Services;
using TMPro;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    public class HUDScoreView : MonoBehaviour
    {
        [Header("Smart Player (Left / Blue)")]
        [SerializeField] private TMP_Text smartScoreText;
        [SerializeField] private GameObject smartTurnHighlight;
        [SerializeField] private TMP_Text smartMultiplierBadge;
        [SerializeField] private TMP_Text smartRecentPointText;

        [Header("Clever Player (Right / Orange)")]
        [SerializeField] private TMP_Text cleverScoreText;
        [SerializeField] private GameObject cleverTurnHighlight;
        [SerializeField] private TMP_Text cleverMultiplierBadge;
        [SerializeField] private TMP_Text cleverRecentPointText;

        private ScoreService _scoreService;
        private TurnService _turnService;

        public void Initialize(ScoreService scoreService, TurnService turnService)
        {
            _scoreService = scoreService;
            _turnService = turnService;

            if (_scoreService != null)
            {
                _scoreService.OnScoreChanged += HandleScoreChanged;
                _scoreService.OnMultiplierChanged += HandleMultiplierChanged;
            }

            if (_turnService != null)
            {
                _turnService.OnTurnStarted += HandleTurnStarted;
            }

            UpdateScores();
            SetTurnIndicator(PlayerId.Smart);
        }

        private void OnDestroy()
        {
            if (_scoreService != null)
            {
                _scoreService.OnScoreChanged -= HandleScoreChanged;
                _scoreService.OnMultiplierChanged -= HandleMultiplierChanged;
            }

            if (_turnService != null)
            {
                _turnService.OnTurnStarted -= HandleTurnStarted;
            }
        }

        private void HandleScoreChanged(PlayerId player, int newScore, int delta)
        {
            if (player == PlayerId.Smart)
            {
                if (smartScoreText != null) smartScoreText.text = newScore.ToString();
                if (smartRecentPointText != null && delta != 0)
                {
                    smartRecentPointText.text = delta > 0 ? $"+{delta}" : delta.ToString();
                }
            }
            else
            {
                if (cleverScoreText != null) cleverScoreText.text = newScore.ToString();
                if (cleverRecentPointText != null && delta != 0)
                {
                    cleverRecentPointText.text = delta > 0 ? $"+{delta}" : delta.ToString();
                }
            }
        }

        private void HandleMultiplierChanged(PlayerId player, int multiplier)
        {
            if (player == PlayerId.Smart && smartMultiplierBadge != null)
            {
                smartMultiplierBadge.gameObject.SetActive(multiplier > 1);
                smartMultiplierBadge.text = $"{multiplier}x";
            }
            else if (player == PlayerId.Clever && cleverMultiplierBadge != null)
            {
                cleverMultiplierBadge.gameObject.SetActive(multiplier > 1);
                cleverMultiplierBadge.text = $"{multiplier}x";
            }
        }

        private void HandleTurnStarted(PlayerId activePlayer)
        {
            SetTurnIndicator(activePlayer);
        }

        public void SetTurnIndicator(PlayerId activePlayer)
        {
            if (smartTurnHighlight != null)
            {
                smartTurnHighlight.SetActive(activePlayer == PlayerId.Smart);
            }

            if (cleverTurnHighlight != null)
            {
                cleverTurnHighlight.SetActive(activePlayer == PlayerId.Clever);
            }
        }

        private void UpdateScores()
        {
            if (_scoreService == null) return;
            if (smartScoreText != null) smartScoreText.text = _scoreService.GetScore(PlayerId.Smart).ToString();
            if (cleverScoreText != null) cleverScoreText.text = _scoreService.GetScore(PlayerId.Clever).ToString();
        }
    }
}
