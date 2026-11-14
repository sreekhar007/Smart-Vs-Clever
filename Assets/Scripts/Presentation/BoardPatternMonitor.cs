using System;
using System.Collections.Generic;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;
using CleverVsSmart.Model;
using CleverVsSmart.Services;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    /// <summary>
    /// Observer interface for components that want to monitor board connection events.
    /// </summary>
    public interface IBoardPatternObserver
    {
        void OnSquareFormed(int u, int v, VertexConnectionReport report);
        void OnSquareBroken(int u, int v, VertexConnectionReport report);
        void OnProbableSquareDetected(int u, int v, VertexConnectionReport report);
        void OnBoardAnalysisUpdated(BoardAnalysisSummary summary);
    }

    /// <summary>
    /// Observer pattern monitoring component that continuously observes the entire board (all 25 vertices),
    /// detecting completed squares, broken squares, and all probable forming squares (hotspots).
    /// </summary>
    public class BoardPatternMonitor : MonoBehaviour
    {
        [Header("Live Board Metrics")]
        [SerializeField] private int activeClosedSquaresCount;
        [SerializeField] private int probableSquaresCount;
        [SerializeField] private int developingSquaresCount;

        [Header("Diagnostics & Settings")]
        [SerializeField] private bool verboseLogging = true;
        [SerializeField] private List<string> activeProbableHotspots = new List<string>();

        private IGridModel _gridModel;
        private SquareLoopEvaluator _evaluator;
        private readonly BoardAnalysisSummary _currentSummary = new BoardAnalysisSummary();
        private readonly Dictionary<(int u, int v), int> _previousVertexConnectedCounts = new Dictionary<(int u, int v), int>();
        private readonly List<IBoardPatternObserver> _observers = new List<IBoardPatternObserver>();

        // C# Events for Observers
        public event Action<int, int, VertexConnectionReport> OnSquareFormed;
        public event Action<int, int, VertexConnectionReport> OnSquareBroken;
        public event Action<int, int, VertexConnectionReport> OnProbableSquareDetected;
        public event Action<BoardAnalysisSummary> OnBoardAnalysisUpdated;

        public BoardAnalysisSummary CurrentSummary => _currentSummary;
        public int ActiveClosedSquaresCount => activeClosedSquaresCount;
        public int ProbableSquaresCount => probableSquaresCount;

        public void Initialize(IGridModel gridModel, SquareLoopEvaluator evaluator)
        {
            // Unsubscribe if previously bound
            if (_gridModel is GridBoardModel oldModel)
            {
                oldModel.OnTileRotated -= HandleTileRotated;
                oldModel.OnBoardInitialized -= HandleBoardInitialized;
            }

            _gridModel = gridModel;
            _evaluator = evaluator ?? new SquareLoopEvaluator();

            if (_gridModel is GridBoardModel newModel)
            {
                newModel.OnTileRotated += HandleTileRotated;
                newModel.OnBoardInitialized += HandleBoardInitialized;
            }

            AnalyzeBoard(notifyChanges: false);
        }

        private void OnDestroy()
        {
            if (_gridModel is GridBoardModel model)
            {
                model.OnTileRotated -= HandleTileRotated;
                model.OnBoardInitialized -= HandleBoardInitialized;
            }
        }

        public void RegisterObserver(IBoardPatternObserver observer)
        {
            if (observer != null && !_observers.Contains(observer))
            {
                _observers.Add(observer);
            }
        }

        public void UnregisterObserver(IBoardPatternObserver observer)
        {
            if (observer != null)
            {
                _observers.Remove(observer);
            }
        }

        private void HandleBoardInitialized()
        {
            _previousVertexConnectedCounts.Clear();
            AnalyzeBoard(notifyChanges: false);
        }

        private void HandleTileRotated(int x, int y, TileOrientation orientation, RotationDirection direction)
        {
            AnalyzeBoard(notifyChanges: true);
        }

        /// <summary>
        /// Analyzes all 25 vertices on the board and detects state changes.
        /// </summary>
        public void AnalyzeBoard(bool notifyChanges = true)
        {
            if (_gridModel == null || _evaluator == null) return;

            _evaluator.AnalyzeEntireBoard(_gridModel, _currentSummary);

            activeClosedSquaresCount = _currentSummary.TotalClosedSquares;
            probableSquaresCount = _currentSummary.TotalProbableSquares;
            developingSquaresCount = _currentSummary.TotalDevelopingSquares;

            activeProbableHotspots.Clear();
            foreach (var prob in _currentSummary.ProbableSquares)
            {
                activeProbableHotspots.Add(prob.GetSummary());
            }

            if (notifyChanges)
            {
                NotifyVertexTransitions();
            }
            else
            {
                // Just update baseline counts
                CacheCurrentVertexCounts();
            }

            // Notify whole-board summary observers
            for (int i = 0; i < _observers.Count; i++)
            {
                _observers[i]?.OnBoardAnalysisUpdated(_currentSummary);
            }
            OnBoardAnalysisUpdated?.Invoke(_currentSummary);
        }

        private void NotifyVertexTransitions()
        {
            int vertW = _gridModel.VertexWidth;
            int vertH = _gridModel.VertexHeight;

            for (int u = 0; u < vertW; u++)
            {
                for (int v = 0; v < vertH; v++)
                {
                    var report = _evaluator.EvaluateVertexConnection(_gridModel, u, v);
                    var key = (u, v);
                    int prevCount = _previousVertexConnectedCounts.TryGetValue(key, out int count) ? count : 0;
                    int curCount = report.ConnectedCount;

                    if (prevCount != curCount)
                    {
                        // 1. Newly Closed Square (became 4)
                        if (curCount == 4 && prevCount < 4)
                        {
                            if (verboseLogging)
                            {
                                Debug.Log($"<color=#00FFCC><b>[BOARD OBSERVER] 🎯 Closed Square Formed at Vertex ({u}, {v})!</b></color>");
                            }
                            for (int i = 0; i < _observers.Count; i++)
                            {
                                _observers[i]?.OnSquareFormed(u, v, report);
                            }
                            OnSquareFormed?.Invoke(u, v, report);
                        }
                        // 2. Broken Square (was 4, now less)
                        else if (prevCount == 4 && curCount < 4)
                        {
                            if (verboseLogging)
                            {
                                Debug.Log($"<color=#FF8800><b>[BOARD OBSERVER] 💔 Square at Vertex ({u}, {v}) was BROKEN!</b></color>");
                            }
                            for (int i = 0; i < _observers.Count; i++)
                            {
                                _observers[i]?.OnSquareBroken(u, v, report);
                            }
                            OnSquareBroken?.Invoke(u, v, report);
                        }
                        // 3. Probable Square Formed (became 3)
                        else if (curCount == 3 && prevCount < 3)
                        {
                            if (verboseLogging)
                            {
                                string alertText = report.IsOneMoveAway ? "⚡ IMMEDIATE THREAT: 1 MOVE AWAY!" : "2 moves away";
                                Debug.Log($"<color=#FFE600><b>[BOARD OBSERVER] ⚡ PROBABLE SQUARE DETECTED at Vertex ({u}, {v})! ({alertText})\n" +
                                          $"   Missing {report.MissingCornerName} tile at ({report.MissingTileX}, {report.MissingTileY}) needs {report.RequiredMissingOrientation} (current: {report.CurrentMissingOrientation})</b></color>");
                            }
                            for (int i = 0; i < _observers.Count; i++)
                            {
                                _observers[i]?.OnProbableSquareDetected(u, v, report);
                            }
                            OnProbableSquareDetected?.Invoke(u, v, report);
                        }

                        _previousVertexConnectedCounts[key] = curCount;
                    }
                }
            }
        }

        private void CacheCurrentVertexCounts()
        {
            _previousVertexConnectedCounts.Clear();
            int vertW = _gridModel.VertexWidth;
            int vertH = _gridModel.VertexHeight;
            for (int u = 0; u < vertW; u++)
            {
                for (int v = 0; v < vertH; v++)
                {
                    var report = _evaluator.EvaluateVertexConnection(_gridModel, u, v);
                    _previousVertexConnectedCounts[(u, v)] = report.ConnectedCount;
                }
            }
        }

        #region Context Menu Diagnostics

        [ContextMenu("Debug: Analyze Entire Board Now")]
        public void LogBoardAnalysis()
        {
            AnalyzeBoard(notifyChanges: false);
            Debug.Log($"<color=#00E5FF><b>═══════════════════════════════════════════════════════════════════\n" +
                      $"📊 [BOARD PATTERN MONITOR: ENTIRE BOARD ANALYSIS (25 VERTICES)]\n" +
                      $"Total Closed Squares (4/4):    {activeClosedSquaresCount}\n" +
                      $"Total Probable Squares (3/4):  {probableSquaresCount}\n" +
                      $"Total Developing Squares (2/4):{developingSquaresCount}\n" +
                      $"═══════════════════════════════════════════════════════════════════</b></color>");

            if (activeClosedSquaresCount > 0)
            {
                foreach (var c in _currentSummary.ClosedSquares)
                {
                    Debug.Log($"<color=#00FF88>   ✔ Closed Square at Vertex ({c.U}, {c.V})</color>");
                }
            }

            if (probableSquaresCount > 0)
            {
                foreach (var p in _currentSummary.ProbableSquares)
                {
                    string badge = p.IsOneMoveAway ? "<color=#FFD700>[1 MOVE AWAY]</color>" : "[2 MOVES]";
                    Debug.Log($"<color=#FFE600>   ⚡ {badge} Vertex ({p.U}, {p.V}): Missing {p.MissingCornerName} tile ({p.MissingTileX}, {p.MissingTileY}) -> Needs {p.RequiredMissingOrientation} (currently {p.CurrentMissingOrientation})</color>");
                }
            }
        }

        [ContextMenu("Debug: Log All Probable Forming Squares")]
        public void LogProbableSquares()
        {
            AnalyzeBoard(notifyChanges: false);
            if (probableSquaresCount == 0)
            {
                Debug.Log("<color=#AAAAAA>[BOARD MONITOR] No 3/4 probable squares on the board currently.</color>");
                return;
            }

            Debug.Log($"<color=#FFE600><b>⚡ [BOARD MONITOR] Found {probableSquaresCount} Probable Forming Squares:</b></color>");
            foreach (var p in _currentSummary.ProbableSquares)
            {
                Debug.Log($"<color=#FFE600>   • {p.GetSummary()}</color>");
            }
        }

        #endregion
    }
}
