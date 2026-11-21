using System;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;
using UnityEngine;

namespace CleverVsSmart.Services
{
    public class TurnService : ITurnManager
    {
        public const float DefaultTurnDuration = 20f; // 20-second dynamic turn timer

        public PlayerId CurrentPlayer { get; private set; } = PlayerId.Smart;
        public float RemainingTurnTime { get; private set; } = DefaultTurnDuration;
        public float TotalTurnDuration { get; private set; } = DefaultTurnDuration;
        public bool IsTurnActive { get; private set; } = false;

        public int RemainingMoves { get; private set; } = 1;
        public bool HasMovesRemaining => RemainingMoves > 0;

        public event Action<PlayerId> OnTurnStarted;
        public event Action<PlayerId> OnTurnEnded;
        public event Action<float, float> OnTurnTimerUpdated; // (remaining, total)
        public event Action OnTurnTimeExpired;
        public event Action<int> OnRemainingMovesChanged;

        public TurnService(float turnDuration = DefaultTurnDuration)
        {
            TotalTurnDuration = turnDuration;
            RemainingTurnTime = turnDuration;
            RemainingMoves = 1;
        }

        public void StartTurn()
        {
            RemainingTurnTime = TotalTurnDuration;
            RemainingMoves = 1;
            IsTurnActive = true;
            OnTurnStarted?.Invoke(CurrentPlayer);
            OnTurnTimerUpdated?.Invoke(RemainingTurnTime, TotalTurnDuration);
            OnRemainingMovesChanged?.Invoke(RemainingMoves);
        }

        public void ResumeTurn()
        {
            IsTurnActive = true;
            // The 20s turn timer is MONARCH: It remains constant and keeps ticking down without restarting!
            if (RemainingMoves <= 0) RemainingMoves = 1;
            OnTurnTimerUpdated?.Invoke(RemainingTurnTime, TotalTurnDuration);
            OnRemainingMovesChanged?.Invoke(RemainingMoves);
        }

        public void AddBonusMoves(int amount)
        {
            if (amount <= 0) return;
            RemainingMoves += amount;
            IsTurnActive = true;
            OnRemainingMovesChanged?.Invoke(RemainingMoves);
        }

        public void ConsumeMove()
        {
            if (RemainingMoves > 0)
            {
                RemainingMoves--;
                OnRemainingMovesChanged?.Invoke(RemainingMoves);
            }
        }

        public void SetRemainingMovesDirect(int moves)
        {
            RemainingMoves = Mathf.Max(0, moves);
            if (RemainingMoves > 0)
            {
                IsTurnActive = true;
            }
            OnRemainingMovesChanged?.Invoke(RemainingMoves);
        }

        public void EndTurn()
        {
            IsTurnActive = false;
            OnTurnEnded?.Invoke(CurrentPlayer);
        }

        public void SwitchTurn()
        {
            EndTurn();
            CurrentPlayer = CurrentPlayer == PlayerId.Smart ? PlayerId.Clever : PlayerId.Smart;
            StartTurn();
        }

        public void SetPlayer(PlayerId player)
        {
            CurrentPlayer = player;
        }

        public void SetDirectState(PlayerId player, float remainingTime, bool isActive)
        {
            bool turnOwnerChanged = CurrentPlayer != player || (!IsTurnActive && isActive);
            CurrentPlayer = player;
            RemainingTurnTime = remainingTime;
            IsTurnActive = isActive;
            if (turnOwnerChanged && isActive)
            {
                OnTurnStarted?.Invoke(CurrentPlayer);
            }
            OnTurnTimerUpdated?.Invoke(RemainingTurnTime, TotalTurnDuration);
        }

        public void Tick(float deltaTime)
        {
            if (!IsTurnActive) return;

            RemainingTurnTime -= deltaTime;
            if (RemainingTurnTime <= 0f)
            {
                RemainingTurnTime = 0f;
                IsTurnActive = false;
                RemainingMoves = 0; // Any unspent default or bonus moves are forfeited under time pressure!
                OnTurnTimerUpdated?.Invoke(RemainingTurnTime, TotalTurnDuration);
                OnRemainingMovesChanged?.Invoke(RemainingMoves);
                OnTurnTimeExpired?.Invoke();
            }
            else
            {
                OnTurnTimerUpdated?.Invoke(RemainingTurnTime, TotalTurnDuration);
            }
        }
    }
}
