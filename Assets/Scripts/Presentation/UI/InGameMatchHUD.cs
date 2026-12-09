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
    /// Displays a sleek, non-intrusive mobile HUD showing:
    /// 1. Top-Left: Player 1 (Smart) live score, turn timer pill, and 2X multiplier badge
    /// 2. Top-Right: Player 2 (Clever) live score, turn timer pill, and 2X multiplier badge
    /// 3. Top-Center Capsule: 5:00 Match countdown timer, remaining mystery boosts counter, and claimed tiles progress
    /// 4. Center Persistent Banner: Active Bonus Moves tracker that stays on screen during bonus streak until turn ends.
    /// 5. Animated floating delta and boost notifications
    /// Built cleanly with 0 raw emojis to prevent square missing-glyph boxes (□).
    /// </summary>
    public class InGameMatchHUD : MonoBehaviour
    {
        public static InGameMatchHUD Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
            {
                if (FindFirstObjectByType<InGameMatchHUD>() == null)
                {
                    var go = new GameObject("[InGameMatchHUD]");
                    go.AddComponent<InGameMatchHUD>();
                    Debug.Log("[InGameMatchHUD] Auto-bootstrapped in MainGameesceeen!");
                }
            }
        }

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private Canvas _worldHudCanvas;
        private bool _usingCustomJungleHUD = false;

        // Smart (P1) UI - Anchored Top-Left
        private TextMeshProUGUI _smartScoreText;
        private GameObject _smartTurnBadge;
        private TextMeshProUGUI _smartTurnText;
        private GameObject _smartMultBadge;
        private RectTransform _smartCardRect;

        // Clever (P2) UI - Anchored Top-Right
        private TextMeshProUGUI _cleverScoreText;
        private GameObject _cleverTurnBadge;
        private TextMeshProUGUI _cleverTurnText;
        private GameObject _cleverMultBadge;
        private RectTransform _cleverCardRect;

        // Top-Center Status Capsule
        private TextMeshProUGUI _matchTimerText;
        private TextMeshProUGUI _boostsCountText;
        private TextMeshProUGUI _boardProgressText;

        // Token Radar Capsule (Coins, Gems, Stars, Traps)
        private GameObject _radarCapsuleGo;
        private TextMeshProUGUI _coinRadarText;
        private TextMeshProUGUI _gemRadarText;
        private TextMeshProUGUI _starRadarText;
        private TextMeshProUGUI _trapRadarText;

        // Alive HUD Animation References (UI Icons + Reactive State)
        private Transform _coinIconTr;
        private Transform _gemIconTr;
        private Transform _starIconTr;
        private Transform _trapIconTr;
        private Transform _tilesIconTr;
        private Transform _turnPillTr;
        private Image _coinIconImg;
        private Image _gemIconImg;
        private Image _starIconImg;
        private Image _trapIconImg;
        private Vector3 _coinIconBasePos, _gemIconBasePos, _starIconBasePos, _trapIconBasePos;
        private Vector3 _coinIconBaseScale, _gemIconBaseScale, _starIconBaseScale, _trapIconBaseScale, _tilesIconBaseScale, _turnPillBaseScale;
        private int _lastCoinCount = -1, _lastGemCount = -1, _lastStarCount = -1, _lastTrapCount = -1;
        private int _lastRevealedTiles = -1, _lastBoostsRemaining = -1;
        private int _lastTurnSec = -1;
        private PlayerId? _lastTurnPlayer = null;
        private bool _isTurnPillPopping = false;

        // Big Center Turn Timer Banner
        private GameObject _centerTurnBannerGo;
        private TextMeshProUGUI _centerTurnBannerText;
        private Image _centerTurnBannerBg;
        private Outline _centerTurnBannerOutline;

        // Active Bonus Moves Tracker Banner (Persists on screen during bonus streak until turn ends)
        private GameObject _activeBonusBanner;
        private TextMeshProUGUI _activeBonusText;
        private Outline _activeBonusOutline;
        private Image _activeBonusPillBg;
        private TextMeshProUGUI _activeBonusPillText;
        private bool _isBonusStreakActive = false;
        private Coroutine _bonusBannerPulseRoutine;

        // Floating notifications
        private TextMeshProUGUI _floatingDeltaText;
        private Coroutine _floatingDeltaRoutine;
        private TextMeshProUGUI _floatingBoostText;
        private Coroutine _floatingBoostRoutine;

        // Safe Area Notch / Punch-Hole Protection
        private RectTransform _safeAreaRoot;
        private Rect _lastSafeArea = Rect.zero;

        // Quick Emotes (Zero-Toxicity Online & Offline Reactions)
        private static readonly string[] QuickEmoteLabels = { "NICE MOVE!", "THINKING...", "OOPS!", "GG!" };
        private GameObject _emoteTrayGo;
        private GameObject _smartEmoteBubbleGo;
        private TextMeshProUGUI _smartEmoteText;
        private Coroutine _smartEmoteRoutine;
        private GameObject _cleverEmoteBubbleGo;
        private TextMeshProUGUI _cleverEmoteText;
        private Coroutine _cleverEmoteRoutine;
        private bool _isSubscribedToNetworkEmotes = false;

        // Game Over Popup Modal
        private GameObject _gameOverPopupGo;
        private TextMeshProUGUI _gameOverTitleText;
        private TextMeshProUGUI _gameOverWinnerWording;
        private TextMeshProUGUI _gameOverScoreText;
        private TextMeshProUGUI _gameOverStatsText;
        private Button _gameOverPlayAgainBtn;
        private TextMeshProUGUI _gameOverPlayAgainLabel;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            BuildHUDCanvas();
        }

        private void Start()
        {
            SubscribeToGameEvents();
            RefreshAll();
        }

        private void Update()
        {
            ApplySafeAreaIfNeeded();
            // Emote UI & network emote bubbles are now handled by standalone EmotePanelController.

            if (GameManager.Instance == null) return;

            // If match is over, stop ticking turn banners and show Match Finished & Game Over Popup
            if (GameManager.Instance.StateMachine?.CurrentState is CleverVsSmart.Core.StateMachine.MatchOverState)
            {
                if (!_usingCustomJungleHUD && _centerTurnBannerGo != null && _centerTurnBannerGo.activeSelf)
                {
                    _centerTurnBannerGo.SetActive(false);
                }
                else if (_usingCustomJungleHUD && _centerTurnBannerText != null)
                {
                    _centerTurnBannerText.text = "MATCH OVER";
                    _centerTurnBannerText.color = new Color(1f, 0.85f, 0.25f);
                }
                if (_activeBonusBanner != null && _activeBonusBanner.activeSelf) _activeBonusBanner.SetActive(false);
                if (_matchTimerText != null) _matchTimerText.text = _usingCustomJungleHUD ? "00:00" : "TIME: 00:00 (OVER)";
                if (_gameOverPopupGo != null && !_gameOverPopupGo.activeSelf)
                {
                    ShowGameOverModal();
                }
                return;
            }

            // 1. Live Turn Timer Countdown
            var turn = GameManager.Instance.TurnService;
            if (turn != null && turn.IsTurnActive)
            {
                int sec = Mathf.CeilToInt(turn.RemainingTurnTime);
                int moves = turn.RemainingMoves;
                bool isSmart = turn.CurrentPlayer == PlayerId.Smart;

                string badgeStr = moves > 1 ? $"{moves} MOVES! ({sec}s)" : $"YOUR TURN ({sec}s)";
                if (isSmart)
                {
                    if (_smartTurnText != null)
                    {
                        _smartTurnText.text = badgeStr;
                        _smartTurnText.color = Color.white;
                    }
                    if (_usingCustomJungleHUD && _cleverTurnText != null)
                    {
                        _cleverTurnText.text = "WAITING...";
                        _cleverTurnText.color = new Color(1f, 0.86f, 0.86f, 0.78f);
                    }
                }
                else
                {
                    if (_cleverTurnText != null)
                    {
                        _cleverTurnText.text = badgeStr;
                        _cleverTurnText.color = Color.white;
                    }
                    if (_usingCustomJungleHUD && _smartTurnText != null)
                    {
                        _smartTurnText.text = "WAITING...";
                        _smartTurnText.color = new Color(0.84f, 0.93f, 1f, 0.78f);
                    }
                }

                if (_centerTurnBannerText != null)
                {
                    if (_usingCustomJungleHUD)
                    {
                        string pName = isSmart ? "SMART" : "CLEVER";
                        _centerTurnBannerText.text = moves > 1
                            ? $"{pName} • {moves}M ({sec}s)"
                            : $"{pName}'S TURN • {sec}s";

                        bool urgentTurn = sec <= 5;
                        if (urgentTurn)
                        {
                            float urgPulse = (Mathf.Sin(Time.time * 12f) + 1f) * 0.5f;
                            _centerTurnBannerText.color = Color.Lerp(
                                new Color(1f, 0.25f, 0.20f, 1f),
                                new Color(1f, 0.92f, 0.35f, 1f),
                                urgPulse);
                        }
                        else
                        {
                            _centerTurnBannerText.color = isSmart
                                ? new Color(0.45f, 0.90f, 1f, 1f)
                                : new Color(1f, 0.72f, 0.30f, 1f);
                        }

                        // Thump the turn text on every second tick during final 5 seconds
                        if (sec != _lastTurnSec)
                        {
                            _lastTurnSec = sec;
                            if (urgentTurn)
                            {
                                StartCoroutine(PunchRectRoutine(_centerTurnBannerText.rectTransform));
                                if (_turnPillTr != null && !_isTurnPillPopping)
                                {
                                    StartCoroutine(PopTurnPillRoutine(1.06f, 0.16f));
                                }
                            }
                        }

                        // Elastic pop on turn switch
                        if (!_lastTurnPlayer.HasValue || _lastTurnPlayer.Value != turn.CurrentPlayer)
                        {
                            _lastTurnPlayer = turn.CurrentPlayer;
                            StartCoroutine(PunchRectRoutine(_centerTurnBannerText.rectTransform));
                            if (_turnPillTr != null && !_isTurnPillPopping)
                            {
                                StartCoroutine(PopTurnPillRoutine(1.10f, 0.24f));
                            }
                        }
                    }
                    else
                    {
                        string pName = isSmart ? "SMART (P1)" : "CLEVER (P2)";
                        string mStr = moves > 1 ? $"  •  {moves} MOVES" : "";
                        _centerTurnBannerText.text = $"{pName}'S TURN  •  {sec}s{mStr}";
                    }
                }
            }

            // 2. Live Match Timer Countdown
            var ctx = GameManager.Instance.Context;
            if (ctx != null)
            {
                HandleMatchTimerUpdated(ctx.RemainingMatchTime);
            }

            // 3. Alive Ambient Micro-Animations on Top Monitoring HUD
            if (_usingCustomJungleHUD)
            {
                AnimateHudAmbientJuice();
            }
        }

        private void OnDestroy()
        {
            UnsubscribeFromGameEvents();
            if (_isSubscribedToNetworkEmotes && CleverVsSmart.Networking.NetworkMatchController.Instance != null)
            {
                CleverVsSmart.Networking.NetworkMatchController.Instance.OnQuickEmoteReceived -= HandleQuickEmoteReceived;
                _isSubscribedToNetworkEmotes = false;
            }
            if (_worldHudCanvas != null)
            {
                Destroy(_worldHudCanvas.gameObject);
                _worldHudCanvas = null;
            }
            if (Instance == this) Instance = null;
        }

        public void SubscribeToGameEvents()
        {
            if (GameManager.Instance == null) return;

            var scoreService = GameManager.Instance.ScoreService;
            if (scoreService != null)
            {
                scoreService.OnScoreChanged += HandleScoreChanged;
                scoreService.OnMultiplierChanged += HandleMultiplierChanged;
            }

            var turnService = GameManager.Instance.TurnService;
            if (turnService != null)
            {
                turnService.OnTurnStarted += HandleTurnStarted;
                turnService.OnTurnEnded += HandleTurnEnded;
                turnService.OnTurnTimerUpdated += HandleTurnTimerUpdated;
                turnService.OnRemainingMovesChanged += HandleRemainingMovesChanged;
            }

            var gridModel = GameManager.Instance.GridModel;
            if (gridModel != null)
            {
                gridModel.OnVertexStateChanged += HandleVertexStateChanged;
                gridModel.OnTileBoostDiscovered += HandleTileBoostDiscovered;
            }

            var context = GameManager.Instance.Context;
            if (context != null)
            {
                context.OnMatchTimerUpdated += HandleMatchTimerUpdated;
                context.OnBonusTurnGranted += HandleBonusTurnGranted;
                context.OnMatchOver += HandleMatchOverEvent;
            }
        }

        private void HandleMatchOverEvent(PlayerId? winner)
        {
            ShowGameOverModal();
        }

        public void UnsubscribeFromGameEvents()
        {
            if (GameManager.Instance == null) return;

            var scoreService = GameManager.Instance.ScoreService;
            if (scoreService != null)
            {
                scoreService.OnScoreChanged -= HandleScoreChanged;
                scoreService.OnMultiplierChanged -= HandleMultiplierChanged;
            }

            var turnService = GameManager.Instance.TurnService;
            if (turnService != null)
            {
                turnService.OnTurnStarted -= HandleTurnStarted;
                turnService.OnTurnEnded -= HandleTurnEnded;
                turnService.OnTurnTimerUpdated -= HandleTurnTimerUpdated;
                turnService.OnRemainingMovesChanged -= HandleRemainingMovesChanged;
            }

            var gridModel = GameManager.Instance.GridModel;
            if (gridModel != null)
            {
                gridModel.OnVertexStateChanged -= HandleVertexStateChanged;
                gridModel.OnTileBoostDiscovered -= HandleTileBoostDiscovered;
            }

            var context = GameManager.Instance.Context;
            if (context != null)
            {
                context.OnMatchTimerUpdated -= HandleMatchTimerUpdated;
                context.OnBonusTurnGranted -= HandleBonusTurnGranted;
                context.OnMatchOver -= HandleMatchOverEvent;
            }
        }

        public void RefreshAll()
        {
            if (GameManager.Instance == null) return;

            var scoreService = GameManager.Instance.ScoreService;
            if (scoreService != null)
            {
                int smartScore = scoreService.GetScore(PlayerId.Smart);
                int cleverScore = scoreService.GetScore(PlayerId.Clever);
                if (_smartScoreText != null) _smartScoreText.text = smartScore.ToString();
                if (_cleverScoreText != null) _cleverScoreText.text = cleverScore.ToString();

                int smartMult = scoreService.GetMultiplier(PlayerId.Smart);
                int cleverMult = scoreService.GetMultiplier(PlayerId.Clever);
                if (_smartMultBadge != null) _smartMultBadge.SetActive(smartMult > 1);
                if (_cleverMultBadge != null) _cleverMultBadge.SetActive(cleverMult > 1);
            }

            var context = GameManager.Instance.Context;
            if (context != null)
            {
                HandleMatchTimerUpdated(context.RemainingMatchTime);
            }

            var turnService = GameManager.Instance.TurnService;
            if (turnService != null)
            {
                SetTurnIndicator(turnService.CurrentPlayer);
                UpdateTurnBadges();
                if (turnService.RemainingMoves > 1)
                {
                    _isBonusStreakActive = true;
                }
                UpdateActiveBonusBanner();
            }

            RefreshBoardTokens();
            RefreshBoostsCount();
            RefreshRadarCounts();
        }

        private void RefreshBoardTokens()
        {
            if (GameManager.Instance == null || GameManager.Instance.GridModel == null) return;

            var grid = GameManager.Instance.GridModel;
            int revealedCount = grid.CountTotalRevealedVertices();
            int totalVertices = GridBoardModel.VertWidth * GridBoardModel.VertHeight;

            if (_boardProgressText != null)
            {
                _boardProgressText.text = _usingCustomJungleHUD
                    ? $"{revealedCount}/{totalVertices}"
                    : $"TILES: {revealedCount}/{totalVertices}";

                if (_lastRevealedTiles >= 0 && revealedCount != _lastRevealedTiles)
                {
                    StartCoroutine(FlashTextPopRoutine(_boardProgressText, Color.white, new Color(1f, 0.95f, 0.82f, 1f), 1.32f));
                    if (_tilesIconTr != null)
                    {
                        StartCoroutine(PopWorldIconRoutine(_tilesIconTr, _tilesIconBaseScale, 1.30f, 0.24f));
                    }
                }
                _lastRevealedTiles = revealedCount;
            }
        }

        private void HandleScoreChanged(PlayerId player, int newScore, int delta)
        {
            if (player == PlayerId.Smart)
            {
                if (_smartScoreText != null)
                {
                    _smartScoreText.text = newScore.ToString();
                    StartCoroutine(PunchRectRoutine(_smartCardRect));
                }
            }
            else
            {
                if (_cleverScoreText != null)
                {
                    _cleverScoreText.text = newScore.ToString();
                    StartCoroutine(PunchRectRoutine(_cleverCardRect));
                }
            }

            if (delta != 0)
            {
                ShowFloatingDelta(player, delta);
            }

            RefreshBoardTokens();
        }

        private void HandleMultiplierChanged(PlayerId player, int newMultiplier)
        {
            if (player == PlayerId.Smart)
            {
                if (_smartMultBadge != null) _smartMultBadge.SetActive(newMultiplier > 1);
            }
            else
            {
                if (_cleverMultBadge != null) _cleverMultBadge.SetActive(newMultiplier > 1);
            }
        }

        private void HandleTurnStarted(PlayerId player)
        {
            _isBonusStreakActive = false;
            SetTurnIndicator(player);
            UpdateTurnBadges();
            UpdateActiveBonusBanner();
        }

        private void HandleTurnEnded(PlayerId player)
        {
            _isBonusStreakActive = false;
            UpdateActiveBonusBanner();
        }

        private void HandleTurnTimerUpdated(float remaining, float total)
        {
            UpdateTurnBadges();
            if (_isBonusStreakActive)
            {
                UpdateActiveBonusBanner();
            }
        }

        private void HandleRemainingMovesChanged(int remainingMoves)
        {
            if (remainingMoves > 1)
            {
                _isBonusStreakActive = true;
            }
            else if (remainingMoves <= 0)
            {
                _isBonusStreakActive = false;
            }
            UpdateTurnBadges();
            UpdateActiveBonusBanner();
        }

        private void HandleBonusTurnGranted(PlayerId player, int newSquaresCount)
        {
            _isBonusStreakActive = true;
            UpdateTurnBadges();
            UpdateActiveBonusBanner(triggerBounce: true);
        }

        private void UpdateTurnBadges()
        {
            if (GameManager.Instance == null || GameManager.Instance.TurnService == null) return;

            var turn = GameManager.Instance.TurnService;
            int sec = Mathf.CeilToInt(turn.RemainingTurnTime);
            int moves = turn.RemainingMoves;

            bool isOnline = GameManager.IsOnlineMatch || (CleverVsSmart.Networking.NetworkMatchController.Instance != null && GameManager.IsOnlineMatch);
            PlayerId localPlayer = (CleverVsSmart.Networking.NetworkMatchController.Instance != null && isOnline)
                ? CleverVsSmart.Networking.NetworkMatchController.Instance.LocalPlayerId
                : PlayerId.Smart;

            string movesSuffix = moves > 1 ? $"{moves} MOVES! ({sec}s)" : "";

            if (turn.CurrentPlayer == PlayerId.Smart)
            {
                if (_smartTurnText != null)
                {
                    if (isOnline)
                    {
                        _smartTurnText.text = localPlayer == PlayerId.Smart
                            ? (moves > 1 ? movesSuffix : $"YOUR TURN ({sec}s)")
                            : (moves > 1 ? movesSuffix : $"SMART'S TURN ({sec}s)");
                    }
                    else
                    {
                        _smartTurnText.text = moves > 1 ? movesSuffix : $"YOUR TURN ({sec}s)";
                    }
                }
            }
            else
            {
                if (_cleverTurnText != null)
                {
                    if (isOnline)
                    {
                        _cleverTurnText.text = localPlayer == PlayerId.Clever
                            ? (moves > 1 ? movesSuffix : $"YOUR TURN ({sec}s)")
                            : (moves > 1 ? movesSuffix : $"CLEVER'S TURN ({sec}s)");
                    }
                    else
                    {
                        _cleverTurnText.text = moves > 1 ? movesSuffix : $"YOUR TURN ({sec}s)";
                    }
                }
            }
        }

        private void HandleMatchTimerUpdated(float remainingSec)
        {
            if (_matchTimerText == null) return;

            int minutes = Mathf.FloorToInt(remainingSec / 60f);
            int seconds = Mathf.FloorToInt(remainingSec % 60f);
            _matchTimerText.text = _usingCustomJungleHUD
                ? $"{minutes:00}:{seconds:00}"
                : $"TIME: {minutes:00}:{seconds:00}";

            if (remainingSec <= 30f)
            {
                _matchTimerText.color = (Mathf.Repeat(Time.time * 2f, 1f) > 0.5f) ? new Color(1f, 0.25f, 0.25f) : new Color(1f, 0.85f, 0.2f);
            }
            else
            {
                _matchTimerText.color = new Color(1f, 0.88f, 0.35f);
            }
        }

        private void RefreshBoostsCount()
        {
            if (GameManager.Instance?.GridModel != null && _boostsCountText != null)
            {
                int remaining = GameManager.Instance.GridModel.RemainingHiddenBoosts;
                _boostsCountText.text = _usingCustomJungleHUD
                    ? $"{remaining}/{GridBoardModel.TotalInitialBoosts}"
                    : $"BOOSTS: {remaining}/{GridBoardModel.TotalInitialBoosts}";

                if (_lastBoostsRemaining >= 0 && remaining != _lastBoostsRemaining)
                {
                    StartCoroutine(FlashTextPopRoutine(_boostsCountText, Color.white, new Color(0.32f, 0.95f, 1f, 1f), 1.38f));
                }
                _lastBoostsRemaining = remaining;
            }
        }

        private void HandleTileBoostDiscovered(int x, int y, int boostAmount, int remainingBoosts)
        {
            _isBonusStreakActive = true;
            RefreshBoostsCount();
            ShowFloatingBoost(boostAmount, remainingBoosts);
            UpdateTurnBadges();
            UpdateActiveBonusBanner(triggerBounce: true);
        }

        private void ShowFloatingBoost(int boostAmount, int remainingBoosts)
        {
            if (_floatingBoostText == null) return;
            if (_floatingBoostRoutine != null) StopCoroutine(_floatingBoostRoutine);

            _floatingBoostText.text = $"+{boostAmount} BONUS MOVES UNCOVERED! ({remainingBoosts}/15 Left)";
            _floatingBoostText.color = new Color(0.12f, 1f, 0.88f, 1f);
            _floatingBoostRoutine = StartCoroutine(FloatingBoostAnimation());
        }

        private IEnumerator FloatingBoostAnimation()
        {
            if (_floatingBoostText == null) yield break;

            _floatingBoostText.gameObject.SetActive(true);
            var rect = _floatingBoostText.rectTransform;
            Vector2 startPos = _usingCustomJungleHUD ? new Vector2(0f, -210f) : new Vector2(0f, -56f);
            Vector2 endPos = _usingCustomJungleHUD ? new Vector2(0f, -250f) : new Vector2(0f, -96f);

            float elapsed = 0f;
            float duration = 2.0f;
            Color baseColor = _floatingBoostText.color;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                rect.anchoredPosition = Vector2.Lerp(startPos, endPos, t);
                float alpha = t > 0.7f ? Mathf.Lerp(1f, 0f, (t - 0.7f) / 0.3f) : 1f;
                _floatingBoostText.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);

                yield return null;
            }

            _floatingBoostText.gameObject.SetActive(false);
        }

        public void RefreshRadarCounts()
        {
            if (GameManager.Instance == null || GameManager.Instance.GridModel == null) return;
            var grid = GameManager.Instance.GridModel;

            int coins = grid.CountRemainingHiddenTokens(TokenType.PlusOne);
            int gems = grid.CountRemainingHiddenTokens(TokenType.PlusTwo);
            int stars = grid.CountRemainingHiddenTokens(TokenType.DoubleBonus);
            int traps = grid.CountRemainingHiddenTokens(TokenType.SkullTrap);

            if (_usingCustomJungleHUD)
            {
                if (_coinRadarText != null) _coinRadarText.text = $"x{coins}";
                if (_gemRadarText != null) _gemRadarText.text = $"x{gems}";
                if (_starRadarText != null) _starRadarText.text = $"x{stars}";
                if (_trapRadarText != null) _trapRadarText.text = $"x{traps}";

                // Reactive pop + flash whenever a specific token count drops!
                if (_lastCoinCount >= 0 && coins != _lastCoinCount)
                {
                    if (_coinRadarText != null) StartCoroutine(FlashTextPopRoutine(_coinRadarText, Color.white, new Color(1f, 0.88f, 0.25f, 1f), 1.40f));
                    if (_coinIconTr != null) StartCoroutine(PopWorldIconRoutine(_coinIconTr, _coinIconBaseScale, 1.36f, 0.26f));
                }
                if (_lastGemCount >= 0 && gems != _lastGemCount)
                {
                    if (_gemRadarText != null) StartCoroutine(FlashTextPopRoutine(_gemRadarText, Color.white, new Color(0.32f, 0.88f, 1f, 1f), 1.40f));
                    if (_gemIconTr != null) StartCoroutine(PopWorldIconRoutine(_gemIconTr, _gemIconBaseScale, 1.36f, 0.26f));
                }
                if (_lastStarCount >= 0 && stars != _lastStarCount)
                {
                    if (_starRadarText != null) StartCoroutine(FlashTextPopRoutine(_starRadarText, Color.white, new Color(0.95f, 0.56f, 1f, 1f), 1.42f));
                    if (_starIconTr != null) StartCoroutine(PopWorldIconRoutine(_starIconTr, _starIconBaseScale, 1.40f, 0.28f));
                }
                if (_lastTrapCount >= 0 && traps != _lastTrapCount)
                {
                    if (_trapRadarText != null) StartCoroutine(FlashTextPopRoutine(_trapRadarText, Color.white, new Color(1f, 0.42f, 0.38f, 1f), 1.42f));
                    if (_trapIconTr != null) StartCoroutine(PopWorldIconRoutine(_trapIconTr, _trapIconBaseScale, 1.40f, 0.28f));
                }

                // Softly dim radar icons that have 0 remaining so players read remaining loot at a glance
                SetIconDimState(_coinIconImg, _coinRadarText, coins > 0, new Color(1f, 0.88f, 0.25f, 1f));
                SetIconDimState(_gemIconImg, _gemRadarText, gems > 0, new Color(0.32f, 0.88f, 1f, 1f));
                SetIconDimState(_starIconImg, _starRadarText, stars > 0, new Color(0.95f, 0.56f, 1f, 1f));
                SetIconDimState(_trapIconImg, _trapRadarText, traps > 0, new Color(1f, 0.42f, 0.38f, 1f));
            }
            else
            {
                if (_coinRadarText != null) _coinRadarText.text = $"+1 COIN: {coins}";
                if (_gemRadarText != null) _gemRadarText.text = $"+2 GEM: {gems}";
                if (_starRadarText != null) _starRadarText.text = $"2X STAR: {stars}";
                if (_trapRadarText != null) _trapRadarText.text = $"TRAP: {traps}";
            }

            _lastCoinCount = coins;
            _lastGemCount = gems;
            _lastStarCount = stars;
            _lastTrapCount = traps;
        }

        private void HandleVertexStateChanged(int u, int v, TokenType token, VertexState state, int pointDelta)
        {
            RefreshBoardTokens();
            RefreshRadarCounts();
        }

        private void SetTurnIndicator(PlayerId activePlayer)
        {
            bool isSmart = activePlayer == PlayerId.Smart;
            if (!_usingCustomJungleHUD)
            {
                if (_smartTurnBadge != null) _smartTurnBadge.SetActive(isSmart);
                if (_cleverTurnBadge != null) _cleverTurnBadge.SetActive(!isSmart);
            }
            else
            {
                if (_smartTurnText != null && !isSmart)
                {
                    _smartTurnText.text = "WAITING...";
                    _smartTurnText.color = new Color(0.84f, 0.93f, 1f, 0.78f);
                }
                if (_cleverTurnText != null && isSmart)
                {
                    _cleverTurnText.text = "WAITING...";
                    _cleverTurnText.color = new Color(1f, 0.86f, 0.86f, 0.78f);
                }
            }

            if (_smartCardRect != null)
            {
                var bg = _smartCardRect.GetComponent<Image>();
                if (bg != null) bg.color = isSmart ? new Color(0.10f, 0.24f, 0.44f, 0.95f) : new Color(0.06f, 0.12f, 0.22f, 0.65f);
            }
            if (_cleverCardRect != null)
            {
                var bg = _cleverCardRect.GetComponent<Image>();
                if (bg != null) bg.color = !isSmart ? new Color(0.42f, 0.20f, 0.08f, 0.95f) : new Color(0.20f, 0.10f, 0.06f, 0.65f);
            }

            if (_centerTurnBannerBg != null)
            {
                _centerTurnBannerBg.color = isSmart ? new Color(0.08f, 0.25f, 0.45f, 0.92f) : new Color(0.45f, 0.2f, 0.08f, 0.92f);
            }
            if (_centerTurnBannerOutline != null)
            {
                _centerTurnBannerOutline.effectColor = isSmart ? new Color(0.2f, 0.85f, 1f, 0.85f) : new Color(1f, 0.6f, 0.15f, 0.85f);
            }
        }

        private void ShowFloatingDelta(PlayerId player, int delta)
        {
            if (_floatingDeltaText == null) return;
            if (_floatingDeltaRoutine != null) StopCoroutine(_floatingDeltaRoutine);

            string sign = delta > 0 ? $"+{delta}" : $"{delta}";
            string pName = player == PlayerId.Smart ? "SMART" : "CLEVER";
            Color col = delta > 0 ? (player == PlayerId.Smart ? new Color(0.2f, 0.8f, 1f) : new Color(1f, 0.6f, 0.2f)) : new Color(1f, 0.3f, 0.3f);

            _floatingDeltaText.text = $"{pName} {sign} PTS!";
            _floatingDeltaText.color = col;
            _floatingDeltaRoutine = StartCoroutine(FloatingDeltaAnimation());
        }

        private IEnumerator FloatingDeltaAnimation()
        {
            if (_floatingDeltaText == null) yield break;

            _floatingDeltaText.gameObject.SetActive(true);
            var rect = _floatingDeltaText.rectTransform;
            Vector2 startPos = _usingCustomJungleHUD ? new Vector2(0f, -210f) : new Vector2(0f, -56f);
            Vector2 endPos = _usingCustomJungleHUD ? new Vector2(0f, -245f) : new Vector2(0f, -86f);

            float elapsed = 0f;
            float duration = 1.3f;
            Color baseColor = _floatingDeltaText.color;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                rect.anchoredPosition = Vector2.Lerp(startPos, endPos, t);
                float alpha = t > 0.6f ? Mathf.Lerp(1f, 0f, (t - 0.6f) / 0.4f) : 1f;
                _floatingDeltaText.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);

                yield return null;
            }

            _floatingDeltaText.gameObject.SetActive(false);
        }

        private IEnumerator PunchRectRoutine(RectTransform target)
        {
            if (target == null) yield break;

            Vector3 baseScale = Vector3.one;
            Vector3 punchScale = new Vector3(1.10f, 1.10f, 1f);

            float half = 0.1f;
            float elapsed = 0f;
            while (elapsed < half)
            {
                elapsed += Time.deltaTime;
                target.localScale = Vector3.Lerp(baseScale, punchScale, elapsed / half);
                yield return null;
            }
            elapsed = 0f;
            while (elapsed < half)
            {
                elapsed += Time.deltaTime;
                target.localScale = Vector3.Lerp(punchScale, baseScale, elapsed / half);
                yield return null;
            }
            target.localScale = baseScale;
        }

        #region Runtime UI Canvas Builder

        private void BuildHUDCanvas()
        {
            var canvasObj = new GameObject("[InGameMatchHUD_Canvas]");
            _canvas = canvasObj.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 50;

            _scaler = canvasObj.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1920, 1080);
            _scaler.matchWidthOrHeight = 1.0f; // Fixed 1080p height, dynamic full width

            canvasObj.AddComponent<GraphicRaycaster>();

            // Ensure EventSystem exists
            if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
#if ENABLE_INPUT_SYSTEM
                esGo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                esGo.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
#endif
            }

            // Safe Area Root Container (protects HUD from camera notches, punch-holes, and rounded corners)
            var safeAreaGo = new GameObject("SafeAreaRoot");
            safeAreaGo.transform.SetParent(canvasObj.transform, false);
            _safeAreaRoot = safeAreaGo.AddComponent<RectTransform>();
            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;
            ApplySafeAreaIfNeeded();

            // Top HUD Root Container (inside Safe Area)
            var topBar = new GameObject("TopHUD_Bar");
            topBar.transform.SetParent(_safeAreaRoot, false);
            var barRect = topBar.AddComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.sizeDelta = new Vector2(0, 135);
            barRect.anchoredPosition = Vector2.zero;

            // Auto-detect custom hand-crafted Jungle HUD sprites in MainGameesceeen
            _usingCustomJungleHUD = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_3") != null;

            if (_usingCustomJungleHUD)
            {
                BuildCustomJungleWorldHUD();
            }
            else
            {
                // Left: Smart Player Card (Anchored Top-Left)
                _smartCardRect = CreatePlayerCard(topBar.transform, isSmart: true);

                // Right: Clever Player Card (Anchored Top-Right)
                _cleverCardRect = CreatePlayerCard(topBar.transform, isSmart: false);

                // Center Row 1: Match Timer, Boosts Counter & Progress Capsule
                CreateCenterStatus(topBar.transform);

                // Center Row 2: Token Radar Capsule (Coins, Gems, Stars, Traps)
                CreateRadarCapsule(topBar.transform);

                // Center Row 3: Prominent 20s Turn Countdown Banner
                CreateCenterTurnBanner(topBar.transform);
            }

            // Floating Delta Text
            var deltaGo = new GameObject("FloatingDeltaText");
            deltaGo.transform.SetParent(topBar.transform, false);
            var deltaRect = deltaGo.AddComponent<RectTransform>();
            deltaRect.anchorMin = new Vector2(0.5f, 1f);
            deltaRect.anchorMax = new Vector2(0.5f, 1f);
            deltaRect.pivot = new Vector2(0.5f, 1f);
            deltaRect.sizeDelta = new Vector2(400, 35);
            deltaRect.anchoredPosition = new Vector2(0, -125);

            _floatingDeltaText = deltaGo.AddComponent<TextMeshProUGUI>();
            _floatingDeltaText.alignment = TextAlignmentOptions.Center;
            _floatingDeltaText.fontSize = 24;
            _floatingDeltaText.fontStyle = FontStyles.Bold;
            _floatingDeltaText.textWrappingMode = TextWrappingModes.NoWrap;
            _floatingDeltaText.text = "";
            deltaGo.SetActive(false);

            // Floating Boost Text
            var boostGo = new GameObject("FloatingBoostText");
            boostGo.transform.SetParent(topBar.transform, false);
            var boostRect = boostGo.AddComponent<RectTransform>();
            boostRect.anchorMin = new Vector2(0.5f, 1f);
            boostRect.anchorMax = new Vector2(0.5f, 1f);
            boostRect.pivot = new Vector2(0.5f, 1f);
            boostRect.sizeDelta = new Vector2(600, 38);
            boostRect.anchoredPosition = new Vector2(0, -125);

            _floatingBoostText = boostGo.AddComponent<TextMeshProUGUI>();
            _floatingBoostText.alignment = TextAlignmentOptions.Center;
            _floatingBoostText.fontSize = 22;
            _floatingBoostText.fontStyle = FontStyles.Bold;
            _floatingBoostText.textWrappingMode = TextWrappingModes.NoWrap;
            _floatingBoostText.text = "";
            boostGo.SetActive(false);

            // Active Bonus Moves Tracker Banner (Persists during bonus streak until turn ends)
            CreateActiveBonusBanner(_safeAreaRoot);

            // Quick Emotes are now handled by standalone EmotePanelController (Italian Brainrot Sticker Grid)
            // CreateQuickEmotesUI(_safeAreaRoot);

            // Game Over Modal Popup (Appears when match completes or match timer expires)
            CreateGameOverPopup(canvasObj.transform);
        }

        private void BuildCustomJungleWorldHUD()
        {
            var worldCanvasGo = new GameObject("[JungleHUD_WorldCanvas]");
            _worldHudCanvas = worldCanvasGo.AddComponent<Canvas>();
            _worldHudCanvas.renderMode = RenderMode.WorldSpace;
            _worldHudCanvas.worldCamera = Camera.main;
            _worldHudCanvas.sortingOrder = 400;

            var wcRect = worldCanvasGo.GetComponent<RectTransform>();
            wcRect.position = Vector3.zero;
            wcRect.sizeDelta = new Vector2(2400f, 1400f);
            wcRect.localScale = new Vector3(0.01f, 0.01f, 1f); // 100 canvas units = 1.0 world unit

            // Helper to fetch live SpriteRenderer bounds by scene object name
            bool TryGetBounds(string objName, out Bounds b)
            {
                var go = GameObject.Find(objName);
                if (go != null)
                {
                    var sr = go.GetComponent<SpriteRenderer>();
                    if (sr != null)
                    {
                        b = sr.bounds;
                        return true;
                    }
                }
                b = default;
                return false;
            }

            // 1. TOP BAR — REAL HorizontalLayoutGroup WITH EQUAL PADDING & SPACING
            bool hasTopBar = TryGetBounds("Glossy Cartoon Game HUD Sprite Atlas_3", out Bounds topBarB);
            GameObject timeLabelGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_0");
            GameObject boostsLabelGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_1");
            GameObject tilesLabelGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_2");
            GameObject tilesIconGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_6");

            // Find the stopwatch icon (left of TIME:) and lightning boost icon (middle of top bar)
            GameObject stopwatchGo = null;
            GameObject boostIconGo = null;
            if (hasTopBar)
            {
                var timeSr = timeLabelGo != null ? timeLabelGo.GetComponent<SpriteRenderer>() : null;
                var tilesIconSr = tilesIconGo != null ? tilesIconGo.GetComponent<SpriteRenderer>() : null;
                float timeMinX = timeSr != null ? timeSr.bounds.min.x : topBarB.min.x + 1.5f;
                float tilesMinX = tilesIconSr != null ? tilesIconSr.bounds.min.x : topBarB.max.x - 2.0f;

                var allSrs = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
                foreach (var sr in allSrs)
                {
                    if (sr == null || sr.gameObject == timeLabelGo || sr.gameObject == boostsLabelGo ||
                        sr.gameObject == tilesLabelGo || sr.gameObject == tilesIconGo ||
                        sr.gameObject.name == "Glossy Cartoon Game HUD Sprite Atlas_3") continue;

                    Vector3 c = sr.bounds.center;
                    if (Mathf.Abs(c.y - topBarB.center.y) >= topBarB.size.y * 0.48f || sr.bounds.size.x >= 1.2f)
                        continue;

                    if (stopwatchGo == null && c.x > topBarB.min.x && c.x < timeMinX)
                    {
                        stopwatchGo = sr.gameObject;
                    }
                    else if (boostIconGo == null && c.x >= timeMinX && c.x < tilesMinX)
                    {
                        boostIconGo = sr.gameObject;
                    }
                }
            }

            if (hasTopBar)
            {
                Sprite stopwatchSprite = ExtractSpriteAndHide(stopwatchGo);
                Sprite boostIconSprite = ExtractSpriteAndHide(boostIconGo);
                Sprite tilesIconSprite = ExtractSpriteAndHide(tilesIconGo);
                HideLooseSprite(timeLabelGo);
                HideLooseSprite(boostsLabelGo);
                HideLooseSprite(tilesLabelGo);

                float topVisualY = topBarB.center.y + topBarB.size.y * 0.055f;
                var topRowGo = CreateHudLayoutRow(
                    worldCanvasGo.transform, "TopBar_LayoutRow",
                    new Vector3(topBarB.center.x, topVisualY, 0f),
                    new Vector2(topBarB.size.x * 100f, topBarB.size.y * 100f * 0.62f),
                    padHorizontal: Mathf.RoundToInt(topBarB.size.x * 100f * 0.082f),
                    spacing: 24f);

                // Group 1: [Stopwatch] TIME: 05:00
                var g1 = CreateHudSubGroup(topRowGo.transform, "Group_Time", spacing: 8f);
                if (stopwatchSprite != null) CreateHudIconSlot(g1.transform, "ClockIcon", stopwatchSprite, 38f, out _, out _);
                CreateHudStaticLabel(g1.transform, "TIME:", 25f, Color.white);
                _matchTimerText = CreateHudValueLabel(g1.transform, "World_TimeValue", "05:00", 26f, 84f, new Color(1f, 0.90f, 0.32f, 1f));

                // Group 2: [Lightning] BOOSTS: 15/15
                var g2 = CreateHudSubGroup(topRowGo.transform, "Group_Boosts", spacing: 8f);
                if (boostIconSprite != null) CreateHudIconSlot(g2.transform, "BoostIcon", boostIconSprite, 36f, out _, out _);
                CreateHudStaticLabel(g2.transform, "BOOSTS:", 25f, Color.white);
                _boostsCountText = CreateHudValueLabel(g2.transform, "World_BoostsValue", "15/15", 25f, 76f, new Color(0.32f, 0.95f, 1f, 1f));

                // Group 3: [GridIcon] TILES: 0/25
                var g3 = CreateHudSubGroup(topRowGo.transform, "Group_Tiles", spacing: 8f);
                if (tilesIconSprite != null)
                {
                    CreateHudIconSlot(g3.transform, "TilesIcon", tilesIconSprite, 34f, out _tilesIconTr, out _);
                    _tilesIconBaseScale = Vector3.one;
                }
                CreateHudStaticLabel(g3.transform, "TILES:", 25f, Color.white);
                _boardProgressText = CreateHudValueLabel(g3.transform, "World_TilesValue", "0/25", 25f, 68f, new Color(1f, 0.95f, 0.82f, 1f));

                LayoutRebuilder.ForceRebuildLayoutImmediate(topRowGo.GetComponent<RectTransform>());
            }

            // 2. SECOND ROW LEFT BAR — REAL HorizontalLayoutGroup WITH 4 EVENLY SPACED RADAR SLOTS
            bool hasRadarBar = TryGetBounds("Glossy Cartoon Game HUD Sprite Atlas_3 (1)", out Bounds radarBarB);
            GameObject coinIconGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_23");
            GameObject gemIconGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_24");
            GameObject starIconGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_25");
            GameObject trapIconGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_26");

            if (hasRadarBar)
            {
                Sprite coinSprite = ExtractSpriteAndHide(coinIconGo);
                Sprite gemSprite = ExtractSpriteAndHide(gemIconGo);
                Sprite starSprite = ExtractSpriteAndHide(starIconGo);
                Sprite trapSprite = ExtractSpriteAndHide(trapIconGo);

                float radarVisualY = radarBarB.center.y + radarBarB.size.y * 0.055f;
                var radarRowGo = CreateHudLayoutRow(
                    worldCanvasGo.transform, "RadarBar_LayoutRow",
                    new Vector3(radarBarB.center.x, radarVisualY, 0f),
                    new Vector2(radarBarB.size.x * 100f, radarBarB.size.y * 100f * 0.62f),
                    padHorizontal: Mathf.RoundToInt(radarBarB.size.x * 100f * 0.090f),
                    spacing: 14f);

                _coinRadarText = CreateRadarLayoutSlot(radarRowGo.transform, "Slot_Coin", coinSprite, new Color(1f, 0.88f, 0.25f, 1f), out _coinIconTr, out _coinIconImg);
                _gemRadarText = CreateRadarLayoutSlot(radarRowGo.transform, "Slot_Gem", gemSprite, new Color(0.32f, 0.88f, 1f, 1f), out _gemIconTr, out _gemIconImg);
                _starRadarText = CreateRadarLayoutSlot(radarRowGo.transform, "Slot_Star", starSprite, new Color(0.95f, 0.56f, 1f, 1f), out _starIconTr, out _starIconImg);
                _trapRadarText = CreateRadarLayoutSlot(radarRowGo.transform, "Slot_Trap", trapSprite, new Color(1f, 0.42f, 0.38f, 1f), out _trapIconTr, out _trapIconImg);

                _coinIconBasePos = Vector3.zero;
                _gemIconBasePos = Vector3.zero;
                _starIconBasePos = Vector3.zero;
                _trapIconBasePos = Vector3.zero;
                _coinIconBaseScale = Vector3.one;
                _gemIconBaseScale = Vector3.one;
                _starIconBaseScale = Vector3.one;
                _trapIconBaseScale = Vector3.one;

                LayoutRebuilder.ForceRebuildLayoutImmediate(radarRowGo.GetComponent<RectTransform>());
            }

            // 3. SECOND ROW RIGHT BAR — LIVE TURN BANNER (true visual center of inner wooden pill)
            if (TryGetBounds("Glossy Cartoon Game HUD Sprite Atlas_3 (2)", out Bounds turnPillB))
            {
                float pillVisualY = turnPillB.center.y + turnPillB.size.y * 0.055f;
                _centerTurnBannerText = CreateWorldLabel(
                    worldCanvasGo.transform, "World_TurnBanner",
                    new Vector3(turnPillB.center.x, pillVisualY, 0f),
                    new Vector2(turnPillB.size.x * 0.78f, turnPillB.size.y * 0.54f),
                    "SMART'S TURN • 20s", 22f, 13f,
                    new Color(0.45f, 0.90f, 1f, 1f), TextAlignmentOptions.Midline, leftPivot: false);
                _centerTurnBannerGo = _centerTurnBannerText.gameObject;
            }

            // 4. LEFT SHIELD — SMART SCORE & 2X BADGE (Bottom turn/waiting ribbon kept clean)
            if (TryGetBounds("Main_game_screnn_elements_4", out Bounds smartShieldB))
            {
                _smartScoreText = CreateWorldLabel(
                    worldCanvasGo.transform, "World_SmartScore",
                    new Vector3(smartShieldB.center.x, smartShieldB.center.y - 0.01f * smartShieldB.size.y, 0f),
                    new Vector2(smartShieldB.size.x * 0.62f, smartShieldB.size.y * 0.30f),
                    "0", 86f, 38f, Color.white, TextAlignmentOptions.Center, leftPivot: false);
                _smartCardRect = _smartScoreText.rectTransform;

                _smartTurnText = null;
                _smartTurnBadge = null;

                _smartMultBadge = CreateWorldMultBadge(
                    worldCanvasGo.transform, "World_SmartMultBadge",
                    new Vector3(smartShieldB.center.x + smartShieldB.size.x * 0.25f, smartShieldB.center.y + smartShieldB.size.y * 0.12f, 0f));
            }

            // 5. RIGHT SHIELD — CLEVER SCORE & 2X BADGE (Bottom turn/waiting ribbon kept clean)
            if (TryGetBounds("Main_game_screnn_elements_5", out Bounds cleverShieldB))
            {
                _cleverScoreText = CreateWorldLabel(
                    worldCanvasGo.transform, "World_CleverScore",
                    new Vector3(cleverShieldB.center.x, cleverShieldB.center.y - 0.01f * cleverShieldB.size.y, 0f),
                    new Vector2(cleverShieldB.size.x * 0.62f, cleverShieldB.size.y * 0.30f),
                    "0", 86f, 38f, Color.white, TextAlignmentOptions.Center, leftPivot: false);
                _cleverCardRect = _cleverScoreText.rectTransform;

                _cleverTurnText = null;
                _cleverTurnBadge = null;

                _cleverMultBadge = CreateWorldMultBadge(
                    worldCanvasGo.transform, "World_CleverMultBadge",
                    new Vector3(cleverShieldB.center.x + cleverShieldB.size.x * 0.25f, cleverShieldB.center.y + cleverShieldB.size.y * 0.12f, 0f));
            }

            // 6. CACHE TURN PILL TRANSFORM FOR ALIVE POP ANIMATION
            var turnPillGo = GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_3 (2)");
            if (turnPillGo != null)
            {
                _turnPillTr = turnPillGo.transform;
                _turnPillBaseScale = _turnPillTr.localScale;
            }
        }

        private Sprite ExtractSpriteAndHide(GameObject go)
        {
            if (go == null) return null;
            var sr = go.GetComponent<SpriteRenderer>();
            Sprite sp = sr != null ? sr.sprite : null;
            if (sr != null) sr.enabled = false;
            return sp;
        }

        private void HideLooseSprite(GameObject go)
        {
            if (go == null) return;
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr != null) sr.enabled = false;
        }

        private GameObject CreateHudLayoutRow(Transform parent, string name, Vector3 worldCenter, Vector2 sizePx, int padHorizontal, float spacing)
        {
            var rowGo = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
            rowGo.transform.SetParent(parent, false);
            var rt = rowGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(worldCenter.x * 100f, worldCenter.y * 100f);
            rt.sizeDelta = sizePx;

            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(padHorizontal, padHorizontal, 0, 0);
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return rowGo;
        }

        private GameObject CreateHudSubGroup(Transform parent, string name, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            return go;
        }

        private void CreateHudIconSlot(Transform parent, string name, Sprite sprite, float sizePx, out Transform animTargetTr, out Image imgOut)
        {
            // Fixed-size slot managed by HorizontalLayoutGroup
            var slotGo = new GameObject(name + "_Slot", typeof(RectTransform), typeof(LayoutElement));
            slotGo.transform.SetParent(parent, false);
            var slotRt = slotGo.GetComponent<RectTransform>();
            slotRt.sizeDelta = new Vector2(sizePx, sizePx);
            var le = slotGo.GetComponent<LayoutElement>();
            le.preferredWidth = sizePx;
            le.preferredHeight = sizePx;

            // Inner image animated freely without fighting HorizontalLayoutGroup
            var imgGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(slotGo.transform, false);
            var imgRt = imgGo.GetComponent<RectTransform>();
            imgRt.anchorMin = Vector2.zero;
            imgRt.anchorMax = Vector2.one;
            imgRt.offsetMin = Vector2.zero;
            imgRt.offsetMax = Vector2.zero;

            imgOut = imgGo.GetComponent<Image>();
            imgOut.sprite = sprite;
            imgOut.preserveAspect = true;
            imgOut.raycastTarget = false;
            animTargetTr = imgGo.transform;
        }

        private void CreateHudStaticLabel(Transform parent, string text, float fontSize, Color color)
        {
            var go = new GameObject("Lbl_" + text, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.MidlineRight;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            tmp.outlineWidth = 0.24f;
            tmp.outlineColor = new Color32(42, 18, 5, 255);

            float prefW = tmp.GetPreferredValues(text).x + 2f;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(prefW, 40f);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = prefW;
            le.preferredHeight = 40f;
        }

        private TextMeshProUGUI CreateHudValueLabel(Transform parent, string name, string initialText, float fontSize, float widthPx, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(widthPx, 40f);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = widthPx;
            le.preferredHeight = 40f;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = initialText;
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 14f;
            tmp.fontSizeMax = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            tmp.outlineWidth = 0.24f;
            tmp.outlineColor = new Color32(42, 18, 5, 255);
            return tmp;
        }

        private TextMeshProUGUI CreateRadarLayoutSlot(Transform parent, string name, Sprite iconSprite, Color textColor, out Transform iconAnimTr, out Image iconImg)
        {
            iconAnimTr = null;
            iconImg = null;
            var grp = CreateHudSubGroup(parent, name, spacing: 6f);
            if (iconSprite != null)
            {
                CreateHudIconSlot(grp.transform, name + "_Icon", iconSprite, 34f, out iconAnimTr, out iconImg);
            }
            return CreateHudValueLabel(grp.transform, name + "_Count", "x0", 23f, 46f, textColor);
        }

        private void AnimateHudAmbientJuice()
        {
            float t = Time.time;

            // Smooth subtle floating bob on the 4 UI radar icons inside their fixed layout slots
            const float bobAmpPx = 2.0f;
            if (_coinIconTr != null && _lastCoinCount != 0)
            {
                _coinIconTr.localPosition = _coinIconBasePos + new Vector3(0f, Mathf.Sin(t * 3.0f) * bobAmpPx, 0f);
            }
            if (_gemIconTr != null && _lastGemCount != 0)
            {
                _gemIconTr.localPosition = _gemIconBasePos + new Vector3(0f, Mathf.Sin(t * 3.0f + 1.1f) * bobAmpPx, 0f);
            }
            if (_starIconTr != null && _lastStarCount != 0)
            {
                _starIconTr.localPosition = _starIconBasePos + new Vector3(0f, Mathf.Sin(t * 3.0f + 2.2f) * bobAmpPx, 0f);
                _starIconTr.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 2.6f) * 6.5f);
            }
            if (_trapIconTr != null && _lastTrapCount != 0)
            {
                _trapIconTr.localPosition = _trapIconBasePos + new Vector3(0f, Mathf.Sin(t * 3.0f + 3.3f) * bobAmpPx, 0f);
            }

            // Subtle breathing pulse on match timer when <= 30s left
            var ctx = GameManager.Instance?.Context;
            if (ctx != null && _matchTimerText != null)
            {
                if (ctx.RemainingMatchTime <= 30f && ctx.RemainingMatchTime > 0f)
                {
                    float s = 1f + Mathf.Abs(Mathf.Sin(t * 5.0f)) * 0.10f;
                    _matchTimerText.rectTransform.localScale = new Vector3(s, s, 1f);
                }
                else
                {
                    _matchTimerText.rectTransform.localScale = Vector3.one;
                }
            }
        }

        private void SetIconDimState(Image img, TextMeshProUGUI label, bool hasRemaining, Color activeColor)
        {
            if (img != null)
            {
                img.color = hasRemaining ? Color.white : new Color(0.65f, 0.65f, 0.65f, 0.45f);
            }
            if (label != null && !hasRemaining)
            {
                label.color = new Color(activeColor.r * 0.6f, activeColor.g * 0.6f, activeColor.b * 0.6f, 0.55f);
            }
        }

        private IEnumerator PopTurnPillRoutine(float peakMult, float duration)
        {
            if (_turnPillTr == null) yield break;
            _isTurnPillPopping = true;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float bump = Mathf.Sin(t * Mathf.PI);
                _turnPillTr.localScale = _turnPillBaseScale * Mathf.Lerp(1f, peakMult, bump);
                yield return null;
            }
            if (_turnPillTr != null) _turnPillTr.localScale = _turnPillBaseScale;
            _isTurnPillPopping = false;
        }

        private IEnumerator PopWorldIconRoutine(Transform iconTr, Vector3 baseScale, float peakMult, float duration)
        {
            if (iconTr == null) yield break;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float bump = Mathf.Sin(t * Mathf.PI);
                iconTr.localScale = baseScale * Mathf.Lerp(1f, peakMult, bump);
                yield return null;
            }
            if (iconTr != null) iconTr.localScale = baseScale;
        }

        private IEnumerator FlashTextPopRoutine(TextMeshProUGUI tmp, Color flashColor, Color baseColor, float peakMult)
        {
            if (tmp == null) yield break;
            var rt = tmp.rectTransform;
            float elapsed = 0f;
            const float duration = 0.28f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float bump = Mathf.Sin(t * Mathf.PI);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, peakMult, bump);
                tmp.color = Color.Lerp(baseColor, flashColor, bump);
                yield return null;
            }
            if (rt != null) rt.localScale = Vector3.one;
            if (tmp != null) tmp.color = baseColor;
        }

        private TextMeshProUGUI CreateWorldLabel(
            Transform parent, string name, Vector3 worldPos, Vector2 worldSize,
            string initialText, float fontSize, float minFontSize, Color color,
            TextAlignmentOptions alignment, bool leftPivot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = leftPivot ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(worldPos.x * 100f, worldPos.y * 100f);
            rt.sizeDelta = new Vector2(worldSize.x * 100f, worldSize.y * 100f);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = initialText;
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = minFontSize;
            tmp.fontSizeMax = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            tmp.outlineWidth = 0.22f;
            tmp.outlineColor = new Color32(42, 18, 5, 255);
            return tmp;
        }

        private GameObject CreateWorldMultBadge(Transform parent, string name, Vector3 worldPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(worldPos.x * 100f, worldPos.y * 100f);
            rt.sizeDelta = new Vector2(64f, 36f);

            var bg = go.AddComponent<Image>();
            bg.color = new Color(1f, 0.82f, 0.10f, 1f);
            bg.raycastTarget = false;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0.28f, 0.12f, 0.02f, 1f);
            outline.effectDistance = new Vector2(2f, -2f);

            var txtGo = new GameObject("MultLabel");
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = txtGo.AddComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;

            var txt = txtGo.AddComponent<TextMeshProUGUI>();
            txt.text = "2X";
            txt.fontSize = 24f;
            txt.fontStyle = FontStyles.Bold;
            txt.color = new Color(0.24f, 0.10f, 0.02f, 1f);
            txt.alignment = TextAlignmentOptions.Center;
            txt.raycastTarget = false;

            go.SetActive(false);
            return go;
        }

        private void ApplySafeAreaIfNeeded()
        {
            if (_safeAreaRoot == null || Screen.width <= 0 || Screen.height <= 0) return;

            Rect safeArea = Screen.safeArea;
            if (safeArea == _lastSafeArea) return;
            _lastSafeArea = safeArea;

            Vector2 anchorMin = safeArea.position;
            Vector2 anchorMax = safeArea.position + safeArea.size;
            anchorMin.x /= Screen.width;
            anchorMin.y /= Screen.height;
            anchorMax.x /= Screen.width;
            anchorMax.y /= Screen.height;

            // On ultra-wide mobile phones (19.5:9 / 20:9 / 21:9), gently constrain HUD horizontal spread
            // toward the 16:9 gameplay zone so top cards stay aligned over the SMART/CLEVER shields just like on laptop!
            float currentAspect = (float)Screen.width / (float)Screen.height;
            const float referenceAspect = 16f / 9f;
            if (currentAspect > referenceAspect + 0.05f)
            {
                float targetNormalizedWidth = referenceAspect / currentAspect;
                float margin = (1f - targetNormalizedWidth) * 0.5f;
                anchorMin.x = Mathf.Max(anchorMin.x, margin);
                anchorMax.x = Mathf.Min(anchorMax.x, 1f - margin);
            }

            _safeAreaRoot.anchorMin = anchorMin;
            _safeAreaRoot.anchorMax = anchorMax;
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;
        }

        private void EnsureSubscribedToNetworkEmotes()
        {
            if (_isSubscribedToNetworkEmotes) return;
            var nmc = CleverVsSmart.Networking.NetworkMatchController.Instance;
            if (nmc != null)
            {
                nmc.OnQuickEmoteReceived -= HandleQuickEmoteReceived;
                nmc.OnQuickEmoteReceived += HandleQuickEmoteReceived;
                _isSubscribedToNetworkEmotes = true;
            }
        }

        private void CreateQuickEmotesUI(Transform parent)
        {
            // Toggle Button at Bottom-Right (clean, non-intrusive)
            var toggleGo = new GameObject("EmoteToggleBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            toggleGo.transform.SetParent(parent, false);
            var tRect = toggleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(1f, 0f);
            tRect.anchorMax = new Vector2(1f, 0f);
            tRect.pivot = new Vector2(1f, 0f);
            tRect.sizeDelta = new Vector2(128, 46);
            tRect.anchoredPosition = new Vector2(-24, 22);
            toggleGo.GetComponent<Image>().color = new Color(0.10f, 0.16f, 0.26f, 0.90f);
            var tOutline = toggleGo.AddComponent<Outline>();
            tOutline.effectColor = new Color(0.35f, 0.85f, 1f, 0.85f);
            tOutline.effectDistance = new Vector2(1.5f, -1.5f);

            var tLblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            tLblGo.transform.SetParent(toggleGo.transform, false);
            var tLblRect = tLblGo.GetComponent<RectTransform>();
            tLblRect.anchorMin = Vector2.zero;
            tLblRect.anchorMax = Vector2.one;
            tLblRect.sizeDelta = Vector2.zero;
            var tTmp = tLblGo.GetComponent<TextMeshProUGUI>();
            tTmp.text = "EMOTE";
            tTmp.fontSize = 18;
            tTmp.fontStyle = FontStyles.Bold;
            tTmp.alignment = TextAlignmentOptions.Center;
            tTmp.color = Color.white;

            // Tray above Toggle Button with 4 quick reaction pills
            _emoteTrayGo = new GameObject("EmoteTray", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            _emoteTrayGo.transform.SetParent(parent, false);
            var trayRect = _emoteTrayGo.GetComponent<RectTransform>();
            trayRect.anchorMin = new Vector2(1f, 0f);
            trayRect.anchorMax = new Vector2(1f, 0f);
            trayRect.pivot = new Vector2(1f, 0f);
            trayRect.sizeDelta = new Vector2(190, 210);
            trayRect.anchoredPosition = new Vector2(-24, 76);
            _emoteTrayGo.GetComponent<Image>().color = new Color(0.06f, 0.10f, 0.16f, 0.94f);
            var trayLayout = _emoteTrayGo.GetComponent<VerticalLayoutGroup>();
            trayLayout.padding = new RectOffset(8, 8, 8, 8);
            trayLayout.spacing = 6;
            trayLayout.childForceExpandWidth = true;
            trayLayout.childForceExpandHeight = true;

            for (byte i = 0; i < QuickEmoteLabels.Length; i++)
            {
                byte emoteId = i;
                var btnGo = new GameObject("Emote_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                btnGo.transform.SetParent(_emoteTrayGo.transform, false);
                btnGo.GetComponent<Image>().color = new Color(0.16f, 0.28f, 0.42f, 0.95f);

                var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                lblGo.transform.SetParent(btnGo.transform, false);
                var lRect = lblGo.GetComponent<RectTransform>();
                lRect.anchorMin = Vector2.zero;
                lRect.anchorMax = Vector2.one;
                lRect.sizeDelta = Vector2.zero;
                var lTmp = lblGo.GetComponent<TextMeshProUGUI>();
                lTmp.text = QuickEmoteLabels[i];
                lTmp.fontSize = 16;
                lTmp.fontStyle = FontStyles.Bold;
                lTmp.alignment = TextAlignmentOptions.Center;
                lTmp.color = Color.white;

                btnGo.GetComponent<Button>().onClick.AddListener(() => OnQuickEmoteClicked(emoteId));
            }

            _emoteTrayGo.SetActive(false);
            toggleGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (_emoteTrayGo != null) _emoteTrayGo.SetActive(!_emoteTrayGo.activeSelf);
            });

            // Speech Bubbles under Smart (Top-Left) and Clever (Top-Right) cards
            _smartEmoteBubbleGo = CreateEmoteBubble(parent, isSmart: true, out _smartEmoteText);
            _cleverEmoteBubbleGo = CreateEmoteBubble(parent, isSmart: false, out _cleverEmoteText);
        }

        private GameObject CreateEmoteBubble(Transform parent, bool isSmart, out TextMeshProUGUI labelOut)
        {
            var bubbleGo = new GameObject(isSmart ? "SmartEmoteBubble" : "CleverEmoteBubble", typeof(RectTransform), typeof(Image));
            bubbleGo.transform.SetParent(parent, false);
            var rect = bubbleGo.GetComponent<RectTransform>();
            rect.anchorMin = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rect.anchorMax = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rect.pivot = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(210, 44);
            rect.anchoredPosition = isSmart ? new Vector2(145, -96) : new Vector2(-145, -96);
            bubbleGo.GetComponent<Image>().color = isSmart
                ? new Color(0.10f, 0.50f, 0.90f, 0.96f)
                : new Color(0.90f, 0.35f, 0.12f, 0.96f);

            var outline = bubbleGo.AddComponent<Outline>();
            outline.effectColor = Color.white;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(bubbleGo.transform, false);
            var tRect = txtGo.GetComponent<RectTransform>();
            tRect.anchorMin = Vector2.zero;
            tRect.anchorMax = Vector2.one;
            tRect.sizeDelta = Vector2.zero;

            labelOut = txtGo.GetComponent<TextMeshProUGUI>();
            labelOut.fontSize = 18;
            labelOut.fontStyle = FontStyles.Bold;
            labelOut.alignment = TextAlignmentOptions.Center;
            labelOut.color = Color.white;

            bubbleGo.SetActive(false);
            return bubbleGo;
        }

        private void OnQuickEmoteClicked(byte emoteId)
        {
            if (_emoteTrayGo != null) _emoteTrayGo.SetActive(false);

            if (GameManager.IsOnlineMatch && CleverVsSmart.Networking.NetworkMatchController.Instance != null)
            {
                CleverVsSmart.Networking.NetworkMatchController.Instance.SendQuickEmote(emoteId);
            }
            else
            {
                PlayerId sender = GameManager.Instance != null ? GameManager.Instance.LocalPlayerId : PlayerId.Smart;
                HandleQuickEmoteReceived(sender, emoteId);
            }
        }

        private void HandleQuickEmoteReceived(PlayerId sender, byte emoteId)
        {
            if (emoteId >= QuickEmoteLabels.Length) return;
            string text = QuickEmoteLabels[emoteId];

            if (sender == PlayerId.Smart)
            {
                if (_smartEmoteRoutine != null) StopCoroutine(_smartEmoteRoutine);
                _smartEmoteRoutine = StartCoroutine(ShowEmoteBubbleRoutine(_smartEmoteBubbleGo, _smartEmoteText, text));
            }
            else
            {
                if (_cleverEmoteRoutine != null) StopCoroutine(_cleverEmoteRoutine);
                _cleverEmoteRoutine = StartCoroutine(ShowEmoteBubbleRoutine(_cleverEmoteBubbleGo, _cleverEmoteText, text));
            }
        }

        private IEnumerator ShowEmoteBubbleRoutine(GameObject bubbleGo, TextMeshProUGUI label, string text)
        {
            if (bubbleGo == null || label == null) yield break;
            label.text = text;
            bubbleGo.SetActive(true);
            yield return new WaitForSecondsRealtime(2.4f);
            bubbleGo.SetActive(false);
        }

        private RectTransform CreatePlayerCard(Transform parent, bool isSmart)
        {
            var cardGo = new GameObject(isSmart ? "SmartCard" : "CleverCard");
            cardGo.transform.SetParent(parent, false);

            var rect = cardGo.AddComponent<RectTransform>();
            if (isSmart)
            {
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                // Offset inward from left edge so the red Back Arrow button stays 100% uncovered & tappable
                rect.anchoredPosition = new Vector2(145, -14);
            }
            else
            {
                rect.anchorMin = new Vector2(1f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(1f, 1f);
                // Offset inward from right edge so the wooden Settings Gear button stays 100% uncovered & tappable
                rect.anchoredPosition = new Vector2(-145, -14);
            }
            rect.sizeDelta = new Vector2(265, 76);

            var bg = cardGo.AddComponent<Image>();
            bg.color = isSmart
                ? new Color(0.08f, 0.16f, 0.28f, 0.88f)
                : new Color(0.28f, 0.14f, 0.08f, 0.88f);

            var outline = cardGo.AddComponent<Outline>();
            outline.effectColor = isSmart
                ? new Color(0.2f, 0.7f, 1f, 0.75f)
                : new Color(1f, 0.58f, 0.15f, 0.75f);
            outline.effectDistance = isSmart ? new Vector2(2, -2) : new Vector2(-2, -2);

            // Player Name Text
            var nameGo = new GameObject("PlayerName");
            nameGo.transform.SetParent(cardGo.transform, false);
            var nameRect = nameGo.AddComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(isSmart ? 0.06f : 0.35f, 0.48f);
            nameRect.anchorMax = new Vector2(isSmart ? 0.65f : 0.94f, 0.92f);
            nameRect.offsetMin = Vector2.zero;
            nameRect.offsetMax = Vector2.zero;

            var nameTxt = nameGo.AddComponent<TextMeshProUGUI>();
            nameTxt.text = isSmart ? "SMART (P1)" : "CLEVER (P2)";
            nameTxt.fontSize = 16;
            nameTxt.fontStyle = FontStyles.Bold;
            nameTxt.color = isSmart ? new Color(0.6f, 0.88f, 1f) : new Color(1f, 0.8f, 0.6f);
            nameTxt.alignment = isSmart ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
            nameTxt.textWrappingMode = TextWrappingModes.NoWrap;

            // Score Number
            var scoreGo = new GameObject("ScoreText");
            scoreGo.transform.SetParent(cardGo.transform, false);
            var scoreRect = scoreGo.AddComponent<RectTransform>();
            scoreRect.anchorMin = new Vector2(isSmart ? 0.65f : 0.06f, 0.08f);
            scoreRect.anchorMax = new Vector2(isSmart ? 0.94f : 0.35f, 0.92f);
            scoreRect.offsetMin = Vector2.zero;
            scoreRect.offsetMax = Vector2.zero;

            var scoreTxt = scoreGo.AddComponent<TextMeshProUGUI>();
            scoreTxt.text = "0";
            scoreTxt.fontSize = 32;
            scoreTxt.fontStyle = FontStyles.Bold;
            scoreTxt.color = Color.white;
            scoreTxt.alignment = TextAlignmentOptions.Center;
            scoreTxt.textWrappingMode = TextWrappingModes.NoWrap;

            if (isSmart) _smartScoreText = scoreTxt;
            else _cleverScoreText = scoreTxt;

            // Turn Indicator Badge (Pill)
            var turnBadgeGo = new GameObject("TurnPill");
            turnBadgeGo.transform.SetParent(cardGo.transform, false);
            var turnRect = turnBadgeGo.AddComponent<RectTransform>();
            turnRect.anchorMin = new Vector2(isSmart ? 0.06f : 0.35f, 0.10f);
            turnRect.anchorMax = new Vector2(isSmart ? 0.65f : 0.94f, 0.46f);
            turnRect.offsetMin = Vector2.zero;
            turnRect.offsetMax = Vector2.zero;

            var turnBg = turnBadgeGo.AddComponent<Image>();
            turnBg.color = isSmart
                ? new Color(0.15f, 0.55f, 0.95f, 0.95f)
                : new Color(0.95f, 0.5f, 0.1f, 0.95f);

            var turnTxtGo = new GameObject("TurnLabel");
            turnTxtGo.transform.SetParent(turnBadgeGo.transform, false);
            var turnTxtRect = turnTxtGo.AddComponent<RectTransform>();
            turnTxtRect.anchorMin = Vector2.zero;
            turnTxtRect.anchorMax = Vector2.one;
            turnTxtRect.offsetMin = Vector2.zero;
            turnTxtRect.offsetMax = Vector2.zero;

            var turnTxt = turnTxtGo.AddComponent<TextMeshProUGUI>();
            turnTxt.text = "YOUR TURN (20s)";
            turnTxt.fontSize = 10;
            turnTxt.fontStyle = FontStyles.Bold;
            turnTxt.alignment = TextAlignmentOptions.Center;
            turnTxt.color = Color.white;
            turnTxt.textWrappingMode = TextWrappingModes.NoWrap;

            if (isSmart)
            {
                _smartTurnBadge = turnBadgeGo;
                _smartTurnText = turnTxt;
                _smartTurnBadge.SetActive(true);
            }
            else
            {
                _cleverTurnBadge = turnBadgeGo;
                _cleverTurnText = turnTxt;
                _cleverTurnBadge.SetActive(false);
            }

            // 2X Multiplier Badge
            var multGo = new GameObject("MultBadge");
            multGo.transform.SetParent(cardGo.transform, false);
            var multRect = multGo.AddComponent<RectTransform>();
            multRect.anchorMin = new Vector2(isSmart ? 1f : 0f, 1f);
            multRect.anchorMax = new Vector2(isSmart ? 1f : 0f, 1f);
            multRect.pivot = new Vector2(isSmart ? 0.8f : 0.2f, 0.8f);
            multRect.sizeDelta = new Vector2(36, 20);
            multRect.anchoredPosition = new Vector2(isSmart ? 6 : -6, 6);

            var multBg = multGo.AddComponent<Image>();
            multBg.color = new Color(1f, 0.85f, 0.1f, 1f);

            var multTxtGo = new GameObject("MultText");
            multTxtGo.transform.SetParent(multGo.transform, false);
            var multTxtRect = multTxtGo.AddComponent<RectTransform>();
            multTxtRect.anchorMin = Vector2.zero;
            multTxtRect.anchorMax = Vector2.one;
            multTxtRect.offsetMin = Vector2.zero;
            multTxtRect.offsetMax = Vector2.zero;

            var multTxt = multTxtGo.AddComponent<TextMeshProUGUI>();
            multTxt.text = "2X";
            multTxt.fontSize = 11;
            multTxt.fontStyle = FontStyles.Bold;
            multTxt.color = new Color(0.2f, 0.1f, 0.0f);
            multTxt.alignment = TextAlignmentOptions.Center;
            multTxt.textWrappingMode = TextWrappingModes.NoWrap;

            if (isSmart) _smartMultBadge = multGo;
            else _cleverMultBadge = multGo;
            multGo.SetActive(false);

            return rect;
        }

        private void CreateCenterStatus(Transform parent)
        {
            var centerGo = new GameObject("CenterStatusCapsule");
            centerGo.transform.SetParent(parent, false);

            var rect = centerGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(560, 42);
            rect.anchoredPosition = new Vector2(0, -10);

            var bg = centerGo.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.10f, 0.15f, 0.85f);

            var outline = centerGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.75f, 0.45f, 0.45f);
            outline.effectDistance = new Vector2(1, -1);

            var layout = centerGo.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 10f;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            // 1. Match Timer Text
            var timerGo = new GameObject("MatchTimer");
            timerGo.transform.SetParent(centerGo.transform, false);
            var timerLe = timerGo.AddComponent<LayoutElement>();
            timerLe.preferredWidth = 150f;
            timerLe.preferredHeight = 36f;
            var timerRect = timerGo.GetComponent<RectTransform>();
            timerRect.sizeDelta = new Vector2(150f, 36f);

            _matchTimerText = timerGo.AddComponent<TextMeshProUGUI>();
            float initDur = GameManager.GetEffectiveMatchDurationSeconds();
            int initMin = Mathf.FloorToInt(initDur / 60f);
            int initSec = Mathf.FloorToInt(initDur % 60f);
            _matchTimerText.text = $"TIME: {initMin:00}:{initSec:00}";
            _matchTimerText.fontSize = 18;
            _matchTimerText.fontStyle = FontStyles.Bold;
            _matchTimerText.alignment = TextAlignmentOptions.Center;
            _matchTimerText.color = new Color(1f, 0.88f, 0.35f);
            _matchTimerText.textWrappingMode = TextWrappingModes.NoWrap;

            // Divider 1
            CreateDivider(centerGo.transform);

            // 2. Boosts Counter Text
            var boostsGo = new GameObject("BoostsCount");
            boostsGo.transform.SetParent(centerGo.transform, false);
            var boostsLe = boostsGo.AddComponent<LayoutElement>();
            boostsLe.preferredWidth = 185f;
            boostsLe.preferredHeight = 36f;
            var boostsRect = boostsGo.GetComponent<RectTransform>();
            boostsRect.sizeDelta = new Vector2(185f, 36f);

            _boostsCountText = boostsGo.AddComponent<TextMeshProUGUI>();
            _boostsCountText.text = "BOOSTS: 15 / 15";
            _boostsCountText.fontSize = 17;
            _boostsCountText.fontStyle = FontStyles.Bold;
            _boostsCountText.alignment = TextAlignmentOptions.Center;
            _boostsCountText.color = new Color(0.12f, 0.95f, 1f);
            _boostsCountText.textWrappingMode = TextWrappingModes.NoWrap;

            // Divider 2
            CreateDivider(centerGo.transform);

            // 3. Board Progress Text
            var progGo = new GameObject("BoardProgress");
            progGo.transform.SetParent(centerGo.transform, false);
            var progLe = progGo.AddComponent<LayoutElement>();
            progLe.preferredWidth = 150f;
            progLe.preferredHeight = 36f;
            var progRect = progGo.GetComponent<RectTransform>();
            progRect.sizeDelta = new Vector2(150f, 36f);

            _boardProgressText = progGo.AddComponent<TextMeshProUGUI>();
            _boardProgressText.text = "TILES: 0 / 25";
            _boardProgressText.fontSize = 17;
            _boardProgressText.fontStyle = FontStyles.Bold;
            _boardProgressText.alignment = TextAlignmentOptions.Center;
            _boardProgressText.color = new Color(0.88f, 0.92f, 0.95f);
            _boardProgressText.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private void CreateDivider(Transform parent)
        {
            var divGo = new GameObject("Divider");
            divGo.transform.SetParent(parent, false);
            var divLe = divGo.AddComponent<LayoutElement>();
            divLe.preferredWidth = 12f;
            divLe.preferredHeight = 32f;
            var divRect = divGo.GetComponent<RectTransform>();
            divRect.sizeDelta = new Vector2(12f, 32f);

            var divTxt = divGo.AddComponent<TextMeshProUGUI>();
            divTxt.text = "|";
            divTxt.fontSize = 13;
            divTxt.alignment = TextAlignmentOptions.Center;
            divTxt.color = new Color(0.55f, 0.6f, 0.7f, 0.6f);
            divTxt.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private void CreateRadarCapsule(Transform parent)
        {
            _radarCapsuleGo = new GameObject("RadarCapsule");
            _radarCapsuleGo.transform.SetParent(parent, false);

            var rect = _radarCapsuleGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(520, 28);
            rect.anchoredPosition = new Vector2(0, -50);

            var bg = _radarCapsuleGo.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.12f, 0.90f);

            var outline = _radarCapsuleGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.35f, 0.6f, 0.8f, 0.5f);
            outline.effectDistance = new Vector2(1, -1);

            var layout = _radarCapsuleGo.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 8f;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            // 1. Plus One (+1 Coin)
            _coinRadarText = CreateRadarLabel(_radarCapsuleGo.transform, "+1 COIN: 0", new Color(1f, 0.85f, 0.2f), 105f);

            CreateDivider(_radarCapsuleGo.transform);

            // 2. Plus Two (+2 Gem)
            _gemRadarText = CreateRadarLabel(_radarCapsuleGo.transform, "+2 GEM: 0", new Color(0.2f, 0.9f, 1f), 100f);

            CreateDivider(_radarCapsuleGo.transform);

            // 3. Double Star (2X Star)
            _starRadarText = CreateRadarLabel(_radarCapsuleGo.transform, "2X STAR: 0", new Color(1f, 0.55f, 0.95f), 105f);

            CreateDivider(_radarCapsuleGo.transform);

            // 4. Trap (Skull Trap)
            _trapRadarText = CreateRadarLabel(_radarCapsuleGo.transform, "TRAP: 0", new Color(1f, 0.35f, 0.3f), 95f);
        }

        private TextMeshProUGUI CreateRadarLabel(Transform parent, string defaultText, Color textColor, float width)
        {
            var go = new GameObject("RadarLabel");
            go.transform.SetParent(parent, false);

            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = 26f;

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 26f);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = defaultText;
            tmp.fontSize = 12;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = textColor;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;

            return tmp;
        }

        private void CreateCenterTurnBanner(Transform parent)
        {
            _centerTurnBannerGo = new GameObject("CenterTurnBanner");
            _centerTurnBannerGo.transform.SetParent(parent, false);

            var rect = _centerTurnBannerGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(420, 32);
            rect.anchoredPosition = new Vector2(0, -84);

            _centerTurnBannerBg = _centerTurnBannerGo.AddComponent<Image>();
            _centerTurnBannerBg.color = new Color(0.08f, 0.25f, 0.45f, 0.92f);

            _centerTurnBannerOutline = _centerTurnBannerGo.AddComponent<Outline>();
            _centerTurnBannerOutline.effectColor = new Color(0.2f, 0.85f, 1f, 0.85f);
            _centerTurnBannerOutline.effectDistance = new Vector2(1, -1);

            var txtGo = new GameObject("TurnText");
            txtGo.transform.SetParent(_centerTurnBannerGo.transform, false);
            var txtRt = txtGo.AddComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;

            _centerTurnBannerText = txtGo.AddComponent<TextMeshProUGUI>();
            _centerTurnBannerText.text = "SMART (P1)'S TURN  •  20s";
            _centerTurnBannerText.fontSize = 13;
            _centerTurnBannerText.fontStyle = FontStyles.Bold;
            _centerTurnBannerText.alignment = TextAlignmentOptions.Center;
            _centerTurnBannerText.color = Color.white;
            _centerTurnBannerText.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private void CreateActiveBonusBanner(Transform parent)
        {
            var bannerGo = new GameObject("ActiveBonusMovesBanner");
            bannerGo.transform.SetParent(parent, false);

            var rect = bannerGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(600, 34);
            rect.anchoredPosition = _usingCustomJungleHUD ? new Vector2(-22f, -238f) : new Vector2(0f, -195f);

            var bg = bannerGo.AddComponent<Image>();
            bg.color = new Color(0.24f, 0.12f, 0.04f, 0.95f);

            _activeBonusOutline = bannerGo.AddComponent<Outline>();
            _activeBonusOutline.effectColor = new Color(1f, 0.82f, 0.22f, 0.95f);
            _activeBonusOutline.effectDistance = new Vector2(2, -2);

            var layout = bannerGo.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 3, 3);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 12f;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            // 1. Left Pill: "BONUS ACTIVE"
            var pillGo = new GameObject("BonusTagPill");
            pillGo.transform.SetParent(bannerGo.transform, false);
            var pillLe = pillGo.AddComponent<LayoutElement>();
            pillLe.preferredWidth = 115f;
            pillLe.preferredHeight = 26f;
            var pillRect = pillGo.GetComponent<RectTransform>();
            pillRect.sizeDelta = new Vector2(115f, 26f);

            _activeBonusPillBg = pillGo.AddComponent<Image>();
            _activeBonusPillBg.color = new Color(0.12f, 0.85f, 1f, 1f);

            var pillTxtGo = new GameObject("TagText");
            pillTxtGo.transform.SetParent(pillGo.transform, false);
            var pillTxtRect = pillTxtGo.AddComponent<RectTransform>();
            pillTxtRect.anchorMin = Vector2.zero;
            pillTxtRect.anchorMax = Vector2.one;
            pillTxtRect.sizeDelta = Vector2.zero;

            _activeBonusPillText = pillTxtGo.AddComponent<TextMeshProUGUI>();
            _activeBonusPillText.text = "BONUS ACTIVE";
            _activeBonusPillText.fontSize = 11;
            _activeBonusPillText.fontStyle = FontStyles.Bold;
            _activeBonusPillText.alignment = TextAlignmentOptions.Center;
            _activeBonusPillText.color = Color.black;
            _activeBonusPillText.textWrappingMode = TextWrappingModes.NoWrap;

            // 2. Main Tracker Text
            var txtGo = new GameObject("TrackerText");
            txtGo.transform.SetParent(bannerGo.transform, false);
            var txtLe = txtGo.AddComponent<LayoutElement>();
            txtLe.preferredWidth = 432f;
            txtLe.preferredHeight = 26f;
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.sizeDelta = new Vector2(432f, 26f);

            _activeBonusText = txtGo.AddComponent<TextMeshProUGUI>();
            _activeBonusText.text = "SMART: 2 BONUS MOVES LEFT  |  18s LEFT";
            _activeBonusText.enableAutoSizing = true;
            _activeBonusText.fontSizeMin = 11;
            _activeBonusText.fontSizeMax = 16;
            _activeBonusText.fontSize = 15;
            _activeBonusText.fontStyle = FontStyles.Bold;
            _activeBonusText.alignment = TextAlignmentOptions.Center;
            _activeBonusText.color = Color.white;
            _activeBonusText.textWrappingMode = TextWrappingModes.NoWrap;

            _activeBonusBanner = bannerGo;
            _activeBonusBanner.SetActive(false);
        }

        private void UpdateActiveBonusBanner(bool triggerBounce = false)
        {
            if (_activeBonusBanner == null) return;

            var turn = GameManager.Instance?.TurnService;
            if (turn == null || !_isBonusStreakActive || !turn.IsTurnActive || turn.RemainingMoves <= 0)
            {
                _isBonusStreakActive = false;
                if (_activeBonusBanner.activeSelf)
                {
                    _activeBonusBanner.SetActive(false);
                }
                return;
            }

            if (!_activeBonusBanner.activeSelf)
            {
                _activeBonusBanner.SetActive(true);
                triggerBounce = true;
            }

            int sec = Mathf.CeilToInt(turn.RemainingTurnTime);
            int moves = turn.RemainingMoves;
            bool isSmart = turn.CurrentPlayer == PlayerId.Smart;

            string pName = isSmart ? "<color=#5CE1FF>SMART</color>" : "<color=#FFA742>CLEVER</color>";
            string moveWord = moves == 1 ? "FINAL BONUS MOVE!" : $"{moves} BONUS MOVES REMAINING";

            if (_activeBonusText != null)
            {
                _activeBonusText.text = $"{pName}: <b>{moveWord}</b>  |  <color=#FFD54F>{sec}s LEFT</color>";
            }

            if (_activeBonusOutline != null)
            {
                _activeBonusOutline.effectColor = isSmart
                    ? new Color(0.12f, 0.9f, 1f, 0.95f)
                    : new Color(1f, 0.6f, 0.1f, 0.95f);
            }

            if (_activeBonusPillBg != null)
            {
                _activeBonusPillBg.color = isSmart
                    ? new Color(0.12f, 0.85f, 1f, 1f)
                    : new Color(1f, 0.65f, 0.12f, 1f);
            }

            if (triggerBounce)
            {
                if (_bonusBannerPulseRoutine != null) StopCoroutine(_bonusBannerPulseRoutine);
                _bonusBannerPulseRoutine = StartCoroutine(PunchRectRoutine(_activeBonusBanner.GetComponent<RectTransform>()));
            }
        }

        private void CreateGameOverPopup(Transform parent)
        {
            _gameOverPopupGo = new GameObject("GameOverPopup_Modal", typeof(RectTransform), typeof(Image));
            _gameOverPopupGo.transform.SetParent(parent, false);
            var rect = _gameOverPopupGo.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            _gameOverPopupGo.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.88f);

            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_gameOverPopupGo.transform, false);
            var wRect = winGo.GetComponent<RectTransform>();
            wRect.sizeDelta = new Vector2(760, 520);
            wRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.10f, 0.14f, 0.22f, 0.98f);

            var outline = winGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0.85f, 1f, 0.8f);
            outline.effectDistance = new Vector2(2, -2);

            // Title
            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(winGo.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchoredPosition = new Vector2(0, 180);
            tRect.sizeDelta = new Vector2(700, 60);
            _gameOverTitleText = titleGo.GetComponent<TextMeshProUGUI>();
            _gameOverTitleText.text = "MATCH COMPLETED!";
            _gameOverTitleText.fontSize = 38;
            _gameOverTitleText.fontStyle = FontStyles.Bold;
            _gameOverTitleText.alignment = TextAlignmentOptions.Center;
            _gameOverTitleText.color = Color.white;

            // Winner Wording
            var winWordingGo = new GameObject("WinnerWording", typeof(RectTransform), typeof(TextMeshProUGUI));
            winWordingGo.transform.SetParent(winGo.transform, false);
            var wwRect = winWordingGo.GetComponent<RectTransform>();
            wwRect.anchoredPosition = new Vector2(0, 105);
            wwRect.sizeDelta = new Vector2(700, 70);
            _gameOverWinnerWording = winWordingGo.GetComponent<TextMeshProUGUI>();
            _gameOverWinnerWording.text = "SMART (PLAYER 1) WINS!";
            _gameOverWinnerWording.fontSize = 36;
            _gameOverWinnerWording.fontStyle = FontStyles.Bold;
            _gameOverWinnerWording.alignment = TextAlignmentOptions.Center;
            _gameOverWinnerWording.color = new Color(0.0f, 0.9f, 1.0f);

            // Score Banner
            var scoreGo = new GameObject("Scores", typeof(RectTransform), typeof(TextMeshProUGUI));
            scoreGo.transform.SetParent(winGo.transform, false);
            var sRect = scoreGo.GetComponent<RectTransform>();
            sRect.anchoredPosition = new Vector2(0, 20);
            sRect.sizeDelta = new Vector2(700, 60);
            _gameOverScoreText = scoreGo.GetComponent<TextMeshProUGUI>();
            _gameOverScoreText.text = "SMART: 0 PTS   |   CLEVER: 0 PTS";
            _gameOverScoreText.fontSize = 28;
            _gameOverScoreText.fontStyle = FontStyles.Bold;
            _gameOverScoreText.alignment = TextAlignmentOptions.Center;
            _gameOverScoreText.color = new Color(1f, 0.88f, 0.3f);

            // Stats Subtext
            var statsGo = new GameObject("Stats", typeof(RectTransform), typeof(TextMeshProUGUI));
            statsGo.transform.SetParent(winGo.transform, false);
            var stRect = statsGo.GetComponent<RectTransform>();
            stRect.anchoredPosition = new Vector2(0, -45);
            stRect.sizeDelta = new Vector2(700, 50);
            _gameOverStatsText = statsGo.GetComponent<TextMeshProUGUI>();
            _gameOverStatsText.text = "Squares Claimed: 0 / 25";
            _gameOverStatsText.fontSize = 22;
            _gameOverStatsText.alignment = TextAlignmentOptions.Center;
            _gameOverStatsText.color = new Color(0.7f, 0.8f, 0.9f);

            // Play Again / Rematch Button
            var playAgainGo = new GameObject("Btn_PlayAgain", typeof(RectTransform), typeof(Image), typeof(Button));
            playAgainGo.transform.SetParent(winGo.transform, false);
            var paRect = playAgainGo.GetComponent<RectTransform>();
            paRect.anchoredPosition = new Vector2(-160, -165);
            paRect.sizeDelta = new Vector2(260, 65);
            playAgainGo.GetComponent<Image>().color = new Color(0.12f, 0.75f, 0.38f);
            _gameOverPlayAgainBtn = playAgainGo.GetComponent<Button>();
            _gameOverPlayAgainBtn.onClick.AddListener(OnGameOverPlayAgainClicked);

            var paLabelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            paLabelGo.transform.SetParent(playAgainGo.transform, false);
            var palRect = paLabelGo.GetComponent<RectTransform>();
            palRect.anchorMin = Vector2.zero;
            palRect.anchorMax = Vector2.one;
            palRect.sizeDelta = Vector2.zero;
            _gameOverPlayAgainLabel = paLabelGo.GetComponent<TextMeshProUGUI>();
            _gameOverPlayAgainLabel.text = "PLAY AGAIN";
            _gameOverPlayAgainLabel.fontSize = 24;
            _gameOverPlayAgainLabel.fontStyle = FontStyles.Bold;
            _gameOverPlayAgainLabel.alignment = TextAlignmentOptions.Center;
            _gameOverPlayAgainLabel.color = Color.white;

            // Main Menu Button
            var menuGo = new GameObject("Btn_MainMenu", typeof(RectTransform), typeof(Image), typeof(Button));
            menuGo.transform.SetParent(winGo.transform, false);
            var mRect = menuGo.GetComponent<RectTransform>();
            mRect.anchoredPosition = new Vector2(160, -165);
            mRect.sizeDelta = new Vector2(260, 65);
            menuGo.GetComponent<Image>().color = new Color(0.35f, 0.42f, 0.52f);
            var mBtn = menuGo.GetComponent<Button>();
            mBtn.onClick.AddListener(OnGameOverMainMenuClicked);

            var mLabelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            mLabelGo.transform.SetParent(menuGo.transform, false);
            var mlRect = mLabelGo.GetComponent<RectTransform>();
            mlRect.anchorMin = Vector2.zero;
            mlRect.anchorMax = Vector2.one;
            mlRect.sizeDelta = Vector2.zero;
            var mlTmp = mLabelGo.GetComponent<TextMeshProUGUI>();
            mlTmp.text = "MAIN MENU";
            mlTmp.fontSize = 24;
            mlTmp.fontStyle = FontStyles.Bold;
            mlTmp.alignment = TextAlignmentOptions.Center;
            mlTmp.color = Color.white;

            _gameOverPopupGo.SetActive(false);
        }

        public void ShowGameOverModal()
        {
            // Yield to our styled Jungle-Parchment MatchGameOverModal so two Game Over popups never stack
            if (MatchGameOverModal.Instance != null)
            {
                if (_gameOverPopupGo != null) _gameOverPopupGo.SetActive(false);
                return;
            }
            if (_gameOverPopupGo == null) return;

            var gm = GameManager.Instance;
            int sScore = gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Smart) : 0;
            int cScore = gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Clever) : 0;
            var winner = gm?.Context != null ? gm.Context.GetLeadingPlayer() : null;

            if (_gameOverWinnerWording != null)
            {
                if (winner.HasValue)
                {
                    if (winner.Value == PlayerId.Smart)
                    {
                        _gameOverWinnerWording.text = "SMART (PLAYER 1) WINS!";
                        _gameOverWinnerWording.color = new Color(0.0f, 0.9f, 1.0f);
                    }
                    else
                    {
                        _gameOverWinnerWording.text = "CLEVER (PLAYER 2) WINS!";
                        _gameOverWinnerWording.color = new Color(1.0f, 0.7f, 0.0f);
                    }
                }
                else
                {
                    _gameOverWinnerWording.text = "IT'S A DRAW!";
                    _gameOverWinnerWording.color = Color.white;
                }
            }

            if (_gameOverScoreText != null)
            {
                _gameOverScoreText.text = $"SMART: {sScore} PTS   |   CLEVER: {cScore} PTS";
            }

            if (_gameOverStatsText != null && gm?.GridModel != null)
            {
                int revealed = gm.GridModel.CountTotalRevealedVertices();
                _gameOverStatsText.text = $"Squares Claimed: {revealed} / 25";
            }

            bool isOnline = gm?.NetworkSession != null && gm.NetworkSession.IsMultiplayerOnline;
            if (isOnline)
            {
                bool isHost = CleverVsSmart.Networking.ConnectionManager.Instance != null && CleverVsSmart.Networking.ConnectionManager.Instance.IsHost;
                if (!isHost)
                {
                    if (_gameOverPlayAgainBtn != null) _gameOverPlayAgainBtn.interactable = false;
                    if (_gameOverPlayAgainLabel != null) _gameOverPlayAgainLabel.text = "WAITING FOR HOST...";
                }
                else
                {
                    if (_gameOverPlayAgainBtn != null) _gameOverPlayAgainBtn.interactable = true;
                    if (_gameOverPlayAgainLabel != null) _gameOverPlayAgainLabel.text = "REMATCH";
                }
            }
            else
            {
                if (_gameOverPlayAgainBtn != null) _gameOverPlayAgainBtn.interactable = true;
                if (_gameOverPlayAgainLabel != null) _gameOverPlayAgainLabel.text = "PLAY AGAIN";
            }

            _gameOverPopupGo.SetActive(true);
        }

        public void HideGameOverModal()
        {
            if (_gameOverPopupGo != null)
            {
                _gameOverPopupGo.SetActive(false);
            }
        }

        private void OnGameOverPlayAgainClicked()
        {
            HideGameOverModal();

            CleverVsSmart.Containers.SecureServices.Shop.AdManager.TryShowPostMatchAd(() =>
            {
                if (GameManager.Instance != null)
                {
                    bool isOnline = GameManager.Instance.NetworkSession != null && GameManager.Instance.NetworkSession.IsMultiplayerOnline;
                    if (isOnline)
                    {
                        if (CleverVsSmart.Networking.ConnectionManager.Instance != null && CleverVsSmart.Networking.ConnectionManager.Instance.IsHost)
                        {
                            int newSeed = UnityEngine.Random.Range(10000, 999999);
                            CleverVsSmart.Networking.NetworkMatchController.Instance?.TriggerRematch(newSeed);
                        }
                    }
                    else
                    {
                        GameManager.Instance.StartNewMatch();
                    }
                }
            });
        }

        private void OnGameOverMainMenuClicked()
        {
            CleverVsSmart.Containers.SecureServices.Shop.AdManager.TryShowPostMatchAd(() =>
            {
                if (CleverVsSmart.Networking.ConnectionManager.Instance != null) CleverVsSmart.Networking.ConnectionManager.Instance.Disconnect();
                if (CleverVsSmart.Networking.LobbyManager.Instance != null) CleverVsSmart.Networking.LobbyManager.Instance.LeaveOrDeleteLobby();
                SceneManager.LoadScene("HomeSceen");
            });
        }

        #endregion
    }
}
