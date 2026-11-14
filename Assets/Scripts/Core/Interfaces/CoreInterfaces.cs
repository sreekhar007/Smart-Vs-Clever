using CleverVsSmart.Core.Enums;
using UnityEngine;

namespace CleverVsSmart.Core.Interfaces
{
    public interface ITileModel
    {
        int X { get; }
        int Y { get; }
        TileOrientation Orientation { get; }
        void Rotate(RotationDirection direction);
    }

    public interface IVertexModel
    {
        int U { get; }
        int V { get; }
        TokenType CurrentToken { get; }
        VertexState State { get; }
        bool IsClosedSquare { get; }
        int Reveal();
        void SetClosedSquare(bool closed);
    }

    public interface IGridModel
    {
        int GridWidth { get; }
        int GridHeight { get; }
        int VertexWidth { get; }
        int VertexHeight { get; }
        ITileModel GetTile(int x, int y);
        IVertexModel GetVertex(int u, int v);
        void InitializeGrid();
    }

    public interface ISquareDetector
    {
        bool EvaluateVertexSquare(IGridModel grid, int u, int v);
    }

    public interface ITurnManager
    {
        PlayerId CurrentPlayer { get; }
        float RemainingTurnTime { get; }
        void StartTurn();
        void EndTurn();
        void SwitchTurn();
    }

    public interface IScoreManager
    {
        int GetScore(PlayerId player);
        void AddScore(PlayerId player, int amount);
        void ApplyMultiplier(PlayerId player, int multiplier);
    }
}
