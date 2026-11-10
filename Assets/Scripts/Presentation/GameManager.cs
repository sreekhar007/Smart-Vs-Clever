using CleverVsSmart.Commands;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.StateMachine;
using CleverVsSmart.Model;
using CleverVsSmart.Networking;
using CleverVsSmart.Services;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation
{
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Views")]
        [SerializeField] private BoardGridView boardGridView;
        [SerializeField] private HUDScoreView hudScoreView;
        [SerializeField] private TokenRadarView tokenRadarView;

        [Header("Rotation UI Buttons")]
        [SerializeField] private Button rotateClockwiseBtn;
        [SerializeField] private Button rotateCounterClockwiseBtn;

        [Header("Player 2 Specific Buttons (Pass & Play)")]
        [SerializeField] private Button p2RotateClockwiseBtn;
        [SerializeField] private Button p2RotateCounterClockwiseBtn;

        [Header("2D Sprite Rotation Buttons (Optional)")]
        [SerializeField] private CleverVsSmart.Presentation.UI.UIButtonJuice rotateClockwiseSpriteBtn;
        [SerializeField] private CleverVsSmart.Presentation.UI.UIButtonJuice rotateCounterClockwiseSpriteBtn;

        [Header("Keyboard Controls & Testing")]
        [Tooltip("When enabled, Player 1 (A/D) only rotates on Player 1's turn, and Player 2 (W/S) only rotates on Player 2's turn. When disabled, both A/W (Anti-CW) and D/S (CW) rotate for whoever's turn it currently is!")]
        [SerializeField] private bool enforcePlayerTurnOnInput = false;
        [Tooltip("When enabled, prevents rotating the opponent's immediately preceding tile (1-turn anti-deadlock freeze). Disable to freely rotate any tile repeatedly during testing.")]
        [SerializeField] private bool enforceTileFreeze = false;

        [Header("Tile Selection Visuals (Color Picker)")]
        [Tooltip("Pick the glow color of the selected L-pipe! HDR enabled for Bloom.")]
        [ColorUsage(true, true)]
        [SerializeField] private Color selectedLColor = new Color(2.5f, 0.2f, 0.2f, 1f); // Vibrant HDR Red

        public Color SelectedLColor => selectedLColor;

        public void SetSelectedLColor(Color color)
        {
            selectedLColor = color;
            if (boardGridView != null)
            {
                boardGridView.SetSelectionGlowColor(color);
            }
        }

        private void OnValidate()
        {
            if (boardGridView != null)
            {
                boardGridView.SetSelectionGlowColor(selectedLColor);
            }
            if (Context != null)
            {
                Context.EnforceTileFreeze = enforceTileFreeze;
            }
        }

        [Header("Game Over Popup")]
        [SerializeField] private GameObject gameOverPanel;
        [SerializeField] private TMPro.TMP_Text winnerWordingText;

        [Header("Monitoring & Observers")]
        [SerializeField] private BoardPatternMonitor boardPatternMonitor;
        [SerializeField] private LiveMatchScoreObserver liveMatchScoreObserver;
        [SerializeField] private PowerupCelebrationPresenter celebrationPresenter;
        public BoardPatternMonitor PatternMonitor => boardPatternMonitor;
        public LiveMatchScoreObserver ScoreObserver => liveMatchScoreObserver;
        public PowerupCelebrationPresenter CelebrationPresenter => celebrationPresenter;

        // Domain Model & Services
        public GridBoardModel GridModel { get; private set; }
        public SquareLoopEvaluator Evaluator { get; private set; }
        public ScoreService ScoreService { get; private set; }
        public TurnService TurnService { get; private set; }
        public GameStateManager StateMachine { get; private set; }
        public MatchContext Context { get; private set; }
        public INetworkSessionAdapter NetworkSession { get; private set; }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);

            InitializeServices();
        }

        private void Start()
        {
            BindUIButtons();

            // In online multiplayer, Client waits for synchronized seed from Host
            bool isOnlineClient = NetworkSession != null && NetworkSession.IsMultiplayerOnline && NetworkSession.LocalPlayerId == PlayerId.Clever;
            if (!isOnlineClient)
            {
                StartNewMatch();
            }
        }

        private void Update()
        {
            StateMachine?.Update(Time.deltaTime);

            HandleInputShortcuts();
        }

        private void HandleInputShortcuts()
        {
            PlayerId activePlayer = TurnService?.CurrentPlayer ?? PlayerId.Smart;

#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                // --- Arrow Keys: Navigate Tile Selection on Board ---
                if (kb.leftArrowKey.wasPressedThisFrame)
                {
                    NavigateTileSelection(-1, 0);
                }
                else if (kb.rightArrowKey.wasPressedThisFrame)
                {
                    NavigateTileSelection(1, 0);
                }
                else if (kb.upArrowKey.wasPressedThisFrame)
                {
                    NavigateTileSelection(0, 1);
                }
                else if (kb.downArrowKey.wasPressedThisFrame)
                {
                    NavigateTileSelection(0, -1);
                }

                // Player 1: A = Anti-Clockwise, D = Clockwise
                if (kb.aKey.wasPressedThisFrame)
                {
                    ExecuteTileRotationForPlayer(PlayerId.Smart, RotationDirection.CounterClockwise);
                }
                else if (kb.dKey.wasPressedThisFrame)
                {
                    ExecuteTileRotationForPlayer(PlayerId.Smart, RotationDirection.Clockwise);
                }

                // Player 2: W = Anti-Clockwise, S = Clockwise
                else if (kb.wKey.wasPressedThisFrame)
                {
                    ExecuteTileRotationForPlayer(PlayerId.Clever, RotationDirection.CounterClockwise);
                }
                else if (kb.sKey.wasPressedThisFrame)
                {
                    ExecuteTileRotationForPlayer(PlayerId.Clever, RotationDirection.Clockwise);
                }
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            // --- Arrow Keys: Navigate Tile Selection on Board ---
            if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                NavigateTileSelection(-1, 0);
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                NavigateTileSelection(1, 0);
            }
            else if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                NavigateTileSelection(0, 1);
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                NavigateTileSelection(0, -1);
            }

            // Player 1: A = Anti-Clockwise, D = Clockwise
            if (Input.GetKeyDown(KeyCode.A))
            {
                ExecuteTileRotationForPlayer(PlayerId.Smart, RotationDirection.CounterClockwise);
            }
            else if (Input.GetKeyDown(KeyCode.D))
            {
                ExecuteTileRotationForPlayer(PlayerId.Smart, RotationDirection.Clockwise);
            }

            // Player 2: W = Anti-Clockwise, S = Clockwise
            else if (Input.GetKeyDown(KeyCode.W))
            {
                ExecuteTileRotationForPlayer(PlayerId.Clever, RotationDirection.CounterClockwise);
            }
            else if (Input.GetKeyDown(KeyCode.S))
            {
                ExecuteTileRotationForPlayer(PlayerId.Clever, RotationDirection.Clockwise);
            }

            // Developer Testing Shortcut: T key configures a near-complete square at (2,2)
            if (Input.GetKeyDown(KeyCode.T))
            {
                SetupNearCompleteSquareTest(2, 2);
            }
#endif
        }

        public void NavigateTileSelection(int deltaX, int deltaY)
        {
            if (boardGridView == null) return;

            int curX = 2;
            int curY = 2;
            if (boardGridView.SelectedTile != null)
            {
                curX = boardGridView.SelectedTile.X;
                curY = boardGridView.SelectedTile.Y;
            }

            int targetX = Mathf.Clamp(curX + deltaX, 0, GridBoardModel.Width - 1);
            int targetY = Mathf.Clamp(curY + deltaY, 0, GridBoardModel.Height - 1);
            boardGridView.SelectTile(targetX, targetY);
        }

        public void RotateSelectedTileClockwise() => ExecuteTileRotationForPlayer(TurnService?.CurrentPlayer ?? PlayerId.Smart, RotationDirection.Clockwise);
        public void RotateSelectedTileCounterClockwise() => ExecuteTileRotationForPlayer(TurnService?.CurrentPlayer ?? PlayerId.Smart, RotationDirection.CounterClockwise);

        private void InitializeServices()
        {
            GridModel = new GridBoardModel();
            Evaluator = new SquareLoopEvaluator();
            ScoreService = new ScoreService();
            TurnService = new TurnService(turnDuration: 30f);
            StateMachine = new GameStateManager();

            Context = new MatchContext(GridModel, Evaluator, ScoreService, TurnService, StateMachine);
            Context.EnforceTileFreeze = enforceTileFreeze;
            Context.OnMatchOver += HandleMatchOver;
            Context.OnTileLocked += HandleTileLocked;
            Context.OnTileUnlocked += HandleTileUnlocked;

            if (boardPatternMonitor == null)
            {
                boardPatternMonitor = GetComponent<BoardPatternMonitor>() ?? gameObject.AddComponent<BoardPatternMonitor>();
            }

            if (liveMatchScoreObserver == null)
            {
                liveMatchScoreObserver = GetComponent<LiveMatchScoreObserver>() ?? gameObject.AddComponent<LiveMatchScoreObserver>();
            }

            if (celebrationPresenter == null)
            {
                celebrationPresenter = GetComponent<PowerupCelebrationPresenter>() ?? gameObject.AddComponent<PowerupCelebrationPresenter>();
            }

            // Setup Network Session (Online or Pass & Play)
            bool isOnline = ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected;
            if (isOnline)
            {
                var netController = NetworkMatchController.Instance;
                if (netController == null)
                {
                    var netGo = new GameObject("[NetworkMatchController]");
                    netController = netGo.AddComponent<NetworkMatchController>();
                }
                NetworkSession = new OnlineMultiplayerSession(netController);
                NetworkSession.OnRemoteMoveReceived += HandleRemoteNetworkMove;
                Debug.Log($"[GameManager] Online Multiplayer Session linked! Role: {NetworkSession.LocalPlayerId}");
            }
            else
            {
                NetworkSession = new LocalPassAndPlaySession();
            }
        }

        private void HandleRemoteNetworkMove(TileMoveNetworkData move)
        {
            if (StateMachine?.CurrentState is PlayerTurnState playerTurnState)
            {
                var command = new RotateTileCommand(GridModel, move.TileX, move.TileY, move.GetDirection(), (PlayerId)move.PlayerId);
                bool success = playerTurnState.SubmitRotationCommand(command);
                if (success)
                {
                    string pName = (PlayerId)move.PlayerId == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
                    string dirName = move.IsClockwise ? "Clockwise" : "Anti-Clockwise";
                    Debug.Log($"[GameManager] Synced Remote Move executed: {pName} at ({move.TileX}, {move.TileY}) {dirName}");
                }
            }
        }

        private void BindUIButtons()
        {
            if (rotateClockwiseBtn != null)
                rotateClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(PlayerId.Smart, RotationDirection.Clockwise));

            if (rotateCounterClockwiseBtn != null)
                rotateCounterClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(PlayerId.Smart, RotationDirection.CounterClockwise));

            if (p2RotateClockwiseBtn != null)
                p2RotateClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(PlayerId.Clever, RotationDirection.Clockwise));

            if (p2RotateCounterClockwiseBtn != null)
                p2RotateCounterClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(PlayerId.Clever, RotationDirection.CounterClockwise));

            if (rotateClockwiseSpriteBtn != null)
                rotateClockwiseSpriteBtn.onClick.AddListener(RotateSelectedTileClockwise);

            if (rotateCounterClockwiseSpriteBtn != null)
                rotateCounterClockwiseSpriteBtn.onClick.AddListener(RotateSelectedTileCounterClockwise);
        }

        public void StartNewMatch(int seed = -1)
        {
            if (gameOverPanel != null) gameOverPanel.SetActive(false);

            if (Context != null)
            {
                Context.EnforceTileFreeze = enforceTileFreeze;
            }

            // 1. Initialize GridModel first so model and views are 100% in sync
            GridModel.InitializeGrid(seed);

            // 2. Initialize views and monitoring services
            if (boardGridView != null)
            {
                boardGridView.ClearAllFrozenTiles();
                boardGridView.SetSelectionGlowColor(selectedLColor);
                boardGridView.BuildBoard(GridModel);
            }
            if (hudScoreView != null) hudScoreView.Initialize(ScoreService, TurnService);
            if (tokenRadarView != null) tokenRadarView.Initialize(GridModel);
            if (boardPatternMonitor != null) boardPatternMonitor.Initialize(GridModel, Evaluator);
            if (liveMatchScoreObserver != null) liveMatchScoreObserver.Initialize(Context, boardPatternMonitor);

            // 3. Transition state machine to setup
            StateMachine.ChangeState(new MatchSetupState(Context, seed));
        }

        public void ExecuteTileRotation(RotationDirection direction)
        {
            ExecuteTileRotationForPlayer(TurnService?.CurrentPlayer ?? PlayerId.Smart, direction);
        }

        public void ExecuteTileRotationForPlayer(PlayerId player, RotationDirection direction)
        {
            if (boardGridView == null) return;

            // Auto-select center tile if no tile is currently selected
            if (boardGridView.SelectedTile == null)
            {
                boardGridView.SelectTile(2, 2);
            }

            var selectedTile = boardGridView.SelectedTile;
            if (selectedTile == null)
            {
                Debug.Log("[GameManager] Please select a tile on the board first!");
                return;
            }

            if (selectedTile.IsAnimating) return;

            // 1-Turn Tile Freeze Check (Anti-Deadlock)
            if (enforceTileFreeze && selectedTile.IsFrozen)
            {
                selectedTile.PlayLockedShake();
                Debug.Log($"[GameManager] Tile ({selectedTile.X}, {selectedTile.Y}) is FROZEN! Opponent just moved it. Pick another tile!");
                return;
            }

            if (enforcePlayerTurnOnInput && TurnService != null)
            {
                if (TurnService.CurrentPlayer != player)
                {
                    string activeName = TurnService.CurrentPlayer == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
                    string hint = TurnService.CurrentPlayer == PlayerId.Smart ? "Player 1: use A (Anti-CW) / D (CW)" : "Player 2: use W (Anti-CW) / S (CW)";
                    Debug.Log($"[GameManager] Not your turn! It is currently {activeName}'s turn. ({hint})");
                    return;
                }
            }

            // Online Multiplayer Check: route move through NetworkSession to broadcast over RPCs
            if (NetworkSession != null && NetworkSession.IsMultiplayerOnline)
            {
                if (NetworkSession.LocalPlayerId != player)
                {
                    Debug.Log($"[GameManager] Online: You are {NetworkSession.LocalPlayerId}. Waiting for opponent ({player}) to move!");
                    return;
                }

                NetworkSession.SendMove(new TileMoveNetworkData(selectedTile.X, selectedTile.Y, direction, player));
                return;
            }

            if (StateMachine.CurrentState is PlayerTurnState playerTurnState)
            {
                var command = new RotateTileCommand(GridModel, selectedTile.X, selectedTile.Y, direction, player);
                bool success = playerTurnState.SubmitRotationCommand(command);
                if (success)
                {
                    string pName = player == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
                    string dirName = direction == RotationDirection.CounterClockwise ? "Anti-Clockwise" : "Clockwise";
                    Debug.Log($"[GameManager] {pName} rotated tile ({selectedTile.X}, {selectedTile.Y}) {dirName}!");
                }
            }
            else
            {
                Debug.Log($"[GameManager] Cannot rotate: State is currently {StateMachine.CurrentState?.GetType().Name}");
            }
        }

        #region Debug & Testing Helpers

        [ContextMenu("Debug: Setup Near-Complete Square (Random Vertex)")]
        public void SetupNearCompleteSquareRandom()
        {
            int u = UnityEngine.Random.Range(0, GridBoardModel.VertWidth);
            int v = UnityEngine.Random.Range(0, GridBoardModel.VertHeight);
            SetupNearCompleteSquareTest(u, v);
        }

        [ContextMenu("Debug: Setup Near-Complete Square At (0,0) [Corner]")]
        public void SetupNearCompleteSquare00() => SetupNearCompleteSquareTest(0, 0);

        [ContextMenu("Debug: Setup Near-Complete Square At (2,2) [Center]")]
        public void SetupNearCompleteSquareTest22() => SetupNearCompleteSquareTest(2, 2);

        [ContextMenu("Debug: Setup Near-Complete Square At (2,4)")]
        public void SetupNearCompleteSquareTest24() => SetupNearCompleteSquareTest(2, 4);

        [ContextMenu("Debug: Setup Near-Complete Square At (4,4) [Corner]")]
        public void SetupNearCompleteSquare44() => SetupNearCompleteSquareTest(4, 4);

        /// <summary>
        /// Test helper: Sets up 3 of the 4 tiles around any vertex (u, v) in their closed positions,
        /// leaving the 4th tile just 1 rotation away and selected.
        /// Works uniformly across ALL 25 vertices on the board!
        /// </summary>
        public void SetupNearCompleteSquareTest(int u = 2, int v = 2)
        {
            if (GridModel == null || boardGridView == null) return;

            u = Mathf.Clamp(u, 0, GridBoardModel.VertWidth - 1);
            v = Mathf.Clamp(v, 0, GridBoardModel.VertHeight - 1);

            // Target loop orientations around vertex (u, v):
            // BL: (u, v) -> NorthEast = 0
            // BR: (u + 1, v) -> NorthWest = 1
            // TL: (u, v + 1) -> SouthEast = 3
            // TR: (u + 1, v + 1) -> SouthWest = 2 (we leave at NorthWest = 1, so 1 Anti-CW turn completes it!)
            SetTileOrientationDirectly(u, v, TileOrientation.NorthEast);
            SetTileOrientationDirectly(u + 1, v, TileOrientation.NorthWest);
            SetTileOrientationDirectly(u, v + 1, TileOrientation.SouthEast);
            SetTileOrientationDirectly(u + 1, v + 1, TileOrientation.NorthWest);

            boardGridView.SelectTile(u + 1, v + 1);

            Debug.Log($"<color=#FFFF00><b>═══════════════════════════════════════════════════════════════════\n" +
                      $"🛠️ [DEBUG TEST READY] Near-complete square set up around Vertex ({u}, {v})!\n" +
                      $"Surrounding tiles: BL:({u},{v}), BR:({u+1},{v}), TL:({u},{v+1}), TR:({u+1},{v+1})\n" +
                      $"Tile ({u + 1}, {v + 1}) is selected.\n" +
                      $"Press 'A' (Player 1) or 'W' (Player 2) to rotate it Anti-Clockwise and complete the square!\n" +
                      $"═══════════════════════════════════════════════════════════════════</b></color>");

            // Trigger real-time monitor update
            boardPatternMonitor?.AnalyzeBoard(notifyChanges: true);
        }

        [ContextMenu("Debug: Log All Probable Forming Squares")]
        public void LogAllProbableSquares()
        {
            if (boardPatternMonitor != null)
            {
                boardPatternMonitor.LogProbableSquares();
            }
        }

        [ContextMenu("Debug: Scan Entire Board & All 25 Vertices")]
        public void ScanEntireBoard()
        {
            if (boardPatternMonitor != null)
            {
                boardPatternMonitor.LogBoardAnalysis();
            }
            else
            {
                ScanBoardForSquares();
            }
        }

        [ContextMenu("Debug: Log Vertex (2, 4) Details")]
        public void LogVertex24Details() => LogVertexDetails(2, 4);

        [ContextMenu("Debug: Log Vertex (2, 2) Details")]
        public void LogVertex22Details() => LogVertexDetails(2, 2);

        public void LogVertexDetails(int u, int v)
        {
            if (GridModel == null || Evaluator == null) return;
            var report = Evaluator.EvaluateVertexConnection(GridModel, u, v);
            SquareLoopEvaluator.GetSurroundingTileCoords(u, v, out var bl, out var br, out var tr, out var tl);
            var blTile = GridModel.GetTile(bl.x, bl.y);
            var brTile = GridModel.GetTile(br.x, br.y);
            var trTile = GridModel.GetTile(tr.x, tr.y);
            var tlTile = GridModel.GetTile(tl.x, tl.y);

            Debug.Log($"<color=#FFD700><b>═══════════════════════════════════════════════════════════════════\n" +
                      $"🔍 [VERTEX ({u}, {v}) CONNECTION REPORT]\n" +
                      $"• Status: {report.GetSummary()}\n" +
                      $"• BL: ({bl.x}, {bl.y}) = {blTile?.Orientation} (Connected: {report.BLConnected})\n" +
                      $"• BR: ({br.x}, {br.y}) = {brTile?.Orientation} (Connected: {report.BRConnected})\n" +
                      $"• TR: ({tr.x}, {tr.y}) = {trTile?.Orientation} (Connected: {report.TRConnected})\n" +
                      $"• TL: ({tl.x}, {tl.y}) = {tlTile?.Orientation} (Connected: {report.TLConnected})\n" +
                      $"═══════════════════════════════════════════════════════════════════</b></color>");
        }

        [ContextMenu("Debug: Scan Board For Closed Squares")]
        public void ScanBoardForSquares()
        {
            if (GridModel == null || Evaluator == null) return;

            var closed = new System.Collections.Generic.List<(int u, int v)>();
            Evaluator.FindAllClosedSquares(GridModel, closed);

            if (closed.Count == 0)
            {
                Debug.Log("<color=#00E5FF><b>[BOARD SCAN]</b> Checked all 25 vertices. No closed squares currently on the board.</color>");
            }
            else
            {
                foreach (var pt in closed)
                {
                    SquareLoopEvaluator.GetSurroundingTileCoords(pt.u, pt.v, out var bl, out var br, out var tr, out var tl);
                    var blTile = GridModel.GetTile(bl.x, bl.y);
                    var brTile = GridModel.GetTile(br.x, br.y);
                    var trTile = GridModel.GetTile(tr.x, tr.y);
                    var tlTile = GridModel.GetTile(tl.x, tl.y);

                    Debug.Log($"<color=#00FF88><b>[BOARD SCAN]</b> ✅ FOUND CLOSED SQUARE at Vertex ({pt.u}, {pt.v})!\n" +
                              $"BL:{bl} ({blTile?.Orientation}), BR:{br} ({brTile?.Orientation}), " +
                              $"TR:{tr} ({trTile?.Orientation}), TL:{tl} ({tlTile?.Orientation})</color>");
                }
            }
        }

        private void SetTileOrientationDirectly(int x, int y, TileOrientation targetOrientation)
        {
            var tile = GridModel.GetTile(x, y) as TilePieceModel;
            if (tile == null) return;

            while (tile.Orientation != targetOrientation)
            {
                tile.Rotate(RotationDirection.CounterClockwise);
            }

            var view = boardGridView.GetTileView(x, y);
            if (view != null)
            {
                view.Initialize(x, y, targetOrientation);
            }
        }

        #endregion

        private void HandleTileLocked(int x, int y)
        {
            if (boardGridView != null)
            {
                boardGridView.SetTileFrozen(x, y);
            }
        }

        private void HandleTileUnlocked()
        {
            if (boardGridView != null)
            {
                boardGridView.ClearAllFrozenTiles();
            }
        }

        private void HandleMatchOver(PlayerId? winner)
        {
            if (gameOverPanel != null) gameOverPanel.SetActive(true);

            if (winnerWordingText != null)
            {
                if (winner.HasValue)
                {
                    string winnerName = winner.Value == PlayerId.Smart ? "SMART (PLAYER 1)" : "CLEVER (PLAYER 2)";
                    winnerWordingText.text = $"{winnerName} WINS!";
                }
                else
                {
                    winnerWordingText.text = "IT'S A DRAW!";
                }
            }
        }

        private void OnDestroy()
        {
            if (NetworkSession != null)
            {
                NetworkSession.OnRemoteMoveReceived -= HandleRemoteNetworkMove;
            }
            if (Instance == this) Instance = null;
        }
    }
}
