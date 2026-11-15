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

        [Header("Views")]
        [SerializeField] private BoardGridView boardGridView;
        [SerializeField] private HUDScoreView hudScoreView;
        [SerializeField] private TokenRadarView tokenRadarView;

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

            // In online multiplayer, Client waits for synchronized seed from Host
            bool isOnlineClient = NetworkSession != null && NetworkSession.IsMultiplayerOnline && NetworkSession.LocalPlayerId == PlayerId.Clever;
            if (!isOnlineClient)
            {
                StartNewMatch();
            }
            else if (NetworkMatchController.Instance != null && NetworkMatchController.Instance.CurrentMatchSeed != -1)
            {
                StartNewMatch(NetworkMatchController.Instance.CurrentMatchSeed);
            }
        }

        private void Update()
        {
            StateMachine?.Update(Time.deltaTime);

            if (StateMachine?.CurrentState is PlayerTurnState)
            {
                Context?.TickMatchTime(Time.deltaTime);
            }

            HandleInputShortcuts();
            HandleDirectScreenClicks();
        }

        private void HandleDirectScreenClicks()
        {
            Vector2 screenPos = Vector2.zero;
            bool clicked = false;

#if ENABLE_INPUT_SYSTEM
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var touch = UnityEngine.InputSystem.Touchscreen.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                screenPos = mouse.position.ReadValue();
                clicked = true;
            }
            else if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
            {
                screenPos = touch.primaryTouch.position.ReadValue();
                clicked = true;
            }
#else
            if (Input.GetMouseButtonDown(0))
            {
                screenPos = Input.mousePosition;
                clicked = true;
            }
#endif
            if (!clicked) return;

            // If pointer is over uGUI Canvas UI (e.g. modals, buttons), let uGUI handle it
            if (UnityEngine.EventSystems.EventSystem.current != null && 
                UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            {
                return;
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

        private PlayerId GetAllowedLocalPlayer()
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

            // Setup Network Session (Online or Pass & Play)
            bool isOnline = IsOnlineMatch || (ConnectionManager.Instance != null && (ConnectionManager.Instance.IsConnected || ConnectionManager.Instance.Driver.IsCreated));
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
                boardGridView.SetOpponentSelectedTile(x, y, player);
            }
        }

        private void HandleNetworkTurnChanged(PlayerId activePlayer)
        {
            hasMovedThisTurn = false;
            isMoveInProgress = false;
            UpdateRotationButtonStates();
        }

        private void HandleTurnEnded(PlayerId player)
        {
            hasMovedThisTurn = true;
            UpdateRotationButtonStates();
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
            // If already assigned via Inspector, keep them
            if (p1RotateCounterClockwiseSprite != null && p1RotateClockwiseSprite != null &&
                p2RotateCounterClockwiseSprite != null && p2RotateClockwiseSprite != null)
            {
                return;
            }

            // Strategy 1: Find by exact GameObject names in the scene
            if (p1RotateCounterClockwiseSprite == null)
                p1RotateCounterClockwiseSprite = GameObject.Find("Main_game_screnn_elements_2");
            if (p1RotateClockwiseSprite == null)
                p1RotateClockwiseSprite = GameObject.Find("Main_game_screnn_elements_3");
            if (p2RotateCounterClockwiseSprite == null)
                p2RotateCounterClockwiseSprite = GameObject.Find("Main_game_screnn_elements_2 (1)");
            if (p2RotateClockwiseSprite == null)
                p2RotateClockwiseSprite = GameObject.Find("Main_game_screnn_elements_3 (1)");

            if (p1RotateCounterClockwiseSprite != null && p1RotateClockwiseSprite != null &&
                p2RotateCounterClockwiseSprite != null && p2RotateClockwiseSprite != null)
            {
                return;
            }

            // Strategy 2: Positional search
            var allSprites = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
            foreach (var sr in allSprites)
            {
                string sName = sr.gameObject.name;
                if (sName.Contains("Tail") || sName.Contains("Box2d") || sName.Contains("Board") || sName.Contains("Main Camera")) continue;

                Vector3 pos = sr.transform.position;
                // Buttons are located in lower half of screen (Y between -5.0 and -1.5)
                if (pos.y < -1.5f && pos.y > -5.0f)
                {
                    // Player 1 (Left side, X < -1.0: elements around x = -7.86 and -5.99)
                    if (pos.x < -6.8f && p1RotateCounterClockwiseSprite == null)
                    {
                        p1RotateCounterClockwiseSprite = sr.gameObject;
                    }
                    else if (pos.x >= -6.8f && pos.x < -1.0f && p1RotateClockwiseSprite == null)
                    {
                        p1RotateClockwiseSprite = sr.gameObject;
                    }
                    // Player 2 (Right side, X > 1.0: elements around x = 6.06 and 7.93)
                    else if (pos.x > 1.0f && pos.x < 7.0f && p2RotateCounterClockwiseSprite == null)
                    {
                        p2RotateCounterClockwiseSprite = sr.gameObject;
                    }
                    else if (pos.x >= 7.0f && p2RotateClockwiseSprite == null)
                    {
                        p2RotateClockwiseSprite = sr.gameObject;
                    }
                }
            }
        }

        private void SetupSpriteButton(GameObject btnGo, UnityEngine.Events.UnityAction action, string label)
        {
            if (btnGo == null) return;

            // 1. Ensure BoxCollider2D exists and is active so clicks register
            var col = btnGo.GetComponent<BoxCollider2D>();
            if (col == null)
            {
                col = btnGo.AddComponent<BoxCollider2D>();
            }
            col.enabled = true;

            var sr = btnGo.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null)
            {
                col.size = sr.sprite.rect.size / sr.sprite.pixelsPerUnit;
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

            // Player 1 2D Sprite Buttons
            SetupSpriteButton(p1RotateCounterClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.CounterClockwise), "P1 Rotate Anti-Clockwise");
            SetupSpriteButton(p1RotateClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.Clockwise), "P1 Rotate Clockwise");

            // Player 2 2D Sprite Buttons
            SetupSpriteButton(p2RotateCounterClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.CounterClockwise), "P2 Rotate Anti-Clockwise");
            SetupSpriteButton(p2RotateClockwiseSprite, () => ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), RotationDirection.Clockwise), "P2 Rotate Clockwise");

            // Legacy fallback
            if (rotateClockwiseSpriteBtn != null)
                rotateClockwiseSpriteBtn.onClick.AddListener(RotateSelectedTileClockwise);

            if (rotateCounterClockwiseSpriteBtn != null)
                rotateCounterClockwiseSpriteBtn.onClick.AddListener(RotateSelectedTileCounterClockwise);

            UpdateRotationButtonStates();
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
            }

            string pName = newPlayer == PlayerId.Smart ? "Player 1 (Smart)" : "Player 2 (Clever)";
            Debug.Log($"<color=#00E5FF><b>[TURN STARTED]</b> It is now {pName}'s turn! Exactly 1 move allowed.</color>");
        }

        public void StartNewMatch(int seed = -1)
        {
            if (gameOverPanel != null) gameOverPanel.SetActive(false);

            hasMovedThisTurn = false;
            isMoveInProgress = false;
            if (_moveLockCoroutine != null)
            {
                StopCoroutine(_moveLockCoroutine);
                _moveLockCoroutine = null;
            }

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
        }

        public void ExecuteTileRotation(RotationDirection direction)
        {
            ExecuteTileRotationForPlayer(GetAllowedLocalPlayer(), direction);
        }

        public void ExecuteTileRotationForPlayer(PlayerId player, RotationDirection direction)
        {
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

        public void UpdateRotationButtonStates()
        {
            bool isOnline = (IsOnlineMatch || (NetworkSession != null && NetworkSession.IsMultiplayerOnline));
            PlayerId activePlayer = TurnService != null ? TurnService.CurrentPlayer : PlayerId.Smart;
            bool hasMovesRemaining = TurnService != null && TurnService.IsTurnActive && TurnService.HasMovesRemaining;
            bool canPlayerAct = hasMovesRemaining && !isMoveInProgress;

            if (isOnline)
            {
                PlayerId localId = NetworkSession != null ? NetworkSession.LocalPlayerId : PlayerId.Smart;
                bool isWaitingForAck = NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsWaitingForHostAck;
                bool canLocalPlayerMove = (localId == activePlayer) && canPlayerAct && !isWaitingForAck;

                SetButtonInteractable(rotateClockwiseBtn, canLocalPlayerMove);
                SetButtonInteractable(rotateCounterClockwiseBtn, canLocalPlayerMove);

                // In Online Mode on mobile, both left and right button pairs are active on local player's turn so either thumb can rotate
                SetSpriteButtonInteractable(p1RotateClockwiseSprite, canLocalPlayerMove);
                SetSpriteButtonInteractable(p1RotateCounterClockwiseSprite, canLocalPlayerMove);
                SetSpriteButtonInteractable(p2RotateClockwiseSprite, canLocalPlayerMove);
                SetSpriteButtonInteractable(p2RotateCounterClockwiseSprite, canLocalPlayerMove);

                SetSpriteButtonInteractable(rotateClockwiseSpriteBtn, canLocalPlayerMove);
                SetSpriteButtonInteractable(rotateCounterClockwiseSpriteBtn, canLocalPlayerMove);

                if (p2RotateClockwiseBtn != null) p2RotateClockwiseBtn.gameObject.SetActive(false);
                if (p2RotateCounterClockwiseBtn != null) p2RotateCounterClockwiseBtn.gameObject.SetActive(false);
            }
            else
            {
                // Local Pass & Play Mode:
                bool canSmartMove = (activePlayer == PlayerId.Smart) && canPlayerAct;
                bool canCleverMove = (activePlayer == PlayerId.Clever) && canPlayerAct;

                SetButtonInteractable(rotateClockwiseBtn, canSmartMove);
                SetButtonInteractable(rotateCounterClockwiseBtn, canSmartMove);

                SetButtonInteractable(p2RotateClockwiseBtn, canCleverMove);
                SetButtonInteractable(p2RotateCounterClockwiseBtn, canCleverMove);

                SetSpriteButtonInteractable(p1RotateClockwiseSprite, canSmartMove);
                SetSpriteButtonInteractable(p1RotateCounterClockwiseSprite, canSmartMove);
                SetSpriteButtonInteractable(p2RotateClockwiseSprite, canCleverMove);
                SetSpriteButtonInteractable(p2RotateCounterClockwiseSprite, canCleverMove);

                SetSpriteButtonInteractable(rotateClockwiseSpriteBtn, canPlayerAct);
                SetSpriteButtonInteractable(rotateCounterClockwiseSpriteBtn, canPlayerAct);
            }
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
                    canvasGroup.alpha = interactable ? 1.0f : 0.38f;
                }
            }
        }

        private void SetSpriteButtonInteractable(GameObject btnGo, bool interactable)
        {
            if (btnGo == null) return;

            var juice = btnGo.GetComponent<CleverVsSmart.Presentation.UI.UIButtonJuice>();
            if (juice != null)
            {
                juice.SetInteractable(interactable);
            }

            var sr = btnGo.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.color = interactable ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.38f);
            }

            var col = btnGo.GetComponent<Collider2D>();
            if (col != null)
            {
                col.enabled = interactable;
            }
        }

        private void SetSpriteButtonInteractable(CleverVsSmart.Presentation.UI.UIButtonJuice spriteBtn, bool interactable)
        {
            if (spriteBtn != null)
            {
                spriteBtn.SetInteractable(interactable);
                var sr = spriteBtn.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.color = interactable ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.38f);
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

            if (enforceTileFreeze && Context != null && Context.LockedTile.HasValue && Context.LockedByPlayer.HasValue)
            {
                PlayerId activePlayer = TurnService != null ? TurnService.CurrentPlayer : PlayerId.Smart;
                // Only show freeze visually if locked by the OPPONENT!
                if (Context.LockedByPlayer.Value != activePlayer)
                {
                    boardGridView.SetTileFrozen(Context.LockedTile.Value.x, Context.LockedTile.Value.y);
                }
            }
        }

        public bool IsTileFrozenForLocalPlayer(int x, int y)
        {
            if (!enforceTileFreeze || Context == null || !Context.LockedTile.HasValue || !Context.LockedByPlayer.HasValue)
            {
                return false;
            }

            if (Context.LockedTile.Value.x != x || Context.LockedTile.Value.y != y)
            {
                return false;
            }

            PlayerId activePlayer = TurnService != null ? TurnService.CurrentPlayer : PlayerId.Smart;
            // Only frozen if locked by the OPPONENT!
            return Context.LockedByPlayer.Value != activePlayer;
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
