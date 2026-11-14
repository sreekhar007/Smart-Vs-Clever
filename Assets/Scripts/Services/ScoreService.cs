using System;
using System.Collections.Generic;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;

namespace CleverVsSmart.Services
{
    public class ScoreService : IScoreManager
    {
        private readonly Dictionary<PlayerId, int> _scores = new Dictionary<PlayerId, int>()
        {
            { PlayerId.Smart, 0 },
            { PlayerId.Clever, 0 }
        };

        private readonly Dictionary<PlayerId, int> _multipliers = new Dictionary<PlayerId, int>()
        {
            { PlayerId.Smart, 1 },
            { PlayerId.Clever, 1 }
        };

        // Events for UI/SFX
        public event Action<PlayerId, int, int> OnScoreChanged; // (player, newScore, delta)
        public event Action<PlayerId, int> OnMultiplierChanged;  // (player, currentMultiplier)

        public int GetScore(PlayerId player)
        {
            return _scores.TryGetValue(player, out int s) ? s : 0;
        }

        public int GetMultiplier(PlayerId player)
        {
            return _multipliers.TryGetValue(player, out int m) ? m : 1;
        }

        public void AddScore(PlayerId player, int basePoints)
        {
            int multiplier = GetMultiplier(player);
            int delta = basePoints;

            // Apply multiplier only to positive points
            if (basePoints > 0 && multiplier > 1)
            {
                delta = basePoints * multiplier;
                // Reset multiplier after consumption
                _multipliers[player] = 1;
                OnMultiplierChanged?.Invoke(player, 1);
            }

            _scores[player] += delta;
            OnScoreChanged?.Invoke(player, _scores[player], delta);
        }

        public void ApplyMultiplier(PlayerId player, int multiplier)
        {
            if (multiplier <= 1) return;
            _multipliers[player] = multiplier;
            OnMultiplierChanged?.Invoke(player, multiplier);
        }

        public void Reset()
        {
            _scores[PlayerId.Smart] = 0;
            _scores[PlayerId.Clever] = 0;
            _multipliers[PlayerId.Smart] = 1;
            _multipliers[PlayerId.Clever] = 1;

            OnScoreChanged?.Invoke(PlayerId.Smart, 0, 0);
            OnScoreChanged?.Invoke(PlayerId.Clever, 0, 0);
            OnMultiplierChanged?.Invoke(PlayerId.Smart, 1);
            OnMultiplierChanged?.Invoke(PlayerId.Clever, 1);
        }

        public void SetDirectState(PlayerId player, int score, int multiplier)
        {
            _scores[player] = score;
            _multipliers[player] = multiplier;
            OnScoreChanged?.Invoke(player, score, 0);
            OnMultiplierChanged?.Invoke(player, multiplier);
        }
    }
}
