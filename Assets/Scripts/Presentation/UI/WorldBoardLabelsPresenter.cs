using CleverVsSmart.Core.Enums;
using CleverVsSmart.Model;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Binds live scores, player titles, and remaining token counts directly onto the
    /// world-space scene sprites (Smart Plaque, Clever Plaque, and the 4 token radar icons).
    /// </summary>
    public class WorldBoardLabelsPresenter : MonoBehaviour
    {
        public static WorldBoardLabelsPresenter Instance { get; private set; }

        private TextMeshPro _smartScoreText;
        private TextMeshPro _cleverScoreText;
        private TextMeshPro _smartTurnIndicator;
        private TextMeshPro _cleverTurnIndicator;

        private TextMeshPro _coinCountText;
        private TextMeshPro _gemCountText;
        private TextMeshPro _starCountText;
        private TextMeshPro _trapCountText;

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
                if (FindFirstObjectByType<WorldBoardLabelsPresenter>() == null)
                {
                    var go = new GameObject("[WorldBoardLabelsPresenter]");
                    go.AddComponent<WorldBoardLabelsPresenter>();
                }
            }
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            SetupWorldLabels();
        }

        private void Start()
        {
            SubscribeEvents();
            RefreshAll();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            if (Instance == this) Instance = null;
        }

        private void SubscribeEvents()
        {
            if (GameManager.Instance == null) return;

            if (GameManager.Instance.ScoreService != null)
            {
                GameManager.Instance.ScoreService.OnScoreChanged += HandleScoreChanged;
            }

            if (GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.OnTurnStarted += HandleTurnStarted;
            }

            if (GameManager.Instance.GridModel != null)
            {
                GameManager.Instance.GridModel.OnVertexStateChanged += HandleVertexStateChanged;
            }
        }

        private void UnsubscribeEvents()
        {
            if (GameManager.Instance == null) return;

            if (GameManager.Instance.ScoreService != null)
            {
                GameManager.Instance.ScoreService.OnScoreChanged -= HandleScoreChanged;
            }

            if (GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.OnTurnStarted -= HandleTurnStarted;
            }

            if (GameManager.Instance.GridModel != null)
            {
                GameManager.Instance.GridModel.OnVertexStateChanged -= HandleVertexStateChanged;
            }
        }

        private void SetupWorldLabels()
        {
            // Yield completely when the custom Jungle HUD artwork is present
            // (InGameMatchHUD handles all scores, timers, and turn banners on the custom shields & wooden bars)
            if (GameObject.Find("Glossy Cartoon Game HUD Sprite Atlas_3") != null)
            {
                return;
            }

            // 1. Smart Plaque (Main_game_screnn_elements_4 on left)
            var smartPlaque = GameObject.Find("Main_game_screnn_elements_4");
            if (smartPlaque != null)
            {
                CreatePlaqueLabel(smartPlaque.transform, "SMART", isSmart: true, out _smartScoreText, out _smartTurnIndicator);
            }

            // 2. Clever Plaque (Main_game_screnn_elements_5 on right)
            var cleverPlaque = GameObject.Find("Main_game_screnn_elements_5");
            if (cleverPlaque != null)
            {
                CreatePlaqueLabel(cleverPlaque.transform, "CLEVER", isSmart: false, out _cleverScoreText, out _cleverTurnIndicator);
            }

            // 3. Radar Icons above board
            var coinIcon = GameObject.Find("Main_game_screnn_elements_8");
            if (coinIcon != null) _coinCountText = CreateIconCountLabel(coinIcon.transform, new Color(1f, 0.88f, 0.2f));

            var gemIcon = GameObject.Find("Main_game_screnn_elements_9");
            if (gemIcon != null) _gemCountText = CreateIconCountLabel(gemIcon.transform, new Color(0.2f, 0.9f, 1f));

            var starIcon = GameObject.Find("Main_game_screnn_elements_10");
            if (starIcon != null) _starCountText = CreateIconCountLabel(starIcon.transform, new Color(1f, 0.6f, 1f));

            var trapIcon = GameObject.Find("Main_game_screnn_elements_11");
            if (trapIcon != null) _trapCountText = CreateIconCountLabel(trapIcon.transform, new Color(1f, 0.35f, 0.3f));
        }

        private void CreatePlaqueLabel(Transform plaque, string playerName, bool isSmart, out TextMeshPro scoreTmp, out TextMeshPro turnTmp)
        {
            // Title Header (on colored ribbon)
            var titleGo = new GameObject("Plaque_Title");
            titleGo.transform.SetParent(plaque, false);
            titleGo.transform.localPosition = new Vector3(0f, 0.65f, -0.05f);

            var titleTmp = titleGo.AddComponent<TextMeshPro>();
            titleTmp.text = playerName;
            titleTmp.fontSize = 3.6f;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.color = isSmart ? new Color(0.85f, 0.95f, 1f) : new Color(1f, 0.9f, 0.85f);
            var titleMr = titleGo.GetComponent<MeshRenderer>();
            if (titleMr != null) titleMr.sortingOrder = 10;

            // Score Number (centered in wooden frame)
            var scoreGo = new GameObject("Plaque_Score");
            scoreGo.transform.SetParent(plaque, false);
            scoreGo.transform.localPosition = new Vector3(0f, -0.15f, -0.05f);

            scoreTmp = scoreGo.AddComponent<TextMeshPro>();
            scoreTmp.text = "0";
            scoreTmp.fontSize = 7f;
            scoreTmp.fontStyle = FontStyles.Bold;
            scoreTmp.alignment = TextAlignmentOptions.Center;
            scoreTmp.color = Color.white;
            var scoreMr = scoreGo.GetComponent<MeshRenderer>();
            if (scoreMr != null) scoreMr.sortingOrder = 10;

            // Turn Indicator (bottom ribbon)
            var turnGo = new GameObject("Plaque_TurnBadge");
            turnGo.transform.SetParent(plaque, false);
            turnGo.transform.localPosition = new Vector3(0f, -0.85f, -0.05f);

            turnTmp = turnGo.AddComponent<TextMeshPro>();
            turnTmp.text = isSmart ? "YOUR TURN" : "";
            turnTmp.fontSize = 2.4f;
            turnTmp.fontStyle = FontStyles.Bold;
            turnTmp.alignment = TextAlignmentOptions.Center;
            turnTmp.color = isSmart ? new Color(0.2f, 1f, 0.5f) : new Color(1f, 0.7f, 0.2f);
            var turnMr = turnGo.GetComponent<MeshRenderer>();
            if (turnMr != null) turnMr.sortingOrder = 10;
        }

        private TextMeshPro CreateIconCountLabel(Transform icon, Color color)
        {
            var labelGo = new GameObject("CountLabel");
            labelGo.transform.SetParent(icon, false);
            labelGo.transform.localPosition = new Vector3(0f, -0.52f, -0.05f);

            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = "x0";
            tmp.fontSize = 3.0f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            var mr = labelGo.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 10;

            return tmp;
        }

        public void RefreshAll()
        {
            if (GameManager.Instance == null) return;

            if (GameManager.Instance.ScoreService != null)
            {
                if (_smartScoreText != null) _smartScoreText.text = GameManager.Instance.ScoreService.GetScore(PlayerId.Smart).ToString();
                if (_cleverScoreText != null) _cleverScoreText.text = GameManager.Instance.ScoreService.GetScore(PlayerId.Clever).ToString();
            }

            if (GameManager.Instance.TurnService != null)
            {
                HandleTurnStarted(GameManager.Instance.TurnService.CurrentPlayer);
            }

            RefreshRadar();
        }

        private void HandleScoreChanged(PlayerId player, int newScore, int delta)
        {
            if (player == PlayerId.Smart)
            {
                if (_smartScoreText != null) _smartScoreText.text = newScore.ToString();
            }
            else
            {
                if (_cleverScoreText != null) _cleverScoreText.text = newScore.ToString();
            }
            RefreshRadar();
        }

        private void HandleTurnStarted(PlayerId player)
        {
            bool isSmart = player == PlayerId.Smart;
            if (_smartTurnIndicator != null) _smartTurnIndicator.text = isSmart ? "ACTIVE" : "";
            if (_cleverTurnIndicator != null) _cleverTurnIndicator.text = !isSmart ? "ACTIVE" : "";
        }

        private void HandleVertexStateChanged(int u, int v, TokenType token, VertexState state, int delta)
        {
            RefreshRadar();
        }

        private void RefreshRadar()
        {
            if (GameManager.Instance == null || GameManager.Instance.GridModel == null) return;
            var grid = GameManager.Instance.GridModel;

            int coins = grid.CountRemainingHiddenTokens(TokenType.PlusOne);
            int gems = grid.CountRemainingHiddenTokens(TokenType.PlusTwo);
            int stars = grid.CountRemainingHiddenTokens(TokenType.DoubleBonus);
            int traps = grid.CountRemainingHiddenTokens(TokenType.SkullTrap);

            if (_coinCountText != null) _coinCountText.text = $"x{coins}";
            if (_gemCountText != null) _gemCountText.text = $"x{gems}";
            if (_starCountText != null) _starCountText.text = $"x{stars}";
            if (_trapCountText != null) _trapCountText.text = $"x{traps}";
        }
    }
}
