using System;
using CleverVsSmart.Commands;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;
using CleverVsSmart.Model;
using CleverVsSmart.Services;
using UnityEngine;

namespace CleverVsSmart.Core.StateMachine
{
    public class MatchContext
    {
        public GridBoardModel Grid { get; }
        public SquareLoopEvaluator Evaluator { get; }
        public ScoreService ScoreService { get; }
        public TurnService TurnService { get; }
        public GameStateManager StateMachine { get; }

        public (int x, int y)? LockedTile { get; private set; } = null;
        public bool EnforceTileFreeze { get; set; } = true;

        public event Action<PlayerId?> OnMatchOver; // null = Draw
        public event Action<int, int> OnTileLocked; // (x, y)
        public event Action OnTileUnlocked;
        public event Action<PlayerId, int> OnBonusTurnGranted; // (player, newSquaresCount)

        public MatchContext(GridBoardModel grid, SquareLoopEvaluator evaluator, ScoreService scoreService, TurnService turnService, GameStateManager stateMachine)
        {
            Grid = grid;
            Evaluator = evaluator;
            ScoreService = scoreService;
            TurnService = turnService;
            StateMachine = stateMachine;
        }

        public void SetLockedTile(int x, int y)
        {
            LockedTile = (x, y);
            OnTileLocked?.Invoke(x, y);
        }

        public void ClearLockedTile()
        {
            LockedTile = null;
            OnTileUnlocked?.Invoke();
        }

        public void TriggerBonusTurnGranted(PlayerId player, int newSquaresCount)
        {
            OnBonusTurnGranted?.Invoke(player, newSquaresCount);
        }

        public void TriggerMatchOver(PlayerId? winner)
        {
            OnMatchOver?.Invoke(winner);
        }
    }

    public class MatchSetupState : IGameState
    {
        private readonly MatchContext _context;
        private readonly int _seed;

        public MatchSetupState(MatchContext context, int seed = -1)
        {
            _context = context;
            _seed = seed;
        }

        public void Enter()
        {
            _context.ClearLockedTile();
            _context.ScoreService.Reset();
            // Only initialize if grid has not already been populated for this match
            if (_context.Grid.GetTile(0, 0) == null)
            {
                _context.Grid.InitializeGrid(_seed);
            }
            _context.StateMachine.ChangeState(new PlayerTurnState(_context));
        }

        public void Update(float deltaTime) { }
        public void Exit() { }
    }

    public class PlayerTurnState : IGameState
    {
        private readonly MatchContext _context;
        private bool _hasMoved = false;

        public bool HasMoved => _hasMoved;

        public PlayerTurnState(MatchContext context)
        {
            _context = context;
        }

        public void Enter()
        {
            _hasMoved = false;
            _context.TurnService.StartTurn();
            _context.TurnService.OnTurnTimeExpired += HandleTurnTimeout;
        }

        public void Update(float deltaTime)
        {
            _context.TurnService.Tick(deltaTime);
        }

        public void Exit()
        {
            _context.TurnService.OnTurnTimeExpired -= HandleTurnTimeout;
            _context.TurnService.EndTurn();
        }

        public bool SubmitRotationCommand(RotateTileCommand command)
        {
            if (command == null) return false;

            // Reject if player has already moved during this turn (strictly 1 move per turn)
            if (_hasMoved)
            {
                Debug.LogWarning("[PlayerTurnState] Move rejected: Exactly ONE move is allowed per turn!");
                return false;
            }

            // Reject if player does not match active turn player
            if (command.Player != _context.TurnService.CurrentPlayer)
            {
                Debug.LogWarning($"[PlayerTurnState] Move rejected: Not {command.Player}'s turn! Current player is {_context.TurnService.CurrentPlayer}");
                return false;
            }

            // Enforce 1-Turn Tile Freeze Rule: cannot rotate opponent's immediately preceding tile
            if (_context.EnforceTileFreeze && _context.LockedTile.HasValue && _context.LockedTile.Value.x == command.X && _context.LockedTile.Value.y == command.Y)
            {
                return false;
            }

            bool success = command.Execute();
            if (success)
            {
                _hasMoved = true;
                _context.SetLockedTile(command.X, command.Y);
                _context.StateMachine.ChangeState(new ResolvingSquaresState(_context, command.X, command.Y, command.Player));
                return true;
            }
            return false;
        }

        private void HandleTurnTimeout()
        {
            // Auto switch turn if player runs out of time
            _context.TurnService.SwitchTurn();
        }
    }

    public class ResolvingSquaresState : IGameState
    {
        private readonly MatchContext _context;
        private readonly int _tileX;
        private readonly int _tileY;
        private readonly PlayerId _actingPlayer;
        private int _newSquaresFormedCount = 0;

        public ResolvingSquaresState(MatchContext context, int tileX, int tileY, PlayerId actingPlayer)
        {
            _context = context;
            _tileX = tileX;
            _tileY = tileY;
            _actingPlayer = actingPlayer;
            _newSquaresFormedCount = 0;
        }

        public void Enter()
        {
            ResolveSquares();
            CheckMatchCompletion();
        }

        public void Update(float deltaTime) { }
        public void Exit() { }

        private void ResolveSquares()
        {
            var grid = _context.Grid;
            var evaluator = _context.Evaluator;
            string playerName = _actingPlayer == PlayerId.Smart ? "PLAYER 1 (SMART)" : "PLAYER 2 (CLEVER)";
            bool anySquareChanged = false;

            // Full-board scan across all 25 vertices (0,0) through (4,4)
            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    var vertex = grid.GetVertex(u, v);
                    if (vertex == null) continue;

                    bool isClosedNow = evaluator.EvaluateVertexSquare(grid, u, v);
                    bool wasClosed = vertex.IsClosedSquare;

                    if (isClosedNow && !wasClosed)
                    {
                        anySquareChanged = true;
                        vertex.SetClosedSquare(true);

                        SquareLoopEvaluator.GetSurroundingTileCoords(u, v, out var bl, out var br, out var tr, out var tl);
                        string tilesDesc = $"[BL:({bl.x},{bl.y}), BR:({br.x},{br.y}), TR:({tr.x},{tr.y}), TL:({tl.x},{tl.y})]";

                        if (vertex.State == VertexState.Hidden)
                        {
                            _newSquaresFormedCount++;
                            int currentMultiplier = _context.ScoreService.GetMultiplier(_actingPlayer);
                            int result = vertex.Reveal();

                            if (result == 100)
                            {
                                // 2x Multiplier star claimed!
                                _context.ScoreService.ApplyMultiplier(_actingPlayer, 2);
                                grid.NotifyVertexStateChanged(u, v, vertex.CurrentToken, vertex.State, 0);

                                Debug.Log($"<color=#FFD700><b>═══════════════════════════════════════════════════════════════════\n" +
                                          $"⭐ [PERFECT SQUARE COMPLETED: 2x STAR MULTIPLIER!]\n" +
                                          $"🏆 Completed by: {playerName}\n" +
                                          $"📍 Vertex: ({u}, {v}) | Formed by 4 Tiles: {tilesDesc}\n" +
                                          $"🎁 Reward: 2X STAR MULTIPLIER! {playerName}'s next score will be doubled!\n" +
                                          $"═══════════════════════════════════════════════════════════════════</b></color>");
                            }
                            else if (result == -2)
                            {
                                // Skull trap penalty!
                                _context.ScoreService.AddScore(_actingPlayer, -2);
                                grid.NotifyVertexStateChanged(u, v, vertex.CurrentToken, vertex.State, -2);

                                Debug.Log($"<color=#FF4444><b>═══════════════════════════════════════════════════════════════════\n" +
                                          $"💀 [PERFECT SQUARE COMPLETED: SKULL TRAP PENALTY!]\n" +
                                          $"⚠️ Triggered by: {playerName}\n" +
                                          $"📍 Vertex: ({u}, {v}) | Formed by 4 Tiles: {tilesDesc}\n" +
                                          $"💥 Penalty: -2 Points to {playerName}!\n" +
                                          $"═══════════════════════════════════════════════════════════════════</b></color>");
                            }
                            else
                            {
                                // Coin (+1) or Gem (+2)
                                string tokenName = result == 2 ? "💎 GEM (+2 Pts)" : "🪙 COIN (+1 Pt)";
                                int pointsAwarded = result * currentMultiplier;
                                _context.ScoreService.AddScore(_actingPlayer, result);
                                grid.NotifyVertexStateChanged(u, v, vertex.CurrentToken, vertex.State, pointsAwarded);

                                string multText = currentMultiplier > 1 ? $" (Multiplied by {currentMultiplier}x -> +{pointsAwarded} pts!)" : $" (+{pointsAwarded} pts)";
                                Debug.Log($"<color=#00FF88><b>═══════════════════════════════════════════════════════════════════\n" +
                                          $"🎉 [PERFECT SQUARE COMPLETED!]\n" +
                                          $"🏆 Completed by: {playerName}\n" +
                                          $"📍 Vertex: ({u}, {v}) | Formed by 4 Tiles: {tilesDesc}\n" +
                                          $"🎁 Reward: {tokenName}{multText} awarded to {playerName}!\n" +
                                          $"═══════════════════════════════════════════════════════════════════</b></color>");
                            }
                        }
                        else
                        {
                            // Already opened vertex re-closed -> -1 TRAP!
                            _context.ScoreService.AddScore(_actingPlayer, -1);
                            grid.NotifyVertexStateChanged(u, v, TokenType.UsedTrap, VertexState.UsedHazard, -1);

                            Debug.Log($"<color=#FF8800><b>═══════════════════════════════════════════════════════════════════\n" +
                                      $"⚠️ [PERFECT SQUARE RE-CLOSED: USED TRAP HAZARD!]\n" +
                                      $"⚠️ Triggered by: {playerName}\n" +
                                      $"📍 Vertex: ({u}, {v}) | Formed by 4 Tiles: {tilesDesc}\n" +
                                      $"💥 Penalty: -1 Point to {playerName}!\n" +
                                      $"═══════════════════════════════════════════════════════════════════</b></color>");
                        }
                    }
                    else if (!isClosedNow && wasClosed)
                    {
                        anySquareChanged = true;
                        vertex.SetClosedSquare(false);
                        Debug.Log($"<color=#AAAAAA><b>[SQUARE BROKEN]</b> Vertex ({u}, {v}) loop was broken by {playerName}'s move.</color>");
                    }
                }
            }

            if (anySquareChanged)
            {
                int p1Score = _context.ScoreService.GetScore(PlayerId.Smart);
                int p1Mult = _context.ScoreService.GetMultiplier(PlayerId.Smart);
                int p2Score = _context.ScoreService.GetScore(PlayerId.Clever);
                int p2Mult = _context.ScoreService.GetMultiplier(PlayerId.Clever);

                Debug.Log($"<color=#00E5FF><b>📊 [SCOREBOARD] Player 1 (Smart): {p1Score} pts (Mult: {p1Mult}x)  |  Player 2 (Clever): {p2Score} pts (Mult: {p2Mult}x)</b></color>");
            }
        }

        private void CheckMatchCompletion()
        {
            int remainingCoins = _context.Grid.CountRemainingHiddenTokens(TokenType.PlusOne);
            int remainingGems = _context.Grid.CountRemainingHiddenTokens(TokenType.PlusTwo);
            int remainingStars = _context.Grid.CountRemainingHiddenTokens(TokenType.DoubleBonus);

            // Match ends when all positive reward tokens (+1, +2, 2x) are claimed!
            if (remainingCoins == 0 && remainingGems == 0 && remainingStars == 0)
            {
                Debug.Log("<color=#FFD700><b>[MATCH COMPLETED!]</b> All positive reward tokens have been claimed from the board!</color>");
                _context.StateMachine.ChangeState(new MatchOverState(_context));
            }
            else if (_newSquaresFormedCount > 0)
            {
                string playerName = _actingPlayer == PlayerId.Smart ? "PLAYER 1 (SMART)" : "PLAYER 2 (CLEVER)";
                Debug.Log($"<color=#FFD700><b>═══════════════════════════════════════════════════════════════════\n" +
                          $"🔥 [COMBO! EXTRA MOVE GRANTED!]\n" +
                          $"🏆 {playerName} formed {_newSquaresFormedCount} NEW square(s)!\n" +
                          $"🔓 All board tiles unfrozen! Cooldown cleared!\n" +
                          $"🎯 {playerName} receives an EXTRA MOVE! Streak active!\n" +
                          $"═══════════════════════════════════════════════════════════════════</b></color>");

                // 1. Unfreeze all tiles across the board (clears 1-turn move lock)
                _context.ClearLockedTile();

                // 2. Broadcast bonus turn event to UI and listeners
                _context.TriggerBonusTurnGranted(_actingPlayer, _newSquaresFormedCount);

                // 3. Keep current player active and restart their turn
                _context.StateMachine.ChangeState(new PlayerTurnState(_context));
            }
            else
            {
                // Switch turn to opponent of the acting player
                PlayerId nextPlayer = _actingPlayer == PlayerId.Smart ? PlayerId.Clever : PlayerId.Smart;
                _context.TurnService.SetPlayer(nextPlayer);
                _context.StateMachine.ChangeState(new PlayerTurnState(_context));
            }
        }
    }

    public class MatchOverState : IGameState
    {
        private readonly MatchContext _context;

        public MatchOverState(MatchContext context)
        {
            _context = context;
        }

        public void Enter()
        {
            int smartScore = _context.ScoreService.GetScore(PlayerId.Smart);
            int cleverScore = _context.ScoreService.GetScore(PlayerId.Clever);

            PlayerId? winner = null;
            if (smartScore > cleverScore) winner = PlayerId.Smart;
            else if (cleverScore > smartScore) winner = PlayerId.Clever;

            _context.TriggerMatchOver(winner);
        }

        public void Update(float deltaTime) { }
        public void Exit() { }
    }
}
