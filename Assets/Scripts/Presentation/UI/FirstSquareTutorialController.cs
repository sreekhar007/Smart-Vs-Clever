using System.Collections;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Model;
using CleverVsSmart.Services;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Interactive First-Time User Experience (FTUE) Guided Hand Tutorial.
    /// Runs ONCE per install across Offline, Random (Bot & Human), and Online Custom Room:
    /// 1. Waits for the Match-Start Token Shuffle Intro (and Online Bidding) to finish.
    /// 2. Finds a real 1-move square (3 of 4 pipes connected, not frozen).
    ///    - In Offline/Bot mode only: guarantees a 1-move square near the center if Turn 1 has none.
    ///    - In Online Human-vs-Human mode: NEVER mutates the synced board; guides on the live board.
    /// 3. Shows a visually stunning animated pointing hand + expanding tap ripples + glowing target frame:
    ///    - Step 1: Points at the exact tile ("TAP THIS TILE") + soft halo on the 3-of-4 '?' vertex.
    ///    - Step 2: Glides smoothly to the exact CW/CCW rotate button ("TAP TO CLOSE SQUARE!").
    ///    - Step 3: Celebrates "AWESOME! SQUARE COMPLETE!" and permanently marks tutorial complete.
    /// </summary>
    public class FirstSquareTutorialController : MonoBehaviour
    {
        public static FirstSquareTutorialController Instance { get; private set; }

        public const string TutorialDonePrefKey = "CVS_FirstSquareTutorialDone";

        public static bool IsTutorialCompleted => PlayerPrefs.GetInt(TutorialDonePrefKey, 0) == 1;

        public static void ResetTutorialForTesting()
        {
            PlayerPrefs.DeleteKey(TutorialDonePrefKey);
            PlayerPrefs.Save();
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/CleverVsSmart/Reset First-Square Tutorial")]
        private static void EditorResetFirstSquareTutorial()
        {
            ResetTutorialForTesting();
            Debug.Log("<color=#00FF88><b>[FirstSquareTutorial] Tutorial flag reset! Next match (or current Play Mode scene) will show the guided hand again.</b></color>");

            if (Application.isPlaying)
            {
                var scene = SceneManager.GetActiveScene();
                if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
                {
                    if (Instance != null) Destroy(Instance.gameObject);
                    var go = new GameObject("[FirstSquareTutorialController]");
                    go.AddComponent<FirstSquareTutorialController>();
                }
            }
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (IsTutorialCompleted) return;
            if (scene.name != "MainGameesceeen" && scene.name != "MainGameScene") return;

            if (FindFirstObjectByType<FirstSquareTutorialController>() == null)
            {
                var go = new GameObject("[FirstSquareTutorialController]");
                go.AddComponent<FirstSquareTutorialController>();
            }
        }

        private enum GuidePhase
        {
            WaitingForReady,
            PointAtTile,
            PointAtRotateButton,
            Celebrating,
            Finished
        }

        private GuidePhase _phase = GuidePhase.WaitingForReady;
        private Canvas _canvas;
        private RectTransform _canvasRt;

        // Visual Elements (all raycastTarget = false so taps pass right through!)
        private GameObject _guideRoot;
        private RectTransform _handContainerRt;
        private RectTransform _handImgRt;
        private Image _handImg;
        private RectTransform _handShadowRt;
        private Image _handShadowImg;

        private RectTransform _ripple1Rt;
        private Image _ripple1Img;
        private RectTransform _ripple2Rt;
        private Image _ripple2Img;

        private RectTransform _targetBoxRt;
        private Image _targetBoxImg;

        private RectTransform _vertexHaloRt;
        private Image _vertexHaloImg;

        private RectTransform _promptPillRt;
        private Image _promptPillBg;
        private TextMeshProUGUI _promptText;

        private GameObject _skipBtnGo;

        // Current target state
        private int _targetVertexU = -1;
        private int _targetVertexV = -1;
        private int _targetTileX = -1;
        private int _targetTileY = -1;
        private RotationDirection _targetDir = RotationDirection.Clockwise;
        private bool _hasTarget = false;
        private bool _ensuredOfflineOpportunity = false;
        private int _initialRevealedCount = 0;

        // Smooth glide interpolation
        private Vector2 _currentHandCanvasPos;
        private Vector2 _glideStartPos;
        private Vector2 _glideTargetPos;
        private float _glideElapsed = 1f;
        private const float GlideDuration = 0.34f;
        private bool _handInitialized = false;

        // Cached procedural sprites
        private static Sprite _handSprite;
        private static Sprite _ringSprite;
        private static Sprite _hollowFrameSprite;
        private static Sprite _roundedPillSprite;
        private static Sprite _softGlowSprite;

        private void Awake()
        {
            if (IsTutorialCompleted)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (IsTutorialCompleted)
            {
                Destroy(gameObject);
                return;
            }

            BuildOverlayCanvas();
            SetGuideVisualsVisible(false);

            var gm = GameManager.Instance;
            if (gm != null && gm.GridModel != null)
            {
                _initialRevealedCount = CountRevealedVertices(gm.GridModel);
                gm.GridModel.OnVertexStateChanged += HandleAnyVertexStateChanged;
            }
        }

        private void OnDestroy()
        {
            var gm = GameManager.Instance;
            if (gm != null && gm.GridModel != null)
            {
                gm.GridModel.OnVertexStateChanged -= HandleAnyVertexStateChanged;
            }
            if (Instance == this) Instance = null;
        }

        private void HandleAnyVertexStateChanged(int u, int v, TokenType token, VertexState newState, int remainingOfType)
        {
            if (_phase == GuidePhase.Celebrating || _phase == GuidePhase.Finished) return;
            if (newState == VertexState.Hidden) return;

            var gm = GameManager.Instance;
            if (gm == null) return;

            // Complete tutorial as soon as the local player closes ANY square!
            bool isLocalTurn = gm.TurnService == null || gm.TurnService.CurrentPlayer == gm.GetAllowedLocalPlayer();
            if (isLocalTurn || _phase == GuidePhase.PointAtRotateButton)
            {
                TriggerCompletionCelebration();
            }
        }

        private void Update()
        {
            if (_phase == GuidePhase.Finished || _phase == GuidePhase.Celebrating) return;

            var gm = GameManager.Instance;
            if (gm == null || gm.GridModel == null || gm.BoardGridView == null || gm.Evaluator == null)
            {
                SetGuideVisualsVisible(false);
                return;
            }

            // Re-subscribe if GridModel was initialized after Start
            if (_initialRevealedCount == 0 && CountRevealedVertices(gm.GridModel) > 0 && _phase == GuidePhase.WaitingForReady)
            {
                _initialRevealedCount = CountRevealedVertices(gm.GridModel);
            }

            // Wait until Match-Start Shuffle Intro & Pre-Match Bidding & Leave Modal are completely clear
            if (BoardGridView.IsShuffleIntroActive ||
                PreMatchBiddingModal.IsBiddingActive ||
                LeaveMatchConfirmModal.IsOpen)
            {
                SetGuideVisualsVisible(false);
                return;
            }

            // Only guide while it is the local player's active turn and they can interact
            if (!gm.CanLocalPlayerInteractWithBoard())
            {
                SetGuideVisualsVisible(false);
                return;
            }

            // Guarantee subscription in case GridModel was replaced during StartNewMatch
            gm.GridModel.OnVertexStateChanged -= HandleAnyVertexStateChanged;
            gm.GridModel.OnVertexStateChanged += HandleAnyVertexStateChanged;

            // If we don't have a valid 1-move square target yet (or board changed), find one!
            if (!_hasTarget || !IsCurrentTargetStillValid(gm))
            {
                if (!FindOneMoveSquareTarget(gm))
                {
                    // In Offline or Bot match ONLY, guarantee a 1-move square near center on Turn 1!
                    // NEVER mutate the board in Online Human-vs-Human matches!
                    bool isOnlineHuman = GameManager.IsOnlineMatch && !CleverVsSmart.AI.CleverBotEngine.IsBotMatch;
                    if (!isOnlineHuman && !_ensuredOfflineOpportunity)
                    {
                        _ensuredOfflineOpportunity = true;
                        SetupGuaranteedCenterOneMoveSquare(gm);
                        FindOneMoveSquareTarget(gm);
                    }
                }
            }

            if (!_hasTarget)
            {
                SetGuideVisualsVisible(false);
                return;
            }

            // Determine whether target tile is currently selected -> Step 1 vs Step 2
            var selected = gm.BoardGridView.SelectedTile;
            bool isTargetSelected = selected != null && selected.X == _targetTileX && selected.Y == _targetTileY;

            GuidePhase desiredPhase = isTargetSelected ? GuidePhase.PointAtRotateButton : GuidePhase.PointAtTile;
            if (_phase != desiredPhase)
            {
                TransitionToPhase(desiredPhase, gm);
            }

            SetGuideVisualsVisible(true);
            UpdateVisualPositionsAndAnimations(gm);
        }

        private void TransitionToPhase(GuidePhase nextPhase, GameManager gm)
        {
            _phase = nextPhase;

            Vector2 dest = GetDestinationCanvasPosition(gm, nextPhase);
            if (!_handInitialized)
            {
                _currentHandCanvasPos = dest;
                _glideStartPos = dest;
                _glideTargetPos = dest;
                _glideElapsed = GlideDuration;
                _handInitialized = true;
            }
            else
            {
                _glideStartPos = _currentHandCanvasPos;
                _glideTargetPos = dest;
                _glideElapsed = 0f;
            }

            if (_promptText != null)
            {
                _promptText.text = nextPhase == GuidePhase.PointAtTile
                    ? "TAP THIS TILE"
                    : "TAP TO CLOSE SQUARE!";
            }
        }

        private void UpdateVisualPositionsAndAnimations(GameManager gm)
        {
            Vector2 liveDest = GetDestinationCanvasPosition(gm, _phase);
            _glideTargetPos = liveDest;

            if (_glideElapsed < GlideDuration)
            {
                _glideElapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_glideElapsed / GlideDuration);
                // Smooth cubic ease-out with subtle upward arc
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                Vector2 linear = Vector2.Lerp(_glideStartPos, _glideTargetPos, ease);
                float arcLift = Mathf.Sin(u * Mathf.PI) * 48f;
                _currentHandCanvasPos = linear + new Vector2(0f, arcLift);
            }
            else
            {
                _currentHandCanvasPos = Vector2.Lerp(_currentHandCanvasPos, _glideTargetPos, Time.unscaledDeltaTime * 14f);
            }

            // Rhythmic tap-bounce cycle (0.95s period)
            float cycle = (Time.unscaledTime % 0.95f) / 0.95f;
            // Quick crisp dip down on [0..0.28], spring release on [0.28..0.60], gentle hover on [0.60..1.0]
            float tapPress = 0f;
            if (cycle < 0.22f)
                tapPress = Mathf.Sin((cycle / 0.22f) * Mathf.PI * 0.5f);
            else if (cycle < 0.52f)
                tapPress = Mathf.Cos(((cycle - 0.22f) / 0.30f) * Mathf.PI * 0.5f);

            // Fingertip sits exactly on _currentHandCanvasPos; hand pulls back-right on lift, dips in on tap
            Vector2 liftOffset = new Vector2(18f, -22f) * (1f - tapPress);
            float handScale = Mathf.Lerp(1.04f, 0.88f, tapPress);
            float handTilt = Mathf.Lerp(-8f, 6f, tapPress);

            if (_handContainerRt != null)
            {
                _handContainerRt.anchoredPosition = _currentHandCanvasPos;
            }
            if (_handImgRt != null)
            {
                _handImgRt.anchoredPosition = liftOffset;
                _handImgRt.localScale = Vector3.one * handScale;
                _handImgRt.localRotation = Quaternion.Euler(0f, 0f, handTilt);
            }
            if (_handShadowRt != null)
            {
                // Shadow stays anchored closer to surface and sharpens on tap impact!
                _handShadowRt.anchoredPosition = liftOffset * 0.45f + new Vector2(8f, -12f);
                _handShadowRt.localScale = Vector3.one * Mathf.Lerp(0.95f, 0.86f, tapPress);
                _handShadowRt.localRotation = Quaternion.Euler(0f, 0f, handTilt);
                if (_handShadowImg != null)
                {
                    _handShadowImg.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.24f, 0.48f, tapPress));
                }
            }

            // Dual staggered expanding golden-cyan ripples right under the fingertip
            UpdateRipple(_ripple1Rt, _ripple1Img, (Time.unscaledTime % 0.95f) / 0.95f);
            UpdateRipple(_ripple2Rt, _ripple2Img, ((Time.unscaledTime + 0.475f) % 0.95f) / 0.95f);

            // Glowing Target Highlight Box (hugs the target tile in Step 1, or the Rotate button in Step 2)
            float pulse = (Mathf.Sin(Time.unscaledTime * 5.2f) + 1f) * 0.5f;
            if (_targetBoxRt != null && _targetBoxImg != null)
            {
                _targetBoxRt.anchoredPosition = _glideTargetPos;
                float boxSize = _phase == GuidePhase.PointAtTile ? 132f : 156f;
                float boxScale = Mathf.Lerp(0.96f, 1.07f, pulse);
                _targetBoxRt.sizeDelta = new Vector2(boxSize, boxSize);
                _targetBoxRt.localScale = Vector3.one * boxScale;
                _targetBoxImg.color = Color.Lerp(
                    new Color(1.00f, 0.85f, 0.22f, 0.85f),
                    new Color(0.45f, 1.00f, 0.72f, 1.00f),
                    pulse);
            }

            // Soft golden halo on the 3-of-4 '?' vertex so the player sees WHICH square is about to close!
            if (_vertexHaloRt != null && _vertexHaloImg != null)
            {
                if (TryGetVertexCanvasPosition(gm, _targetVertexU, _targetVertexV, out Vector2 vPos))
                {
                    _vertexHaloRt.gameObject.SetActive(true);
                    _vertexHaloRt.anchoredPosition = vPos;
                    float vScale = Mathf.Lerp(0.90f, 1.18f, pulse);
                    _vertexHaloRt.localScale = Vector3.one * vScale;
                    _vertexHaloImg.color = new Color(1.00f, 0.88f, 0.30f, Mathf.Lerp(0.40f, 0.80f, pulse));
                }
                else
                {
                    _vertexHaloRt.gameObject.SetActive(false);
                }
            }

            // Compact Jungle Prompt Pill positioned cleanly above the target (clamped inside viewport)
            if (_promptPillRt != null)
            {
                float pillYOffset = _phase == GuidePhase.PointAtTile ? 115f : 132f;
                Vector2 desiredPill = _glideTargetPos + new Vector2(0f, pillYOffset + Mathf.Sin(Time.unscaledTime * 4.0f) * 5f);

                // Clamp safely inside 1920x1080 reference canvas bounds
                float halfW = _canvasRt != null ? _canvasRt.rect.width * 0.5f : 960f;
                float halfH = _canvasRt != null ? _canvasRt.rect.height * 0.5f : 540f;
                desiredPill.x = Mathf.Clamp(desiredPill.x, -halfW + 220f, halfW - 220f);
                desiredPill.y = Mathf.Clamp(desiredPill.y, -halfH + 80f, halfH - 130f);

                _promptPillRt.anchoredPosition = Vector2.Lerp(_promptPillRt.anchoredPosition, desiredPill, Time.unscaledDeltaTime * 12f);
            }
        }

        private void UpdateRipple(RectTransform rt, Image img, float t)
        {
            if (rt == null || img == null) return;
            float eased = 1f - Mathf.Pow(1f - t, 2f);
            float size = Mathf.Lerp(34f, 155f, eased);
            rt.sizeDelta = new Vector2(size, size);
            float alpha = (1f - t) * (1f - t) * 0.85f;
            img.color = new Color(1.0f, 0.90f, 0.32f, alpha);
        }

        private void TriggerCompletionCelebration()
        {
            if (_phase == GuidePhase.Celebrating || _phase == GuidePhase.Finished) return;
            _phase = GuidePhase.Celebrating;

            PlayerPrefs.SetInt(TutorialDonePrefKey, 1);
            PlayerPrefs.Save();

            StartCoroutine(CompletionCelebrationRoutine());
        }

        private IEnumerator CompletionCelebrationRoutine()
        {
            // Hide hand, ripples, highlight box, vertex halo, and skip button immediately
            if (_handContainerRt != null) _handContainerRt.gameObject.SetActive(false);
            if (_targetBoxRt != null) _targetBoxRt.gameObject.SetActive(false);
            if (_vertexHaloRt != null) _vertexHaloRt.gameObject.SetActive(false);
            if (_skipBtnGo != null) _skipBtnGo.SetActive(false);

            if (_guideRoot != null) _guideRoot.SetActive(true);

            // Show celebratory golden pop badge right in the upper-center above the board
            if (_promptPillRt != null && _promptText != null)
            {
                _promptPillRt.gameObject.SetActive(true);
                _promptPillRt.sizeDelta = new Vector2(460f, 68f);
                _promptPillRt.anchoredPosition = new Vector2(0f, 250f);
                _promptText.text = "AWESOME! SQUARE COMPLETE!";
                _promptText.color = new Color(1.0f, 0.95f, 0.65f, 1f);
                if (_promptPillBg != null)
                {
                    _promptPillBg.color = new Color(0.11f, 0.48f, 0.22f, 0.96f);
                }

                // Elastic pop-in
                float t = 0f;
                while (t < 0.30f)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / 0.30f);
                    float s = u < 0.7f
                        ? Mathf.Lerp(0.35f, 1.14f, u / 0.7f)
                        : Mathf.Lerp(1.14f, 1.00f, (u - 0.7f) / 0.3f);
                    _promptPillRt.localScale = Vector3.one * s;
                    yield return null;
                }
                _promptPillRt.localScale = Vector3.one;

                yield return new WaitForSecondsRealtime(1.55f);

                // Smooth float up & fade out
                var cg = _promptPillRt.GetComponent<CanvasGroup>();
                if (cg == null) cg = _promptPillRt.gameObject.AddComponent<CanvasGroup>();
                Vector2 startPos = _promptPillRt.anchoredPosition;
                float fadeT = 0f;
                while (fadeT < 0.35f)
                {
                    fadeT += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(fadeT / 0.35f);
                    cg.alpha = 1f - u;
                    _promptPillRt.anchoredPosition = startPos + new Vector2(0f, u * 42f);
                    yield return null;
                }
            }

            _phase = GuidePhase.Finished;
            Destroy(gameObject);
        }

        private void SkipTutorial()
        {
            PlayerPrefs.SetInt(TutorialDonePrefKey, 1);
            PlayerPrefs.Save();
            _phase = GuidePhase.Finished;
            Destroy(gameObject);
        }

        #region Board Scanning & Guaranteed Offline First-Move Helper

        private bool IsCurrentTargetStillValid(GameManager gm)
        {
            if (!_hasTarget) return false;
            if (gm.IsTileFrozenForLocalPlayer(_targetTileX, _targetTileY)) return false;

            var report = gm.Evaluator.EvaluateVertexConnection(gm.GridModel, _targetVertexU, _targetVertexV);
            if (report.ConnectedCount != 3 || report.RotationsNeeded != 1) return false;
            if (report.MissingTileX != _targetTileX || report.MissingTileY != _targetTileY) return false;

            var vert = gm.GridModel.GetVertex(_targetVertexU, _targetVertexV);
            if (vert != null && vert.State != VertexState.Hidden) return false;

            return true;
        }

        private bool FindOneMoveSquareTarget(GameManager gm)
        {
            _hasTarget = false;
            float bestScore = float.MaxValue;

            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    var vert = gm.GridModel.GetVertex(u, v);
                    if (vert != null && vert.State != VertexState.Hidden) continue;

                    var report = gm.Evaluator.EvaluateVertexConnection(gm.GridModel, u, v);
                    if (report.ConnectedCount == 3 && report.RotationsNeeded == 1)
                    {
                        int tx = report.MissingTileX;
                        int ty = report.MissingTileY;
                        if (gm.IsTileFrozenForLocalPlayer(tx, ty)) continue;

                        int diff = ((int)report.RequiredMissingOrientation - (int)report.CurrentMissingOrientation + 4) % 4;
                        if (diff != 1 && diff != 3) continue;

                        // Prefer vertices closest to board center (2, 2) for clearest mobile visibility
                        float distToCenter = Mathf.Abs(u - 2f) + Mathf.Abs(v - 2f);
                        if (distToCenter < bestScore)
                        {
                            bestScore = distToCenter;
                            _targetVertexU = u;
                            _targetVertexV = v;
                            _targetTileX = tx;
                            _targetTileY = ty;
                            _targetDir = (diff == 1) ? RotationDirection.CounterClockwise : RotationDirection.Clockwise;
                            _hasTarget = true;
                        }
                    }
                }
            }

            return _hasTarget;
        }

        /// <summary>
        /// Offline / Bot-only safety fallback: if Turn 1's random board has zero 1-move squares,
        /// silently arranges 3 tiles around center vertex (2,2) and puts the 4th tile 1 rotation away
        /// so brand-new players ALWAYS get an instant, rewarding first-square experience.
        /// Never called in Online Human-vs-Human matches!
        /// </summary>
        private void SetupGuaranteedCenterOneMoveSquare(GameManager gm)
        {
            const int u = 2;
            const int v = 2;
            SetTileSilent(gm, u, v, TileOrientation.NorthEast);
            SetTileSilent(gm, u + 1, v, TileOrientation.NorthWest);
            SetTileSilent(gm, u, v + 1, TileOrientation.SouthEast);
            SetTileSilent(gm, u + 1, v + 1, TileOrientation.NorthWest); // 1 CCW turn -> SouthWest!
        }

        private void SetTileSilent(GameManager gm, int x, int y, TileOrientation ori)
        {
            if (gm.GridModel.GetTile(x, y) is TilePieceModel model)
            {
                model.SetOrientationDirect(ori);
            }
            var view = gm.BoardGridView.GetTileView(x, y);
            if (view != null)
            {
                view.Initialize(x, y, ori);
            }
        }

        private int CountRevealedVertices(GridBoardModel grid)
        {
            int count = 0;
            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    var vert = grid.GetVertex(u, v);
                    if (vert != null && vert.State != VertexState.Hidden) count++;
                }
            }
            return count;
        }

        #endregion

        #region Coordinate Conversions

        private Vector2 GetDestinationCanvasPosition(GameManager gm, GuidePhase phase)
        {
            if (phase == GuidePhase.PointAtRotateButton)
            {
                PlayerId localPlayer = gm.GetAllowedLocalPlayer();
                if (gm.TryGetRotateButtonScreenPosition(localPlayer, _targetDir, out Vector2 btnScreen))
                {
                    return ScreenToCanvasLocal(btnScreen);
                }
            }

            // Default: Target tile center
            var tileView = gm.BoardGridView.GetTileView(_targetTileX, _targetTileY);
            if (tileView != null)
            {
                Camera cam = Camera.main ?? FindFirstObjectByType<Camera>();
                if (cam != null)
                {
                    Vector3 sp = cam.WorldToScreenPoint(tileView.transform.position);
                    return ScreenToCanvasLocal(new Vector2(sp.x, sp.y));
                }
            }

            return Vector2.zero;
        }

        private bool TryGetVertexCanvasPosition(GameManager gm, int u, int v, out Vector2 canvasPos)
        {
            canvasPos = Vector2.zero;
            if (u < 0 || v < 0) return false;

            var bl = gm.BoardGridView.GetTileView(u, v);
            var tr = gm.BoardGridView.GetTileView(u + 1, v + 1);
            Camera cam = Camera.main ?? FindFirstObjectByType<Camera>();
            if (bl == null || tr == null || cam == null) return false;

            Vector3 midWorld = (bl.transform.position + tr.transform.position) * 0.5f;
            Vector3 sp = cam.WorldToScreenPoint(midWorld);
            canvasPos = ScreenToCanvasLocal(new Vector2(sp.x, sp.y));
            return true;
        }

        private Vector2 ScreenToCanvasLocal(Vector2 screenPos)
        {
            if (_canvasRt == null) return Vector2.zero;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, screenPos, null, out Vector2 localPt);
            return localPt;
        }

        #endregion

        #region UI Construction & Procedural AAA Art

        private void BuildOverlayCanvas()
        {
            var canvasGo = new GameObject("FirstSquareTutorialCanvas");
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 165; // Crisp above board & HUD, below modals (200+)

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            _canvasRt = canvasGo.GetComponent<RectTransform>();

            _guideRoot = new GameObject("GuideRoot", typeof(RectTransform));
            _guideRoot.transform.SetParent(canvasGo.transform, false);
            var rootRt = _guideRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.sizeDelta = Vector2.zero;

            // 1. Soft golden halo over the 3-of-4 '?' vertex
            var vHaloGo = new GameObject("VertexHalo", typeof(RectTransform), typeof(Image));
            vHaloGo.transform.SetParent(_guideRoot.transform, false);
            _vertexHaloRt = vHaloGo.GetComponent<RectTransform>();
            _vertexHaloRt.sizeDelta = new Vector2(96f, 96f);
            _vertexHaloImg = vHaloGo.GetComponent<Image>();
            _vertexHaloImg.sprite = GetSoftGlowSprite();
            _vertexHaloImg.raycastTarget = false;

            // 2. Pulsing golden hollow target frame around target tile / rotate button
            var boxGo = new GameObject("TargetFrame", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(_guideRoot.transform, false);
            _targetBoxRt = boxGo.GetComponent<RectTransform>();
            _targetBoxRt.sizeDelta = new Vector2(132f, 132f);
            _targetBoxImg = boxGo.GetComponent<Image>();
            _targetBoxImg.sprite = GetHollowFrameSprite();
            _targetBoxImg.raycastTarget = false;

            // 3. Hand Container anchored at the exact fingertip hotspot
            var handContGo = new GameObject("HandContainer", typeof(RectTransform));
            handContGo.transform.SetParent(_guideRoot.transform, false);
            _handContainerRt = handContGo.GetComponent<RectTransform>();
            _handContainerRt.sizeDelta = new Vector2(200f, 200f);

            // Expanding tap ripples directly underneath the fingertip (0,0 of HandContainer)
            var r1Go = new GameObject("Ripple1", typeof(RectTransform), typeof(Image));
            r1Go.transform.SetParent(handContGo.transform, false);
            _ripple1Rt = r1Go.GetComponent<RectTransform>();
            _ripple1Img = r1Go.GetComponent<Image>();
            _ripple1Img.sprite = GetRingSprite();
            _ripple1Img.raycastTarget = false;

            var r2Go = new GameObject("Ripple2", typeof(RectTransform), typeof(Image));
            r2Go.transform.SetParent(handContGo.transform, false);
            _ripple2Rt = r2Go.GetComponent<RectTransform>();
            _ripple2Img = r2Go.GetComponent<Image>();
            _ripple2Img.sprite = GetRingSprite();
            _ripple2Img.raycastTarget = false;

            // Hand Drop Shadow (pivot at fingertip: top-left (0.20, 0.84))
            var shadowGo = new GameObject("HandShadow", typeof(RectTransform), typeof(Image));
            shadowGo.transform.SetParent(handContGo.transform, false);
            _handShadowRt = shadowGo.GetComponent<RectTransform>();
            _handShadowRt.sizeDelta = new Vector2(150f, 150f);
            _handShadowRt.pivot = new Vector2(0.18f, 0.84f);
            _handShadowImg = shadowGo.GetComponent<Image>();
            _handShadowImg.sprite = GetHandPointerSprite();
            _handShadowImg.color = new Color(0f, 0f, 0f, 0.35f);
            _handShadowImg.raycastTarget = false;

            // Crisp Illustrated Pointing Hand Sprite
            var handGo = new GameObject("HandPointer", typeof(RectTransform), typeof(Image));
            handGo.transform.SetParent(handContGo.transform, false);
            _handImgRt = handGo.GetComponent<RectTransform>();
            _handImgRt.sizeDelta = new Vector2(150f, 150f);
            _handImgRt.pivot = new Vector2(0.18f, 0.84f);
            _handImg = handGo.GetComponent<Image>();
            _handImg.sprite = GetHandPointerSprite();
            _handImg.color = Color.white;
            _handImg.raycastTarget = false;

            // 4. Compact Jungle Prompt Pill
            var pillGo = new GameObject("PromptPill", typeof(RectTransform), typeof(Image));
            pillGo.transform.SetParent(_guideRoot.transform, false);
            _promptPillRt = pillGo.GetComponent<RectTransform>();
            _promptPillRt.sizeDelta = new Vector2(360f, 58f);
            _promptPillBg = pillGo.GetComponent<Image>();
            _promptPillBg.sprite = GetRoundedPillSprite();
            _promptPillBg.color = new Color(0.22f, 0.11f, 0.04f, 0.94f);
            _promptPillBg.raycastTarget = false;

            var pillOutline = pillGo.AddComponent<Outline>();
            pillOutline.effectColor = new Color(1.0f, 0.82f, 0.24f, 0.95f);
            pillOutline.effectDistance = new Vector2(3f, -3f);

            var txtGo = new GameObject("PromptText", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(pillGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(18f, 4f);
            txtRt.offsetMax = new Vector2(-18f, -4f);

            _promptText = txtGo.GetComponent<TextMeshProUGUI>();
            _promptText.text = "TAP THIS TILE";
            _promptText.fontSize = 26f;
            _promptText.fontStyle = FontStyles.Bold;
            _promptText.alignment = TextAlignmentOptions.Center;
            _promptText.color = new Color(1.0f, 0.94f, 0.68f, 1f);
            _promptText.enableAutoSizing = true;
            _promptText.fontSizeMin = 18f;
            _promptText.fontSizeMax = 28f;
            _promptText.raycastTarget = false;

            // 5. Tiny Unobtrusive SKIP Pill (Top-Right below Settings gear)
            _skipBtnGo = new GameObject("SkipTutorialBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            _skipBtnGo.transform.SetParent(_guideRoot.transform, false);
            var skipRt = _skipBtnGo.GetComponent<RectTransform>();
            skipRt.anchorMin = new Vector2(1f, 1f);
            skipRt.anchorMax = new Vector2(1f, 1f);
            skipRt.pivot = new Vector2(1f, 1f);
            skipRt.anchoredPosition = new Vector2(-28f, -155f);
            skipRt.sizeDelta = new Vector2(146f, 44f);

            var skipBg = _skipBtnGo.GetComponent<Image>();
            skipBg.sprite = GetRoundedPillSprite();
            skipBg.color = new Color(0.24f, 0.13f, 0.06f, 0.85f);

            var skipBtn = _skipBtnGo.GetComponent<Button>();
            skipBtn.onClick.AddListener(SkipTutorial);

            var skipTxtGo = new GameObject("SkipLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            skipTxtGo.transform.SetParent(_skipBtnGo.transform, false);
            var skipTxtRt = skipTxtGo.GetComponent<RectTransform>();
            skipTxtRt.anchorMin = Vector2.zero;
            skipTxtRt.anchorMax = Vector2.one;
            skipTxtRt.sizeDelta = Vector2.zero;

            var skipTxt = skipTxtGo.GetComponent<TextMeshProUGUI>();
            skipTxt.text = "SKIP GUIDE";
            skipTxt.fontSize = 18f;
            skipTxt.fontStyle = FontStyles.Bold;
            skipTxt.alignment = TextAlignmentOptions.Center;
            skipTxt.color = new Color(1.0f, 0.90f, 0.65f, 0.95f);
            skipTxt.raycastTarget = false;
        }

        private void SetGuideVisualsVisible(bool visible)
        {
            if (_guideRoot != null && _guideRoot.activeSelf != visible)
            {
                _guideRoot.SetActive(visible);
            }
        }

        /// <summary>
        /// High-resolution 160x160 procedural cartoon-illustrated pointing hand sprite
        /// (extended index finger pointing cleanly to upper-left fingertip hotspot,
        /// curled fingers, thumb, emerald-gold jungle cuff, and bold dark-espresso outline).
        /// </summary>
        private static Sprite GetHandPointerSprite()
        {
            if (_handSprite != null) return _handSprite;

            const int sz = 160;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color outlineCol = new Color(0.20f, 0.10f, 0.04f, 1f);
            Color skinLight = new Color(1.00f, 0.96f, 0.88f, 1f);
            Color skinShade = new Color(0.95f, 0.84f, 0.68f, 1f);
            Color cuffGreen = new Color(0.14f, 0.68f, 0.30f, 1f);
            Color cuffGold = new Color(1.00f, 0.80f, 0.22f, 1f);

            // Hand geometry in [0..160] texture coordinates (fingertip at ~(29, 134))
            Vector2 indexTip = new Vector2(29f, 134f);
            Vector2 indexBase = new Vector2(72f, 88f);
            Vector2 palmCenter = new Vector2(88f, 66f);

            Vector2 midA = new Vector2(88f, 96f);
            Vector2 midB = new Vector2(106f, 78f);
            Vector2 ringA = new Vector2(104f, 82f);
            Vector2 ringB = new Vector2(118f, 66f);
            Vector2 pinkyA = new Vector2(116f, 68f);
            Vector2 pinkyB = new Vector2(124f, 54f);
            Vector2 thumbA = new Vector2(54f, 64f);
            Vector2 thumbB = new Vector2(74f, 54f);

            Vector2 cuffA = new Vector2(104f, 36f);
            Vector2 cuffB = new Vector2(132f, 20f);

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    Vector2 p = new Vector2(x, y);

                    // Signed distances for each hand part
                    float dIndex = SdfCapsule(p, indexTip, indexBase, 11.5f);
                    float dPalm = Vector2.Distance(p, palmCenter) - 27.5f;
                    float dMid = SdfCapsule(p, midA, midB, 10.5f);
                    float dRing = SdfCapsule(p, ringA, ringB, 9.8f);
                    float dPinky = SdfCapsule(p, pinkyA, pinkyB, 8.8f);
                    float dThumb = SdfCapsule(p, thumbA, thumbB, 10.2f);
                    float dCuff = SdfCapsule(p, cuffA, cuffB, 17.5f);

                    float dHand = Mathf.Min(dIndex, Mathf.Min(dPalm, Mathf.Min(dMid, Mathf.Min(dRing, Mathf.Min(dPinky, dThumb)))));
                    float dAll = Mathf.Min(dHand, dCuff);

                    // Smooth anti-aliased edge
                    float outerAlpha = Mathf.Clamp01(1f - (dAll - 3.5f) / 1.8f);
                    if (outerAlpha <= 0.005f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    // Determine fill vs crisp dark comic outline
                    Color col;
                    if (dAll > -0.8f)
                    {
                        col = outlineCol;
                    }
                    else if (dCuff < dHand + 1.5f)
                    {
                        // Jungle emerald wrist cuff with golden trim band near palm
                        float trimDist = Mathf.Abs(Vector2.Distance(p, palmCenter) - 36f);
                        col = trimDist < 4.5f ? cuffGold : cuffGreen;
                    }
                    else
                    {
                        // Soft top-left highlight gradient across cream glove/hand
                        float grad = Mathf.Clamp01((p.x - 25f) / 110f * 0.6f + (135f - p.y) / 110f * 0.4f);
                        col = Color.Lerp(skinLight, skinShade, grad);

                        // Subtle finger-crease outlines between curled fingers for crisp comic readability
                        if (Mathf.Abs(dMid) < 1.3f && dIndex > 0f && dPalm > -10f)
                            col = Color.Lerp(col, outlineCol, 0.55f);
                        else if (Mathf.Abs(dRing) < 1.3f && dMid > 0f)
                            col = Color.Lerp(col, outlineCol, 0.55f);
                    }

                    col.a = outerAlpha;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            _handSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.18f, 0.84f), 100f);
            return _handSprite;
        }

        private static float SdfCapsule(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(0.0001f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - r;
        }

        private static Sprite GetRingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float r = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                    float band = 1f - Mathf.Clamp01(Mathf.Abs(r - 0.86f) / 0.11f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(band, 1.6f)));
                }
            }
            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _ringSprite;
        }

        private static Sprite GetHollowFrameSprite()
        {
            if (_hollowFrameSprite != null) return _hollowFrameSprite;
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            float cornerR = 20f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    Vector2 q = new Vector2(Mathf.Abs(x - half), Mathf.Abs(y - half)) - new Vector2(half - cornerR - 6f, half - cornerR - 6f);
                    float d = (new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f))).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - cornerR;
                    // Strictly hollow frame: 0 alpha inside, bright glowing border band around d = 0
                    float band = 1f - Mathf.Clamp01(Mathf.Abs(d) / 6.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(band, 1.4f)));
                }
            }
            tex.Apply();
            _hollowFrameSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _hollowFrameSprite;
        }

        private static Sprite GetRoundedPillSprite()
        {
            if (_roundedPillSprite != null) return _roundedPillSprite;
            const int w = 128;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            float rad = h * 0.5f - 2f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float cx = Mathf.Clamp(x, rad + 1f, w - rad - 2f);
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(cx, h * 0.5f));
                    float a = Mathf.Clamp01(rad - dist + 1f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _roundedPillSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(30, 0, 30, 0));
            return _roundedPillSprite;
        }

        private static Sprite GetSoftGlowSprite()
        {
            if (_softGlowSprite != null) return _softGlowSprite;
            const int sz = 96;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float r = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _softGlowSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _softGlowSprite;
        }

        #endregion
    }
}
