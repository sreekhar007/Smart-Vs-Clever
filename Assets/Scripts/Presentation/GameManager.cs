using System.Collections;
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
        public static bool IsOnlineMatch { get; set; } = false;
        /// <summary>
        /// Selected match duration in seconds (default 300s = 5 min; custom rooms can select 5, 7, or 10 min).
        /// </summary>
        public static float SelectedMatchDurationSeconds { get; set; } = 300f;

        public static float GetEffectiveMatchDurationSeconds()
        {
            return SelectedMatchDurationSeconds > 0f ? SelectedMatchDurationSeconds : 300f;
        }

        [Header("Views")]
        [SerializeField] private BoardGridView boardGridView;
        public BoardGridView BoardGridView => boardGridView;
        [SerializeField] private HUDScoreView hudScoreView;
        [SerializeField] private TokenRadarView tokenRadarView;
        public TokenRadarView TokenRadarView => tokenRadarView;

        [Header("Rotation UI Buttons (uGUI Canvas)")]
        [SerializeField] private Button rotateClockwiseBtn;
        [SerializeField] private Button rotateCounterClockwiseBtn;

        [Header("Player 2 Specific Buttons (Pass & Play Canvas)")]
        [SerializeField] private Button p2RotateClockwiseBtn;
        [SerializeField] private Button p2RotateCounterClockwiseBtn;

        [Header("Player 1 (Smart - Left) 2D Sprite Rotation Buttons")]
        [Tooltip("Drop the Player 1 (Left) Counter-Clockwise Sprite GameObject here.")]
        [SerializeField] private GameObject p1RotateCounterClockwiseSprite;
        [Tooltip("Drop the Player 1 (Left) Clockwise Sprite GameObject here.")]
        [SerializeField] private GameObject p1RotateClockwiseSprite;

        [Header("Player 2 (Clever - Right) 2D Sprite Rotation Buttons")]
        [Tooltip("Drop the Player 2 (Right) Counter-Clockwise Sprite GameObject here.")]
        [SerializeField] private GameObject p2RotateCounterClockwiseSprite;
        [Tooltip("Drop the Player 2 (Right) Clockwise Sprite GameObject here.")]
        [SerializeField] private GameObject p2RotateClockwiseSprite;

        [Header("Legacy 2D Sprite Rotation Buttons (Optional)")]
        [SerializeField] private CleverVsSmart.Presentation.UI.UIButtonJuice rotateClockwiseSpriteBtn;
        [SerializeField] private CleverVsSmart.Presentation.UI.UIButtonJuice rotateCounterClockwiseSpriteBtn;

        [Header("Keyboard Controls & Testing")]
        [Tooltip("When enabled, Player 1 (A/D) only rotates on Player 1's turn, and Player 2 (W/S) only rotates on Player 2's turn.")]
        [SerializeField] private bool enforcePlayerTurnOnInput = true;
        [Tooltip("When enabled, prevents rotating the opponent's immediately preceding tile (1-turn anti-deadlock freeze).")]
        [SerializeField] private bool enforceTileFreeze = true;

        [Header("Turn & Move Lock (Strict 1 Move & Anti-Spam)")]
        [SerializeField] private float moveCooldownSeconds = 0.35f;
        private bool isMoveInProgress = false;
        private bool hasMovedThisTurn = false;
        private Coroutine _moveLockCoroutine;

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
                Context.SetRemainingMatchTimeDirect(GetEffectiveMatchDurationSeconds());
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
            EnsureRaycasterAndEventSystem();
            AutoLocateSpriteButtons();
            BindUIButtons();

            // In online multiplayer:
            // Host generates and sets CurrentMatchSeed authoritatively, transmitting to Client.
            // Client waits for synchronized seed from Host.
            bool isBotMatch = CleverVsSmart.AI.CleverBotEngine.IsBotMatch;
            if (isBotMatch) IsOnlineMatch = false;
            bool isOnline = !isBotMatch && (IsOnlineMatch || (ConnectionManager.Instance != null && (ConnectionManager.Instance.IsConnected || !string.IsNullOrEmpty(ConnectionManager.Instance.JoinCode))));
            if (isOnline)
            {
                if (NetworkMatchController.Instance != null && NetworkMatchController.Instance.CurrentMatchSeed != -1)
                {
                    StartNewMatch(NetworkMatchController.Instance.CurrentMatchSeed);
                }
                else if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    int matchSeed = UnityEngine.Random.Range(10000, 999999);
                    NetworkMatchController.Instance?.SetMatchSeed(matchSeed);
                    StartNewMatch(matchSeed);
                }
                else
                {
                    // Client device: If seed was not yet received via SceneTransition or handshake,
                    // start with deterministic placeholder seed 10001 (immediately updated when Host transmits MatchSeed or Snapshot)
                    StartNewMatch(10001);
                }

                // If Client already received a snapshot before scene Start(), apply it immediately
                NetworkMatchController.Instance?.ApplyPendingSnapshotIfAny();
            }
            else
            {
                StartNewMatch(-1);
            }
        }

        private void Update()
        {
            // Pause match timer, turn timer, and all board input while the Pre-Match Bidding Window or Match-Start Shuffle Intro is active!
            if (CleverVsSmart.Presentation.UI.PreMatchBiddingModal.IsBiddingActive || BoardGridView.IsShuffleIntroActive)
            {
                return;
            }

            StateMachine?.Update(Time.deltaTime);

            if (StateMachine != null && !(StateMachine.CurrentState is MatchOverState))
            {
                Context?.TickMatchTime(Time.deltaTime);
            }

            if (StateMachine == null || StateMachine.CurrentState is MatchOverState)
            {
                return;
            }

            HandleInputShortcuts();
            HandleDirectScreenClicks();
        }

        private void HandleDirectScreenClicks()
        {
            Vector2 screenPos = Vector2.zero;
            bool clicked = false;

#if ENABLE_INPUT_SYSTEM
            try
            {
                var touch = UnityEngine.InputSystem.Touchscreen.current;
                if (touch != null && touch.primaryTouch != null && touch.primaryTouch.press != null && touch.primaryTouch.press.wasPressedThisFrame)
                {
                    screenPos = touch.primaryTouch.position.ReadValue();
                    clicked = true;
                }
                else
                {
                    var mouse = UnityEngine.InputSystem.Mouse.current;
                    if (mouse != null && mouse.leftButton != null && mouse.leftButton.wasPressedThisFrame)
                    {
                        screenPos = mouse.position.ReadValue();
                        clicked = true;
                    }
                }
            }
            catch { }
#else
            if (Input.GetMouseButtonDown(0))
            {
                screenPos = Input.mousePosition;
                clicked = true;
            }
#endif
            if (!clicked) return;

            // If pointer is over uGUI Canvas UI (e.g. modals, buttons), let uGUI handle it
            try
            {
                if (UnityEngine.EventSystems.EventSystem.current != null && 
                    UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }
            }
            catch
            {
                // Safety fallback for mobile touch pointer checks
            }

            var cam = Camera.main ?? FindFirstObjectByType<Camera>();
            if (cam == null) return;

            Vector3 worldPos = cam.ScreenToWorldPoint(screenPos);
            Collider2D hit = Physics2D.OverlapPoint(new Vector2(worldPos.x, worldPos.y));
            if (hit == null) return;

            // 1. Check if clicked on a TilePieceView or child Box2d
            var tile = hit.GetComponentInParent<TilePieceView>();
            if (tile != null)
            {
                if (!CanLocalPlayerInteractWithBoard())
                {
                    return; // Non-active player has zero board touch access
                }
                tile.HandleClick();
                return;
            }

            // 2. Check if clicked on one of the 4 Rotation Sprite Buttons
            var juice = hit.GetComponentInParent<CleverVsSmart.Presentation.UI.UIButtonJuice>();
            if (juice != null)
            {
                juice.TriggerClick();
                return;
            }
        }

        private void HandleInputShortcuts()
        {
            if (IsOnlineMatch && NetworkMatchController.Instance != null && !NetworkMatchController.Instance.IsLocalTurn)
            {
                return; // Ignore keyboard inputs when waiting for opponent
            }

            if (CleverVsSmart.AI.CleverBotEngine.IsBotMatch && TurnService != null && TurnService.CurrentPlayer != PlayerId.Smart)
            {
                return; // Ignore keyboard inputs during bot's turn
            }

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

                // Player Rotation Keys (Blocked while locked or if no moves remaining)
                bool canAct = !isMoveInProgress && (TurnService != null && TurnService.IsTurnActive && TurnService.HasMovesRemaining);
                if (canAct)
                {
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

            // Player Rotation Keys (Blocked while locked or if no moves remaining)
            bool canActLegacy = !isMoveInProgress && (TurnService != null && TurnService.IsTurnActive && TurnService.HasMovesRemaining);
            if (canActLegacy)
            {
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

        public void RotateSelectedTileClockwise() => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.Clockwise);
        public void RotateSelectedTileCounterClockwise() => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.CounterClockwise);

        public PlayerId LocalPlayerId => GetAllowedLocalPlayer();

        public PlayerId GetAllowedLocalPlayer()
        {
            if (NetworkSession != null && NetworkSession.IsMultiplayerOnline)
            {
                return NetworkSession.LocalPlayerId;
            }
            return TurnService != null ? TurnService.CurrentPlayer : PlayerId.Smart;
        }

        private void InitializeServices()
        {
            GridModel = new GridBoardModel();
            Evaluator = new SquareLoopEvaluator();
            ScoreService = new ScoreService();
            TurnService = new TurnService(turnDuration: 20f);
            TurnService.OnTurnStarted += HandleTurnStarted;
            TurnService.OnTurnEnded += HandleTurnEnded;
            TurnService.OnRemainingMovesChanged += HandleRemainingMovesChanged;
            StateMachine = new GameStateManager();

            Context = new MatchContext(GridModel, Evaluator, ScoreService, TurnService, StateMachine);
            Context.EnforceTileFreeze = enforceTileFreeze;
            Context.SetRemainingMatchTimeDirect(GetEffectiveMatchDurationSeconds());
            Context.OnMatchOver += HandleMatchOver;
            Context.OnTileLocked += HandleTileLocked;
            Context.OnTileUnlocked += HandleTileUnlocked;
            Context.OnBonusTurnGranted += HandleBonusTurnGranted;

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

            if (GetComponent<CleverVsSmart.Presentation.UI.MultiplayerReconnectionOverlay>() == null)
            {
                gameObject.AddComponent<CleverVsSmart.Presentation.UI.MultiplayerReconnectionOverlay>();
            }

            // Setup Network Session (Online or Pass & Play / Bot)
            bool isBotMatch = CleverVsSmart.AI.CleverBotEngine.IsBotMatch;
            if (isBotMatch) IsOnlineMatch = false;
            bool isOnline = !isBotMatch && (IsOnlineMatch || (ConnectionManager.Instance != null && (ConnectionManager.Instance.IsConnected || !string.IsNullOrEmpty(ConnectionManager.Instance.JoinCode))));
            if (isOnline)
            {
                IsOnlineMatch = true;
                var netController = NetworkMatchController.Instance;
                if (netController == null)
                {
                    var netGo = new GameObject("[NetworkMatchController]");
                    netController = netGo.AddComponent<NetworkMatchController>();
                }
                NetworkSession = new OnlineMultiplayerSession(netController);
                NetworkSession.OnRemoteMoveReceived += HandleRemoteNetworkMove;
                netController.OnBoardSnapshotRestored += HandleBoardSnapshotRestored;
                netController.OnRemoteTileSelected += HandleRemoteTileSelected;
                netController.OnTurnChanged += HandleNetworkTurnChanged;
                Debug.Log($"[GameManager] Online Multiplayer Session linked! Role: {NetworkSession.LocalPlayerId}");
            }
            else
            {
                NetworkSession = new LocalPassAndPlaySession();
            }
        }

        private void HandleRemoteTileSelected(int x, int y, PlayerId player)
        {
            if (boardGridView != null)
            {
                boardGridView.SelectRemoteTile(x, y, player);
            }
        }

        /// <summary>
        /// Authoritatively rotates a tile on the board upon receiving Host-authoritative packet or approval.
        /// Executes directly on GridBoardModel (firing OnTileRotated -> smooth view animation) with zero drift.
        /// </summary>
        public void ExecuteAuthoritativeTileRotation(int x, int y, RotationDirection direction, PlayerId player)
        {
            if (GridModel == null) return;

            // 1. Move selection cursor to the rotated tile
            if (boardGridView != null)
            {
                boardGridView.SelectRemoteTile(x, y, player);
            }

            // 2. Authoritatively rotate in domain model -> fires OnTileRotated -> animates visual tile
            GridModel.RotateTile(x, y, direction);

            // Play rotation SFX when this authoritative rotation comes from the remote opponent (local moves already played SFX immediately on tap)
            if (player != GetAllowedLocalPlayer())
            {
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayRotationSfx(direction == RotationDirection.Clockwise);
            }

            // 3. Apply anti-deadlock lock
            if (enforceTileFreeze && Context != null)
            {
                Context.SetLockedTile(x, y, player);
                UpdateVisualFrozenTile();
            }

            // 4. Update button states
            UpdateRotationButtonStates();
            Debug.Log($"<color=#00FF88><b>[GameManager] Executed Authoritative Tile Rotation at ({x}, {y}) {direction} for {player}</b></color>");
        }

        public void OnNetworkTurnSyncReceived(PlayerId activePlayer)
        {
            hasMovedThisTurn = false;
            isMoveInProgress = false;
            if (_moveLockCoroutine != null)
            {
                StopCoroutine(_moveLockCoroutine);
                _moveLockCoroutine = null;
            }
            UpdateVisualFrozenTile();
            UpdateRotationButtonStates();

            // Auto-select valid unfrozen tile for active local player if needed
            if (boardGridView != null && GetAllowedLocalPlayer() == activePlayer)
            {
                boardGridView.ClearOpponentSelection();
                if (boardGridView.SelectedTile == null || IsTileFrozenForLocalPlayer(boardGridView.SelectedTile.X, boardGridView.SelectedTile.Y))
                {
                    int autoX = 2;
                    int autoY = 2;
                    if (IsTileFrozenForLocalPlayer(autoX, autoY))
                    {
                        if (!IsTileFrozenForLocalPlayer(2, 3)) { autoX = 2; autoY = 3; }
                        else if (!IsTileFrozenForLocalPlayer(3, 2)) { autoX = 3; autoY = 2; }
                        else if (!IsTileFrozenForLocalPlayer(1, 2)) { autoX = 1; autoY = 2; }
                        else { autoX = 2; autoY = 1; }
                    }
                    boardGridView.SelectTile(autoX, autoY);
                }
            }
        }

        private void HandleNetworkTurnChanged(PlayerId activePlayer)
        {
            OnNetworkTurnSyncReceived(activePlayer);
        }

        private void HandleTurnEnded(PlayerId player)
        {
            hasMovedThisTurn = true;
            UpdateRotationButtonStates();
        }

        private void HandleRemoteNetworkMove(TileMoveNetworkData move)
        {
            // Only the Host processes incoming moves through the authoritative state machine validator.
            // The Client executes authoritative moves directly via ExecuteAuthoritativeTileRotation.
            if (NetworkSession != null && NetworkSession.IsMultiplayerOnline)
            {
                if (ConnectionManager.Instance != null && !ConnectionManager.Instance.IsHost)
                {
                    return;
                }
            }

            if (StateMachine?.CurrentState is PlayerTurnState playerTurnState)
            {
                var command = new RotateTileCommand(GridModel, move.TileX, move.TileY, move.GetDirection(), (PlayerId)move.PlayerId);
                bool success = playerTurnState.SubmitRotationCommand(command);
                if (success)
                {
                    if ((PlayerId)move.PlayerId != GetAllowedLocalPlayer())
                    {
                        CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayRotationSfx(move.IsClockwise);
                    }
                    string pName = (PlayerId)move.PlayerId == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
                    string dirName = move.IsClockwise ? "Clockwise" : "Anti-Clockwise";
                    Debug.Log($"[GameManager] Synced Remote Move executed: {pName} at ({move.TileX}, {move.TileY}) {dirName}");
                }
            }
        }

        private void EnsureRaycasterAndEventSystem()
        {
            var es = FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>();
            if (es == null)
            {
                var esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
                Debug.Log("[GameManager] Created EventSystem in scene.");
            }
            CleverVsSmart.Presentation.UI.MultiplayerRoomModals.FixEventSystemInputModule(es);

            var cam = Camera.main ?? FindFirstObjectByType<Camera>();
            if (cam != null && cam.GetComponent<UnityEngine.EventSystems.Physics2DRaycaster>() == null)
            {
                cam.gameObject.AddComponent<UnityEngine.EventSystems.Physics2DRaycaster>();
                Debug.Log("[GameManager] Attached Physics2DRaycaster to Main Camera for 2D Sprite buttons.");
            }

            Physics2D.queriesHitTriggers = true;
        }

        private void AutoLocateSpriteButtons()
        {
            // If already assigned via Inspector, preserve the designer's exact scene positions & scales
            if (p1RotateCounterClockwiseSprite != null && p1RotateClockwiseSprite != null &&
                p2RotateCounterClockwiseSprite != null && p2RotateClockwiseSprite != null)
            {
                p1RotateCounterClockwiseSprite.SetActive(true);
                p1RotateClockwiseSprite.SetActive(true);
                p2RotateCounterClockwiseSprite.SetActive(true);
                p2RotateClockwiseSprite.SetActive(true);

                SetButtonSorting(p1RotateCounterClockwiseSprite, 15);
                SetButtonSorting(p1RotateClockwiseSprite, 15);
                SetButtonSorting(p2RotateCounterClockwiseSprite, 15);
                SetButtonSorting(p2RotateClockwiseSprite, 15);
                return;
            }

            var allSprites = FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var leftButtons = new System.Collections.Generic.List<GameObject>();
            var rightButtons = new System.Collections.Generic.List<GameObject>();

            foreach (var sr in allSprites)
            {
                string sName = sr.gameObject.name;
                string spriteName = sr.sprite != null ? sr.sprite.name : "";
                if (sName.Contains("Tail") || sName.Contains("Box2d") || sName.Contains("Board") || sName.Contains("Main Camera")) continue;

                bool isRotationElement = sName.Contains("Main_game_screnn_elements_2") || sName.Contains("Main_game_screnn_elements_3") ||
                                         spriteName.Contains("Main_game_screnn_elements_2") || spriteName.Contains("Main_game_screnn_elements_3");

                if (isRotationElement)
                {
                    sr.sortingOrder = 10; // Elevate above background and terrain so never obscured
                    if (sr.transform.position.x < 0f)
                    {
                        if (!leftButtons.Contains(sr.gameObject)) leftButtons.Add(sr.gameObject);
                    }
                    else
                    {
                        if (!rightButtons.Contains(sr.gameObject)) rightButtons.Add(sr.gameObject);
                    }
                }
            }

            // Assign Left Buttons (Player 1 - Smart)
            foreach (var go in leftButtons)
            {
                if (go.name.Contains("elements_2") && p1RotateCounterClockwiseSprite == null)
                    p1RotateCounterClockwiseSprite = go;
                else if (go.name.Contains("elements_3") && p1RotateClockwiseSprite == null)
                    p1RotateClockwiseSprite = go;
            }
            if (leftButtons.Count >= 2)
            {
                leftButtons.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
                if (p1RotateCounterClockwiseSprite == null) p1RotateCounterClockwiseSprite = leftButtons[0];
                if (p1RotateClockwiseSprite == null) p1RotateClockwiseSprite = leftButtons[1];
            }

            // Assign Right Buttons (Player 2 - Clever)
            foreach (var go in rightButtons)
            {
                if (go.name.Contains("elements_2") && p2RotateCounterClockwiseSprite == null)
                    p2RotateCounterClockwiseSprite = go;
                else if (go.name.Contains("elements_3") && p2RotateClockwiseSprite == null)
                    p2RotateClockwiseSprite = go;
            }
            if (rightButtons.Count >= 2)
            {
                rightButtons.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
                if (p2RotateCounterClockwiseSprite == null) p2RotateCounterClockwiseSprite = rightButtons[0];
                if (p2RotateClockwiseSprite == null) p2RotateClockwiseSprite = rightButtons[1];
            }

            // Fail-safe duplication: If Counter-Clockwise button is missing on Left, duplicate Clockwise button and flip
            if (p1RotateCounterClockwiseSprite == null && p1RotateClockwiseSprite != null)
            {
                var clone = Instantiate(p1RotateClockwiseSprite, new Vector3(-6.75f, -3.35f, 0f), Quaternion.identity);
                clone.name = "Main_game_screnn_elements_2";
                var cloneSr = clone.GetComponent<SpriteRenderer>();
                if (cloneSr != null) { cloneSr.flipX = true; cloneSr.sortingOrder = 10; }
                p1RotateCounterClockwiseSprite = clone;
                Debug.Log("[GameManager] Spawned P1 Counter-Clockwise button duplicate at (-6.75, -3.35).");
            }

            // Fail-safe duplication: If Counter-Clockwise button is missing on Right, duplicate Clockwise button and flip
            if (p2RotateCounterClockwiseSprite == null && p2RotateClockwiseSprite != null)
            {
                var clone = Instantiate(p2RotateClockwiseSprite, new Vector3(5.20f, -3.35f, 0f), Quaternion.identity);
                clone.name = "Main_game_screnn_elements_2 (1)";
                var cloneSr = clone.GetComponent<SpriteRenderer>();
                if (cloneSr != null) { cloneSr.flipX = true; cloneSr.sortingOrder = 10; }
                p2RotateCounterClockwiseSprite = clone;
                Debug.Log("[GameManager] Spawned P2 Counter-Clockwise button duplicate at (5.20, -3.35).");
            }

            // Fail-safe: If Right buttons are missing entirely, clone from Left side
            if (p2RotateClockwiseSprite == null && p1RotateClockwiseSprite != null)
            {
                var clone = Instantiate(p1RotateClockwiseSprite, new Vector3(6.75f, -3.35f, 0f), Quaternion.identity);
                clone.name = "Main_game_screnn_elements_3 (1)";
                var cloneSr = clone.GetComponent<SpriteRenderer>();
                if (cloneSr != null) { cloneSr.sortingOrder = 10; }
                p2RotateClockwiseSprite = clone;
            }
            if (p2RotateCounterClockwiseSprite == null && p1RotateCounterClockwiseSprite != null)
            {
                var clone = Instantiate(p1RotateCounterClockwiseSprite, new Vector3(5.20f, -3.35f, 0f), Quaternion.identity);
                clone.name = "Main_game_screnn_elements_2 (1)";
                var cloneSr = clone.GetComponent<SpriteRenderer>();
                if (cloneSr != null) { cloneSr.sortingOrder = 10; }
                p2RotateCounterClockwiseSprite = clone;
            }

            // Preserve designer's exact scene positions & scales for all 4 rotation controllers
            SetButtonSorting(p1RotateCounterClockwiseSprite, 15);
            SetButtonSorting(p1RotateClockwiseSprite, 15);
            SetButtonSorting(p2RotateCounterClockwiseSprite, 15);
            SetButtonSorting(p2RotateClockwiseSprite, 15);

            Debug.Log($"[GameManager] Sprite Buttons Located -> P1 CCW: {p1RotateCounterClockwiseSprite?.name}, P1 CW: {p1RotateClockwiseSprite?.name}, P2 CCW: {p2RotateCounterClockwiseSprite?.name}, P2 CW: {p2RotateClockwiseSprite?.name}");
        }

        private void SetButtonSorting(GameObject go, int order)
        {
            if (go == null) return;
            var srs = go.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var sr in srs)
            {
                if (sr != null) sr.sortingOrder = order;
            }
        }

        private void SetupSpriteButton(GameObject btnGo, UnityEngine.Events.UnityAction action, string label)
        {
            if (btnGo == null) return;

            btnGo.SetActive(true);

            // 1. Ensure BoxCollider2D exists and is active so clicks register
            var col = btnGo.GetComponent<BoxCollider2D>();
            if (col == null)
            {
                col = btnGo.AddComponent<BoxCollider2D>();
            }
            col.enabled = true;

            var sr = btnGo.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.sortingOrder = 10; // Ensure visible above terrain!
                if (sr.sprite != null)
                {
                    col.size = sr.sprite.rect.size / sr.sprite.pixelsPerUnit;
                }
            }

            // 2. Ensure UIButtonJuice exists for click handling and bounce animation
            var juice = btnGo.GetComponent<CleverVsSmart.Presentation.UI.UIButtonJuice>();
            if (juice == null)
            {
                juice = btnGo.AddComponent<CleverVsSmart.Presentation.UI.UIButtonJuice>();
            }

            if (juice.onClick == null)
            {
                juice.onClick = new UnityEngine.Events.UnityEvent();
            }

            juice.onClick.RemoveAllListeners();
            juice.onClick.AddListener(action);
            Debug.Log($"[GameManager] Wired {label} ({btnGo.name}) successfully.");
        }

        private void BindUIButtons()
        {
            if (rotateClockwiseBtn != null)
                rotateClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.Clockwise));

            if (rotateCounterClockwiseBtn != null)
                rotateCounterClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.CounterClockwise));

            if (p2RotateClockwiseBtn != null)
                p2RotateClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.Clockwise));

            if (p2RotateCounterClockwiseBtn != null)
                p2RotateCounterClockwiseBtn.onClick.AddListener(() => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.CounterClockwise));

            // Player 1 (Smart - Left) 2D Sprite Buttons
            SetupSpriteButton(p1RotateCounterClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.CounterClockwise), "P1 Rotate Anti-Clockwise");
            SetupSpriteButton(p1RotateClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.Clockwise), "P1 Rotate Clockwise");

            // Player 2 (Clever - Right) 2D Sprite Buttons
            SetupSpriteButton(p2RotateCounterClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.CounterClockwise), "P2 Rotate Anti-Clockwise");
            SetupSpriteButton(p2RotateClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.Clockwise), "P2 Rotate Clockwise");

            // Legacy fallback
            if (rotateClockwiseSpriteBtn != null)
                rotateClockwiseSpriteBtn.onClick.AddListener(RotateSelectedTileClockwise);

            if (rotateCounterClockwiseSpriteBtn != null)
                rotateCounterClockwiseSpriteBtn.onClick.AddListener(RotateSelectedTileCounterClockwise);

            UpdateRotationButtonStates();
        }

        /// <summary>
        /// Returns the exact screen-space center of the active player's Clockwise or Anti-Clockwise
        /// rotate button (supports both 2D sprite buttons and uGUI Buttons). Used by the First-Square Tutorial.
        /// </summary>
        public bool TryGetRotateButtonScreenPosition(PlayerId player, RotationDirection direction, out Vector2 screenPos)
        {
            screenPos = Vector2.zero;
            Camera cam = Camera.main ?? FindFirstObjectByType<Camera>();

            // 1. Prefer 2D Sprite rotation buttons (used in the Jungle HUD)
            GameObject spriteBtn = null;
            if (player == PlayerId.Smart)
            {
                spriteBtn = direction == RotationDirection.Clockwise
                    ? p1RotateClockwiseSprite
                    : p1RotateCounterClockwiseSprite;
            }
            else
            {
                spriteBtn = direction == RotationDirection.Clockwise
                    ? p2RotateClockwiseSprite
                    : p2RotateCounterClockwiseSprite;
            }

            if (spriteBtn != null && spriteBtn.activeInHierarchy && cam != null)
            {
                Vector3 wp = spriteBtn.transform.position;
                var sr = spriteBtn.GetComponentInChildren<SpriteRenderer>();
                if (sr != null) wp = sr.bounds.center;
                Vector3 sp = cam.WorldToScreenPoint(wp);
                screenPos = new Vector2(sp.x, sp.y);
                return true;
            }

            // 2. Fallback to uGUI Button
            Button uiBtn = null;
            if (player == PlayerId.Smart)
                uiBtn = direction == RotationDirection.Clockwise ? rotateClockwiseBtn : rotateCounterClockwiseBtn;
            else
                uiBtn = direction == RotationDirection.Clockwise ? p2RotateClockwiseBtn : p2RotateCounterClockwiseBtn;

            if (uiBtn != null && uiBtn.gameObject.activeInHierarchy)
            {
                var rt = uiBtn.GetComponent<RectTransform>();
                if (rt != null)
                {
                    screenPos = RectTransformUtility.WorldToScreenPoint(null, rt.position);
                    return true;
                }
            }

            return false;
        }

        private void HandleTurnStarted(PlayerId newPlayer)
        {
            hasMovedThisTurn = false;
            isMoveInProgress = false;
            if (_moveLockCoroutine != null)
            {
                StopCoroutine(_moveLockCoroutine);
                _moveLockCoroutine = null;
            }
            UpdateVisualFrozenTile();
            UpdateRotationButtonStates();

            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.SyncActivePlayer(newPlayer);
                if (IsOnlineMatch && ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    NetworkMatchController.Instance.SendTurnStateSync(newPlayer, 20f, 1);
                }
            }

            // Auto-select center tile (or adjacent unfrozen tile) for the active player and broadcast so both players see the active cursor
            if (boardGridView != null)
            {
                if (GetAllowedLocalPlayer() == newPlayer)
                {
                    int autoX = 2;
                    int autoY = 2;
                    if (IsTileFrozenForLocalPlayer(autoX, autoY))
                    {
                        if (!IsTileFrozenForLocalPlayer(2, 3)) { autoX = 2; autoY = 3; }
                        else if (!IsTileFrozenForLocalPlayer(3, 2)) { autoX = 3; autoY = 2; }
                        else if (!IsTileFrozenForLocalPlayer(1, 2)) { autoX = 1; autoY = 2; }
                        else { autoX = 2; autoY = 1; }
                    }
                    boardGridView.SelectTile(autoX, autoY);
                }
            }

            string pName = newPlayer == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
            Debug.Log($"<color=#00E5FF><b>[TURN STARTED]</b> It is now {pName}'s turn! Exactly 1 move allowed.</color>");
        }

        public void StartNewMatch(int seed = -1)
        {
            if (gameOverPanel != null) gameOverPanel.SetActive(false);
            if (CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance != null)
            {
                CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance.Hide();
            }
            if (CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance != null)
            {
                CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance.HideGameOverModal();
            }

            hasMovedThisTurn = false;
            isMoveInProgress = false;
            if (_moveLockCoroutine != null)
            {
                StopCoroutine(_moveLockCoroutine);
                _moveLockCoroutine = null;
            }

            // 0. Reset scoreboard to 0-0 and multipliers to 1
            ScoreService?.Reset();

            if (Context != null)
            {
                Context.ClearLockedTile();
                Context.EnforceTileFreeze = enforceTileFreeze;
                Context.IsAuthoritativeTimer = !(IsOnlineMatch && ConnectionManager.Instance != null && !ConnectionManager.Instance.IsHost);
                Context.SetRemainingMatchTimeDirect(GetEffectiveMatchDurationSeconds());
            }

            // 1. Initialize GridModel first so model and views are 100% in sync with new random board layout and tokens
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

            // 3. Reset all UI presenters to fresh 0 score, 5:00 timer, and round counts
            if (CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance != null)
            {
                CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance.RefreshAll();
            }
            if (CleverVsSmart.Presentation.UI.WorldBoardLabelsPresenter.Instance != null)
            {
                CleverVsSmart.Presentation.UI.WorldBoardLabelsPresenter.Instance.RefreshAll();
            }

            // 4. Transition state machine to setup
            EnsureHUDExists();
            StateMachine.ChangeState(new MatchInitState(Context));
            UpdateRotationButtonStates();
        }

        private void EnsureHUDExists()
        {
            if (CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance == null && FindFirstObjectByType<CleverVsSmart.Presentation.UI.InGameMatchHUD>() == null)
            {
                var hudGo = new GameObject("[InGameMatchHUD]");
                hudGo.AddComponent<CleverVsSmart.Presentation.UI.InGameMatchHUD>();
                Debug.Log("[GameManager] InGameMatchHUD auto-bootstrapped.");
            }
            if (CleverVsSmart.Presentation.UI.WorldBoardLabelsPresenter.Instance == null && FindFirstObjectByType<CleverVsSmart.Presentation.UI.WorldBoardLabelsPresenter>() == null)
            {
                var worldGo = new GameObject("[WorldBoardLabelsPresenter]");
                worldGo.AddComponent<CleverVsSmart.Presentation.UI.WorldBoardLabelsPresenter>();
                Debug.Log("[GameManager] WorldBoardLabelsPresenter auto-bootstrapped.");
            }
            if (CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance == null && FindFirstObjectByType<CleverVsSmart.Presentation.UI.MatchGameOverModal>() == null)
            {
                var modalGo = new GameObject("[MatchGameOverModal]");
                modalGo.AddComponent<CleverVsSmart.Presentation.UI.MatchGameOverModal>();
                Debug.Log("[GameManager] MatchGameOverModal auto-bootstrapped.");
            }
            if (CleverVsSmart.Presentation.ScreenAspectAdapter.Instance == null && FindFirstObjectByType<CleverVsSmart.Presentation.ScreenAspectAdapter>() == null)
            {
                var adapterGo = new GameObject("[ScreenAspectAdapter]");
                adapterGo.AddComponent<CleverVsSmart.Presentation.ScreenAspectAdapter>();
                DontDestroyOnLoad(adapterGo);
                Debug.Log("[GameManager] ScreenAspectAdapter auto-bootstrapped.");
            }
        }

        public void ExecuteTileRotation(RotationDirection direction)
        {
            ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), direction);
        }

        public void ExecuteTileRotationForPlayer(PlayerId player, RotationDirection direction)
        {
            if (CleverVsSmart.Presentation.UI.LeaveMatchConfirmModal.IsOpen) return;
            if (boardGridView == null) return;

            // 1. Move Lock / Anti-Spam Check: block if move is already executing or player has no moves remaining
            bool hasMoves = TurnService != null && TurnService.IsTurnActive && TurnService.HasMovesRemaining;
            if (isMoveInProgress || !hasMoves || (NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsWaitingForHostAck))
            {
                Debug.Log($"<color=#FFAA00>[GameManager] Move blocked: Move in progress ({isMoveInProgress}) or no moves remaining!</color>");
                return;
            }

            // 2. Check if any tile on board is currently executing an animation
            if (boardGridView.IsAnyTileAnimating())
            {
                Debug.Log("[GameManager] Move blocked: Board tile is currently animating. Please wait!");
                return;
            }

            // 3. Turn Check: Is turn active?
            if (TurnService == null || !TurnService.IsTurnActive)
            {
                Debug.Log("[GameManager] Move blocked: Turn is not currently active.");
                return;
            }

            // 4. Strict Turn Enforcement: Player 1 cannot move on Player 2's turn, and vice-versa
            if (enforcePlayerTurnOnInput && TurnService.CurrentPlayer != player)
            {
                string activeName = TurnService.CurrentPlayer == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
                string yourName = player == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
                Debug.Log($"<color=#FF5555>[GameManager] Not your turn! You are {yourName}. It is currently {activeName}'s turn.</color>");
                return;
            }

            // 5. Online Multiplayer Check:
            if (NetworkSession != null && NetworkSession.IsMultiplayerOnline)
            {
                if (NetworkSession.LocalPlayerId != player)
                {
                    Debug.Log($"[GameManager] Online: You are {NetworkSession.LocalPlayerId}. Waiting for opponent ({player}) to move!");
                    return;
                }
            }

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

            // 6. Check frozen tile (anti-deadlock): only blocks if tile was locked by the OPPONENT!
            if (enforceTileFreeze && Context != null && Context.LockedTile.HasValue &&
                Context.LockedTile.Value.x == selectedTile.X && Context.LockedTile.Value.y == selectedTile.Y)
            {
                if (Context.LockedByPlayer.HasValue && Context.LockedByPlayer.Value != player)
                {
                    selectedTile.PlayLockedShake();
                    if (IsOnlineMatch && NetworkMatchController.Instance != null)
                    {
                        NetworkMatchController.Instance.SendFrozenTileTapped(selectedTile.X, selectedTile.Y);
                    }
                    string oppName = Context.LockedByPlayer.Value == PlayerId.Smart ? "Smart (P1)" : "Clever (P2)";
                    Debug.Log($"<color=#FFAA00>[GameManager] Tile ({selectedTile.X}, {selectedTile.Y}) was just rotated by {oppName}. Anti-deadlock freeze: Pick another tile this turn!</color>");
                    return;
                }
            }

            // Lock input immediately to prevent button spamming
            hasMovedThisTurn = true;
            isMoveInProgress = true;
            UpdateRotationButtonStates();

            // Online route
            if (NetworkSession != null && NetworkSession.IsMultiplayerOnline)
            {
                CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayRotationSfx(direction == RotationDirection.Clockwise);
                NetworkSession.SendMove(new TileMoveNetworkData(selectedTile.X, selectedTile.Y, direction, player));
                StartMoveLockRoutine(selectedTile);
                return;
            }

            // Local pass & play route
            if (StateMachine.CurrentState is PlayerTurnState playerTurnState)
            {
                var command = new RotateTileCommand(GridModel, selectedTile.X, selectedTile.Y, direction, player);
                bool success = playerTurnState.SubmitRotationCommand(command);
                if (success)
                {
                    CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayRotationSfx(direction == RotationDirection.Clockwise);
                    string pName = player == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
                    string dirName = direction == RotationDirection.CounterClockwise ? "Anti-Clockwise" : "Clockwise";
                    Debug.Log($"[GameManager] {pName} rotated tile ({selectedTile.X}, {selectedTile.Y}) {dirName}!");
                    StartMoveLockRoutine(selectedTile);
                }
                else
                {
                    // Move rejected (e.g. frozen tile or duplicate)
                    hasMovedThisTurn = false;
                    isMoveInProgress = false;
                    UpdateRotationButtonStates();
                }
            }
            else
            {
                Debug.Log($"[GameManager] Cannot rotate: State is currently {StateMachine.CurrentState?.GetType().Name}");
                hasMovedThisTurn = false;
                isMoveInProgress = false;
                UpdateRotationButtonStates();
            }
        }

        private void StartMoveLockRoutine(TilePieceView tile)
        {
            if (_moveLockCoroutine != null) StopCoroutine(_moveLockCoroutine);
            _moveLockCoroutine = StartCoroutine(MoveLockRoutine(tile));
        }

        private IEnumerator MoveLockRoutine(TilePieceView tile)
        {
            // Wait for tile rotation animation to complete with safety timeout
            float animTimeout = 0.4f;
            if (tile != null)
            {
                while (tile.IsAnimating && animTimeout > 0f)
                {
                    animTimeout -= Time.deltaTime;
                    yield return null;
                }
            }

            // Cooldown pause for visual clarity and celebration popups
            yield return new WaitForSeconds(moveCooldownSeconds);

            // Wait until any active square resolution finishes with safety timeout
            float stateTimeout = 0.6f;
            while (StateMachine != null && !(StateMachine.CurrentState is PlayerTurnState) && !(StateMachine.CurrentState is MatchOverState) && stateTimeout > 0f)
            {
                stateTimeout -= Time.deltaTime;
                yield return null;
            }

            isMoveInProgress = false;
            if (TurnService != null && TurnService.HasMovesRemaining)
            {
                hasMovedThisTurn = false;
            }
            UpdateRotationButtonStates();
            _moveLockCoroutine = null;
        }

        public bool CanLocalPlayerInteractWithBoard()
        {
            if (CleverVsSmart.Presentation.UI.PreMatchBiddingModal.IsBiddingActive) return false;
            if (CleverVsSmart.Presentation.UI.LeaveMatchConfirmModal.IsOpen) return false;
            if (StateMachine == null || StateMachine.CurrentState is MatchOverState) return false;

            if (CleverVsSmart.AI.CleverBotEngine.IsBotMatch)
            {
                // In Bot match, local player is Smart. Zero board touch access during Bot's turn!
                if (TurnService != null && TurnService.CurrentPlayer != PlayerId.Smart)
                {
                    return false;
                }
            }

            bool isOnline = IsOnlineMatch || 
                            (NetworkSession != null && NetworkSession.IsMultiplayerOnline) || 
                            (ConnectionManager.Instance != null && (ConnectionManager.Instance.IsConnected || !string.IsNullOrEmpty(ConnectionManager.Instance.JoinCode)));
            if (isOnline)
            {
                if (NetworkMatchController.Instance != null)
                {
                    // Strictly disallow board touch if it is NOT the local player's turn
                    if (!NetworkMatchController.Instance.IsLocalTurn)
                    {
                        return false;
                    }

                    if (NetworkMatchController.Instance.IsWaitingForHostAck)
                    {
                        return false;
                    }
                }
                else
                {
                    PlayerId localId = (ConnectionManager.Instance != null && !ConnectionManager.Instance.IsHost)
                        ? PlayerId.Clever
                        : (NetworkSession != null ? NetworkSession.LocalPlayerId : PlayerId.Smart);

                    if (TurnService != null && TurnService.CurrentPlayer != localId)
                    {
                        return false;
                    }
                }
            }

            if (TurnService == null || !TurnService.IsTurnActive) return false;
            if (!TurnService.HasMovesRemaining || isMoveInProgress) return false;

            return true;
        }

        public void UpdateRotationButtonStates()
        {
            bool isOnline = IsOnlineMatch || 
                            (NetworkSession != null && NetworkSession.IsMultiplayerOnline) || 
                            (ConnectionManager.Instance != null && (ConnectionManager.Instance.IsConnected || !string.IsNullOrEmpty(ConnectionManager.Instance.JoinCode)));

            PlayerId activePlayer = (isOnline && NetworkMatchController.Instance != null)
                ? NetworkMatchController.Instance.CurrentActivePlayer
                : (TurnService != null ? TurnService.CurrentPlayer : PlayerId.Smart);
            bool isMatchOver = StateMachine != null && StateMachine.CurrentState is MatchOverState;
            bool hasMovesRemaining = !isMatchOver && TurnService != null && TurnService.IsTurnActive && TurnService.HasMovesRemaining;

            bool isTileFrozen = boardGridView != null && boardGridView.SelectedTile != null &&
                                IsTileFrozenForLocalPlayer(boardGridView.SelectedTile.X, boardGridView.SelectedTile.Y);
            bool canAct = hasMovesRemaining && !isMoveInProgress && !isTileFrozen;

            bool isSmartTurn = (activePlayer == PlayerId.Smart) && !isMatchOver;
            bool isCleverTurn = (activePlayer == PlayerId.Clever) && !isMatchOver;

            // Visual Enable / Disable (Visible to BOTH players on BOTH screens):
            // - During Smart's turn: Left buttons = ENABLED (bright full color), Right buttons = DISABLED (dimmed gray)
            // - During Clever's turn: Right buttons = ENABLED (bright full color), Left buttons = DISABLED (dimmed gray)
            bool p1VisuallyActive = isSmartTurn && canAct;
            bool p2VisuallyActive = isCleverTurn && canAct;

            bool canP1Click = false;
            bool canP2Click = false;

            if (isOnline)
            {
                // Host is ALWAYS Smart (P1); Client is ALWAYS Clever (P2)
                PlayerId localId = (ConnectionManager.Instance != null && !ConnectionManager.Instance.IsHost)
                    ? PlayerId.Clever
                    : (NetworkSession != null ? NetworkSession.LocalPlayerId : PlayerId.Smart);

                bool isWaitingForAck = NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsWaitingForHostAck;
                bool isMyTurn = (activePlayer == localId) && !isMatchOver;

                // Physical interactivity: When it is local player's turn on mobile, allow them to click
                canP1Click = isMyTurn && canAct && !isWaitingForAck;
                canP2Click = isMyTurn && canAct && !isWaitingForAck;
            }
            else if (CleverVsSmart.AI.CleverBotEngine.IsBotMatch)
            {
                // In Bot Match, the local human is Smart (P1). Clever (P2) is operated automatically by CleverBotEngine!
                canP1Click = isSmartTurn && canAct;
                canP2Click = false;
            }
            else
            {
                // Local Pass & Play: Active player clicks their side
                canP1Click = isSmartTurn && canAct;
                canP2Click = isCleverTurn && canAct;
            }

            // Player 1 (Smart) Buttons on LEFT:
            SetButtonInteractable(rotateClockwiseBtn, canP1Click);
            SetButtonInteractable(rotateCounterClockwiseBtn, canP1Click);
            SetSpriteButtonVisualAndInteractable(p1RotateClockwiseSprite, p1VisuallyActive, canP1Click);
            SetSpriteButtonVisualAndInteractable(p1RotateCounterClockwiseSprite, p1VisuallyActive, canP1Click);
            SetSpriteButtonVisualAndInteractable(rotateClockwiseSpriteBtn != null ? rotateClockwiseSpriteBtn.gameObject : null, p1VisuallyActive, canP1Click);
            SetSpriteButtonVisualAndInteractable(rotateCounterClockwiseSpriteBtn != null ? rotateCounterClockwiseSpriteBtn.gameObject : null, p1VisuallyActive, canP1Click);

            // Player 2 (Clever) Buttons on RIGHT:
            SetButtonInteractable(p2RotateClockwiseBtn, canP2Click);
            SetButtonInteractable(p2RotateCounterClockwiseBtn, canP2Click);
            SetSpriteButtonVisualAndInteractable(p2RotateClockwiseSprite, p2VisuallyActive, canP2Click);
            SetSpriteButtonVisualAndInteractable(p2RotateCounterClockwiseSprite, p2VisuallyActive, canP2Click);

            // Keep P2 buttons visible (dimmed/non-interactable during Bot match) so both stone pedestals remain visually symmetrical
            if (p2RotateClockwiseBtn != null) p2RotateClockwiseBtn.gameObject.SetActive(true);
            if (p2RotateCounterClockwiseBtn != null) p2RotateCounterClockwiseBtn.gameObject.SetActive(true);
            if (p2RotateClockwiseSprite != null) p2RotateClockwiseSprite.SetActive(true);
            if (p2RotateCounterClockwiseSprite != null) p2RotateCounterClockwiseSprite.SetActive(true);
        }

        private void SetButtonInteractable(Button btn, bool interactable)
        {
            if (btn != null)
            {
                btn.interactable = interactable;
                var canvasGroup = btn.GetComponent<CanvasGroup>();
                if (canvasGroup == null && btn.GetComponent<Graphic>() != null)
                {
                    canvasGroup = btn.gameObject.AddComponent<CanvasGroup>();
                }
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = interactable ? 1.0f : 0.35f;
                }
            }
        }

        private void SetSpriteButtonVisualAndInteractable(GameObject btnGo, bool visuallyActive, bool canClick)
        {
            if (btnGo == null) return;

            btnGo.SetActive(true);

            var juice = btnGo.GetComponent<CleverVsSmart.Presentation.UI.UIButtonJuice>();
            if (juice != null)
            {
                juice.SetInteractable(canClick);
            }

            var srs = btnGo.GetComponentsInChildren<SpriteRenderer>(true);
            // Clearly visible state: Bright opaque white when active; distinctly dimmed dark-gray when inactive
            Color targetColor = visuallyActive ? Color.white : new Color(0.38f, 0.38f, 0.38f, 0.90f);
            foreach (var sr in srs)
            {
                sr.sortingOrder = 15;
                sr.color = targetColor;
            }

            var col = btnGo.GetComponent<Collider2D>();
            if (col != null)
            {
                col.enabled = canClick;
            }
        }

        private void SetSpriteButtonInteractable(GameObject btnGo, bool interactable)
        {
            SetSpriteButtonVisualAndInteractable(btnGo, interactable, interactable);
        }

        private void SetSpriteButtonInteractable(CleverVsSmart.Presentation.UI.UIButtonJuice spriteBtn, bool interactable)
        {
            if (spriteBtn != null)
            {
                spriteBtn.SetInteractable(interactable);
                var sr = spriteBtn.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.sortingOrder = 10;
                    sr.color = interactable ? Color.white : new Color(0.40f, 0.40f, 0.40f, 0.40f);
                }
                var col = spriteBtn.GetComponent<Collider2D>();
                if (col != null)
                {
                    col.enabled = interactable;
                }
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

        public void UpdateVisualFrozenTile()
        {
            if (boardGridView == null) return;
            boardGridView.ClearAllFrozenTiles();

            // Do NOT freeze or deselect the tile while the SAME player still has bonus moves (+1/+2) on this turn!
            // Once their turn ends and passes to the opponent, the last rotated tile freezes for BOTH players.
            bool samePlayerStillHasMoves = TurnService != null && TurnService.IsTurnActive && TurnService.HasMovesRemaining &&
                                           Context != null && Context.LockedByPlayer.HasValue &&
                                           Context.LockedByPlayer.Value == TurnService.CurrentPlayer;

            if (enforceTileFreeze && Context != null && Context.LockedTile.HasValue && !samePlayerStillHasMoves)
            {
                boardGridView.SetTileFrozen(Context.LockedTile.Value.x, Context.LockedTile.Value.y);
            }
        }

        public bool IsTileFrozenForLocalPlayer(int x, int y)
        {
            if (!enforceTileFreeze || Context == null || !Context.LockedTile.HasValue)
            {
                return false;
            }

            if (Context.LockedTile.Value.x != x || Context.LockedTile.Value.y != y)
            {
                return false;
            }

            // In online multiplayer: Tile rotated by Player A is frozen against Player B on Player B's turn
            if (Context.LockedByPlayer.HasValue)
            {
                bool isOnline = IsOnlineMatch || 
                                (NetworkSession != null && NetworkSession.IsMultiplayerOnline) || 
                                (ConnectionManager.Instance != null && (ConnectionManager.Instance.IsConnected || !string.IsNullOrEmpty(ConnectionManager.Instance.JoinCode)));

                PlayerId localId = (NetworkMatchController.Instance != null && isOnline)
                    ? NetworkMatchController.Instance.LocalPlayerId
                    : (TurnService != null ? TurnService.CurrentPlayer : PlayerId.Smart);

                // If this tile was locked by the local player on a bonus move, allow them to re-rotate; otherwise frozen against opponent
                if (Context.LockedByPlayer.Value == localId && TurnService != null && TurnService.CurrentPlayer == localId)
                {
                    return false;
                }
            }

            return true;
        }

        private void HandleTileLocked(int x, int y)
        {
            UpdateVisualFrozenTile();
        }

        private void HandleTileUnlocked()
        {
            if (boardGridView != null)
            {
                boardGridView.ClearAllFrozenTiles();
            }
        }

        private void HandleBonusTurnGranted(PlayerId player, int newSquaresCount)
        {
            hasMovedThisTurn = false;
            string pName = player == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
            Debug.Log($"<color=#FFD700><b>🔥 [BONUS TURN GRANTED]</b> {pName} scored {newSquaresCount} new square(s)! All board tiles unfrozen. Bonus move awarded!</color>");
            if (boardGridView != null)
            {
                boardGridView.ClearAllFrozenTiles();
            }
            UpdateRotationButtonStates();
        }

        private void HandleRemainingMovesChanged(int remainingMoves)
        {
            if (remainingMoves > 0 && !isMoveInProgress)
            {
                hasMovedThisTurn = false;
            }
            UpdateRotationButtonStates();
        }

        private void HandleMatchOver(PlayerId? winner)
        {
            isMoveInProgress = false;
            hasMovedThisTurn = false;
            UpdateRotationButtonStates();

            // Broadcast authoritative match termination to remote player if this is the Host
            if (IsOnlineMatch && ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
            {
                NetworkMatchController.Instance?.SendMatchOver(winner);
            }

            // Record match win to Firebase 24-Hour Daily Leaderboard (Online & Random matches only)
            bool isCompetitive = IsOnlineMatch || CleverVsSmart.AI.CleverBotEngine.IsBotMatch;
            if (isCompetitive && CleverVsSmart.Containers.SecureServices.Leaderboard.DailyLeaderboardManager.Instance != null)
            {
                PlayerId localPlayer = CleverVsSmart.AI.CleverBotEngine.IsBotMatch
                    ? PlayerId.Smart
                    : (IsOnlineMatch && NetworkMatchController.Instance != null
                        ? NetworkMatchController.Instance.LocalPlayerId
                        : GetAllowedLocalPlayer());

                bool isWinner = winner.HasValue && winner.Value == localPlayer;
                if (isWinner)
                {
                    // If an active escrow exists, settleMatchRoom atomically increments the server daily leaderboard (+1) — avoid double-counting!
                    bool settledByEscrow = CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance != null &&
                                           CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance.ActiveEscrow != null &&
                                           CleverVsSmart.Containers.SecureServices.CloudData.FirebaseEconomyService.Instance.ActiveEscrow.IsLocked;
                    _ = CleverVsSmart.Containers.SecureServices.Leaderboard.DailyLeaderboardManager.Instance.RecordMatchWinAsync(pushToServer: !settledByEscrow);
                }
            }

            // Trigger sleek, full Game Over Modal with Winner, Final Scores, and Play Again / Main Menu buttons
            if (CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance != null)
            {
                CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance.HandleMatchOver(winner);
            }
            else
            {
                var modalGo = new GameObject("[MatchGameOverModal]");
                var modal = modalGo.AddComponent<CleverVsSmart.Presentation.UI.MatchGameOverModal>();
                modal.HandleMatchOver(winner);
            }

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

        private void HandleBoardSnapshotRestored()
        {
            hasMovedThisTurn = false;
            isMoveInProgress = false;
            UpdateVisualFrozenTile();
            UpdateRotationButtonStates();
            if (boardGridView != null && boardGridView.SelectedTile == null)
            {
                boardGridView.SelectTile(2, 2);
            }
            Debug.Log("[GameManager] Board snapshot applied. UI and selection re-synchronized!");
        }

        private void OnDestroy()
        {
            if (TurnService != null)
            {
                TurnService.OnTurnStarted -= HandleTurnStarted;
                TurnService.OnTurnEnded -= HandleTurnEnded;
                TurnService.OnRemainingMovesChanged -= HandleRemainingMovesChanged;
            }
            if (NetworkSession != null)
            {
                NetworkSession.OnRemoteMoveReceived -= HandleRemoteNetworkMove;
            }
            if (Context != null)
            {
                Context.OnBonusTurnGranted -= HandleBonusTurnGranted;
            }
            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnBoardSnapshotRestored -= HandleBoardSnapshotRestored;
                NetworkMatchController.Instance.OnRemoteTileSelected -= HandleRemoteTileSelected;
                NetworkMatchController.Instance.OnTurnChanged -= HandleNetworkTurnChanged;
            }
            if (Instance == this) Instance = null;
        }
    }
}
