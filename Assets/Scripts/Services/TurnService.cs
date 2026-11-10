using System;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;

namespace CleverVsSmart.Services
{
    public class TurnService : ITurnManager
    {
        public const float DefaultTurnDuration = 25f;

        public PlayerId CurrentPlayer { get; private set; } = PlayerId.Smart;
        public float RemainingTurnTime { get; private set; } = DefaultTurnDuration;
        public float TotalTurnDuration { get; private set; } = DefaultTurnDuration;
        public bool IsTurnActive { get; private set; } = false;

        public event Action<PlayerId> OnTurnStarted;
        public event Action<PlayerId> OnTurnEnded;
        public event Action<float, float> OnTurnTimerUpdated; // (remaining, total)
        public event Action OnTurnTimeExpired;

        public TurnService(float turnDuration = DefaultTurnDuration)
        {
            TotalTurnDuration = turnDuration;
            RemainingTurnTime = turnDuration;
        }

        public void StartTurn()
        {
            RemainingTurnTime = TotalTurnDuration;
            IsTurnActive = true;
            OnTurnStarted?.Invoke(CurrentPlayer);
            OnTurnTimerUpdated?.Invoke(RemainingTurnTime, TotalTurnDuration);
        }

        public void EndTurn()
        {
            if (!IsTurnActive) return;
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
            EndTurn();
            CurrentPlayer = player;
            StartTurn();
        }

        public void SetDirectState(PlayerId player, float remainingTime, bool isActive)
        {
            CurrentPlayer = player;
            RemainingTurnTime = remainingTime;
            IsTurnActive = isActive;
            OnTurnStarted?.Invoke(CurrentPlayer);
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
                OnTurnTimerUpdated?.Invoke(0f, TotalTurnDuration);
                OnTurnTimeExpired?.Invoke();
            }
            else
            {
                OnTurnTimerUpdated?.Invoke(RemainingTurnTime, TotalTurnDuration);
            }
        }
    }
}
