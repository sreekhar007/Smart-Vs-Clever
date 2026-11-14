using System;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.StateMachine;
using CleverVsSmart.Model;
using CleverVsSmart.Services;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    [Serializable]
    public class PlayerLiveStats
    {
        public PlayerId Player;
        public string PlayerName;
        public int Score;
        public int Multiplier = 1;
        public int MovesCount;
        public int SquaresFormed;
        public int TrapsHit;
        public int CoinsClaimed;
        public int GemsClaimed;
        public int StarsClaimed;
        public int BonusMovesAwarded;

        public void Reset(PlayerId player, string name)
        {
            Player = player;
            PlayerName = name;
            Score = 0;
            Multiplier = 1;
            MovesCount = 0;
            SquaresFormed = 0;
            TrapsHit = 0;
            CoinsClaimed = 0;
            GemsClaimed = 0;
            StarsClaimed = 0;
            BonusMovesAwarded = 0;
        }
    }

    /// <summary>
    /// Observer pattern component that monitors player movements, square completions,
    /// and live scores, printing real-time audit trails and scoreboards to the console.
    /// </summary>
    public class LiveMatchScoreObserver : MonoBehaviour, IBoardPatternObserver
    {
        [Header("Player 1 (Smart - Blue) Live Stats")]
        [SerializeField] private PlayerLiveStats p1Stats = new PlayerLiveStats { Player = PlayerId.Smart, PlayerName = "Player 1 (Smart)" };

        [Header("Player 2 (Clever - Red) Live Stats")]
        [SerializeField] private PlayerLiveStats p2Stats = new PlayerLiveStats { Player = PlayerId.Clever, PlayerName = "Player 2 (Clever)" };

        [Header("Live Match Status")]
        [SerializeField] private int totalMovesCount;
        [SerializeField] private string currentLeaderSummary = "Tied at 0 pts";
        [SerializeField] private bool verboseConsoleOutput = true;

        private MatchContext _context;
        private BoardPatternMonitor _boardMonitor;

        public PlayerLiveStats P1Stats => p1Stats;
        public PlayerLiveStats P2Stats => p2Stats;
        public int TotalMovesCount => totalMovesCount;
        public string CurrentLeaderSummary => currentLeaderSummary;

        public void Initialize(MatchContext context, BoardPatternMonitor boardMonitor)
        {
            UnsubscribeAll();

            _context = context;
            _boardMonitor = boardMonitor;

            p1Stats.Reset(PlayerId.Smart, "Player 1 (Smart)");
            p2Stats.Reset(PlayerId.Clever, "Player 2 (Clever)");
            totalMovesCount = 0;
            currentLeaderSummary = "Tied at 0 pts";

            if (_context != null)
            {
                if (_context.ScoreService != null)
                {
                    _context.ScoreService.OnScoreChanged += HandleScoreChanged;
                    _context.ScoreService.OnMultiplierChanged += HandleMultiplierChanged;
                }

                if (_context.Grid != null)
                {
                    _context.Grid.OnTileRotated += HandleTileRotated;
                    _context.Grid.OnVertexStateChanged += HandleVertexStateChanged;
                    _context.Grid.OnBoardInitialized += HandleBoardInitialized;
                }

                _context.OnMatchOver += HandleMatchOver;
                _context.OnBonusTurnGranted += HandleBonusTurnGranted;
            }

            if (_boardMonitor != null)
            {
                _boardMonitor.RegisterObserver(this);
            }

            PrintMatchStartBanner();
        }

        private void OnDestroy()
        {
            UnsubscribeAll();
        }

        private void UnsubscribeAll()
        {
            if (_context != null)
            {
                if (_context.ScoreService != null)
                {
                    _context.ScoreService.OnScoreChanged -= HandleScoreChanged;
                    _context.ScoreService.OnMultiplierChanged -= HandleMultiplierChanged;
                }

                if (_context.Grid != null)
                {
                    _context.Grid.OnTileRotated -= HandleTileRotated;
                    _context.Grid.OnVertexStateChanged -= HandleVertexStateChanged;
                    _context.Grid.OnBoardInitialized -= HandleBoardInitialized;
                }

                _context.OnMatchOver -= HandleMatchOver;
                _context.OnBonusTurnGranted -= HandleBonusTurnGranted;
            }

            if (_boardMonitor != null)
            {
                _boardMonitor.UnregisterObserver(this);
            }
        }

        private void HandleBonusTurnGranted(PlayerId player, int newSquaresCount)
        {
            var stats = player == PlayerId.Smart ? p1Stats : p2Stats;
            stats.BonusMovesAwarded += newSquaresCount;
            if (verboseConsoleOutput)
            {
                Debug.Log($"<color=#FFD700><b>🎯 [STATS OBSERVER] {stats.PlayerName} awarded {newSquaresCount} bonus move(s)! Total combo streak moves this match: {stats.BonusMovesAwarded}</b></color>");
            }
        }

        private void HandleBoardInitialized()
        {
            p1Stats.Reset(PlayerId.Smart, "Player 1 (Smart)");
            p2Stats.Reset(PlayerId.Clever, "Player 2 (Clever)");
            totalMovesCount = 0;
            UpdateLeaderSummary();
        }

        private void HandleTileRotated(int x, int y, TileOrientation orientation, RotationDirection direction)
        {
            totalMovesCount++;
            PlayerId activePlayer = _context?.TurnService?.CurrentPlayer ?? PlayerId.Smart;
            var stats = activePlayer == PlayerId.Smart ? p1Stats : p2Stats;
            stats.MovesCount++;

            if (verboseConsoleOutput)
            {
                string pColor = activePlayer == PlayerId.Smart ? "#00E5FF" : "#FF5533";
                string pName = activePlayer == PlayerId.Smart ? "🔵 Player 1 (Smart)" : "🔴 Player 2 (Clever)";
                string dirStr = direction == RotationDirection.CounterClockwise ? "Anti-Clockwise ↺" : "Clockwise ↻";

                Debug.Log($"<color={pColor}><b>[MOVE #{totalMovesCount}] {pName} rotated Tile ({x}, {y}) {dirStr} (Orientation: {orientation})</b></color>");
            }
        }

        private void HandleScoreChanged(PlayerId player, int newScore, int delta)
        {
            var stats = player == PlayerId.Smart ? p1Stats : p2Stats;
            stats.Score = newScore;
            UpdateLeaderSummary();

            if (verboseConsoleOutput)
            {
                PrintLiveScoreboard();
            }
        }

        private void HandleMultiplierChanged(PlayerId player, int multiplier)
        {
            var stats = player == PlayerId.Smart ? p1Stats : p2Stats;
            stats.Multiplier = multiplier;

            if (verboseConsoleOutput && multiplier > 1)
            {
                string pName = player == PlayerId.Smart ? "🔵 Player 1" : "🔴 Player 2";
                Debug.Log($"<color=#FFD700><b>⭐ [MULTIPLIER ACTIVE] {pName} now has a {multiplier}X SCORE MULTIPLIER on next reward!</b></color>");
            }
        }

        private void HandleVertexStateChanged(int u, int v, TokenType token, VertexState state, int pointDelta)
        {
            PlayerId activePlayer = _context?.TurnService?.CurrentPlayer ?? PlayerId.Smart;
            var stats = activePlayer == PlayerId.Smart ? p1Stats : p2Stats;

            switch (token)
            {
                case TokenType.PlusOne:
                    stats.CoinsClaimed++;
                    break;
                case TokenType.PlusTwo:
                    stats.GemsClaimed++;
                    break;
                case TokenType.DoubleBonus:
                    stats.StarsClaimed++;
                    break;
                case TokenType.SkullTrap:
                case TokenType.UsedTrap:
                    stats.TrapsHit++;
                    break;
            }
        }

        #region IBoardPatternObserver Implementation

        public void OnSquareFormed(int u, int v, VertexConnectionReport report)
        {
            PlayerId activePlayer = _context?.TurnService?.CurrentPlayer ?? PlayerId.Smart;
            var stats = activePlayer == PlayerId.Smart ? p1Stats : p2Stats;
            stats.SquaresFormed++;

            string pColor = activePlayer == PlayerId.Smart ? "#00E5FF" : "#FF5533";
            string pName = activePlayer == PlayerId.Smart ? "🔵 Player 1 (Smart)" : "🔴 Player 2 (Clever)";

            Debug.Log($"<color={pColor}><b>🎯 [OBSERVER: SQUARE FORMED!] {pName} closed a perfect square at Vertex ({u}, {v})! (Total P1: {p1Stats.SquaresFormed}, P2: {p2Stats.SquaresFormed})</b></color>");
        }

        public void OnSquareBroken(int u, int v, VertexConnectionReport report)
        {
            PlayerId activePlayer = _context?.TurnService?.CurrentPlayer ?? PlayerId.Smart;
            string pName = activePlayer == PlayerId.Smart ? "Player 1" : "Player 2";
            Debug.Log($"<color=#AAAAAA><b>💔 [OBSERVER: SQUARE BROKEN] Square at Vertex ({u}, {v}) was broken by {pName}'s rotation.</b></color>");
        }

        public void OnProbableSquareDetected(int u, int v, VertexConnectionReport report)
        {
            // Probable square alert
            string moveText = report.IsOneMoveAway ? "⚡ IMMEDIATE 1-MOVE OPPORTUNITY" : "2 moves away";
            Debug.Log($"<color=#FFE600><b>⚡ [OBSERVER: PROBABLE SQUARE DETECTED] Vertex ({u}, {v}) is 3/4 formed! ({moveText})\n" +
                      $"   Rotate {report.MissingCornerName} tile at ({report.MissingTileX}, {report.MissingTileY}) to complete!</b></color>");
        }

        public void OnBoardAnalysisUpdated(BoardAnalysisSummary summary) { }

        #endregion

        private void UpdateLeaderSummary()
        {
            if (p1Stats.Score > p2Stats.Score)
            {
                int diff = p1Stats.Score - p2Stats.Score;
                currentLeaderSummary = $"🔵 Player 1 (Smart) LEADS by +{diff} pt{(diff > 1 ? "s" : "")}";
            }
            else if (p2Stats.Score > p1Stats.Score)
            {
                int diff = p2Stats.Score - p1Stats.Score;
                currentLeaderSummary = $"🔴 Player 2 (Clever) LEADS by +{diff} pt{(diff > 1 ? "s" : "")}";
            }
            else
            {
                currentLeaderSummary = $"⚖️ TIED at {p1Stats.Score} pts";
            }
        }

        public void PrintMatchStartBanner()
        {
            if (_context?.Grid == null) return;
            int coins = _context.Grid.CountRemainingHiddenTokens(TokenType.PlusOne);
            int gems = _context.Grid.CountRemainingHiddenTokens(TokenType.PlusTwo);
            int stars = _context.Grid.CountRemainingHiddenTokens(TokenType.DoubleBonus);
            int skulls = _context.Grid.CountRemainingHiddenTokens(TokenType.SkullTrap);

            Debug.Log($"<color=#00E5FF><b>══════════════════════════════════════════════════════════════════════════\n" +
                      $"🎮 [MATCH INITIALIZED: CLEVER vs SMART]\n" +
                      $"• Board: 6x6 Movable Tiles (36 pieces)  |  5x5 Vertices (25 Hidden Tokens)\n" +
                      $"• Token Distribution: {coins} Coins (+1), {gems} Gems (+2), {stars} Stars (2x), {skulls} Skull Traps (-2)\n" +
                      $"• Controls:\n" +
                      $"    🔵 Player 1 (Smart):  A (Anti-Clockwise ↺)  |  D (Clockwise ↻)\n" +
                      $"    🔴 Player 2 (Clever): W (Anti-Clockwise ↺)  |  S (Clockwise ↻)\n" +
                      $"    🧭 Navigation: Arrow Keys (Select any Tile)\n" +
                      $"• Rule: 1-Turn Tile Freeze active (prevents immediate undo deadlocks)!\n" +
                      $"══════════════════════════════════════════════════════════════════════════</b></color>");
        }

        [ContextMenu("Debug: Print Live Scoreboard")]
        public void PrintLiveScoreboard()
        {
            string m1 = p1Stats.Multiplier > 1 ? $" <color=#FFD700>({p1Stats.Multiplier}x Multiplier)</color>" : "";
            string m2 = p2Stats.Multiplier > 1 ? $" <color=#FFD700>({p2Stats.Multiplier}x Multiplier)</color>" : "";

            Debug.Log($"<color=#00E5FF><b>╔══════════════════════════════════════════════════════════════════════╗\n" +
                      $"║ 📊 [LIVE SCOREBOARD] Move #{totalMovesCount}                                     \n" +
                      $"║ 🔵 Player 1 (Smart):  {p1Stats.Score,3} pts{m1,-24} | Squares: {p1Stats.SquaresFormed} | Moves: {p1Stats.MovesCount}\n" +
                      $"║ 🔴 Player 2 (Clever): {p2Stats.Score,3} pts{m2,-24} | Squares: {p2Stats.SquaresFormed} | Moves: {p2Stats.MovesCount}\n" +
                      $"║ 🏆 Status: {currentLeaderSummary}\n" +
                      $"╚══════════════════════════════════════════════════════════════════════╝</b></color>");
        }

        private void HandleMatchOver(PlayerId? winner)
        {
            string winnerHeader;
            if (winner.HasValue)
            {
                winnerHeader = winner.Value == PlayerId.Smart
                    ? "🏆🔵 PLAYER 1 (SMART) WINS THE MATCH! 🔵🏆"
                    : "🏆🔴 PLAYER 2 (CLEVER) WINS THE MATCH! 🔴🏆";
            }
            else
            {
                winnerHeader = "⚖️ IT'S A DRAW! ⚖️";
            }

            Debug.Log($"<color=#FFD700><b>══════════════════════════════════════════════════════════════════════════\n" +
                      $"🏁 [MATCH FINISHED - FINAL STANDINGS]\n" +
                      $"{winnerHeader}\n\n" +
                      $"Final Score:\n" +
                      $"  🔵 Player 1 (Smart):  {p1Stats.Score} pts (Squares: {p1Stats.SquaresFormed}, Coins: {p1Stats.CoinsClaimed}, Gems: {p1Stats.GemsClaimed}, Stars: {p1Stats.StarsClaimed}, Traps: {p1Stats.TrapsHit})\n" +
                      $"  🔴 Player 2 (Clever): {p2Stats.Score} pts (Squares: {p2Stats.SquaresFormed}, Coins: {p2Stats.CoinsClaimed}, Gems: {p2Stats.GemsClaimed}, Stars: {p2Stats.StarsClaimed}, Traps: {p2Stats.TrapsHit})\n" +
                      $"Total Moves Played: {totalMovesCount}\n" +
                      $"══════════════════════════════════════════════════════════════════════════</b></color>");
        }
    }
}
