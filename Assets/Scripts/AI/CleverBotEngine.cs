using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;
using CleverVsSmart.Model;
using CleverVsSmart.Presentation;
using CleverVsSmart.Services;

namespace CleverVsSmart.AI
{
    /// <summary>
    /// High-performance Human-Like AI Bot for Clever vs Smart.
    /// Operates as Player 2 (Clever) during single-player "Ghost Online" matches.
    /// Simulates human thinking delays, touch cursor navigation, tactical decision-making,
    /// trap avoidance, and subtle ping fluctuations so players genuinely believe they are playing a live opponent.
    /// </summary>
    public class CleverBotEngine : MonoBehaviour
    {
        public static CleverBotEngine Instance { get; private set; }

        public static bool IsBotMatch { get; set; } = false;
        public static BotPersona CurrentPersona { get; set; }

        private Coroutine _botTurnCoroutine;
        private Coroutine _pingJitterCoroutine;
        private GameObject _opponentHudCardGo;
        private TextMeshProUGUI _opponentHudNameText;
        private bool _isSubscribedToTurnService = false;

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
            if (scene.name == "HomeSceen" || scene.name == "Online_Sceen" || scene.name == "OnlineScene")
            {
                // Clear bot match flag when returning to menus so Pass & Play / Custom Rooms never inherit Bot mode
                IsBotMatch = false;
                return;
            }

            if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
            {
                if (IsBotMatch)
                {
                    // Guarantee GameManager runs in local authoritative mode so bot moves are never blocked by Online adapter
                    GameManager.IsOnlineMatch = false;
                    if (FindFirstObjectByType<CleverBotEngine>() == null)
                    {
                        var go = new GameObject("[CleverBotEngine]");
                        go.AddComponent<CleverBotEngine>();
                        Debug.Log("<color=#00FF88><b>[CleverBotEngine] Initialized for Ghost Online Match against " +
                                  (CurrentPersona?.DisplayName ?? "Player 2") + "</b></color>");
                    }
                }
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
                return;
            }
        }

        private void Start()
        {
            if (!IsBotMatch) return;

            GameManager.IsOnlineMatch = false;

            if (CurrentPersona == null)
            {
                CurrentPersona = BotPersonaDatabase.GenerateRandomPersona();
            }

            SetupOpponentHUD();
            TrySubscribeToTurnService();

            _pingJitterCoroutine = StartCoroutine(PingJitterRoutine());
        }

        private void Update()
        {
            if (!IsBotMatch) return;

            TrySubscribeToTurnService();

            // Watchdog: if it is Clever's turn with moves remaining and no coroutine is running, launch it!
            var gm = GameManager.Instance;
            if (gm != null && gm.TurnService != null &&
                !(gm.StateMachine?.CurrentState is CleverVsSmart.Core.StateMachine.MatchOverState) &&
                gm.TurnService.IsTurnActive &&
                gm.TurnService.CurrentPlayer == PlayerId.Clever &&
                gm.TurnService.HasMovesRemaining &&
                _botTurnCoroutine == null)
            {
                _botTurnCoroutine = StartCoroutine(ExecuteBotTurnRoutine());
            }
        }

        private void TrySubscribeToTurnService()
        {
            if (_isSubscribedToTurnService) return;
            if (GameManager.Instance != null && GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.OnTurnStarted -= HandleTurnStarted;
                GameManager.Instance.TurnService.OnTurnStarted += HandleTurnStarted;
                GameManager.Instance.TurnService.OnTurnEnded -= HandleTurnEnded;
                GameManager.Instance.TurnService.OnTurnEnded += HandleTurnEnded;
                _isSubscribedToTurnService = true;

                // If starting player happens to be Clever (Player 2), trigger immediately
                if (GameManager.Instance.TurnService.CurrentPlayer == PlayerId.Clever && _botTurnCoroutine == null)
                {
                    HandleTurnStarted(PlayerId.Clever);
                }
            }
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null && GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.OnTurnStarted -= HandleTurnStarted;
                GameManager.Instance.TurnService.OnTurnEnded -= HandleTurnEnded;
            }

            if (_botTurnCoroutine != null) StopCoroutine(_botTurnCoroutine);
            if (_pingJitterCoroutine != null) StopCoroutine(_pingJitterCoroutine);
            if (_opponentHudCardGo != null)
            {
                Destroy(_opponentHudCardGo);
                _opponentHudCardGo = null;
            }
            if (Instance == this) Instance = null;
        }

        #region HUD Masking (Real Player Illusion)

        private void SetupOpponentHUD()
        {
            try
            {
                if (CurrentPersona == null) return;

                // Create a dedicated scene-scoped overlay Canvas owned by CleverBotEngine
                // so it NEVER attaches to a DontDestroyOnLoad canvas or leaks into HomeSceen!
                var hudCanvasGo = new GameObject("Bot_Opponent_HUD_Canvas", typeof(RectTransform));
                hudCanvasGo.transform.SetParent(transform, false);
                var c = hudCanvasGo.AddComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 60;
                var scaler = hudCanvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
                scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 1f;
                _opponentHudCardGo = hudCanvasGo;

                var hudGo = new GameObject("Bot_Opponent_Card", typeof(RectTransform));
                hudGo.transform.SetParent(hudCanvasGo.transform, false);
                var rt = hudGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(-145f, -94f);
                rt.sizeDelta = new Vector2(300, 34);

                var nameGo = new GameObject("NameText", typeof(RectTransform), typeof(TextMeshProUGUI));
                nameGo.transform.SetParent(hudGo.transform, false);
                var nrt = nameGo.GetComponent<RectTransform>();
                nrt.anchorMin = Vector2.zero;
                nrt.anchorMax = Vector2.one;
                nrt.sizeDelta = Vector2.zero;

                _opponentHudNameText = nameGo.GetComponent<TextMeshProUGUI>();
                _opponentHudNameText.fontSize = 18;
                _opponentHudNameText.fontStyle = FontStyles.Bold;
                _opponentHudNameText.alignment = TextAlignmentOptions.Right;
                _opponentHudNameText.color = new Color(1f, 0.85f, 0.30f);
                _opponentHudNameText.raycastTarget = false;
                _opponentHudNameText.text = $"{CurrentPersona.DisplayName}  |  <color=#2ECC71>{CurrentPersona.BasePingMs}ms</color>";
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CleverBotEngine] Non-fatal SetupOpponentHUD note: {ex.Message}");
            }
        }

        private IEnumerator PingJitterRoutine()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(1.2f, 2.5f));
                if (_opponentHudNameText != null && CurrentPersona != null)
                {
                    int jitter = UnityEngine.Random.Range(-3, 4);
                    int dynamicPing = Mathf.Clamp(CurrentPersona.BasePingMs + jitter, 28, 98);
                    _opponentHudNameText.text = $"{CurrentPersona.DisplayName}  |  <color=#2ECC71>{dynamicPing}ms</color>";
                }
            }
        }

        #endregion

        #region Turn Handling & Simulated Intelligence

        private void HandleTurnStarted(PlayerId activePlayer)
        {
            if (!IsBotMatch) return;

            if (activePlayer == PlayerId.Clever)
            {
                if (_botTurnCoroutine != null) StopCoroutine(_botTurnCoroutine);
                _botTurnCoroutine = StartCoroutine(ExecuteBotTurnRoutine());
            }
        }

        private void HandleTurnEnded(PlayerId endedPlayer)
        {
            if (_botTurnCoroutine != null)
            {
                StopCoroutine(_botTurnCoroutine);
                _botTurnCoroutine = null;
            }

            // Remove visual opponent highlight when turn ends
            if (GameManager.Instance != null && GameManager.Instance.BoardGridView != null)
            {
                GameManager.Instance.BoardGridView.SetOpponentSelectedTile(-1, -1, PlayerId.Clever);
            }
        }

        private IEnumerator ExecuteBotTurnRoutine()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.GridModel == null)
            {
                _botTurnCoroutine = null;
                yield break;
            }

            int moveIndexInTurn = 0;

            // Loop handles both the normal move AND any Bonus Moves (+1/+2) uncovered during the bot's turn!
            while (gm != null && gm.TurnService != null &&
                   !(gm.StateMachine?.CurrentState is CleverVsSmart.Core.StateMachine.MatchOverState) &&
                   gm.TurnService.IsTurnActive &&
                   gm.TurnService.CurrentPlayer == PlayerId.Clever &&
                   gm.TurnService.HasMovesRemaining)
            {
                // 1. Human Thinking Delay (slightly quicker on follow-up bonus moves)
                float thinkingDelay = (moveIndexInTurn == 0)
                    ? UnityEngine.Random.Range(1.4f, 2.8f)
                    : UnityEngine.Random.Range(0.9f, 1.6f);
                yield return new WaitForSeconds(thinkingDelay);

                // Wait if any tile is still rotating or move cooldown is finishing
                float waitSafety = 2.0f;
                while (gm.BoardGridView != null && gm.BoardGridView.IsAnyTileAnimating() && waitSafety > 0f)
                {
                    waitSafety -= Time.deltaTime;
                    yield return null;
                }

                // Re-verify match still active and still Clever's turn with moves left
                if (gm.TurnService == null || !gm.TurnService.IsTurnActive ||
                    gm.TurnService.CurrentPlayer != PlayerId.Clever || !gm.TurnService.HasMovesRemaining)
                {
                    break;
                }

                // 2. Tactical Move Decision
                var bestMove = CalculateBestMove(gm);

                // 3. Simulated Human Finger Browsing / Touch Intent (on first move of turn)
                if (moveIndexInTurn == 0 && UnityEngine.Random.value < 0.35f)
                {
                    int dummyX = Mathf.Clamp(bestMove.X + UnityEngine.Random.Range(-1, 2), 0, 5);
                    int dummyY = Mathf.Clamp(bestMove.Y + UnityEngine.Random.Range(-1, 2), 0, 5);
                    if (gm.BoardGridView != null)
                    {
                        gm.BoardGridView.SetOpponentSelectedTile(dummyX, dummyY, PlayerId.Clever);
                    }
                    yield return new WaitForSeconds(UnityEngine.Random.Range(0.4f, 0.7f));
                }

                // Move cursor to chosen target tile cleanly (updates SelectedTile + orange highlight)
                if (gm.BoardGridView != null)
                {
                    gm.BoardGridView.SelectRemoteTile(bestMove.X, bestMove.Y, PlayerId.Clever);
                }

                // Short human reaction pause before tapping rotation button
                yield return new WaitForSeconds(UnityEngine.Random.Range(0.25f, 0.45f));

                // 4. Authoritative Move Execution
                Debug.Log($"<color=#00FFFF>[CleverBotEngine] {CurrentPersona?.DisplayName ?? "Bot"} executing {bestMove.Direction} on ({bestMove.X}, {bestMove.Y}) [Tactical Score: {bestMove.Score}]</color>");
                gm.ExecuteTileRotationForPlayer(PlayerId.Clever, bestMove.Direction);
                moveIndexInTurn++;

                // Wait for rotation animation + GameManager move cooldown (0.35s) before checking for bonus moves
                yield return new WaitForSeconds(0.75f);
            }

            // Clear visual highlight after turn completes
            if (gm != null && gm.BoardGridView != null)
            {
                gm.BoardGridView.ClearOpponentSelection();
            }

            _botTurnCoroutine = null;
        }

        private struct CandidateMove
        {
            public int X;
            public int Y;
            public RotationDirection Direction;
            public float Score;
        }

        private CandidateMove CalculateBestMove(GameManager gm)
        {
            var grid = gm.GridModel;
            var evaluator = gm.Evaluator ?? new SquareLoopEvaluator();
            var context = gm.Context;

            var candidates = new List<CandidateMove>();

            // 12% Blunder Factor (Natural human imperfection)
            bool makeBlunder = UnityEngine.Random.value < 0.12f;

            for (int x = 0; x < 6; x++)
            {
                for (int y = 0; y < 6; y++)
                {
                    // Check Anti-Deadlock Freeze: Skip tile locked by Player 1 (Smart)
                    if (context != null && context.LockedTile.HasValue &&
                        context.LockedTile.Value.x == x && context.LockedTile.Value.y == y &&
                        context.LockedByPlayer.HasValue && context.LockedByPlayer.Value == PlayerId.Smart)
                    {
                        continue;
                    }

                    var tile = grid.GetTile(x, y) as TilePieceModel;
                    if (tile == null) continue;

                    foreach (RotationDirection dir in new[] { RotationDirection.Clockwise, RotationDirection.CounterClockwise })
                    {
                        float score = 0f;

                        // Simulate rotation
                        tile.Rotate(dir);

                        // Check 4 adjacent vertices around tile (x, y)
                        // In an internal 5x5 grid, tile (x, y) touches vertices:
                        // (x-1, y-1), (x, y-1), (x-1, y), (x, y)
                        int[] uCoords = { x - 1, x, x - 1, x };
                        int[] vCoords = { y - 1, y - 1, y, y };

                        for (int i = 0; i < 4; i++)
                        {
                            int u = uCoords[i];
                            int v = vCoords[i];

                            if (u < 0 || u >= 5 || v < 0 || v >= 5) continue;

                            var vertex = grid.GetVertex(u, v);
                            if (vertex == null) continue;

                            bool isSquare = evaluator.EvaluateVertexSquare(grid, u, v);

                            if (isSquare)
                            {
                                if (vertex.State == VertexState.Hidden)
                                {
                                    if (vertex.CurrentToken == TokenType.DoubleBonus || vertex.CurrentToken == TokenType.PlusTwo)
                                    {
                                        score += 150f; // High-value target!
                                    }
                                    else if (vertex.CurrentToken == TokenType.PlusOne)
                                    {
                                        score += 70f;  // Standard reward!
                                    }
                                    else if (vertex.CurrentToken == TokenType.SkullTrap)
                                    {
                                        score -= 280f; // Avoid deadly trap!
                                    }
                                }
                                else if (vertex.State == VertexState.Revealed || vertex.State == VertexState.UsedHazard)
                                {
                                    score -= 200f; // Avoid -1 used hazard trap!
                                }
                            }
                            else
                            {
                                // Check connection report
                                var report = evaluator.EvaluateVertexConnection(grid, u, v);
                                if (report.ConnectedCount == 3)
                                {
                                    score += 20f; // Set up square for future turn
                                }
                            }
                        }

                        // Revert rotation to restore clean board state
                        RotationDirection revertDir = dir == RotationDirection.Clockwise
                            ? RotationDirection.CounterClockwise
                            : RotationDirection.Clockwise;
                        tile.Rotate(revertDir);

                        // Slight preference for central tiles over corners
                        float centerBonus = 5f - (Mathf.Abs(x - 2.5f) + Mathf.Abs(y - 2.5f));
                        score += centerBonus;

                        candidates.Add(new CandidateMove { X = x, Y = y, Direction = dir, Score = score });
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return new CandidateMove { X = 2, Y = 2, Direction = RotationDirection.Clockwise, Score = 0f };
            }

            // Sort descending by tactical score
            candidates.Sort((a, b) => b.Score.CompareTo(a.Score));

            if (makeBlunder && candidates.Count > 3)
            {
                // Pick a safe move among ranks 2 to 4 instead of top 1
                int blunderIdx = UnityEngine.Random.Range(1, Mathf.Min(4, candidates.Count));
                if (candidates[blunderIdx].Score >= -50f)
                {
                    return candidates[blunderIdx];
                }
            }

            return candidates[0];
        }

        #endregion
    }
}
