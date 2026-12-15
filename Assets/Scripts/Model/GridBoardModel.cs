using System;
using System.Collections.Generic;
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

        // 15 Hidden Mystery Boosts under tiles (+1 or +2 moves only)
        private readonly int[,] _tileBoosts = new int[Width, Height];
        public const int TotalInitialBoosts = 15;
        public int RemainingHiddenBoosts { get; private set; } = TotalInitialBoosts;

        // Observer Events
        public event Action<int, int, TileOrientation, RotationDirection> OnTileRotated;
        public event Action<int, int, TokenType, VertexState, int> OnVertexStateChanged;
        public event Action<int, int, int, int> OnTileBoostDiscovered; // (x, y, boostAmount, remainingBoostsOnBoard)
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
            System.Random rnd = seed != -1 ? new System.Random(seed) : new System.Random();
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    TileOrientation initialDir = (TileOrientation)rnd.Next(0, 4);
                    _tiles[x, y] = new TilePieceModel(x, y, initialDir);
                }
            }

            // 1b. Fair-Start Guarantee: eliminate ALL closed (4/4) AND 1-move-away (3/4) squares at match spawn
            // so Player 1 never gets a free Turn-1 square + bonus move before Player 2 even plays!
            // 100% deterministic from seed -> Host & Client stay identically synced across all modes.
            var evaluator = new SquareLoopEvaluator();
            for (int sweep = 0; sweep < 12; sweep++)
            {
                bool anyFixed = false;
                for (int u = 0; u < VertWidth; u++)
                {
                    for (int v = 0; v < VertHeight; v++)
                    {
                        var report = evaluator.EvaluateVertexConnection(this, u, v);
                        if (report.ConnectedCount >= 3)
                        {
                            anyFixed = true;
                            // Choose a currently connected corner tile of (u, v) to break the 3/4 or 4/4 loop
                            int breakX = u, breakY = v;
                            if (report.BLConnected) { breakX = u; breakY = v; }
                            else if (report.BRConnected) { breakX = u + 1; breakY = v; }
                            else if (report.TRConnected) { breakX = u + 1; breakY = v + 1; }
                            else if (report.TLConnected) { breakX = u; breakY = v + 1; }

                            // Pick the orientation among the other 3 that minimizes neighbor vertex connections
                            var tile = _tiles[breakX, breakY];
                            TileOrientation origOri = tile.Orientation;
                            TileOrientation bestOri = (TileOrientation)(((int)origOri + 1) % 4);
                            int bestWorstCount = int.MaxValue;

                            for (int rot = 1; rot <= 3; rot++)
                            {
                                TileOrientation cand = (TileOrientation)(((int)origOri + rot) % 4);
                                tile.SetOrientationDirect(cand);
                                int worst = GetMaxAdjacentVertexConnections(evaluator, breakX, breakY);
                                if (worst < bestWorstCount)
                                {
                                    bestWorstCount = worst;
                                    bestOri = cand;
                                }
                            }
                            tile.SetOrientationDirect(bestOri);
                        }
                    }
                }
                if (!anyFixed) break;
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

            // 3. Scatter exactly 15 Hidden Mystery Boosts under tiles (+1 or +2 moves only — zero +3 runaway snowballs!)
            // Distribution: 10x (+1), 5x (+2), sum = 15
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    _tileBoosts[x, y] = 0;
                }
            }

            var boostPool = new List<int>(TotalInitialBoosts);
            for (int i = 0; i < 10; i++) boostPool.Add(1);
            for (int i = 0; i < 5; i++) boostPool.Add(2);

            var tilePositions = new List<(int x, int y)>(Width * Height);
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    tilePositions.Add((x, y));
                }
            }

            // Shuffle tile positions with deterministic rnd
            for (int i = 0; i < tilePositions.Count; i++)
            {
                int swapIdx = rnd.Next(i, tilePositions.Count);
                var temp = tilePositions[i];
                tilePositions[i] = tilePositions[swapIdx];
                tilePositions[swapIdx] = temp;
            }

            // Assign boosts to first 15 positions
            for (int i = 0; i < boostPool.Count; i++)
            {
                var pos = tilePositions[i];
                _tileBoosts[pos.x, pos.y] = boostPool[i];
            }

            RemainingHiddenBoosts = TotalInitialBoosts;

            OnBoardInitialized?.Invoke();
        }

        private int GetMaxAdjacentVertexConnections(SquareLoopEvaluator evaluator, int tileX, int tileY)
        {
            int maxConn = 0;
            // A tile at (tileX, tileY) touches up to 4 vertices: (tileX-1..tileX, tileY-1..tileY)
            for (int du = -1; du <= 0; du++)
            {
                int u = tileX + du;
                if (u < 0 || u >= VertWidth) continue;
                for (int dv = -1; dv <= 0; dv++)
                {
                    int v = tileY + dv;
                    if (v < 0 || v >= VertHeight) continue;
                    int c = evaluator.EvaluateVertexConnection(this, u, v).ConnectedCount;
                    if (c > maxConn) maxConn = c;
                }
            }
            return maxConn;
        }

        public int CheckAndConsumeTileBonus(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return 0;
            int boost = _tileBoosts[x, y];
            if (boost > 0)
            {
                _tileBoosts[x, y] = 0;
                RemainingHiddenBoosts = Math.Max(0, RemainingHiddenBoosts - 1);
                OnTileBoostDiscovered?.Invoke(x, y, boost, RemainingHiddenBoosts);
                return boost;
            }
            return 0;
        }

        public int GetTileBonus(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return 0;
            return _tileBoosts[x, y];
        }

        public void SetTileBonusDirect(int x, int y, int bonus)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height)
            {
                _tileBoosts[x, y] = Math.Max(0, Math.Min(2, bonus));
            }
        }

        public void SetRemainingHiddenBoostsDirect(int count)
        {
            RemainingHiddenBoosts = count;
        }

        public int CountTotalRevealedVertices()
        {
            int count = 0;
            for (int u = 0; u < VertWidth; u++)
            {
                for (int v = 0; v < VertHeight; v++)
                {
                    if (_vertices[u, v].State == VertexState.Revealed)
                    {
                        count++;
                    }
                }
            }
            return count;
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
