using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Leaderboard
{
    /// <summary>
    /// Populates your hand-designed Daily Leaderboard ScrollView with Top 10 live players
    /// (plus your own standing) by cloning your reusable LeaderboardRowView template.
    /// </summary>
    public class CustomLeaderboardView : MonoBehaviour
    {
        [Header("Template & Scroll Content")]
        [SerializeField] private LeaderboardRowView rowTemplate;
        [SerializeField] private RectTransform scrollContent;
        [SerializeField] private TMP_Text resetTimerText;

        [Header("Row Spacing (Adjust live in Inspector!)")]
        [Tooltip("Negative values tighten out transparent top/bottom padding on the blue pill sprite.")]
        [SerializeField] private float rowSpacing = -2.2f;

        private readonly List<GameObject> _spawnedRows = new List<GameObject>();
        private ScrollRect _scrollRect;
        private float _timerTick = 0f;

        public void SetReferences(LeaderboardRowView template, RectTransform content, TMP_Text timerText = null)
        {
            rowTemplate = template;
            scrollContent = content;
            resetTimerText = timerText;
        }

        private void Awake()
        {
            // Keep the template row hidden at runtime so only cloned live rows appear
            if (rowTemplate != null && rowTemplate.gameObject.scene.IsValid())
            {
                rowTemplate.gameObject.SetActive(false);
            }
            ConfigureSmoothScrollingAndTightLayout();
        }

        private void ConfigureSmoothScrollingAndTightLayout()
        {
            if (scrollContent == null) return;

            // 1. Tighten vertical spacing (negative value removes built-in transparent padding on the blue pill sprite)
            var vlg = scrollContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.spacing = rowSpacing;
                vlg.padding = new RectOffset(0, 0, 0, 2);
            }

            // 2. Tune ScrollRect for buttery-smooth mobile momentum & mouse-wheel scrolling
            _scrollRect = scrollContent.GetComponentInParent<ScrollRect>();
            if (_scrollRect != null)
            {
                _scrollRect.horizontal = false;
                _scrollRect.vertical = true;
                _scrollRect.inertia = true;
                _scrollRect.decelerationRate = 0.03f; // Silky mobile glide instead of abrupt stop
                _scrollRect.elasticity = 0.08f;
                _scrollRect.scrollSensitivity = 6f;   // Smooth calibrated speed for local scale

                // Keep viewport cleanly inside the dark brown wooden inner frame so rows never spill over the bottom orange wood
                var vpRect = _scrollRect.viewport ?? _scrollRect.GetComponent<RectTransform>();
                if (vpRect != null && vpRect.sizeDelta.y > 41f)
                {
                    vpRect.sizeDelta = new Vector2(vpRect.sizeDelta.x, 38.5f);
                }
            }
        }

        private void OnEnable()
        {
            EnsureLeaderboardManagerExists();

            if (DailyLeaderboardManager.Instance != null)
            {
                DailyLeaderboardManager.Instance.OnLeaderboardRefreshed -= HandleLeaderboardRefreshed;
                DailyLeaderboardManager.Instance.OnLeaderboardRefreshed += HandleLeaderboardRefreshed;

                // Show cached data immediately while cloud fetch refreshes
                if (DailyLeaderboardManager.Instance.CachedTop10 != null && DailyLeaderboardManager.Instance.CachedTop10.Count > 0)
                {
                    RenderEntries(DailyLeaderboardManager.Instance.CachedTop10, DailyLeaderboardManager.Instance.CurrentPlayerEntry);
                }

                _ = DailyLeaderboardManager.Instance.FetchDailyLeaderboardAsync();
            }
            else
            {
                RenderFallbackPreview();
            }

            UpdateResetTimerText();
        }

        private void OnDisable()
        {
            if (DailyLeaderboardManager.Instance != null)
            {
                DailyLeaderboardManager.Instance.OnLeaderboardRefreshed -= HandleLeaderboardRefreshed;
            }
        }

        private void Update()
        {
            _timerTick += Time.unscaledDeltaTime;
            if (_timerTick >= 1f)
            {
                _timerTick = 0f;
                UpdateResetTimerText();
            }
        }

        private void UpdateResetTimerText()
        {
            if (resetTimerText != null && DailyLeaderboardManager.Instance != null)
            {
                resetTimerText.text = $"RESETS IN: {DailyLeaderboardManager.Instance.GetFormattedTimeUntilReset()}";
            }
        }

        private void EnsureLeaderboardManagerExists()
        {
            if (DailyLeaderboardManager.Instance == null)
            {
                var go = new GameObject("[DailyLeaderboardManager]");
                go.AddComponent<DailyLeaderboardManager>();
            }
        }

        private void HandleLeaderboardRefreshed(List<LeaderboardEntryModel> top10, LeaderboardEntryModel currentPlayer)
        {
            RenderEntries(top10, currentPlayer);
        }

        public void RenderEntries(List<LeaderboardEntryModel> top10, LeaderboardEntryModel currentPlayer)
        {
            if (rowTemplate == null || scrollContent == null) return;

            ClearSpawnedRows();

            int count = (top10 != null) ? Mathf.Min(10, top10.Count) : 0;
            bool localAlreadyShown = false;

            for (int i = 0; i < count; i++)
            {
                var entry = top10[i];
                if (entry.IsCurrentPlayer) localAlreadyShown = true;
                SpawnRow(entry);
            }

            // If no entries exist yet today, show the current player's entry so the board is never blank
            if (count == 0 && currentPlayer != null)
            {
                SpawnRow(currentPlayer);
                localAlreadyShown = true;
            }
            else if (!localAlreadyShown && currentPlayer != null)
            {
                // Append local player's standing at the bottom of the scroll list
                SpawnRow(currentPlayer);
            }

            // Force immediate layout rebuild & snap cleanly to Top (#1)
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollContent);
            if (_scrollRect != null)
            {
                _scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private void RenderFallbackPreview()
        {
            var local = new LeaderboardEntryModel(1, "local", "You", 0, 500, isCurrentPlayer: true);
            RenderEntries(new List<LeaderboardEntryModel> { local }, local);
        }

        private void SpawnRow(LeaderboardEntryModel entry)
        {
            var rowGo = Instantiate(rowTemplate.gameObject, scrollContent, false);
            rowGo.name = $"Row_Rank{entry.Rank}_{entry.DisplayName}";
            rowGo.SetActive(true);

            var rowView = rowGo.GetComponent<LeaderboardRowView>();
            if (rowView != null)
            {
                rowView.Bind(entry);
            }
            _spawnedRows.Add(rowGo);
        }

        private void ClearSpawnedRows()
        {
            for (int i = 0; i < _spawnedRows.Count; i++)
            {
                if (_spawnedRows[i] != null) Destroy(_spawnedRows[i]);
            }
            _spawnedRows.Clear();
        }
    }
}
