using System;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Model;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    public class BoardGridView : MonoBehaviour
    {
        public enum GridFitMode
        {
            [Tooltip("Strict square fitting inside the smaller dimension (no overflow).")]
            FitInsideMin,
            [Tooltip("Strict square expanding to fill the larger dimension.")]
            FillMax,
            [Tooltip("Stretch width and height independently to fill box exactly.")]
            StretchExact
        }

        [Header("Visual Bounds Target (Playarena)")]
        [Tooltip("Drag your board's 'boxcollider' GameObject here. If left empty, it will automatically find 'boxcollider' in the scene!")]
        [SerializeField] private BoxCollider2D playAreaCollider;

        [Header("Wooden Frame Reference (Optional)")]
        [SerializeField] private SpriteRenderer boardFrameRenderer;

        [Header("Grid Fit & Alignment")]
        [Tooltip("Fit mode: FitInsideMin (safe square), FillMax (full square fill), StretchExact (stretches to box).")]
        [SerializeField] private GridFitMode fitMode = GridFitMode.FitInsideMin;
        [Tooltip("Fine-tuning scale multiplier (1.0 = exact).")]
        [Range(0.8f, 1.25f)]
        [SerializeField] private float boardScaleMultiplier = 1.0f;
        [Tooltip("Optional manual offset to fine-tune center position if desired.")]
        [SerializeField] private Vector2 manualOffset = Vector2.zero;
        [Tooltip("Margin / padding from the edges of the box collider (0 = exact edge-to-edge fit).")]
        [Range(0.0f, 0.15f)]
        [SerializeField] private float boardMarginPadding = 0.0f;
        [Tooltip("Tile spacing multiplier (1.0 = exact snug touch with zero gaps).")]
        [Range(0.95f, 1.05f)]
        [SerializeField] private float tileSpacingRatio = 1.0f;

        [Header("Prefabs / Prototypes")]
        [Tooltip("Your tile piece prefab (with BoxCollider2D and SpriteRenderer).")]
        [SerializeField] private GameObject tilePrefab;
        [Tooltip("Optional vertex / pin token prefab.")]
        [SerializeField] private GameObject vertexPrefab;

        [Header("Rendering & Layering")]
        [SerializeField] private int tileSortingOrder = 5;
        [SerializeField] private int vertexSortingOrder = 10;

        [Header("Vertex / Pin Appearance")]
        [Range(0.15f, 0.5f)]
        [SerializeField] private float vertexSizeRatio = 0.28f;

        [Header("Optional Sprite Overrides (Leave empty to use prefab's own sprite)")]
        [SerializeField] private Sprite lPipeTileSprite;
        [SerializeField] private Sprite questionMysterySprite;
        [SerializeField] private Sprite coinPlusOneSprite;
        [SerializeField] private Sprite gemPlusTwoSprite;
        [SerializeField] private Sprite starDoubleBonusSprite;
        [SerializeField] private Sprite skullMinusTwoSprite;
        [SerializeField] private Sprite usedTrapMinusOneSprite;
        [Header("Tile Selection Visuals")]
        [Tooltip("Bright catchy selection color for Smart (Player 1).")]
        [ColorUsage(true, true)]
        [SerializeField] private Color smartSelectionColor = new Color(1.0f, 0.94f, 0.08f, 1f); // Blazing Neon Yellow-Gold
        [Tooltip("Bright catchy selection color for Clever (Player 2).")]
        [ColorUsage(true, true)]
        [SerializeField] private Color cleverSelectionColor = new Color(1.0f, 0.12f, 0.40f, 1f); // Blazing Neon Hot Magenta-Red
        [Tooltip("Fallback selection color.")]
        [ColorUsage(true, true)]
        [SerializeField] private Color selectedLColor = new Color(1.0f, 0.94f, 0.08f, 1f);

        public Color SelectedLColor => selectedLColor;
        public Color GetPlayerSelectionColor(PlayerId player)
        {
            return player == PlayerId.Smart ? smartSelectionColor : cleverSelectionColor;
        }

        public void SetSelectionGlowColor(Color color)
        {
            selectedLColor = color;
            if (SelectedTile != null)
            {
                SelectedTile.SetGlowColor(color);
            }
        }

        private TilePieceView[,] _tileViews = new TilePieceView[GridBoardModel.Width, GridBoardModel.Height];
        private VertexNodeView[,] _vertexViews = new VertexNodeView[GridBoardModel.VertWidth, GridBoardModel.VertHeight];
        private GridBoardModel _boundModel;
        private Vector3 _boardStart;
        private float _tileSize;
        private float _boardSquareSpan;

        public TilePieceView SelectedTile { get; private set; }

        public event Action<TilePieceView> OnTileSelectionChanged;

        private void Awake()
        {
            EnsurePlayAreaCollider();
        }

        private void OnValidate()
        {
            EnsurePlayAreaCollider();
        }

        private void EnsurePlayAreaCollider()
        {
            if (playAreaCollider == null)
            {
                var foundObj = GameObject.Find("boxcollider");
                if (foundObj != null)
                {
                    playAreaCollider = foundObj.GetComponent<BoxCollider2D>();
                }
                if (playAreaCollider == null)
                {
                    #if UNITY_2023_1_OR_NEWER
                    playAreaCollider = FindAnyObjectByType<BoxCollider2D>();
                    #else
                    playAreaCollider = FindObjectOfType<BoxCollider2D>();
                    #endif
                }
            }
        }

        [ContextMenu("Preview 6x6 Grid In Scene")]
        public void PreviewGridInEditor()
        {
            EnsurePlayAreaCollider();
            var dummyModel = new GridBoardModel();
            BuildBoard(dummyModel);
            Debug.Log("[BoardGridView] 6x6 Grid preview generated inside BoxCollider2D bounds!");
        }

        [ContextMenu("Clear Grid")]
        public void ClearGridInEditor()
        {
            ClearExisting();
            Debug.Log("[BoardGridView] Grid cleared!");
        }

        public void EnsureTokenSpritesLoaded()
        {
            if (questionMysterySprite == null) questionMysterySprite = Resources.Load<Sprite>("Tokens/mystery");
            if (coinPlusOneSprite == null) coinPlusOneSprite = Resources.Load<Sprite>("Tokens/coin");
            if (gemPlusTwoSprite == null) gemPlusTwoSprite = Resources.Load<Sprite>("Tokens/gem");
            if (starDoubleBonusSprite == null) starDoubleBonusSprite = Resources.Load<Sprite>("Tokens/star");
            if (skullMinusTwoSprite == null) skullMinusTwoSprite = Resources.Load<Sprite>("Tokens/skull");
            if (usedTrapMinusOneSprite == null) usedTrapMinusOneSprite = Resources.Load<Sprite>("Tokens/used_trap");
        }

        public void BuildBoard(GridBoardModel model)
        {
            if (model == null) return;

            ClearExisting();
            EnsurePlayAreaCollider();
            EnsureTokenSpritesLoaded();

            // 1. Calculate Play Area Dimensions from BoxCollider2D
            Vector3 origin;
            float usableW;
            float usableH;

            if (playAreaCollider != null)
            {
                origin = playAreaCollider.bounds.center + (Vector3)manualOffset;
                usableW = playAreaCollider.bounds.size.x * (1f - (boardMarginPadding * 2f)) * boardScaleMultiplier;
                usableH = playAreaCollider.bounds.size.y * (1f - (boardMarginPadding * 2f)) * boardScaleMultiplier;
            }
            else if (boardFrameRenderer != null)
            {
                origin = boardFrameRenderer.bounds.center + (Vector3)manualOffset;
                usableW = boardFrameRenderer.bounds.size.x * 0.75f * boardScaleMultiplier;
                usableH = boardFrameRenderer.bounds.size.y * 0.75f * boardScaleMultiplier;
            }
            else
            {
                origin = transform.position + (Vector3)manualOffset;
                usableW = 4.8f * boardScaleMultiplier;
                usableH = 4.8f * boardScaleMultiplier;
            }

            // A 6x6 board where tiles rotate by 90 degrees MUST be a pure 1:1 square!
            // If scale.x != scale.y, 90-degree rotations invert the scaling axes and distort the tile shape.
            float boardSquareSpan = (fitMode == GridFitMode.FillMax) 
                ? Mathf.Max(usableW, usableH) 
                : Mathf.Min(usableW, usableH);

            float tileSize = boardSquareSpan / GridBoardModel.Width;
            float totalSpanX = boardSquareSpan;
            float totalSpanY = boardSquareSpan;

            Vector3 boardStart = origin - new Vector3(boardSquareSpan * 0.5f, boardSquareSpan * 0.5f, 0f);

            _boardSquareSpan = boardSquareSpan;
            _tileSize = tileSize;
            _boardStart = boardStart;

            // 2. Measure Prefab Base Dimensions to Calculate Exact Uniform Scale
            GetTilePrefabBaseDimensions(out float prefabBaseWidth, out float prefabBaseHeight);
            float baseDimension = Mathf.Max(0.001f, Mathf.Max(prefabBaseWidth, prefabBaseHeight));
            float uniformScale = (tileSize / baseDimension) * tileSpacingRatio;

            Debug.Log($"[BoardGridView] Calculated Grid Fit: BoxCollider Bounds = ({usableW:F2} x {usableH:F2}), BoardSquareSpan = {boardSquareSpan:F3}, TileSize = {tileSize:F3}, PrefabBaseDim = {baseDimension:F3}, UniformScale = {uniformScale:F4}");

            // Compute Vertex Scale
            float vertScale = 0.28f;
            if (questionMysterySprite != null)
            {
                float vertSpriteW = Mathf.Max(questionMysterySprite.rect.width, questionMysterySprite.rect.height) / questionMysterySprite.pixelsPerUnit;
                vertScale = (tileSize * vertexSizeRatio) / vertSpriteW;
            }
            else
            {
                vertScale = uniformScale * vertexSizeRatio;
            }

            // 3. Instantiate 36 Perfectly Fitted Pure Square Tiles
            for (int x = 0; x < GridBoardModel.Width; x++)
            {
                for (int y = 0; y < GridBoardModel.Height; y++)
                {
                    Vector3 tilePos = new Vector3(
                        boardStart.x + (x + 0.5f) * tileSize,
                        boardStart.y + (y + 0.5f) * tileSize,
                        origin.z
                    );

                    GameObject tileObj;
                    if (tilePrefab != null)
                    {
                        tileObj = Instantiate(tilePrefab, tilePos, Quaternion.identity, transform);
                    }
                    else
                    {
                        tileObj = new GameObject($"Tile_{x}_{y}");
                        tileObj.transform.position = tilePos;
                        tileObj.transform.SetParent(transform);
                    }

                    // STRICT UNIFORM 1:1 SCALE (scale.x == scale.y):
                    // Guarantees zero shape deformation / squashing upon 90-degree rotations!
                    tileObj.transform.localScale = new Vector3(uniformScale, uniformScale, 1f);

                    var tileView = tileObj.GetComponent<TilePieceView>();
                    if (tileView == null)
                    {
                        tileView = tileObj.AddComponent<TilePieceView>();
                    }

                    var tileModel = model.GetTile(x, y);
                    tileView.Initialize(x, y, tileModel.Orientation, lPipeTileSprite);
                    tileView.SetSortingOrder(tileSortingOrder);
                    tileView.OnTileClicked += HandleTileClicked;

                    _tileViews[x, y] = tileView;
                }
            }

            // 4. Instantiate 25 Vertices at the 4-tile corner intersections (always present)
            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    Vector3 vertPos = new Vector3(
                        boardStart.x + (u + 1.0f) * tileSize,
                        boardStart.y + (v + 1.0f) * tileSize,
                        origin.z - 0.1f
                    );

                    GameObject vertObj;
                    if (vertexPrefab != null)
                    {
                        vertObj = Instantiate(vertexPrefab, vertPos, Quaternion.identity, transform);
                    }
                    else
                    {
                        vertObj = new GameObject($"Vertex_{u}_{v}");
                        vertObj.transform.position = vertPos;
                        vertObj.transform.SetParent(transform);
                    }

                    vertObj.transform.localScale = new Vector3(vertScale, vertScale, 1f);

                    var vertView = vertObj.GetComponent<VertexNodeView>();
                    if (vertView == null)
                    {
                        vertView = vertObj.AddComponent<VertexNodeView>();
                    }

                    vertView.SetSprites(
                        questionMysterySprite,
                        coinPlusOneSprite,
                        gemPlusTwoSprite,
                        starDoubleBonusSprite,
                        skullMinusTwoSprite,
                        usedTrapMinusOneSprite
                    );

                    vertView.Initialize(u, v, questionMysterySprite);
                    vertView.SetSortingOrder(vertexSortingOrder);
                    _vertexViews[u, v] = vertView;
                }
            }

            _boundModel = model;

            // Bind to model events (unsubscribe first to avoid duplicate listeners)
            model.OnBoardInitialized -= HandleBoardInitialized;
            model.OnBoardInitialized += HandleBoardInitialized;
            model.OnBoardStateRestored -= HandleBoardStateRestored;
            model.OnBoardStateRestored += HandleBoardStateRestored;
            model.OnTileRotated -= HandleTileRotatedInModel;
            model.OnTileRotated += HandleTileRotatedInModel;
            model.OnVertexStateChanged -= HandleVertexStateChangedInModel;
            model.OnVertexStateChanged += HandleVertexStateChangedInModel;
        }

        private void HandleBoardInitialized()
        {
            RefreshTileViewsFromModel();
        }

        private void HandleBoardStateRestored()
        {
            RefreshAllFromModel();
        }

        public void RefreshAllFromModel()
        {
            if (_boundModel == null) return;
            RefreshTileViewsFromModel();

            // Refresh all 25 vertex views
            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    var vertModel = _boundModel.GetVertex(u, v);
                    var vertView = _vertexViews != null ? _vertexViews[u, v] : null;
                    if (vertModel != null && vertView != null)
                    {
                        if (vertModel.State == VertexState.Hidden)
                        {
                            vertView.RefreshState(vertModel.CurrentToken, VertexState.Hidden);
                        }
                        else
                        {
                            vertView.RevealToken(vertModel.CurrentToken, vertModel.State);
                        }
                    }
                }
            }
        }

        public void RefreshTileViewsFromModel()
        {
            if (_boundModel == null) return;
            for (int x = 0; x < GridBoardModel.Width; x++)
            {
                for (int y = 0; y < GridBoardModel.Height; y++)
                {
                    var tileModel = _boundModel.GetTile(x, y);
                    if (tileModel != null && _tileViews[x, y] != null)
                    {
                        if (!_tileViews[x, y].IsAnimating)
                        {
                            _tileViews[x, y].Initialize(x, y, tileModel.Orientation);
                        }
                    }
                }
            }
        }

        private void HandleTileClicked(TilePieceView clickedTile) => HandleTileClicked(clickedTile, broadcast: true);

        private void HandleTileClicked(TilePieceView clickedTile, bool broadcast)
        {
            if (clickedTile == null) return;

            // When triggered locally: verify it is the local player's turn and tile is not frozen
            if (broadcast)
            {
                if (GameManager.Instance != null && !GameManager.Instance.CanLocalPlayerInteractWithBoard())
                {
                    return; // Not local player's turn - board touch access completely blocked
                }

                if (GameManager.IsOnlineMatch && CleverVsSmart.Networking.NetworkMatchController.Instance != null && !CleverVsSmart.Networking.NetworkMatchController.Instance.IsLocalTurn)
                {
                    return; // Strictly block non-active player from selecting tiles locally
                }

                if (GameManager.Instance != null && GameManager.Instance.IsTileFrozenForLocalPlayer(clickedTile.X, clickedTile.Y))
                {
                    clickedTile.PlayLockedShake();
                    Debug.Log($"<color=#FFAA00>[BoardGridView] Tile ({clickedTile.X}, {clickedTile.Y}) is FROZEN by opponent. Selection DENIED!</color>");
                    return; // Selection denied!
                }
            }

            if (SelectedTile != null)
            {
                SelectedTile.SetSelected(false);
            }

            SelectedTile = clickedTile;
            if (SelectedTile != null)
            {
                // Dynamic HDR Glow Color based on local player (Smart = Cyan HDR, Clever = Orange HDR)
                PlayerId localPlayer = (CleverVsSmart.Networking.NetworkMatchController.Instance != null && GameManager.IsOnlineMatch)
                    ? CleverVsSmart.Networking.NetworkMatchController.Instance.LocalPlayerId
                    : (GameManager.Instance?.TurnService?.CurrentPlayer ?? PlayerId.Smart);

                Color glowColor = GetPlayerSelectionColor(localPlayer);

                SelectedTile.SetGlowColor(glowColor);
                SelectedTile.SetSelected(true);

                // Broadcast selection in online mode so opponent sees our cursor live
                if (broadcast && GameManager.IsOnlineMatch && CleverVsSmart.Networking.NetworkMatchController.Instance != null)
                {
                    CleverVsSmart.Networking.NetworkMatchController.Instance.SendTileSelection(
                        clickedTile.X,
                        clickedTile.Y,
                        localPlayer
                    );
                }
            }

            OnTileSelectionChanged?.Invoke(SelectedTile);
        }

        private void HandleTileRotatedInModel(int x, int y, TileOrientation newOrientation, RotationDirection direction)
        {
            if (x >= 0 && x < GridBoardModel.Width && y >= 0 && y < GridBoardModel.Height)
            {
                if (_tileViews != null && _tileViews[x, y] != null)
                {
                    _tileViews[x, y].AnimateRotation(newOrientation, direction);
                }
            }
        }

        private void HandleVertexStateChangedInModel(int u, int v, TokenType token, VertexState state, int pointDelta)
        {
            if (u >= 0 && u < GridBoardModel.VertWidth && v >= 0 && v < GridBoardModel.VertHeight)
            {
                var vertView = _vertexViews[u, v];
                if (vertView != null)
                {
                    if (state == VertexState.Hidden)
                    {
                        vertView.RefreshState(token, VertexState.Hidden);
                        return;
                    }

                    vertView.RevealToken(token, state);

                    PlayerId actingPlayer = GameManager.Instance != null && GameManager.Instance.TurnService != null
                        ? GameManager.Instance.TurnService.CurrentPlayer
                        : PlayerId.Smart;

                    // If Host in online match: Transmit authoritative VertexUnlocked so Client gets the synced coin/reward animation!
                    if (GameManager.IsOnlineMatch && CleverVsSmart.Networking.ConnectionManager.Instance != null && CleverVsSmart.Networking.ConnectionManager.Instance.IsHost)
                    {
                        CleverVsSmart.Networking.NetworkMatchController.Instance?.SendVertexUnlocked((byte)u, (byte)v, token, state, actingPlayer, (short)pointDelta);
                    }

                    // Trigger cinematic center-screen big powerup showcase & board dimmer
                    if (PowerupCelebrationPresenter.Instance != null)
                    {
                        Sprite tokenSprite = vertView.GetSpriteForToken(token, state);
                        PowerupCelebrationPresenter.Instance.EnqueueUnlock(
                            vertView.transform.position,
                            tokenSprite,
                            token,
                            actingPlayer,
                            pointDelta
                        );
                    }
                }
            }
        }

        /// <summary>
        /// Plays the synced vertex reveal bounce and center-screen powerup animation received over the network.
        /// </summary>
        public void AnimateRemoteVertexReveal(int u, int v, TokenType token, VertexState state, PlayerId actingPlayer, int pointDelta)
        {
            if (u >= 0 && u < GridBoardModel.VertWidth && v >= 0 && v < GridBoardModel.VertHeight)
            {
                var vertView = _vertexViews != null ? _vertexViews[u, v] : null;
                if (vertView != null)
                {
                    // 1. Reveal on board
                    vertView.RevealToken(token, state);

                    // 2. Play synced center-screen hero pop-up & banner
                    if (PowerupCelebrationPresenter.Instance != null)
                    {
                        Sprite tokenSprite = vertView.GetSpriteForToken(token, state);
                        PowerupCelebrationPresenter.Instance.EnqueueUnlock(
                            vertView.transform.position,
                            tokenSprite,
                            token,
                            actingPlayer,
                            pointDelta
                        );
                    }
                }
            }
        }

        private void Update()
        {
            HandlePointerTileSelection();
        }

        private void HandlePointerTileSelection()
        {
            // Block all local pointer/touch interaction if it is not the local player's turn
            if (GameManager.Instance != null && !GameManager.Instance.CanLocalPlayerInteractWithBoard())
            {
                return;
            }
            if (GameManager.IsOnlineMatch && CleverVsSmart.Networking.NetworkMatchController.Instance != null && !CleverVsSmart.Networking.NetworkMatchController.Instance.IsLocalTurn)
            {
                return;
            }

            Vector2? screenPos = null;

#if ENABLE_INPUT_SYSTEM
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && mouse.leftButton != null && mouse.leftButton.wasPressedThisFrame)
            {
                screenPos = mouse.position.ReadValue();
            }
            else if (UnityEngine.InputSystem.Touchscreen.current != null &&
                     UnityEngine.InputSystem.Touchscreen.current.primaryTouch != null &&
                     UnityEngine.InputSystem.Touchscreen.current.primaryTouch.press != null &&
                     UnityEngine.InputSystem.Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                screenPos = UnityEngine.InputSystem.Touchscreen.current.primaryTouch.position.ReadValue();
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetMouseButtonDown(0))
            {
                screenPos = Input.mousePosition;
            }
#endif

            if (screenPos.HasValue && Camera.main != null)
            {
                Vector3 worldPoint = Camera.main.ScreenToWorldPoint(screenPos.Value);
                worldPoint.z = 0f;

                TilePieceView hitTile = null;

                // 1. RaycastAll to pierce through any board colliders
                RaycastHit2D[] hits = Physics2D.RaycastAll(worldPoint, Vector2.zero);
                foreach (var h in hits)
                {
                    if (h.collider != null)
                    {
                        var tv = h.collider.GetComponentInParent<TilePieceView>();
                        if (tv != null)
                        {
                            hitTile = tv;
                            break;
                        }
                    }
                }

                // 2. Direct mathematical grid coordinate hit detection (bypasses any collider blocking)
                if (hitTile == null && _tileSize > 0.001f)
                {
                    int gx = Mathf.FloorToInt((worldPoint.x - _boardStart.x) / _tileSize);
                    int gy = Mathf.FloorToInt((worldPoint.y - _boardStart.y) / _tileSize);
                    if (gx >= 0 && gx < GridBoardModel.Width && gy >= 0 && gy < GridBoardModel.Height)
                    {
                        hitTile = _tileViews[gx, gy];
                    }
                }

                if (hitTile != null)
                {
                    HandleTileClicked(hitTile);
                }
            }
        }

        private TilePieceView _frozenTileView;

        public void SelectTile(int x, int y) => SelectTileDirect(x, y, broadcast: true);

        public void SelectTileDirect(int x, int y, bool broadcast = true)
        {
            if (x >= 0 && x < GridBoardModel.Width && y >= 0 && y < GridBoardModel.Height)
            {
                var targetTile = _tileViews[x, y];
                if (targetTile != null)
                {
                    HandleTileClicked(targetTile, broadcast);
                }
            }
        }

        /// <summary>
        /// Synchronizes tile cursor selection received over the network without echo-broadcasting.
        /// Distinctly sets the glow color matching the remote player (Smart = Cyan, Clever = Orange).
        /// </summary>
        public void SelectRemoteTile(int x, int y, PlayerId player)
        {
            if (x < 0 || x >= GridBoardModel.Width || y < 0 || y >= GridBoardModel.Height) return;

            var targetTile = _tileViews[x, y];
            if (targetTile == null) return;

            if (_opponentSelectedTileView != null && _opponentSelectedTileView != targetTile)
            {
                _opponentSelectedTileView.SetOpponentSelected(false, player);
            }

            _opponentSelectedTileView = targetTile;

            // Highlight target tile with opponent's glowing cursor
            targetTile.SetOpponentSelected(true, player);

            // If the remote player is the active player, also update SelectedTile for authoritative moves
            PlayerId activePlayer = GameManager.Instance?.TurnService?.CurrentPlayer ?? PlayerId.Smart;
            if (player == activePlayer)
            {
                if (SelectedTile != null && SelectedTile != targetTile)
                {
                    SelectedTile.SetSelected(false);
                }
                SelectedTile = targetTile;
                Color glowColor = GetPlayerSelectionColor(player);
                targetTile.SetGlowColor(glowColor);
                targetTile.SetSelected(true);
            }

            OnTileSelectionChanged?.Invoke(targetTile);
            Debug.Log($"<color=#00E5FF><b>[BoardGridView] Remote Player {player} highlighted Tile ({x}, {y})</b></color>");
        }

        public TilePieceView GetTileView(int x, int y)
        {
            if (x >= 0 && x < GridBoardModel.Width && y >= 0 && y < GridBoardModel.Height)
            {
                return _tileViews[x, y];
            }
            return null;
        }

        public void SetTileFrozen(int x, int y)
        {
            if (_frozenTileView != null)
            {
                _frozenTileView.SetFrozen(false);
                _frozenTileView = null;
            }

            if (x >= 0 && x < GridBoardModel.Width && y >= 0 && y < GridBoardModel.Height)
            {
                _frozenTileView = _tileViews[x, y];
                if (_frozenTileView != null)
                {
                    if (SelectedTile == _frozenTileView)
                    {
                        SelectedTile.SetSelected(false);
                        SelectedTile = null;
                    }
                    _frozenTileView.SetFrozen(true);
                    Debug.Log($"[BoardGridView] Tile ({x}, {y}) is now FROZEN with Glacial Bloom!");
                }
            }
        }

        public void ClearAllFrozenTiles()
        {
            if (_frozenTileView != null)
            {
                _frozenTileView.SetFrozen(false);
                _frozenTileView = null;
            }

            for (int x = 0; x < GridBoardModel.Width; x++)
            {
                for (int y = 0; y < GridBoardModel.Height; y++)
                {
                    if (_tileViews[x, y] != null && _tileViews[x, y].IsFrozen)
                    {
                        _tileViews[x, y].SetFrozen(false);
                    }
                }
            }
        }

        private TilePieceView _opponentSelectedTileView;

        public void SetOpponentSelectedTile(int x, int y, PlayerId player)
        {
            if (_opponentSelectedTileView != null)
            {
                _opponentSelectedTileView.SetOpponentSelected(false, player);
                _opponentSelectedTileView = null;
            }

            if (x >= 0 && x < GridBoardModel.Width && y >= 0 && y < GridBoardModel.Height)
            {
                _opponentSelectedTileView = _tileViews[x, y];
                if (_opponentSelectedTileView != null)
                {
                    _opponentSelectedTileView.SetOpponentSelected(true, player);
                }
            }
        }

        public void ClearOpponentSelection()
        {
            if (_opponentSelectedTileView != null)
            {
                _opponentSelectedTileView.SetOpponentSelected(false, PlayerId.Smart);
                _opponentSelectedTileView = null;
            }
        }

        private void ClearExisting()
        {
            _frozenTileView = null;
            SelectedTile = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                if (Application.isPlaying)
                {
                    Destroy(child);
                }
                else
                {
                    DestroyImmediate(child);
                }
            }
        }

        /// <summary>
        /// Calculates the unscaled base visual dimensions of the tile prefab at root localScale (1, 1, 1).
        /// Prioritizes the active visual SpriteRenderer, properly taking into account child relative scales,
        /// or falls back to BoxCollider2D bounds, ensuring any sprite resolution or prefab hierarchy
        /// scales down or up to perfectly fit the board's box collider cell size.
        /// </summary>
        private void GetTilePrefabBaseDimensions(out float baseWidth, out float baseHeight)
        {
            baseWidth = 1f;
            baseHeight = 1f;

            // 1. If an explicit sprite override is provided, use its dimensions
            if (lPipeTileSprite != null)
            {
                baseWidth = lPipeTileSprite.rect.width / lPipeTileSprite.pixelsPerUnit;
                baseHeight = lPipeTileSprite.rect.height / lPipeTileSprite.pixelsPerUnit;
                return;
            }

            if (tilePrefab == null)
            {
                return;
            }

            // 2. Primary: inspect visual SpriteRenderer
            var sr = tilePrefab.GetComponentInChildren<SpriteRenderer>();
            if (sr != null && sr.sprite != null)
            {
                float relX = 1f;
                float relY = 1f;
                Transform curr = sr.transform;
                while (curr != null && curr != tilePrefab.transform)
                {
                    relX *= curr.localScale.x;
                    relY *= curr.localScale.y;
                    curr = curr.parent;
                }

                baseWidth = (sr.sprite.rect.width / sr.sprite.pixelsPerUnit) * Mathf.Abs(relX);
                baseHeight = (sr.sprite.rect.height / sr.sprite.pixelsPerUnit) * Mathf.Abs(relY);
                return;
            }

            // 3. Secondary: inspect BoxCollider2D
            var col = tilePrefab.GetComponentInChildren<BoxCollider2D>();
            if (col != null)
            {
                float relX = 1f;
                float relY = 1f;
                Transform curr = col.transform;
                while (curr != null && curr != tilePrefab.transform)
                {
                    relX *= curr.localScale.x;
                    relY *= curr.localScale.y;
                    curr = curr.parent;
                }

                baseWidth = col.size.x * Mathf.Abs(relX);
                baseHeight = col.size.y * Mathf.Abs(relY);
                return;
            }
        }

        /// <summary>
        /// Returns true if any tile on the board is currently executing a rotation animation.
        /// </summary>
        public bool IsAnyTileAnimating()
        {
            if (_tileViews == null) return false;
            for (int x = 0; x < GridBoardModel.Width; x++)
            {
                for (int y = 0; y < GridBoardModel.Height; y++)
                {
                    if (_tileViews[x, y] != null && _tileViews[x, y].IsAnimating)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void OnDrawGizmos()
        {
            EnsurePlayAreaCollider();

            if (playAreaCollider != null)
            {
                // Play area boundary
                Gizmos.color = new Color(0f, 1f, 1f, 0.6f);
                Gizmos.DrawWireCube(playAreaCollider.bounds.center, playAreaCollider.bounds.size);

                Vector3 origin = playAreaCollider.bounds.center + (Vector3)manualOffset;
                float usableW = playAreaCollider.bounds.size.x * (1f - (boardMarginPadding * 2f)) * boardScaleMultiplier;
                float usableH = playAreaCollider.bounds.size.y * (1f - (boardMarginPadding * 2f)) * boardScaleMultiplier;

                float boardSquareSpan = (fitMode == GridFitMode.FillMax) 
                    ? Mathf.Max(usableW, usableH) 
                    : Mathf.Min(usableW, usableH);

                float tileSize = boardSquareSpan / GridBoardModel.Width;
                Vector3 boardStart = origin - new Vector3(boardSquareSpan * 0.5f, boardSquareSpan * 0.5f, 0f);

                // 6x6 outer boundary
                Gizmos.color = Color.green;
                Gizmos.DrawWireCube(origin, new Vector3(boardSquareSpan, boardSquareSpan, 0.05f));

                // 36 individual tile grid cells
                Gizmos.color = new Color(0.2f, 1f, 0.2f, 0.4f);
                for (int x = 0; x < GridBoardModel.Width; x++)
                {
                    for (int y = 0; y < GridBoardModel.Height; y++)
                    {
                        Vector3 cellCenter = new Vector3(
                            boardStart.x + (x + 0.5f) * tileSize,
                            boardStart.y + (y + 0.5f) * tileSize,
                            origin.z
                        );
                        Gizmos.DrawWireCube(cellCenter, new Vector3(tileSize * 0.96f, tileSize * 0.96f, 0.01f));
                    }
                }
            }
            else if (boardFrameRenderer != null)
            {
                Gizmos.color = Color.green;
                float s = boardFrameRenderer.bounds.size.y * 0.75f;
                Gizmos.DrawWireCube(boardFrameRenderer.bounds.center, new Vector3(s, s, 0.1f));
            }
        }
    }
}
