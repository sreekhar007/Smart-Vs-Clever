using System;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;
using CleverVsSmart.Services;

namespace CleverVsSmart.Model
{
    public class GridBoardModel : IGridModel
    {
        public const int Width = 6;
        public const int Height = 6;
        public const int VertWidth = 5;
        public const int VertHeight = 5;

        public int GridWidth => Width;
        public int GridHeight => Height;
        public int VertexWidth => VertWidth;
        public int VertexHeight => VertHeight;

        private readonly TilePieceModel[,] _tiles = new TilePieceModel[Width, Height];
        private readonly VertexNodeModel[,] _vertices = new VertexNodeModel[VertWidth, VertHeight];

        // Observer Events
        public event Action<int, int, TileOrientation, RotationDirection> OnTileRotated;
        public event Action<int, int, TokenType, VertexState, int> OnVertexStateChanged;
        public event Action OnBoardInitialized;
        public event Action OnBoardStateRestored;

        public GridBoardModel()
        {
            InitializeGrid();
        }

        public void InitializeGrid()
        {
            InitializeGrid(seed: -1);
        }

        public void InitializeGrid(int seed)
        {
            // 1. Populate 36 Tiles with initial orientations
            // Use deterministic or randomized initial corners
            System.Random rnd = seed != -1 ? new System.Random(seed) : new System.Random();
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    TileOrientation initialDir = (TileOrientation)rnd.Next(0, 4);
                    _tiles[x, y] = new TilePieceModel(x, y, initialDir);
                }
            }

            // 1b. Guarantee no vertex starts in an already-closed square at match start
            var evaluator = new SquareLoopEvaluator();
            for (int u = 0; u < VertWidth; u++)
            {
                for (int v = 0; v < VertHeight; v++)
                {
                    if (evaluator.EvaluateVertexSquare(this, u, v))
                    {
                        _tiles[u, v].Rotate(RotationDirection.Clockwise);
                    }
                }
            }

            // 2. Populate 25 Vertices with weighted shuffled token pool
            var tokenPool = TokenDistributionService.GenerateTokenPool(VertWidth * VertHeight, seed);
            int tokenIndex = 0;

            for (int u = 0; u < VertWidth; u++)
            {
                for (int v = 0; v < VertHeight; v++)
                {
                    TokenType token = tokenPool[tokenIndex++];
                    _vertices[u, v] = new VertexNodeModel(u, v, token);
                }
            }

            OnBoardInitialized?.Invoke();
        }

        public ITileModel GetTile(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return null;
            return _tiles[x, y];
        }

        public IVertexModel GetVertex(int u, int v)
        {
            if (u < 0 || u >= VertWidth || v < 0 || v >= VertHeight) return null;
            return _vertices[u, v];
        }

        public bool RotateTile(int x, int y, RotationDirection direction)
        {
            var tile = _tiles[x, y];
            if (tile == null) return false;

            tile.Rotate(direction);
            OnTileRotated?.Invoke(x, y, tile.Orientation, direction);
            return true;
        }

        public void NotifyVertexStateChanged(int u, int v, TokenType token, VertexState state, int pointDelta)
        {
            OnVertexStateChanged?.Invoke(u, v, token, state, pointDelta);
        }

        public int CountRemainingHiddenTokens(TokenType type)
        {
            int count = 0;
            for (int u = 0; u < VertWidth; u++)
            {
                for (int v = 0; v < VertHeight; v++)
                {
                    var vert = _vertices[u, v];
                    if (vert.State == VertexState.Hidden && vert.CurrentToken == type)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        public void SetTileOrientationDirect(int x, int y, TileOrientation orientation)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height)
            {
                _tiles[x, y]?.SetOrientationDirect(orientation);
            }
        }

        public void SetVertexDirect(int u, int v, TokenType token, VertexState state, bool isClosedSquare)
        {
            if (u >= 0 && u < VertWidth && v >= 0 && v < VertHeight)
            {
                _vertices[u, v]?.SetDirectState(token, state, isClosedSquare);
            }
        }

        public void TriggerBoardStateRestored()
        {
            OnBoardStateRestored?.Invoke();
        }
    }
}
