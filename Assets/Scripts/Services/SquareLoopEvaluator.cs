using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;

namespace CleverVsSmart.Services
{
    /// <summary>
    /// Evaluates if 4 surrounding tiles form a closed square around vertex (u, v).
    /// Executes in O(1) constant time without any runtime allocations.
    /// </summary>
    public class SquareLoopEvaluator : ISquareDetector
    {
        public bool EvaluateVertexSquare(IGridModel grid, int u, int v)
        {
            if (grid == null) return false;

            // 4 Surrounding Tiles:
            // Top-Left:     (u, v + 1)
            // Top-Right:    (u + 1, v + 1)
            // Bottom-Left:  (u, v)
            // Bottom-Right: (u + 1, v)
            var tl = grid.GetTile(u, v + 1);
            var tr = grid.GetTile(u + 1, v + 1);
            var bl = grid.GetTile(u, v);
            var br = grid.GetTile(u + 1, v);

            if (tl == null || tr == null || bl == null || br == null)
            {
                return false;
            }

            // For Glowing Cyan L-Track on Wood (raw unrotated sprite connects Top & Right):
            // - Bottom-Left  (u, v):         connects Top & Right    -> 0 deg   (TileOrientation.NorthEast = 0)
            // - Bottom-Right (u + 1, v):     connects Top & Left     -> 90 deg  (TileOrientation.NorthWest = 1)
            // - Top-Right    (u + 1, v + 1): connects Bottom & Left  -> 180 deg (TileOrientation.SouthWest = 2)
            // - Top-Left     (u, v + 1):     connects Bottom & Right -> 270 deg (TileOrientation.SouthEast = 3)
            bool isTLInward = tl.Orientation == TileOrientation.SouthEast;
            bool isTRInward = tr.Orientation == TileOrientation.SouthWest;
            bool isBLInward = bl.Orientation == TileOrientation.NorthEast;
            bool isBRInward = br.Orientation == TileOrientation.NorthWest;

            return isTLInward && isTRInward && isBLInward && isBRInward;
        }

        /// <summary>
        /// Evaluates detailed connection status around vertex (u, v) - detecting closed, probable, and developing loops.
        /// </summary>
        public VertexConnectionReport EvaluateVertexConnection(IGridModel grid, int u, int v)
        {
            var report = new VertexConnectionReport { U = u, V = v };
            if (grid == null) return report;

            var tl = grid.GetTile(u, v + 1);
            var tr = grid.GetTile(u + 1, v + 1);
            var bl = grid.GetTile(u, v);
            var br = grid.GetTile(u + 1, v);

            report.BLConnected = bl != null && bl.Orientation == TileOrientation.NorthEast;
            report.BRConnected = br != null && br.Orientation == TileOrientation.NorthWest;
            report.TRConnected = tr != null && tr.Orientation == TileOrientation.SouthWest;
            report.TLConnected = tl != null && tl.Orientation == TileOrientation.SouthEast;

            report.ConnectedCount = (report.BLConnected ? 1 : 0) +
                                    (report.BRConnected ? 1 : 0) +
                                    (report.TRConnected ? 1 : 0) +
                                    (report.TLConnected ? 1 : 0);

            // If 3 of 4 corners are connected, identify the single missing tile and calculate rotations needed
            if (report.ConnectedCount == 3)
            {
                if (!report.BLConnected && bl != null)
                {
                    report.MissingTileX = u;
                    report.MissingTileY = v;
                    report.CurrentMissingOrientation = bl.Orientation;
                    report.RequiredMissingOrientation = TileOrientation.NorthEast;
                    report.MissingCornerName = "Bottom-Left";
                }
                else if (!report.BRConnected && br != null)
                {
                    report.MissingTileX = u + 1;
                    report.MissingTileY = v;
                    report.CurrentMissingOrientation = br.Orientation;
                    report.RequiredMissingOrientation = TileOrientation.NorthWest;
                    report.MissingCornerName = "Bottom-Right";
                }
                else if (!report.TRConnected && tr != null)
                {
                    report.MissingTileX = u + 1;
                    report.MissingTileY = v + 1;
                    report.CurrentMissingOrientation = tr.Orientation;
                    report.RequiredMissingOrientation = TileOrientation.SouthWest;
                    report.MissingCornerName = "Top-Right";
                }
                else if (!report.TLConnected && tl != null)
                {
                    report.MissingTileX = u;
                    report.MissingTileY = v + 1;
                    report.CurrentMissingOrientation = tl.Orientation;
                    report.RequiredMissingOrientation = TileOrientation.SouthEast;
                    report.MissingCornerName = "Top-Left";
                }

                int diff = ((int)report.RequiredMissingOrientation - (int)report.CurrentMissingOrientation + 4) % 4;
                report.RotationsNeeded = (diff == 3) ? 1 : diff; // 1 turn CW or 1 turn CCW = 1 move away!
            }

            return report;
        }

        /// <summary>
        /// Analyzes all 25 vertices on the entire board and populates the summary with closed, probable, and developing squares.
        /// </summary>
        public void AnalyzeEntireBoard(IGridModel grid, BoardAnalysisSummary summary)
        {
            if (grid == null || summary == null) return;
            summary.Clear();

            int vertW = grid.VertexWidth;
            int vertH = grid.VertexHeight;

            for (int u = 0; u < vertW; u++)
            {
                for (int v = 0; v < vertH; v++)
                {
                    var report = EvaluateVertexConnection(grid, u, v);
                    if (report.IsClosed)
                    {
                        summary.TotalClosedSquares++;
                        summary.ClosedSquares.Add(report);
                    }
                    else if (report.IsProbable)
                    {
                        summary.TotalProbableSquares++;
                        summary.ProbableSquares.Add(report);
                    }
                    else if (report.IsDeveloping)
                    {
                        summary.TotalDevelopingSquares++;
                        summary.DevelopingSquares.Add(report);
                    }
                }
            }
        }

        /// <summary>
        /// Retrieves the coordinates of the 4 surrounding tiles for a vertex (u, v).
        /// </summary>
        public static void GetSurroundingTileCoords(int u, int v, 
            out (int x, int y) bl, 
            out (int x, int y) br, 
            out (int x, int y) tr, 
            out (int x, int y) tl)
        {
            bl = (u, v);
            br = (u + 1, v);
            tr = (u + 1, v + 1);
            tl = (u, v + 1);
        }

        /// <summary>
        /// Scans all vertices on the board and populates the provided list with all currently closed squares.
        /// Zero allocation if reusable list is provided.
        /// </summary>
        public void FindAllClosedSquares(IGridModel grid, System.Collections.Generic.List<(int u, int v)> results)
        {
            if (grid == null || results == null) return;
            results.Clear();

            int vertW = grid.VertexWidth;
            int vertH = grid.VertexHeight;

            for (int u = 0; u < vertW; u++)
            {
                for (int v = 0; v < vertH; v++)
                {
                    if (EvaluateVertexSquare(grid, u, v))
                    {
                        results.Add((u, v));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Detailed connection status of the 4 surrounding tiles for a vertex (u, v).
    /// Evaluates if a square is closed (4/4), probable (3/4), developing (2/4), or open.
    /// </summary>
    public struct VertexConnectionReport
    {
        public int U;
        public int V;
        public bool BLConnected;
        public bool BRConnected;
        public bool TRConnected;
        public bool TLConnected;
        public int ConnectedCount;

        public bool IsClosed => ConnectedCount == 4;
        public bool IsProbable => ConnectedCount == 3;
        public bool IsDeveloping => ConnectedCount == 2;

        public int MissingTileX;
        public int MissingTileY;
        public TileOrientation CurrentMissingOrientation;
        public TileOrientation RequiredMissingOrientation;
        public int RotationsNeeded; // 1 or 2 minimum rotations
        public bool IsOneMoveAway => ConnectedCount == 3 && RotationsNeeded == 1;

        public string MissingCornerName;

        public string GetSummary()
        {
            if (IsClosed)
            {
                return $"Vertex ({U}, {V}): CLOSED SQUARE (4/4 connected)";
            }
            if (IsProbable)
            {
                string moveText = IsOneMoveAway ? "⚡ 1 MOVE AWAY!" : "2 moves away";
                return $"Vertex ({U}, {V}): PROBABLE ({moveText}) - Missing {MissingCornerName} tile at ({MissingTileX}, {MissingTileY}) needs {RequiredMissingOrientation} (current: {CurrentMissingOrientation})";
            }
            if (IsDeveloping)
            {
                return $"Vertex ({U}, {V}): Developing (2/4 connected)";
            }
            return $"Vertex ({U}, {V}): Open ({ConnectedCount}/4 connected)";
        }
    }

    /// <summary>
    /// Comprehensive summary of the entire 25-vertex board connection state.
    /// </summary>
    public class BoardAnalysisSummary
    {
        public int TotalClosedSquares;
        public int TotalProbableSquares;
        public int TotalDevelopingSquares;
        public readonly System.Collections.Generic.List<VertexConnectionReport> ClosedSquares = new System.Collections.Generic.List<VertexConnectionReport>();
        public readonly System.Collections.Generic.List<VertexConnectionReport> ProbableSquares = new System.Collections.Generic.List<VertexConnectionReport>();
        public readonly System.Collections.Generic.List<VertexConnectionReport> DevelopingSquares = new System.Collections.Generic.List<VertexConnectionReport>();

        public void Clear()
        {
            TotalClosedSquares = 0;
            TotalProbableSquares = 0;
            TotalDevelopingSquares = 0;
            ClosedSquares.Clear();
            ProbableSquares.Clear();
            DevelopingSquares.Clear();
        }
    }
}
