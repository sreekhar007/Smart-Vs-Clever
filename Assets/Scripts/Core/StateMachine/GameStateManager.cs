namespace CleverVsSmart.Core.StateMachine
{
    public interface IGameState
    {
        void Enter();
        void Update(float deltaTime);
        void Exit();
    }

    public class GameStateManager
    {
        public IGameState CurrentState { get; private set; }

        public void ChangeState(IGameState newState)
        {
            CurrentState?.Exit();
            CurrentState = newState;
            CurrentState?.Enter();
        }

        public void Update(float deltaTime)
        {
            CurrentState?.Update(deltaTime);
        }
    }
}
