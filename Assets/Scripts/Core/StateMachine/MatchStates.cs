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
        public PlayerId? LockedByPlayer { get; private set; } = null;
        public bool EnforceTileFreeze { get; set; } = true;

        // Match Countdown Timer
        public float RemainingMatchTime { get; private set; } = 300f; // Default 5 minutes
        public bool IsAuthoritativeTimer { get; set; } = true;
        public event Action<float> OnMatchTimerUpdated;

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
            RemainingMatchTime = 300f;
        }

        public void TickMatchTime(float dt)
        {
            if (RemainingMatchTime > 0f)
            {
                if (!IsAuthoritativeTimer)
                {
                    // Online Client: tick visually down to 0.1s, but wait for Host's authoritative MatchOver packet
                    RemainingMatchTime = Mathf.Max(0.1f, RemainingMatchTime - dt);
                    OnMatchTimerUpdated?.Invoke(RemainingMatchTime);
                    return;
                }

                RemainingMatchTime = Mathf.Max(0f, RemainingMatchTime - dt);
                OnMatchTimerUpdated?.Invoke(RemainingMatchTime);
                if (RemainingMatchTime <= 0f)
                {
                    // Time up -> End active turns and transition to MatchOverState immediately
                    RemainingMatchTime = 0f;
                    TurnService?.EndTurn();
                    StateMachine?.ChangeState(new MatchOverState(this));
                }
            }
        }

        public void SetRemainingMatchTimeDirect(float time)
        {
            RemainingMatchTime = time;
            OnMatchTimerUpdated?.Invoke(RemainingMatchTime);
        }

        public PlayerId? GetLeadingPlayer()
        {
            int sScore = ScoreService.GetScore(PlayerId.Smart);
            int cScore = ScoreService.GetScore(PlayerId.Clever);
            if (sScore > cScore) return PlayerId.Smart;
            if (cScore > sScore) return PlayerId.Clever;
            return null;
        }

        public void SetLockedTile(int x, int y, PlayerId player = PlayerId.Smart)
        {
            LockedTile = (x, y);
            LockedByPlayer = player;
            OnTileLocked?.Invoke(x, y);
        }

        public void ClearLockedTile()
        {
            LockedTile = null;
            LockedByPlayer = null;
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

    public class MatchInitState : IGameState
    {
        private readonly MatchContext _context;

        public MatchInitState(MatchContext context)
        {
            _context = context;
        }

        public void Enter()
        {
            _context.TurnService.SetPlayer(PlayerId.Smart);
            _context.StateMachine.ChangeState(new PlayerTurnState(_context));
        }

        public void Update(float deltaTime) { }
        public void Exit() { }
    }

    public class PlayerTurnState : IGameState
    {
        private readonly MatchContext _context;
        private readonly bool _isContinuation;
        private bool _hasMoved;

        public PlayerTurnState(MatchContext context, bool isContinuation = false)
        {
            _context = context;
            _isContinuation = isContinuation;
        }

        public void Enter()
        {
            _hasMoved = false;
            if (!_isContinuation)
            {
                _context.TurnService.StartTurn();
            }
            else
            {
                _context.TurnService.ResumeTurn();
            }
            _context.TurnService.OnTurnTimeExpired += HandleTurnTimeout;
        }

        public void Update(float deltaTime)
        {
            _context.TurnService.Tick(deltaTime);
        }

        public void Exit()
        {
            _context.TurnService.OnTurnTimeExpired -= HandleTurnTimeout;
            // NOTE: Do not call EndTurn() here, as state may transition to square resolution during a bonus streak.
        }

        public bool SubmitRotationCommand(RotateTileCommand command)
        {
            if (command == null) return false;

            if (_hasMoved || !_context.TurnService.HasMovesRemaining)
            {
                Debug.LogWarning("[PlayerTurnState] Move rejected: No remaining moves!");
                return false;
            }

            if (command.Player != _context.TurnService.CurrentPlayer)
            {
                Debug.LogWarning($"[PlayerTurnState] Move rejected: Not {command.Player}'s turn! Current is {_context.TurnService.CurrentPlayer}");
                return false;
            }

            // Tile freeze check: Only restricts the OPPONENT, never the active player on bonus moves!
            if (_context.EnforceTileFreeze && _context.LockedTile.HasValue &&
                _context.LockedTile.Value.x == command.X && _context.LockedTile.Value.y == command.Y)
            {
                if (command.Player != _context.LockedByPlayer)
                {
                    return false;
                }
            }

            bool success = command.Execute();
            if (success)
            {
                _hasMoved = true;
                _context.TurnService.ConsumeMove();

                // Check and consume mystery boost under tile (+1, +2, +3 moves)
                int tileBoost = _context.Grid.CheckAndConsumeTileBonus(command.X, command.Y);
                if (tileBoost > 0)
                {
                    _context.TurnService.AddBonusMoves(tileBoost);
                }

                _context.SetLockedTile(command.X, command.Y, command.Player);
                _context.StateMachine.ChangeState(new ResolvingSquaresState(_context, command.X, command.Y, command.Player));
                return true;
            }
            return false;
        }

        private void HandleTurnTimeout()
        {
            // In online multiplayer, ONLY the Host authoritatively dictates turn timeouts and transitions!
            bool isOnline = Presentation.GameManager.IsOnlineMatch || (Networking.ConnectionManager.Instance != null && Networking.ConnectionManager.Instance.IsConnected);
            if (isOnline && Networking.ConnectionManager.Instance != null && !Networking.ConnectionManager.Instance.IsHost)
            {
                // Client waits for Host authoritative TurnStateSync
                return;
            }

            _context.TurnService.EndTurn();
            PlayerId nextPlayer = _context.TurnService.CurrentPlayer == PlayerId.Smart ? PlayerId.Clever : PlayerId.Smart;
            _context.TurnService.SetPlayer(nextPlayer);
            _context.StateMachine.ChangeState(new PlayerTurnState(_context));

            if (isOnline && Networking.ConnectionManager.Instance != null && Networking.ConnectionManager.Instance.IsHost)
            {
                Networking.NetworkMatchController.Instance?.SendTurnStateSync(nextPlayer, 20f, 1);
            }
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
                                _context.ScoreService.ApplyMultiplier(_actingPlayer, 2);
                                grid.NotifyVertexStateChanged(u, v, vertex.CurrentToken, vertex.State, 0);
                            }
                            else if (result == -1 || result == -2)
                            {
                                int pen = -1; // Skull trap penalty: -1 pt
                                _context.ScoreService.AddScore(_actingPlayer, pen);
                                grid.NotifyVertexStateChanged(u, v, vertex.CurrentToken, vertex.State, pen);
                            }
                            else
                            {
                                int pointsAwarded = result * currentMultiplier;
                                _context.ScoreService.AddScore(_actingPlayer, result);
                                grid.NotifyVertexStateChanged(u, v, vertex.CurrentToken, vertex.State, pointsAwarded);
                            }
                        }
                        else
                        {
                            // Re-closed vertex hazard -> -1 TRAP
                            _context.ScoreService.AddScore(_actingPlayer, -1);
                            grid.NotifyVertexStateChanged(u, v, TokenType.UsedTrap, VertexState.UsedHazard, -1);
                        }
                    }
                    else if (!isClosedNow && wasClosed)
                    {
                        anySquareChanged = true;
                        vertex.SetClosedSquare(false);
                    }
                }
            }

            if (anySquareChanged)
            {
                int p1Score = _context.ScoreService.GetScore(PlayerId.Smart);
                int p1Mult = _context.ScoreService.GetMultiplier(PlayerId.Smart);
                int p2Score = _context.ScoreService.GetScore(PlayerId.Clever);
                int p2Mult = _context.ScoreService.GetMultiplier(PlayerId.Clever);
                Debug.Log($"<color=#00E5FF><b>[SCORE] Smart: {p1Score} (x{p1Mult}) | Clever: {p2Score} (x{p2Mult})</b></color>");
            }
        }

        private void CheckMatchCompletion()
        {
            int remainingCoins = _context.Grid.CountRemainingHiddenTokens(TokenType.PlusOne);
            int remainingGems = _context.Grid.CountRemainingHiddenTokens(TokenType.PlusTwo);
            int remainingStars = _context.Grid.CountRemainingHiddenTokens(TokenType.DoubleBonus);

            if ((remainingCoins == 0 && remainingGems == 0 && remainingStars == 0) || _context.RemainingMatchTime <= 0f)
            {
                Debug.Log("<color=#FFD700><b>[MATCH COMPLETED!]</b></color>");
                _context.TurnService.EndTurn();
                _context.StateMachine.ChangeState(new MatchOverState(_context));
                return;
            }

            if (_newSquaresFormedCount > 0)
            {
                _context.ClearLockedTile();
                _context.TurnService.AddBonusMoves(_newSquaresFormedCount);
                _context.TriggerBonusTurnGranted(_actingPlayer, _newSquaresFormedCount);
            }

            // If player still has remaining moves (from tile boost or square loop formation):
            if (_context.TurnService.HasMovesRemaining)
            {
                _context.StateMachine.ChangeState(new PlayerTurnState(_context, isContinuation: true));
            }
            else
            {
                _context.TurnService.EndTurn();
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
            _context.TriggerMatchOver(_context.GetLeadingPlayer());
        }

        public void Update(float deltaTime) { }
        public void Exit() { }
    }
}
