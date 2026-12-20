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
        public static bool IsShuffleIntroActive { get; private set; } = false;
        private Coroutine _shuffleIntroRoutine;
        private readonly System.Collections.Generic.List<GameObject> _shuffleTempObjs = new System.Collections.Generic.List<GameObject>();
        private bool _hasPlayedShuffleIntroThisMatch = false;
        private static Sprite _cinematicDiscSprite;
        private static Sprite _cinematicBloomSprite;
        private static Sprite _cinematicRaysSprite;
        private static Sprite _cinematicRingSprite;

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

            // Stop any running shuffle intro coroutine BEFORE ClearExisting() destroys child SpriteRenderers!
            bool interruptedIntro = (_shuffleIntroRoutine != null);
            CleanupShuffleIntroObjects();
            if (interruptedIntro) _hasPlayedShuffleIntroThisMatch = false;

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

            // Play the cinematic Token Mix & Flip-to-? Intro ONCE per fresh match (Offline, Online Host, Online Client, Random!)
            if (Application.isPlaying && !_hasPlayedShuffleIntroThisMatch && model.CountTotalRevealedVertices() == 0)
            {
                _hasPlayedShuffleIntroThisMatch = true;
                PlayMatchStartTokenShuffleIntro();
            }
        }

        private void OnDestroy()
        {
            CleanupShuffleIntroObjects();
        }

        private void CleanupShuffleIntroObjects()
        {
            IsShuffleIntroActive = false;
            if (_shuffleIntroRoutine != null)
            {
                StopCoroutine(_shuffleIntroRoutine);
                _shuffleIntroRoutine = null;
            }
            for (int i = 0; i < _shuffleTempObjs.Count; i++)
            {
                if (_shuffleTempObjs[i] != null) Destroy(_shuffleTempObjs[i]);
            }
            _shuffleTempObjs.Clear();

            // Ensure all real vertex views are visible again
            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    if (_vertexViews[u, v] != null && !_vertexViews[u, v].gameObject.activeSelf)
                    {
                        _vertexViews[u, v].gameObject.SetActive(true);
                    }
                }
            }
        }

        public void PlayMatchStartTokenShuffleIntro()
        {
            CleanupShuffleIntroObjects();
            if (!Application.isPlaying || _boundModel == null) return;
            _shuffleIntroRoutine = StartCoroutine(MatchStartTokenShuffleRoutine());
        }

        private System.Collections.IEnumerator MatchStartTokenShuffleRoutine()
        {
            // Wait 2 frames so Online/Random PreMatchBiddingModal activates first on scene load!
            yield return null;
            yield return null;

            // In Online & Random modes, wait cleanly until the Bid Window closes so the intro NEVER plays behind it!
            while (CleverVsSmart.Presentation.UI.PreMatchBiddingModal.IsBiddingActive)
            {
                yield return null;
            }

            // If match already started or a vertex was already revealed (e.g. reconnection), skip cleanly
            if (_boundModel == null || _boundModel.CountTotalRevealedVertices() > 0)
            {
                _shuffleIntroRoutine = null;
                yield break;
            }

            IsShuffleIntroActive = true;

            const int total = GridBoardModel.VertWidth * GridBoardModel.VertHeight; // 25
            var targetPositions = new Vector3[total];
            var targetScales = new Vector3[total];
            var targetViews = new VertexNodeView[total];

            Vector3 boardCenter = Vector3.zero;
            int idx = 0;
            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    var vv = _vertexViews[u, v];
                    targetViews[idx] = vv;
                    if (vv != null)
                    {
                        targetPositions[idx] = vv.transform.position;
                        targetScales[idx] = vv.transform.localScale;
                        boardCenter += vv.transform.position;
                        if (vv.CurrentState == VertexState.Hidden)
                        {
                            vv.gameObject.SetActive(false);
                        }
                    }
                    idx++;
                }
            }
            boardCenter /= total;

            // Build a 100% cheat-proof visual pool matching the exact Coin/Gem/Star/Skull counts + bloom color per token!
            var decoySprites = new System.Collections.Generic.List<Sprite>(total);
            var decoyGlowColors = new System.Collections.Generic.List<Color>(total);
            int coins = _boundModel.CountRemainingHiddenTokens(TokenType.PlusOne);
            int gems = _boundModel.CountRemainingHiddenTokens(TokenType.PlusTwo);
            int stars = _boundModel.CountRemainingHiddenTokens(TokenType.DoubleBonus);
            int skulls = _boundModel.CountRemainingHiddenTokens(TokenType.SkullTrap);

            Color colCoin = new Color(1.00f, 0.82f, 0.16f, 1f);
            Color colGem = new Color(0.18f, 0.88f, 1.00f, 1f);
            Color colStar = new Color(0.95f, 0.36f, 1.00f, 1f);
            Color colSkull = new Color(1.00f, 0.22f, 0.18f, 1f);

            for (int i = 0; i < coins; i++) { decoySprites.Add(coinPlusOneSprite); decoyGlowColors.Add(colCoin); }
            for (int i = 0; i < gems; i++) { decoySprites.Add(gemPlusTwoSprite); decoyGlowColors.Add(colGem); }
            for (int i = 0; i < stars; i++) { decoySprites.Add(starDoubleBonusSprite); decoyGlowColors.Add(colStar); }
            for (int i = 0; i < skulls; i++) { decoySprites.Add(skullMinusTwoSprite); decoyGlowColors.Add(colSkull); }
            while (decoySprites.Count < total) { decoySprites.Add(coinPlusOneSprite); decoyGlowColors.Add(colCoin); }

            // Fisher-Yates shuffle so visual positions NEVER leak real hidden board positions!
            for (int i = decoySprites.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                var tmpSp = decoySprites[i]; decoySprites[i] = decoySprites[j]; decoySprites[j] = tmpSp;
                var tmpCl = decoyGlowColors[i]; decoyGlowColors[i] = decoyGlowColors[j]; decoyGlowColors[j] = tmpCl;
            }

            // =================================================================
            // CINEMATIC LIGHTING LAYERS (Full-Screen Dimmer, Sunburst, Bloom & Shockwave!)
            // =================================================================
            const int baseCinSort = 500;

            // 1. Full-Screen Warm-Midnight Dimmer Backdrop
            var dimGo = new GameObject("ShuffleIntro_Dimmer");
            dimGo.transform.SetParent(transform, false);
            dimGo.transform.position = new Vector3(boardCenter.x, boardCenter.y, -0.5f);
            dimGo.transform.localScale = new Vector3(36f, 22f, 1f);
            var dimSr = dimGo.AddComponent<SpriteRenderer>();
            dimSr.sprite = GetCinematicSquareSprite();
            dimSr.color = new Color(0.04f, 0.02f, 0.01f, 0f);
            dimSr.sortingOrder = baseCinSort;
            _shuffleTempObjs.Add(dimGo);

            // 2. Rotating Golden Volumetric Sunburst Rays
            var raysGo = new GameObject("ShuffleIntro_Sunburst");
            raysGo.transform.SetParent(transform, false);
            raysGo.transform.position = new Vector3(boardCenter.x, boardCenter.y, -0.45f);
            raysGo.transform.localScale = Vector3.zero;
            var raysSr = raysGo.AddComponent<SpriteRenderer>();
            raysSr.sprite = GetCinematicRaysSprite();
            raysSr.color = new Color(1.0f, 0.80f, 0.24f, 0f);
            raysSr.sortingOrder = baseCinSort + 2;
            _shuffleTempObjs.Add(raysGo);

            // 3. Soft Center Golden Bloom Core
            var coreBloomGo = new GameObject("ShuffleIntro_CoreBloom");
            coreBloomGo.transform.SetParent(transform, false);
            coreBloomGo.transform.position = new Vector3(boardCenter.x, boardCenter.y, -0.42f);
            coreBloomGo.transform.localScale = Vector3.zero;
            var coreBloomSr = coreBloomGo.AddComponent<SpriteRenderer>();
            coreBloomSr.sprite = GetCinematicBloomSprite();
            coreBloomSr.color = new Color(1.0f, 0.88f, 0.38f, 0f);
            coreBloomSr.sortingOrder = baseCinSort + 3;
            _shuffleTempObjs.Add(coreBloomGo);

            // 4. Expanding Golden Shockwave Ring (fires on scatter launch!)
            var shockGo = new GameObject("ShuffleIntro_Shockwave");
            shockGo.transform.SetParent(transform, false);
            shockGo.transform.position = new Vector3(boardCenter.x, boardCenter.y, -0.40f);
            shockGo.transform.localScale = Vector3.zero;
            var shockSr = shockGo.AddComponent<SpriteRenderer>();
            shockSr.sprite = GetCinematicRingSprite();
            shockSr.color = new Color(1.0f, 0.90f, 0.40f, 0f);
            shockSr.sortingOrder = baseCinSort + 4;
            _shuffleTempObjs.Add(shockGo);

            // 5. 24 Orbiting Golden Magic Sparkles
            const int sparkCount = 24;
            var sparkTrs = new Transform[sparkCount];
            var sparkSrs = new SpriteRenderer[sparkCount];
            var sparkAngles = new float[sparkCount];
            var sparkRadii = new float[sparkCount];
            var sparkSpeeds = new float[sparkCount];
            for (int s = 0; s < sparkCount; s++)
            {
                var spGo = new GameObject($"ShuffleSpark_{s}");
                spGo.transform.SetParent(transform, false);
                spGo.transform.position = boardCenter;
                var spSr = spGo.AddComponent<SpriteRenderer>();
                spSr.sprite = GetCinematicBloomSprite();
                spSr.color = new Color(1f, 0.92f, 0.45f, 0f);
                spSr.sortingOrder = baseCinSort + 5;
                sparkTrs[s] = spGo.transform;
                sparkSrs[s] = spSr;
                sparkAngles[s] = (s / (float)sparkCount) * Mathf.PI * 2f;
                sparkRadii[s] = UnityEngine.Random.Range(_tileSize * 1.4f, _tileSize * 4.8f);
                sparkSpeeds[s] = UnityEngine.Random.Range(1.8f, 3.8f) * (s % 2 == 0 ? 1f : -1f);
                _shuffleTempObjs.Add(spGo);
            }

            // 6. Spawn 25 BIG Full-Screen Showcase Tokens, each with its own Colored Bloom Aura!
            var tokenTrs = new Transform[total];
            var tokenSrs = new SpriteRenderer[total];
            var haloSrs = new SpriteRenderer[total];
            var ringRadiiX = new float[total];
            var ringRadiiY = new float[total];
            var ringAngles = new float[total];
            var ringSpeeds = new float[total];
            var showcaseScales = new Vector3[total];

            // Wide cinematic elliptical rings sweeping majestically across the full 16:9 screen!
            float innerRx = _tileSize * 2.25f;
            float innerRy = _tileSize * 1.75f;
            float outerRx = _tileSize * 4.35f;
            float outerRy = _tileSize * 2.95f;
            const int innerCount = 9;

            for (int i = 0; i < total; i++)
            {
                var go = new GameObject($"ShuffleToken_{i}");
                go.transform.SetParent(transform, false);
                go.transform.position = boardCenter;

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = decoySprites[i] != null ? decoySprites[i] : questionMysterySprite;
                sr.sortingOrder = baseCinSort + 20 + i * 2;

                // Big, unmistakable showcase size (~0.88 * tileSize) so every Coin/Gem/Star/Skull pops on phones!
                float desiredWorld = _tileSize * 0.88f;
                float spriteMax = (sr.sprite != null) ? Mathf.Max(0.01f, Mathf.Max(sr.sprite.bounds.size.x, sr.sprite.bounds.size.y)) : 1f;
                float sc = desiredWorld / spriteMax;
                showcaseScales[i] = new Vector3(sc, sc, 1f);
                go.transform.localScale = Vector3.zero;

                // Per-token colored bloom halo right behind each token!
                var haloGo = new GameObject("TokenBloom");
                haloGo.transform.SetParent(go.transform, false);
                haloGo.transform.localPosition = Vector3.zero;
                haloGo.transform.localScale = Vector3.one * (spriteMax * 2.35f);
                var hSr = haloGo.AddComponent<SpriteRenderer>();
                hSr.sprite = GetCinematicBloomSprite();
                Color gc = decoyGlowColors[i];
                hSr.color = new Color(gc.r, gc.g, gc.b, 0.72f);
                hSr.sortingOrder = sr.sortingOrder - 1;

                if (i < innerCount)
                {
                    ringRadiiX[i] = innerRx;
                    ringRadiiY[i] = innerRy;
                    ringAngles[i] = (i / (float)innerCount) * Mathf.PI * 2f;
                    ringSpeeds[i] = 4.6f; // Clockwise grand sweep
                }
                else
                {
                    ringRadiiX[i] = outerRx;
                    ringRadiiY[i] = outerRy;
                    ringAngles[i] = ((i - innerCount) / (float)(total - innerCount)) * Mathf.PI * 2f;
                    ringSpeeds[i] = -3.4f; // Counter-clockwise grand sweep
                }

                tokenTrs[i] = go.transform;
                tokenSrs[i] = sr;
                haloSrs[i] = hSr;
                _shuffleTempObjs.Add(go);
            }

            // -----------------------------------------------------------------
            // STAGE 1: FULL-SCREEN CINEMATIC BURST & SPOTLIGHT (0.00s -> 0.58s)
            // -----------------------------------------------------------------
            CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayMultiplierSfx();
            float elapsed = 0f;
            const float burstDur = 0.58f;
            while (elapsed < burstDur)
            {
                if (dimSr == null || raysGo == null || coreBloomSr == null) yield break;
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / burstDur);
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);

                // Deep dramatic theater dimming so the glowing tokens, bloom & rays POP!
                dimSr.color = new Color(0.015f, 0.008f, 0.004f, Mathf.Lerp(0f, 0.92f, u));
                raysGo.transform.localScale = Vector3.one * Mathf.Lerp(2f, 16f, u);
                raysGo.transform.Rotate(0f, 0f, -26f * Time.deltaTime);
                raysSr.color = new Color(1.0f, 0.78f, 0.20f, Mathf.Lerp(0f, 0.36f, u));
                coreBloomGo.transform.localScale = Vector3.one * Mathf.Lerp(1f, 7.2f, u);
                coreBloomSr.color = new Color(1.0f, 0.86f, 0.34f, Mathf.Lerp(0f, 0.40f, u));

                for (int s = 0; s < sparkCount; s++)
                {
                    sparkAngles[s] += Time.deltaTime * sparkSpeeds[s];
                    float srRad = sparkRadii[s] * u;
                    sparkTrs[s].position = boardCenter + new Vector3(Mathf.Cos(sparkAngles[s]) * srRad * 1.25f, Mathf.Sin(sparkAngles[s]) * srRad * 0.85f, -0.35f);
                    float spSc = 0.28f + Mathf.Sin(elapsed * 12f + s) * 0.12f;
                    sparkTrs[s].localScale = Vector3.one * spSc;
                    sparkSrs[s].color = new Color(1f, 0.94f, 0.50f, u * 0.85f);
                }

                for (int i = 0; i < total; i++)
                {
                    if (tokenTrs[i] == null) continue;
                    float ang = ringAngles[i] + elapsed * ringSpeeds[i] * 0.32f;
                    float rFactor = Mathf.Clamp01(eased);
                    tokenTrs[i].position = boardCenter + new Vector3(Mathf.Cos(ang) * ringRadiiX[i] * rFactor, Mathf.Sin(ang) * ringRadiiY[i] * rFactor, -0.25f);
                    tokenTrs[i].localScale = showcaseScales[i] * Mathf.Clamp(eased, 0f, 1.18f);
                }
                yield return null;
            }

            // -----------------------------------------------------------------
            // STAGE 2: FULL-SCREEN VORTEX SWIRL & VIVID BLOOM PULSE (0.58s -> 1.28s)
            // -----------------------------------------------------------------
            elapsed = 0f;
            const float mixDur = 0.70f;
            float nextShuffleTickSfx = 0.05f;
            var preScatterPos = new Vector3[total];
            while (elapsed < mixDur)
            {
                if (dimSr == null || raysGo == null || coreBloomSr == null) yield break;
                elapsed += Time.deltaTime;
                if (elapsed >= nextShuffleTickSfx)
                {
                    CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayRotationSfx(clockwise: (nextShuffleTickSfx * 10f) % 2f < 1f);
                    nextShuffleTickSfx += 0.18f;
                }
                float u = Mathf.Clamp01(elapsed / mixDur);
                float spinBoost = 1f + Mathf.Sin(u * Mathf.PI) * 2.1f;
                float vortexPull = 1f - Mathf.Sin(u * Mathf.PI) * 0.52f; // Pulls dramatically inward then expands!

                raysGo.transform.Rotate(0f, 0f, (-42f - u * 80f) * Time.deltaTime);
                float bloomPulse = 0.40f + Mathf.Sin(u * Mathf.PI) * 0.28f;
                coreBloomSr.color = new Color(1.0f, 0.90f, 0.44f, bloomPulse);
                coreBloomGo.transform.localScale = Vector3.one * (7.2f + Mathf.Sin(u * Mathf.PI) * 2.6f);

                for (int s = 0; s < sparkCount; s++)
                {
                    sparkAngles[s] += Time.deltaTime * sparkSpeeds[s] * spinBoost;
                    float srRad = sparkRadii[s] * vortexPull;
                    sparkTrs[s].position = boardCenter + new Vector3(Mathf.Cos(sparkAngles[s]) * srRad * 1.25f, Mathf.Sin(sparkAngles[s]) * srRad * 0.85f, -0.35f);
                    float spSc = 0.30f + Mathf.Sin(elapsed * 18f + s) * 0.14f;
                    sparkTrs[s].localScale = Vector3.one * spSc;
                }

                for (int i = 0; i < total; i++)
                {
                    if (tokenTrs[i] == null) continue;
                    ringAngles[i] += Time.deltaTime * ringSpeeds[i] * spinBoost;
                    Vector3 pos = boardCenter + new Vector3(
                        Mathf.Cos(ringAngles[i]) * ringRadiiX[i] * vortexPull,
                        Mathf.Sin(ringAngles[i]) * ringRadiiY[i] * vortexPull,
                        -0.25f);
                    tokenTrs[i].position = pos;
                    tokenTrs[i].localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(elapsed * 16f + i) * 22f);
                    preScatterPos[i] = pos;
                }
                yield return null;
            }

            // -----------------------------------------------------------------
            // STAGE 3: SHOCKWAVE LAUNCH + RADIAL SCATTER + 3D FLIP TO '?' (1.28s -> 2.24s)
            // -----------------------------------------------------------------
            CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayCoinSfx();
            var flipped = new bool[total];
            var finished = new bool[total];
            float questionSpriteMax = (questionMysterySprite != null)
                ? Mathf.Max(0.01f, Mathf.Max(questionMysterySprite.bounds.size.x, questionMysterySprite.bounds.size.y))
                : 1f;

            elapsed = 0f;
            const float scatterTotalDur = 0.96f;
            while (elapsed < scatterTotalDur)
            {
                if (dimSr == null || raysGo == null || coreBloomSr == null || shockSr == null) yield break;
                elapsed += Time.deltaTime;
                float su = Mathf.Clamp01(elapsed / scatterTotalDur);

                // Expanding golden shockwave ring on scatter launch!
                float shockU = Mathf.Clamp01(elapsed / 0.45f);
                shockGo.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 15.5f, 1f - Mathf.Pow(1f - shockU, 2f));
                shockSr.color = new Color(1.0f, 0.92f, 0.45f, (1f - shockU) * 0.80f);

                // Smoothly lift deep dimmer, sunburst, core bloom & sparkles as tokens settle onto the board!
                float fadeOut = 1f - Mathf.SmoothStep(0.15f, 0.92f, su);
                dimSr.color = new Color(0.015f, 0.008f, 0.004f, 0.92f * fadeOut);
                raysGo.transform.Rotate(0f, 0f, -35f * Time.deltaTime);
                raysSr.color = new Color(1.0f, 0.78f, 0.20f, 0.36f * fadeOut);
                coreBloomSr.color = new Color(1.0f, 0.86f, 0.34f, 0.40f * fadeOut);
                for (int s = 0; s < sparkCount; s++)
                {
                    sparkAngles[s] += Time.deltaTime * sparkSpeeds[s];
                    sparkSrs[s].color = new Color(1f, 0.94f, 0.50f, 0.85f * fadeOut);
                }

                for (int i = 0; i < total; i++)
                {
                    if (finished[i] || tokenTrs[i] == null) continue;

                    float delay = (i % 5) * 0.028f + (i / 5) * 0.024f;
                    float localT = elapsed - delay;
                    if (localT <= 0f) continue;

                    const float flyDur = 0.36f;
                    const float flipDur = 0.30f;

                    if (localT < flyDur)
                    {
                        float fu = localT / flyDur;
                        float ease = 1f - Mathf.Pow(1f - fu, 3f);
                        Vector3 p = Vector3.Lerp(preScatterPos[i], targetPositions[i], ease);
                        p.y += Mathf.Sin(fu * Mathf.PI) * (_tileSize * 0.32f);
                        p.z = -0.20f;
                        tokenTrs[i].position = p;
                        tokenTrs[i].localEulerAngles = Vector3.zero;
                        tokenTrs[i].localScale = Vector3.Lerp(showcaseScales[i], showcaseScales[i] * 0.62f, ease);
                    }
                    else if (localT < flyDur + flipDur)
                    {
                        float flU = (localT - flyDur) / flipDur;
                        tokenTrs[i].position = new Vector3(targetPositions[i].x, targetPositions[i].y, -0.15f);

                        if (flU < 0.5f)
                        {
                            float sx = Mathf.Lerp(1f, 0f, flU * 2f);
                            Vector3 baseSc = showcaseScales[i] * 0.62f;
                            tokenTrs[i].localScale = new Vector3(baseSc.x * sx, baseSc.y, 1f);
                        }
                        else
                        {
                            if (!flipped[i])
                            {
                                flipped[i] = true;
                                if (questionMysterySprite != null && tokenSrs[i] != null)
                                {
                                    tokenSrs[i].sprite = questionMysterySprite;
                                    tokenSrs[i].color = new Color(1f, 0.98f, 0.78f, 1f);
                                }
                                // Bright golden bloom flash right when the pin flips to '?'!
                                if (haloSrs[i] != null)
                                {
                                    haloSrs[i].color = new Color(1f, 0.94f, 0.45f, 0.95f);
                                }
                            }
                            float halfU = (flU - 0.5f) * 2f;
                            float sx = Mathf.Lerp(0f, 1f, halfU);
                            float pop = 1f + Mathf.Sin(halfU * Mathf.PI) * 0.28f;
                            Vector3 qBase = targetScales[i] != Vector3.zero
                                ? targetScales[i]
                                : Vector3.one * ((_tileSize * vertexSizeRatio) / questionSpriteMax);
                            tokenTrs[i].localScale = new Vector3(qBase.x * sx * pop, qBase.y * pop, 1f);
                            if (haloSrs[i] != null)
                            {
                                haloSrs[i].color = new Color(1f, 0.90f, 0.35f, (1f - halfU) * 0.85f);
                            }
                        }
                    }
                    else
                    {
                        finished[i] = true;
                        Destroy(tokenTrs[i].gameObject);
                        tokenTrs[i] = null;
                        if (targetViews[i] != null)
                        {
                            targetViews[i].gameObject.SetActive(true);
                        }
                    }
                }
                yield return null;
            }

            CleanupShuffleIntroObjects();
        }

        private static Sprite GetCinematicSquareSprite()
        {
            if (_cinematicDiscSprite != null) return _cinematicDiscSprite;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var cols = new Color32[16];
            for (int i = 0; i < 16; i++) cols[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(cols);
            tex.Apply();
            _cinematicDiscSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            return _cinematicDiscSprite;
        }

        private static Sprite GetCinematicBloomSprite()
        {
            if (_cinematicBloomSprite != null) return _cinematicBloomSprite;
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = r >= 1f ? 0f : Mathf.Pow(1f - r, 2.4f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _cinematicBloomSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _cinematicBloomSprite;
        }

        private static Sprite GetCinematicRaysSprite()
        {
            if (_cinematicRaysSprite != null) return _cinematicRaysSprite;
            const int sz = 256;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r >= 1f) { tex.SetPixel(x, y, Color.clear); continue; }
                    float angle = Mathf.Atan2(dy, dx);
                    float rays = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle * 16f)), 2.2f);
                    float fade = Mathf.Pow(1f - r, 1.35f);
                    float a = Mathf.Clamp01((rays * 0.78f + 0.16f) * fade);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _cinematicRaysSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _cinematicRaysSprite;
        }

        private static Sprite GetCinematicRingSprite()
        {
            if (_cinematicRingSprite != null) return _cinematicRingSprite;
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float band = 1f - Mathf.Clamp01(Mathf.Abs(r - 0.84f) / 0.14f);
                    float a = Mathf.Pow(band, 1.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _cinematicRingSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _cinematicRingSprite;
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
                    if (GameManager.IsOnlineMatch && CleverVsSmart.Networking.NetworkMatchController.Instance != null)
                    {
                        CleverVsSmart.Networking.NetworkMatchController.Instance.SendFrozenTileTapped(clickedTile.X, clickedTile.Y);
                    }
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

                    // If a real unlock happens while the shuffle intro is still running, finish the intro cleanly first!
                    if (_shuffleIntroRoutine != null) CleanupShuffleIntroObjects();
                    if (!vertView.gameObject.activeSelf) vertView.gameObject.SetActive(true);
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
                    // Ensure shuffle intro completes cleanly if Host made a fast move before Client's intro ended!
                    if (_shuffleIntroRoutine != null) CleanupShuffleIntroObjects();
                    if (!vertView.gameObject.activeSelf) vertView.gameObject.SetActive(true);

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
                    // Only clear selection if this tile is actually frozen for the active local player
                    // (NEVER wipe selection while the same player still has +1/+2 bonus moves!)
                    bool frozenForLocal = GameManager.Instance == null || GameManager.Instance.IsTileFrozenForLocalPlayer(x, y);
                    if (SelectedTile == _frozenTileView && frozenForLocal)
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
