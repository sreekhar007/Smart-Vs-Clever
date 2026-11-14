using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;

namespace CleverVsSmart.Model
{
    public class VertexNodeModel : IVertexModel
    {
        public int U { get; }
        public int V { get; }
        public TokenType CurrentToken { get; private set; }
        public VertexState State { get; private set; }
        public bool IsClosedSquare { get; private set; }

        public VertexNodeModel(int u, int v, TokenType token)
        {
            U = u;
            V = v;
            CurrentToken = token;
            State = VertexState.Hidden;
            IsClosedSquare = false;
        }

        public void SetClosedSquare(bool closed)
        {
            IsClosedSquare = closed;
        }

        public void SetDirectState(TokenType token, VertexState state, bool isClosed)
        {
            CurrentToken = token;
            State = state;
            IsClosedSquare = isClosed;
        }

        public int Reveal()
        {
            if (State == VertexState.Hidden)
            {
                State = VertexState.Revealed;
                switch (CurrentToken)
                {
                    case TokenType.PlusOne:
                        return 1;
                    case TokenType.PlusTwo:
                        return 2;
                    case TokenType.DoubleBonus:
                        return 100; // Special multiplier code
                    case TokenType.SkullTrap:
                        return -1; // Skull trap penalty: -1 pt
                    default:
                        return 0;
                }
            }
            else if (State == VertexState.Revealed || State == VertexState.UsedHazard)
            {
                State = VertexState.UsedHazard;
                return -1; // Hazard trap re-triggered
            }

            return 0;
        }
    }
}
