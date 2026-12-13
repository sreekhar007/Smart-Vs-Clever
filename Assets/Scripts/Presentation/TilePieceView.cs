using System;
using System.Collections;
using CleverVsSmart.Core.Enums;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    [RequireComponent(typeof(SpriteRenderer))]
    public class TilePieceView : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private GameObject selectionGlow;
        [SerializeField] private SpriteRenderer glowSpriteRenderer;
        [SerializeField] private float rotationDuration = 0.12f;
        [Header("Glow & Bloom Juice")]
        [SerializeField] private float glowPulseSpeed = 5.5f;
        [SerializeField] private float minGlowIntensity = 0.92f;
        [SerializeField] private float maxGlowIntensity = 1.15f;
        [ColorUsage(true, true)]
        [SerializeField] private Color glowHdrColor = new Color(1.0f, 0.94f, 0.08f, 1f); // Ultra-Bright Neon Gold

        private static Sprite _selectionFrameSprite;

        private static Sprite GetSelectionFrameSprite()
        {
            if (_selectionFrameSprite != null) return _selectionFrameSprite;

            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "Procedural_TileSelectionFrame"
            };

            Color[] pixels = new Color[size * size];
            const float borderOuter = 0.11f;    // Thick vibrant outer neon border
            const float borderCore = 0.055f;    // Crisp white-hot rim core
            const float cornerLen = 0.28f;      // Bold L-shaped corner brackets
            const float cornerThick = 0.145f;   // Extra thick corner highlight
            const float innerGlowBand = 0.22f;  // Soft inner glow falloff

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size;
                float dy = Mathf.Min(ny, 1f - ny);

                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size;
                    float dx = Mathf.Min(nx, 1f - nx);
                    float edgeDist = Mathf.Min(dx, dy);

                    bool inCornerBracket =
                        (dx < cornerThick && dy < cornerLen) ||
                        (dy < cornerThick && dx < cornerLen);

                    float alpha = 0f;
                    float whiteness = 0f;

                    if (edgeDist < borderCore)
                    {
                        // Outer bright white-tinted neon rim (pops even without HDR bloom)
                        alpha = 1f;
                        whiteness = 0.55f;
                    }
                    else if (edgeDist < borderOuter || inCornerBracket)
                    {
                        // Solid vibrant neon border + bold corner brackets
                        alpha = 0.98f;
                        whiteness = inCornerBracket ? 0.35f : 0.15f;
                    }
                    else if (edgeDist < innerGlowBand)
                    {
                        // Smooth neon glow bleeding inward
                        float t = 1f - ((edgeDist - borderOuter) / (innerGlowBand - borderOuter));
                        alpha = Mathf.Lerp(0.18f, 0.55f, t * t);
                        whiteness = 0.05f;
                    }
                    else
                    {
                        // Light translucent center sheen so the L-pipe stays 100% crisp and clear
                        alpha = 0.18f;
                        whiteness = 0f;
                    }

                    // Encode slight whiteness boost into RGB (1.0 = full color tint)
                    float c = Mathf.Lerp(0.95f, 1.0f, whiteness);
                    pixels[y * size + x] = new Color(c, c, c, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();

            // PPU = size so native local size is exact 1.0 x 1.0 world units
            _selectionFrameSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            _selectionFrameSprite.name = "Procedural_TileSelectionFrameSprite";
            return _selectionFrameSprite;
        }

        private void FitFrameOverlayToTile(GameObject overlayObj, float scaleMultiplier)
        {
            if (overlayObj == null) return;
            Vector2 tileSize = Vector2.one;
            if (spriteRenderer != null && spriteRenderer.sprite != null)
            {
                Vector3 b = spriteRenderer.sprite.bounds.size;
                if (b.x > 0.001f && b.y > 0.001f)
                {
                    tileSize = new Vector2(b.x, b.y);
                }
            }
            overlayObj.transform.localPosition = Vector3.zero;
            overlayObj.transform.localRotation = Quaternion.identity;
            overlayObj.transform.localScale = new Vector3(tileSize.x * scaleMultiplier, tileSize.y * scaleMultiplier, 1f);
        }

        [Header("Glacial Freeze Lock (Anti-Deadlock Juice)")]
        [SerializeField] private GameObject freezeGlow;
        [SerializeField] private SpriteRenderer freezeSpriteRenderer;
        [ColorUsage(true, true)]
        [SerializeField] private Color freezeHdrColor = new Color(0.2f, 1.8f, 2.5f, 1f); // Glacial Cyan HDR Bloom
        [SerializeField] private float freezePulseSpeed = 3.2f;

        [Header("Opponent Cursor Glow (Real-Time Multiplayer)")]
        [SerializeField] private GameObject opponentGlow;
        [SerializeField] private SpriteRenderer opponentSpriteRenderer;
        public bool IsOpponentSelected { get; private set; }
        private Coroutine _opponentGlowCoroutine;
        private Color _currentOpponentColor;

        public Color GlowHdrColor => glowHdrColor;
        public Color FreezeHdrColor => freezeHdrColor;

        public int X { get; private set; }
        public int Y { get; private set; }
        public TileOrientation CurrentOrientation { get; private set; }
        public bool IsSelected { get; private set; }
        public bool IsFrozen { get; private set; }
        public bool IsAnimating { get; private set; }

        public event Action<TilePieceView> OnTileClicked;

        private Coroutine _rotationCoroutine;
        private Coroutine _glowCoroutine;
        private Coroutine _freezeCoroutine;
        private Coroutine _shakeCoroutine;
        private Vector3 _baseScale = Vector3.one;
        private bool _hasBaseScale = false;
        private Vector3 _originalLocalPosition;
        private bool _hasOriginalPosition = false;
        private float _currentAngle = 0f;

        private void Awake()
        {
            EnsureGlowComponents();

            var col = GetComponentInChildren<Collider2D>();
            if (col == null)
            {
                gameObject.AddComponent<BoxCollider2D>();
            }
            else if (col.gameObject != gameObject)
            {
                // Collider is on a child object (e.g. Box2d), add click forwarder
                var forwarder = col.gameObject.GetComponent<TileClickForwarder>();
                if (forwarder == null)
                {
                    forwarder = col.gameObject.AddComponent<TileClickForwarder>();
                }
                forwarder.Init(this);
            }

            SetSelected(false);
        }

        private void OnDisable()
        {
            if (_rotationCoroutine != null)
            {
                StopCoroutine(_rotationCoroutine);
                _rotationCoroutine = null;
            }
            IsAnimating = false;
        }

        private void EnsureGlowComponents()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            // Parent glow overlays to the visual SpriteRenderer's transform so they inherit
            // any child scale inside the tile prefab and NEVER render oversized across neighbor tiles.
            Transform glowParent = (spriteRenderer != null) ? spriteRenderer.transform : transform;

            if (selectionGlow == null)
            {
                var glowChild = glowParent.Find("SelectionGlow") ?? transform.Find("SelectionGlow");
                if (glowChild != null)
                {
                    selectionGlow = glowChild.gameObject;
                }
                else
                {
                    var glowObj = new GameObject("SelectionGlow");
                    glowObj.transform.SetParent(glowParent, false);
                    selectionGlow = glowObj;
                }
            }
            if (selectionGlow != null)
            {
                if (selectionGlow.transform.parent != glowParent)
                {
                    selectionGlow.transform.SetParent(glowParent, false);
                }
                FitFrameOverlayToTile(selectionGlow, 1.03f);
            }

            if (glowSpriteRenderer == null && selectionGlow != null)
            {
                glowSpriteRenderer = selectionGlow.GetComponent<SpriteRenderer>();
                if (glowSpriteRenderer == null)
                {
                    glowSpriteRenderer = selectionGlow.AddComponent<SpriteRenderer>();
                }
            }

            if (glowSpriteRenderer != null)
            {
                glowSpriteRenderer.sprite = GetSelectionFrameSprite();
                if (spriteRenderer != null)
                {
                    glowSpriteRenderer.sortingOrder = spriteRenderer.sortingOrder + 2;
                }
                // Use standard alpha-blended sprite shader so bright neon borders never muddy the tile underneath
                Shader defaultSpriteShader = Shader.Find("Sprites/Default");
                if (defaultSpriteShader != null && (glowSpriteRenderer.sharedMaterial == null || glowSpriteRenderer.sharedMaterial.shader != defaultSpriteShader))
                {
                    glowSpriteRenderer.material = new Material(defaultSpriteShader);
                }
            }

            if (freezeGlow == null)
            {
                var fChild = glowParent.Find("FreezeGlow") ?? transform.Find("FreezeGlow");
                if (fChild != null)
                {
                    freezeGlow = fChild.gameObject;
                }
                else
                {
                    var fObj = new GameObject("FreezeGlow");
                    fObj.transform.SetParent(glowParent, false);
                    freezeGlow = fObj;
                    freezeGlow.SetActive(false);
                }
            }
            if (freezeGlow != null)
            {
                if (freezeGlow.transform.parent != glowParent)
                {
                    freezeGlow.transform.SetParent(glowParent, false);
                }
                FitFrameOverlayToTile(freezeGlow, 1.03f);
            }

            if (freezeSpriteRenderer == null && freezeGlow != null)
            {
                freezeSpriteRenderer = freezeGlow.GetComponent<SpriteRenderer>();
                if (freezeSpriteRenderer == null)
                {
                    freezeSpriteRenderer = freezeGlow.AddComponent<SpriteRenderer>();
                }
            }

            if (freezeSpriteRenderer != null)
            {
                freezeSpriteRenderer.sprite = GetFrostOverlaySprite();
                if (spriteRenderer != null)
                {
                    freezeSpriteRenderer.sortingOrder = spriteRenderer.sortingOrder + 3;
                }
                Shader defaultSpriteShader = Shader.Find("Sprites/Default");
                if (defaultSpriteShader != null && (freezeSpriteRenderer.sharedMaterial == null || freezeSpriteRenderer.sharedMaterial.shader != defaultSpriteShader))
                {
                    freezeSpriteRenderer.material = new Material(defaultSpriteShader);
                }
            }

            if (opponentGlow == null)
            {
                var oChild = glowParent.Find("OpponentGlow") ?? transform.Find("OpponentGlow");
                if (oChild != null)
                {
                    opponentGlow = oChild.gameObject;
                }
                else
                {
                    var oObj = new GameObject("OpponentGlow");
                    oObj.transform.SetParent(glowParent, false);
                    opponentGlow = oObj;
                    opponentGlow.SetActive(false);
                }
            }
            if (opponentGlow != null)
            {
                if (opponentGlow.transform.parent != glowParent)
                {
                    opponentGlow.transform.SetParent(glowParent, false);
                }
                FitFrameOverlayToTile(opponentGlow, 1.03f);
            }

            if (opponentSpriteRenderer == null && opponentGlow != null)
            {
                opponentSpriteRenderer = opponentGlow.GetComponent<SpriteRenderer>();
                if (opponentSpriteRenderer == null)
                {
                    opponentSpriteRenderer = opponentGlow.AddComponent<SpriteRenderer>();
                }
            }

            if (opponentSpriteRenderer != null)
            {
                opponentSpriteRenderer.sprite = GetSelectionFrameSprite();
                if (spriteRenderer != null)
                {
                    opponentSpriteRenderer.sortingOrder = spriteRenderer.sortingOrder + 2;
                }
                Shader defaultSpriteShader = Shader.Find("Sprites/Default");
                if (defaultSpriteShader != null && (opponentSpriteRenderer.sharedMaterial == null || opponentSpriteRenderer.sharedMaterial.shader != defaultSpriteShader))
                {
                    opponentSpriteRenderer.material = new Material(defaultSpriteShader);
                }
            }
        }

        public void SetSortingOrder(int order)
        {
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer != null) spriteRenderer.sortingOrder = order;

            if (glowSpriteRenderer != null) glowSpriteRenderer.sortingOrder = order + 2;
            if (opponentSpriteRenderer != null) opponentSpriteRenderer.sortingOrder = order + 2;
            if (freezeSpriteRenderer != null) freezeSpriteRenderer.sortingOrder = order + 3;
        }

        public void Initialize(int x, int y, TileOrientation initialOrientation, Sprite tileSprite = null)
        {
            X = x;
            Y = y;
            CurrentOrientation = initialOrientation;
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (tileSprite != null && spriteRenderer != null)
            {
                spriteRenderer.sprite = tileSprite;
            }

            EnsureGlowComponents();
            if (spriteRenderer != null && spriteRenderer.sprite != null)
            {
                if (glowSpriteRenderer != null) glowSpriteRenderer.sprite = GetSelectionFrameSprite();
                if (opponentSpriteRenderer != null) opponentSpriteRenderer.sprite = GetSelectionFrameSprite();
                if (freezeSpriteRenderer != null) freezeSpriteRenderer.sprite = spriteRenderer.sprite;
                FitFrameOverlayToTile(selectionGlow, 1.03f);
                FitFrameOverlayToTile(opponentGlow, 1.03f);
            }

            _currentAngle = (int)initialOrientation * 90f;
            transform.localEulerAngles = new Vector3(0f, 0f, _currentAngle);

            // Capture base scale and position ONCE during initial board build.
            // Never overwrite _baseScale on subsequent snapshot refreshes (which caused 1.05x compounding growth!).
            if (!_hasBaseScale && transform.localScale.sqrMagnitude > 0.001f)
            {
                _baseScale = transform.localScale;
                _hasBaseScale = true;
            }
            else if (_hasBaseScale)
            {
                transform.localScale = (IsSelected || IsOpponentSelected) ? _baseScale * 1.05f : _baseScale;
            }

            if (!_hasOriginalPosition)
            {
                _originalLocalPosition = transform.localPosition;
                _hasOriginalPosition = true;
            }
        }

        private void OnMouseDown()
        {
            HandleClick();
        }

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            HandleClick();
        }

        public void HandleClick()
        {
            if (IsAnimating) return;

            var gm = GameManager.Instance;
            if (gm == null) return;

            // 1. Strict Turn Check: If it is NOT local player's turn, deny all board touches completely!
            if (!gm.CanLocalPlayerInteractWithBoard())
            {
                return;
            }

            if (GameManager.IsOnlineMatch && CleverVsSmart.Networking.NetworkMatchController.Instance != null && !CleverVsSmart.Networking.NetworkMatchController.Instance.IsLocalTurn)
            {
                return;
            }

            // 2. Strict Freeze Check: If tile is frozen for local player, deny selection and shake!
            if (gm.IsTileFrozenForLocalPlayer(X, Y))
            {
                PlayLockedShake();
                return; // Selection denied!
            }

            OnTileClicked?.Invoke(this);
        }

        public void SetGlowColor(Color color)
        {
            glowHdrColor = color;
            if (glowSpriteRenderer != null && IsSelected)
            {
                glowSpriteRenderer.color = color;
            }
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            EnsureGlowComponents();

            if (!_hasBaseScale && transform.localScale.sqrMagnitude > 0.001f)
            {
                _baseScale = transform.localScale;
                _hasBaseScale = true;
            }

            if (_glowCoroutine != null)
            {
                StopCoroutine(_glowCoroutine);
                _glowCoroutine = null;
            }

            if (selected)
            {
                // Visual Layer 1: Subtle scale punch/lift
                if (_hasBaseScale)
                {
                    transform.localScale = _baseScale * 1.05f;
                }

                // Visual Layer 2: Subtle warm tint matching the glow color (or frost tint if frozen)
                if (spriteRenderer != null)
                {
                    if (IsFrozen)
                    {
                        spriteRenderer.color = Color.Lerp(Color.white, new Color(0.7f, 0.95f, 1f, 1f), 0.5f);
                    }
                    else
                    {
                        Color tint = Color.Lerp(Color.white, glowHdrColor, 0.15f);
                        tint.a = 1f;
                        spriteRenderer.color = tint;
                    }
                }

                // Visual Layer 3: Neon pulse glow
                if (selectionGlow != null && !IsFrozen)
                {
                    selectionGlow.SetActive(true);
                    _glowCoroutine = StartCoroutine(GlowPulseRoutine());
                }

                Debug.Log($"[TilePieceView] Tile ({X}, {Y}) Selected!");
            }
            else
            {
                // Reset scale and color
                if (_hasBaseScale)
                {
                    transform.localScale = _baseScale;
                }

                if (spriteRenderer != null)
                {
                    spriteRenderer.color = IsFrozen ? Color.Lerp(Color.white, new Color(0.7f, 0.95f, 1f, 1f), 0.45f) : Color.white;
                }

                if (selectionGlow != null && selectionGlow.activeSelf)
                {
                    _glowCoroutine = StartCoroutine(GlowFadeOutRoutine());
                }
            }
        }

        public void SetOpponentSelected(bool selected, PlayerId player)
        {
            IsOpponentSelected = selected;
            EnsureGlowComponents();

            if (_opponentGlowCoroutine != null)
            {
                StopCoroutine(_opponentGlowCoroutine);
                _opponentGlowCoroutine = null;
            }

            if (selected)
            {
                _currentOpponentColor = player == PlayerId.Smart
                    ? new Color(1.0f, 0.94f, 0.08f, 1f)  // Blazing Neon Yellow-Gold for Smart
                    : new Color(1.0f, 0.12f, 0.40f, 1f); // Blazing Neon Hot Magenta-Red for Clever

                // Scale lift so opponent cursor selection is immediately obvious
                if (_hasBaseScale)
                {
                    transform.localScale = _baseScale * 1.06f;
                }

                // Clean subtle highlight tint so the L-pipe remains sharp and readable
                if (spriteRenderer != null && !IsFrozen)
                {
                    Color tint = Color.Lerp(Color.white, _currentOpponentColor, 0.16f);
                    tint.a = 1f;
                    spriteRenderer.color = tint;
                }

                if (opponentGlow != null)
                {
                    if (opponentSpriteRenderer != null)
                    {
                        opponentSpriteRenderer.sprite = GetSelectionFrameSprite();
                        opponentSpriteRenderer.sortingOrder = (spriteRenderer != null ? spriteRenderer.sortingOrder : 5) + 2;
                    }
                    FitFrameOverlayToTile(opponentGlow, 1.03f);
                    opponentGlow.SetActive(true);
                    _opponentGlowCoroutine = StartCoroutine(OpponentGlowPulseRoutine());
                }
            }
            else
            {
                if (_hasBaseScale)
                {
                    transform.localScale = _baseScale;
                }

                if (opponentGlow != null)
                {
                    opponentGlow.SetActive(false);
                }
                if (_opponentGlowCoroutine != null)
                {
                    StopCoroutine(_opponentGlowCoroutine);
                    _opponentGlowCoroutine = null;
                }
                if (spriteRenderer != null && !IsSelected)
                {
                    spriteRenderer.color = IsFrozen ? Color.Lerp(Color.white, new Color(0.7f, 0.95f, 1f, 1f), 0.45f) : Color.white;
                }
            }
        }

        private IEnumerator OpponentGlowPulseRoutine()
        {
            while (IsOpponentSelected)
            {
                float pulse = (Mathf.Sin(Time.time * 6.0f) + 1f) * 0.5f;

                if (opponentSpriteRenderer != null)
                {
                    Color c = Color.Lerp(_currentOpponentColor, Color.white, pulse * 0.30f);
                    c.a = Mathf.Lerp(0.90f, 1.0f, pulse);
                    opponentSpriteRenderer.color = c;
                }
                yield return null;
            }
        }

        private IEnumerator OpponentGlowFadeOutRoutine()
        {
            float elapsed = 0f;
            float duration = 0.15f;
            Color startColor = opponentSpriteRenderer != null ? opponentSpriteRenderer.color : Color.white;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (opponentSpriteRenderer != null)
                {
                    opponentSpriteRenderer.color = Color.Lerp(startColor, Color.clear, t);
                }
                yield return null;
            }

            if (opponentGlow != null)
            {
                opponentGlow.SetActive(false);
            }
            _opponentGlowCoroutine = null;
        }

        public void SetFrozen(bool frozen)
        {
            IsFrozen = frozen;
            EnsureGlowComponents();

            if (!_hasBaseScale && transform.localScale.sqrMagnitude > 0.001f)
            {
                _baseScale = transform.localScale;
                _hasBaseScale = true;
            }

            if (!_hasOriginalPosition)
            {
                _originalLocalPosition = transform.localPosition;
                _hasOriginalPosition = true;
            }

            if (_freezeCoroutine != null)
            {
                StopCoroutine(_freezeCoroutine);
                _freezeCoroutine = null;
            }

            if (frozen)
            {
                // Disengage local and remote selection glow so freeze state takes clear precedence
                if (IsSelected)
                {
                    SetSelected(false);
                }
                if (IsOpponentSelected)
                {
                    SetOpponentSelected(false, PlayerId.Smart);
                }

                _freezeCoroutine = StartCoroutine(FreezeRoutine());
            }
            else
            {
                _freezeCoroutine = StartCoroutine(ThawRoutine());
            }
        }

        private IEnumerator FreezeRoutine()
        {
            if (freezeGlow != null) freezeGlow.SetActive(true);

            // Flash freeze burst scale punch
            float punchDuration = 0.18f;
            float elapsed = 0f;
            Vector3 startScale = _hasBaseScale ? _baseScale : transform.localScale;
            Vector3 peakScale = startScale * 1.07f;

            while (elapsed < punchDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / punchDuration);
                float punch = Mathf.Sin(t * Mathf.PI);
                transform.localScale = Vector3.Lerp(startScale, peakScale, punch);

                if (spriteRenderer != null)
                {
                    Color frostTint = Color.Lerp(Color.white, new Color(0.35f, 0.85f, 1.25f, 1f), t);
                    spriteRenderer.color = frostTint;
                }
                yield return null;
            }

            transform.localScale = startScale;

            // Persistent unmistakable icy-crystal shimmer while keeping the tile & pipe clearly visible underneath
            while (IsFrozen)
            {
                float pulse = (Mathf.Sin(Time.time * (freezePulseSpeed * 1.35f)) + 1f) * 0.5f;

                if (freezeSpriteRenderer != null)
                {
                    freezeSpriteRenderer.color = Color.Lerp(
                        new Color(0.62f, 0.95f, 1.00f, 0.72f),
                        new Color(0.95f, 0.99f, 1.00f, 0.88f),
                        pulse);
                }
                if (spriteRenderer != null)
                {
                    spriteRenderer.color = Color.Lerp(
                        new Color(0.78f, 0.93f, 1.00f, 1f),
                        new Color(0.90f, 0.98f, 1.00f, 1f),
                        pulse);
                }
                yield return null;
            }
        }

        private static Sprite _frostOverlaySprite;

        /// <summary>
        /// Procedural crisp Translucent Frost Crystal Overlay: icy frosted border, subtle glass sheen,
        /// and a semi-transparent 6-point Snowflake Crystal emblem so players clearly see BOTH
        /// the frozen state and the underlying tile's pipe path!
        /// </summary>
        private static Sprite GetFrostOverlaySprite()
        {
            if (_frostOverlaySprite != null) return _frostOverlaySprite;

            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float half = (sz - 1) * 0.5f;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    int edgeDist = Mathf.Min(Mathf.Min(x, sz - 1 - x), Mathf.Min(y, sz - 1 - y));

                    // 1. Crisp frosted crystal border (outer 7px) + delicate icy corner frost
                    float borderAlpha = edgeDist < 7 ? 0.84f : (edgeDist < 12 ? Mathf.Lerp(0.32f, 0f, (edgeDist - 7) / 5f) : 0f);
                    float cornerDist = Mathf.Min(
                        Mathf.Min(Vector2.Distance(new Vector2(x, y), new Vector2(0, 0)), Vector2.Distance(new Vector2(x, y), new Vector2(sz - 1, 0))),
                        Mathf.Min(Vector2.Distance(new Vector2(x, y), new Vector2(0, sz - 1)), Vector2.Distance(new Vector2(x, y), new Vector2(sz - 1, sz - 1))));
                    float cornerFrost = cornerDist < 22f ? (1f - cornerDist / 22f) * 0.30f : 0f;

                    // 2. Very light translucent ice-glass veil + soft diagonal sheen so the tile pipe stays sharp
                    float sheen = Mathf.Abs((x + y) - sz) < 9 ? 0.10f : (Mathf.Abs((x + y) - (sz + 30)) < 5 ? 0.06f : 0f);
                    float glassFill = 0.05f + sheen;

                    // 3. Compact semi-transparent 6-Point Snowflake Crystal Emblem in the center
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float snowflake = 0f;
                    if (r < 24f)
                    {
                        float ang = Mathf.Atan2(dy, dx);
                        float sector = Mathf.Abs(Mathf.Repeat(ang + Mathf.PI / 6f, Mathf.PI / 3f) - Mathf.PI / 6f);
                        float perpDist = r * Mathf.Sin(sector);
                        if (perpDist < 2.1f && r < 23f) snowflake = Mathf.Max(snowflake, 0.58f);

                        if (r > 10f && r < 19f)
                        {
                            float barb = Mathf.Abs(perpDist - (r - 10f) * 0.65f);
                            if (barb < 1.5f) snowflake = Mathf.Max(snowflake, 0.50f);
                        }

                        if (r < 4.8f) snowflake = 0.62f;
                    }

                    float alpha = Mathf.Clamp01(Mathf.Max(Mathf.Max(borderAlpha, cornerFrost), Mathf.Max(glassFill, snowflake)));
                    Color c = snowflake > 0.3f || edgeDist < 4
                        ? new Color(1.0f, 1.0f, 1.0f, alpha)        // Pure crystal white highlights
                        : new Color(0.55f, 0.92f, 1.0f, alpha);     // Frosted glacial ice cyan

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            _frostOverlaySprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _frostOverlaySprite;
        }

        private IEnumerator ThawRoutine()
        {
            float elapsed = 0f;
            float duration = 0.22f;
            Color startGlow = freezeSpriteRenderer != null ? freezeSpriteRenderer.color : Color.white;
            Color startTint = spriteRenderer != null ? spriteRenderer.color : Color.white;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                if (freezeSpriteRenderer != null)
                {
                    freezeSpriteRenderer.color = Color.Lerp(startGlow, Color.clear, t);
                }
                if (spriteRenderer != null)
                {
                    spriteRenderer.color = Color.Lerp(startTint, Color.white, t);
                }
                yield return null;
            }

            if (freezeGlow != null) freezeGlow.SetActive(false);
            if (spriteRenderer != null) spriteRenderer.color = Color.white;
            _freezeCoroutine = null;
        }

        public void PlayLockedShake()
        {
            // Play dedicated frozen-tile ice sound whenever a player tries to tap a frozen tile!
            CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayFreezeTileSfx();

            if (_shakeCoroutine != null)
            {
                StopCoroutine(_shakeCoroutine);
            }
            _shakeCoroutine = StartCoroutine(LockedShakeRoutine());
        }

        private IEnumerator LockedShakeRoutine()
        {
            if (!_hasOriginalPosition)
            {
                _originalLocalPosition = transform.localPosition;
                _hasOriginalPosition = true;
            }

            // Quick bright white-cyan frost flash + crisp icy rattle wobble
            float duration = 0.32f;
            float elapsed = 0f;
            Vector3 baseSc = _hasBaseScale ? _baseScale : transform.localScale;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float decay = 1f - t;
                float xOffset = Mathf.Sin(elapsed * 65f) * 0.11f * decay;
                float yOffset = Mathf.Cos(elapsed * 52f) * 0.03f * decay;
                float shiverScale = 1f + Mathf.Sin(t * Mathf.PI) * 0.08f;

                transform.localPosition = _originalLocalPosition + new Vector3(xOffset, yOffset, 0f);
                transform.localScale = baseSc * shiverScale;

                if (freezeSpriteRenderer != null)
                {
                    // Flash crisp glacial white-cyan frost pulse when tapped
                    freezeSpriteRenderer.color = Color.Lerp(Color.white, new Color(0.55f, 0.94f, 1f, 0.92f), t);
                }
                yield return null;
            }

            transform.localPosition = _originalLocalPosition;
            transform.localScale = baseSc;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = IsFrozen ? new Color(0.60f, 0.88f, 1.0f, 1f) : Color.white;
            }
            _shakeCoroutine = null;
        }

        private IEnumerator GlowPulseRoutine()
        {
            while (IsSelected)
            {
                float pulse = (Mathf.Sin(Time.time * glowPulseSpeed) + 1f) * 0.5f;

                // Subtle lively breathing scale on the selected tile
                if (_hasBaseScale && !IsAnimating)
                {
                    float scaleMult = Mathf.Lerp(1.04f, 1.075f, pulse);
                    transform.localScale = _baseScale * scaleMult;
                }

                if (glowSpriteRenderer != null)
                {
                    // Shimmer between pure bright neon color and bright white-hot peak so it pops on all screens
                    Color c = Color.Lerp(glowHdrColor, Color.white, pulse * 0.32f);
                    c.a = Mathf.Lerp(0.92f, 1.0f, pulse);
                    glowSpriteRenderer.color = c;
                }
                yield return null;
            }
        }

        private IEnumerator GlowFadeOutRoutine()
        {
            float elapsed = 0f;
            float duration = 0.1f;
            Color startColor = glowSpriteRenderer != null ? glowSpriteRenderer.color : Color.white;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (glowSpriteRenderer != null)
                {
                    glowSpriteRenderer.color = Color.Lerp(startColor, Color.clear, t);
                }
                yield return null;
            }

            if (selectionGlow != null)
            {
                selectionGlow.SetActive(false);
            }
            _glowCoroutine = null;
        }

        public void AnimateRotation(TileOrientation newOrientation, RotationDirection direction, Action onComplete = null)
        {
            CurrentOrientation = newOrientation;
            if (_rotationCoroutine != null)
            {
                StopCoroutine(_rotationCoroutine);
                _rotationCoroutine = null;
                IsAnimating = false;
            }

            float delta = direction == RotationDirection.Clockwise ? -90f : 90f;
            float fromAngle = _currentAngle;
            float toAngle = _currentAngle + delta;
            _currentAngle = toAngle;

            _rotationCoroutine = StartCoroutine(SmoothRotationRoutine(fromAngle, toAngle, onComplete));
        }

        private IEnumerator SmoothRotationRoutine(float fromAngle, float toAngle, Action onComplete)
        {
            IsAnimating = true;
            float elapsed = 0f;

            while (elapsed < rotationDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / rotationDuration);
                float easeT = 1f - Mathf.Pow(1f - t, 3);
                float angle = Mathf.Lerp(fromAngle, toAngle, easeT);
                transform.localEulerAngles = new Vector3(0f, 0f, angle);
                yield return null;
            }

            transform.localEulerAngles = new Vector3(0f, 0f, toAngle);
            IsAnimating = false;
            _rotationCoroutine = null;
            onComplete?.Invoke();
        }
    }

    /// <summary>
    /// Forwards mouse clicks from child colliders (e.g. Box2d) to the parent TilePieceView.
    /// </summary>
    public class TileClickForwarder : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        private TilePieceView _tilePieceView;

        public void Init(TilePieceView view)
        {
            _tilePieceView = view;
        }

        private void OnMouseDown()
        {
            _tilePieceView?.HandleClick();
        }

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            _tilePieceView?.HandleClick();
        }
    }
}
