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
        [SerializeField] private float glowPulseSpeed = 4.5f;
        [SerializeField] private float minGlowIntensity = 0.85f;
        [SerializeField] private float maxGlowIntensity = 1.35f;
        [ColorUsage(true, true)]
        [SerializeField] private Color glowHdrColor = new Color(2.5f, 0.2f, 0.2f, 1f); // Vibrant HDR Red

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
                selectionGlow.transform.localPosition = Vector3.zero;
                selectionGlow.transform.localRotation = Quaternion.identity;
                selectionGlow.transform.localScale = new Vector3(1.06f, 1.06f, 1f);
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
                if (glowSpriteRenderer.sprite == null && spriteRenderer != null)
                {
                    glowSpriteRenderer.sprite = spriteRenderer.sprite;
                }
                if (spriteRenderer != null)
                {
                    glowSpriteRenderer.sortingOrder = spriteRenderer.sortingOrder + 1;
                }
                if (glowSpriteRenderer.sharedMaterial == null || glowSpriteRenderer.sharedMaterial.name.StartsWith("Sprites-Default"))
                {
                    var neonMat = Resources.Load<Material>("M_NeonTileGlow");
                    if (neonMat != null)
                    {
                        glowSpriteRenderer.sharedMaterial = neonMat;
                    }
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
                freezeGlow.transform.localPosition = Vector3.zero;
                freezeGlow.transform.localRotation = Quaternion.identity;
                freezeGlow.transform.localScale = new Vector3(1.08f, 1.08f, 1f);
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
                if (freezeSpriteRenderer.sprite == null && spriteRenderer != null)
                {
                    freezeSpriteRenderer.sprite = spriteRenderer.sprite;
                }
                if (spriteRenderer != null)
                {
                    freezeSpriteRenderer.sortingOrder = spriteRenderer.sortingOrder + 2;
                }
                if (freezeSpriteRenderer.sharedMaterial == null || freezeSpriteRenderer.sharedMaterial.name.StartsWith("Sprites-Default"))
                {
                    var neonMat = Resources.Load<Material>("M_NeonTileGlow");
                    if (neonMat != null)
                    {
                        freezeSpriteRenderer.sharedMaterial = neonMat;
                    }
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
                opponentGlow.transform.localPosition = Vector3.zero;
                opponentGlow.transform.localRotation = Quaternion.identity;
                opponentGlow.transform.localScale = new Vector3(1.06f, 1.06f, 1f);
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
                if (opponentSpriteRenderer.sprite == null && spriteRenderer != null)
                {
                    opponentSpriteRenderer.sprite = spriteRenderer.sprite;
                }
                if (spriteRenderer != null)
                {
                    opponentSpriteRenderer.sortingOrder = spriteRenderer.sortingOrder + 1;
                }
                if (opponentSpriteRenderer.sharedMaterial == null || opponentSpriteRenderer.sharedMaterial.name.StartsWith("Sprites-Default"))
                {
                    var neonMat = Resources.Load<Material>("M_NeonTileGlow");
                    if (neonMat != null)
                    {
                        opponentSpriteRenderer.sharedMaterial = neonMat;
                    }
                }
            }
        }

        public void SetSortingOrder(int order)
        {
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer != null) spriteRenderer.sortingOrder = order;

            if (glowSpriteRenderer != null) glowSpriteRenderer.sortingOrder = order + 1;
            if (opponentSpriteRenderer != null) opponentSpriteRenderer.sortingOrder = order + 1;
            if (freezeSpriteRenderer != null) freezeSpriteRenderer.sortingOrder = order + 2;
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
                if (glowSpriteRenderer != null) glowSpriteRenderer.sprite = spriteRenderer.sprite;
                if (freezeSpriteRenderer != null) freezeSpriteRenderer.sprite = spriteRenderer.sprite;
                if (opponentSpriteRenderer != null) opponentSpriteRenderer.sprite = spriteRenderer.sprite;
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
                    ? new Color(0.2f, 1.8f, 2.5f, 1f)  // Vibrant Cyan HDR for Smart (Host)
                    : new Color(2.5f, 1.3f, 0.1f, 1f); // Vibrant Orange HDR for Clever (Client)

                // Scale lift so opponent cursor selection is immediately obvious
                if (_hasBaseScale)
                {
                    transform.localScale = _baseScale * 1.05f;
                }

                // Direct tile tint for guaranteed visibility across all shaders/devices
                if (spriteRenderer != null && !IsFrozen)
                {
                    Color tint = Color.Lerp(Color.white, _currentOpponentColor, 0.35f);
                    tint.a = 1f;
                    spriteRenderer.color = tint;
                }

                if (opponentGlow != null)
                {
                    if (opponentSpriteRenderer != null)
                    {
                        if (spriteRenderer != null && opponentSpriteRenderer.sprite == null)
                        {
                            opponentSpriteRenderer.sprite = spriteRenderer.sprite;
                        }
                        opponentSpriteRenderer.sortingOrder = (spriteRenderer != null ? spriteRenderer.sortingOrder : 5) + 3;
                    }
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
                float intensity = Mathf.Lerp(0.85f, 1.35f, pulse);

                if (opponentSpriteRenderer != null)
                {
                    opponentSpriteRenderer.color = new Color(
                        _currentOpponentColor.r * intensity,
                        _currentOpponentColor.g * intensity,
                        _currentOpponentColor.b * intensity,
                        1f
                    );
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

            // Persistent slow frosty crystal pulse with HDR Glacial Bloom
            while (IsFrozen)
            {
                float pulse = (Mathf.Sin(Time.time * freezePulseSpeed) + 1f) * 0.5f;
                float intensity = Mathf.Lerp(0.9f, 1.6f, pulse);

                if (freezeSpriteRenderer != null)
                {
                    freezeSpriteRenderer.color = new Color(
                        0.3f * intensity,
                        1.7f * intensity,
                        2.5f * intensity,
                        1f
                    );
                }
                if (spriteRenderer != null)
                {
                    // Unmistakable deep glacial ice frost color
                    spriteRenderer.color = new Color(0.35f, 0.82f, 1.20f, 1f);
                }
                yield return null;
            }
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

            // Quick bright flash on freeze glow + rapid wobble
            float duration = 0.28f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float decay = 1f - t;
                float xOffset = Mathf.Sin(elapsed * 60f) * 0.08f * decay;

                transform.localPosition = _originalLocalPosition + new Vector3(xOffset, 0f, 0f);

                if (freezeSpriteRenderer != null)
                {
                    // Flash intense warning frost-red/cyan burst
                    freezeSpriteRenderer.color = new Color(
                        2.5f * decay,
                        1.2f * decay,
                        2.5f,
                        1f
                    );
                }
                yield return null;
            }

            transform.localPosition = _originalLocalPosition;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = IsFrozen ? new Color(0.35f, 0.82f, 1.20f, 1f) : Color.white;
            }
            _shakeCoroutine = null;
        }

        private IEnumerator GlowPulseRoutine()
        {
            while (IsSelected)
            {
                float pulse = (Mathf.Sin(Time.time * glowPulseSpeed) + 1f) * 0.5f;
                float intensity = Mathf.Lerp(minGlowIntensity, maxGlowIntensity, pulse);

                if (glowSpriteRenderer != null)
                {
                    glowSpriteRenderer.color = new Color(
                        glowHdrColor.r * intensity,
                        glowHdrColor.g * intensity,
                        glowHdrColor.b * intensity,
                        Mathf.Clamp01(intensity)
                    );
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
