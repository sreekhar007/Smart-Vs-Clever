using System;

namespace CleverVsSmart.Containers.SecureServices.Leaderboard
{
    [Serializable]
    public class LeaderboardEntryModel
    {
        public int Rank = 0;
        public string UserId = "";
        public string DisplayName = "Player";
        public int Score = 0;
        public int RewardCoins = 0;
        public bool IsCurrentPlayer = false;
        public string AvatarUrl = "";

        public LeaderboardEntryModel() { }

        public LeaderboardEntryModel(int rank, string userId, string displayName, int score, int rewardCoins, bool isCurrentPlayer = false)
        {
            Rank = rank;
            UserId = userId;
            DisplayName = displayName;
            Score = score;
            RewardCoins = rewardCoins;
            IsCurrentPlayer = isCurrentPlayer;
        }
    }
}
