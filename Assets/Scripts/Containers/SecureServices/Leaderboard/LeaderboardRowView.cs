using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Leaderboard
{
    /// <summary>
    /// Reusable row template component attached to your blue "leadeboard prefab" bar.
    /// Maps live player data cleanly into the 4 columns: RANK | PLAYER | WINS | DAILY PRIZE (COINS).
    /// </summary>
    public class LeaderboardRowView : MonoBehaviour
    {
        [Header("Column Text References (Auto-wired by LeaderboardTemplateBuilder)")]
        [SerializeField] private TMP_Text rankText;
        [SerializeField] private TMP_Text playerNameText;
        [SerializeField] private TMP_Text winsText;
        [SerializeField] private TMP_Text coinsPrizeText;
        [SerializeField] private Image rowBackground;

        private bool _isSupporterRow = false;

        private void Update()
        {
            if (!_isSupporterRow || playerNameText == null) return;
            float shimmer = (Mathf.Sin(Time.unscaledTime * 4.2f) + 1f) * 0.5f;
            playerNameText.color = Color.Lerp(
                new Color(1.0f, 0.80f, 0.14f, 1f),
                new Color(1.0f, 0.99f, 0.78f, 1f),
                shimmer);
        }

        public void SetReferences(TMP_Text rank, TMP_Text player, TMP_Text wins, TMP_Text prize, Image bg)
        {
            rankText = rank;
            playerNameText = player;
            winsText = wins;
            coinsPrizeText = prize;
            rowBackground = bg;
        }

        public void Bind(LeaderboardEntryModel entry)
        {
            if (entry == null) return;

            bool isPatron = CleverVsSmart.Containers.SecureServices.CloudData.CommunityPatronService.Instance != null &&
                            CleverVsSmart.Containers.SecureServices.CloudData.CommunityPatronService.Instance.IsPatron(entry.UserId, entry.DisplayName);
            _isSupporterRow = isPatron;

            if (rankText != null)
            {
                rankText.text = entry.Rank > 0 ? $"#{entry.Rank}" : "-";
                rankText.color = GetRankColor(entry.Rank);
            }

            if (playerNameText != null)
            {
                string nameStr = string.IsNullOrEmpty(entry.DisplayName) ? "Player" : entry.DisplayName;
                string supTag = isPatron ? " <color=#FFE048>[SUPPORTER]</color>" : "";
                playerNameText.text = entry.IsCurrentPlayer ? $"{nameStr} (YOU){supTag}" : $"{nameStr}{supTag}";
                playerNameText.color = isPatron
                    ? new Color(1f, 0.88f, 0.25f, 1f)
                    : (entry.IsCurrentPlayer ? new Color(1f, 0.92f, 0.35f, 1f) : Color.white);
            }

            if (winsText != null)
            {
                winsText.text = entry.Score.ToString();
                winsText.color = Color.white;
            }

            if (coinsPrizeText != null)
            {
                coinsPrizeText.text = entry.RewardCoins > 0 ? $"+{entry.RewardCoins}" : "-";
                coinsPrizeText.color = entry.RewardCoins > 0 ? new Color(1f, 0.86f, 0.25f, 1f) : new Color(0.8f, 0.85f, 0.92f, 0.85f);
            }

            if (rowBackground != null)
            {
                if (entry.IsCurrentPlayer)
                {
                    // Vibrant golden-cyan tint for local player
                    rowBackground.color = new Color(1f, 0.95f, 0.65f, 1f);
                }
                else if (entry.Rank == 1)
                {
                    rowBackground.color = new Color(1f, 0.92f, 0.72f, 1f);
                }
                else if (entry.Rank == 2)
                {
                    rowBackground.color = new Color(0.92f, 0.96f, 1f, 1f);
                }
                else if (entry.Rank == 3)
                {
                    rowBackground.color = new Color(1f, 0.86f, 0.74f, 1f);
                }
                else
                {
                    rowBackground.color = Color.white;
                }
            }
        }

        private static Color GetRankColor(int rank)
        {
            switch (rank)
            {
                case 1: return new Color(1f, 0.86f, 0.20f, 1f); // Gold
                case 2: return new Color(0.90f, 0.94f, 0.98f, 1f); // Silver
                case 3: return new Color(1f, 0.68f, 0.38f, 1f); // Bronze
                default: return Color.white;
            }
        }
    }
}
