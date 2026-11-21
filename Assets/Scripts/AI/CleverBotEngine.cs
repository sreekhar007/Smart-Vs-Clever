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
        private TextMeshProUGUI _opponentHudNameText;
        private TextMeshProUGUI _opponentPingText;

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
                if (IsBotMatch)
                {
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

            if (CurrentPersona == null)
            {
                CurrentPersona = BotPersonaDatabase.GenerateRandomPersona();
            }

            SetupOpponentHUD();

            if (GameManager.Instance != null && GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.OnTurnStarted += HandleTurnStarted;
                GameManager.Instance.TurnService.OnTurnEnded += HandleTurnEnded;

                // If starting player happens to be Clever (Player 2), trigger immediately
                if (GameManager.Instance.TurnService.CurrentPlayer == PlayerId.Clever)
                {
                    HandleTurnStarted(PlayerId.Clever);
                }
            }

            _pingJitterCoroutine = StartCoroutine(PingJitterRoutine());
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
        }

        #region HUD Masking (Real Player Illusion)

        private void SetupOpponentHUD()
        {
            try
            {
                // Auto-create sleek opponent name & ping badge on Player 2 (Clever) side
                var canvas = FindFirstObjectByType<Canvas>();
                if (canvas != null && CurrentPersona != null)
                {
                    var hudGo = new GameObject("Bot_Opponent_Card", typeof(RectTransform));
                    hudGo.transform.SetParent(canvas.transform, false);
                    var rt = hudGo.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(1f, 1f);
                    rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = new Vector2(-25f, -20f);
                    rt.sizeDelta = new Vector2(360, 50);

                    var nameGo = new GameObject("NameText", typeof(RectTransform), typeof(TextMeshProUGUI));
                    nameGo.transform.SetParent(hudGo.transform, false);
                    var nrt = nameGo.GetComponent<RectTransform>();
                    nrt.anchorMin = Vector2.zero;
                    nrt.anchorMax = Vector2.one;
                    nrt.sizeDelta = Vector2.zero;

                    _opponentHudNameText = nameGo.GetComponent<TextMeshProUGUI>();
                    _opponentHudNameText.fontSize = 20;
                    _opponentHudNameText.fontStyle = FontStyles.Bold;
                    _opponentHudNameText.alignment = TextAlignmentOptions.Right;
                    _opponentHudNameText.color = new Color(1f, 0.78f, 0.25f);
                    _opponentHudNameText.text = $"{CurrentPersona.DisplayName} {CurrentPersona.CountryFlag} <color=#2ECC71>● {CurrentPersona.BasePingMs}ms</color>";
                }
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
                    _opponentHudNameText.text = $"{CurrentPersona.DisplayName} {CurrentPersona.CountryFlag} <color=#2ECC71>● {dynamicPing}ms</color>";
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
            if (gm == null || gm.GridModel == null) yield break;

            // 1. Human Thinking Delay (1.8s - 3.8s)
            float thinkingDelay = UnityEngine.Random.Range(1.8f, 3.8f);
            yield return new WaitForSeconds(thinkingDelay);

            // Double check match still active and still Clever's turn
            if (gm.TurnService == null || !gm.TurnService.IsTurnActive || gm.TurnService.CurrentPlayer != PlayerId.Clever)
            {
                yield break;
            }

            // 2. Tactical Move Decision
            var bestMove = CalculateBestMove(gm);

            // 3. Simulated Human Finger Browsing / Touch Intent
            // 40% chance the bot hesitates on a nearby tile first before picking final target
            if (UnityEngine.Random.value < 0.40f)
            {
                int dummyX = Mathf.Clamp(bestMove.X + UnityEngine.Random.Range(-1, 2), 0, 5);
                int dummyY = Mathf.Clamp(bestMove.Y + UnityEngine.Random.Range(-1, 2), 0, 5);
                if (gm.BoardGridView != null)
                {
                    gm.BoardGridView.SetOpponentSelectedTile(dummyX, dummyY, PlayerId.Clever);
                }
                yield return new WaitForSeconds(UnityEngine.Random.Range(0.5f, 0.8f));
            }

            // Move cursor to chosen target tile
            if (gm.BoardGridView != null)
            {
                gm.BoardGridView.SetOpponentSelectedTile(bestMove.X, bestMove.Y, PlayerId.Clever);
                gm.BoardGridView.SelectTile(bestMove.X, bestMove.Y);
            }

            // Short human reaction pause before tapping rotation button
            yield return new WaitForSeconds(UnityEngine.Random.Range(0.25f, 0.45f));

            // 4. Authoritative Move Execution
            Debug.Log($"<color=#00FFFF>[CleverBotEngine] {CurrentPersona?.DisplayName ?? "Bot"} executing {bestMove.Direction} on ({bestMove.X}, {bestMove.Y}) [Tactical Score: {bestMove.Score}]</color>");
            gm.ExecuteTileRotationForPlayer(PlayerId.Clever, bestMove.Direction);

            // Clear visual highlight after move completes
            yield return new WaitForSeconds(0.5f);
            if (gm.BoardGridView != null)
            {
                gm.BoardGridView.SetOpponentSelectedTile(-1, -1, PlayerId.Clever);
            }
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
