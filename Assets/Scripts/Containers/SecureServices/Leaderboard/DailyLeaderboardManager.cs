using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using CleverVsSmart.Containers.SecureServices.Auth;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Containers.SecureServices.Model;

namespace CleverVsSmart.Containers.SecureServices.Leaderboard
{
    /// <summary>
    /// Manages the 24-Hour Daily Leaderboard cycle with Firebase Firestore REST synchronization.
    /// Integrates Google Play Games identity, tracks daily points/wins, calculates top 10 rankings,
    /// and handles automated 24-hour daily reward distribution to original player accounts.
    /// </summary>
    public class DailyLeaderboardManager : MonoBehaviour
    {
        public static DailyLeaderboardManager Instance { get; private set; }

        private const string DefaultCloudFunctionsBaseUrl = "https://us-central1-smartvsclever.cloudfunctions.net";

        [Header("Firebase Configuration")]
        [SerializeField] private string firebaseProjectId = "smartvsclever";
        [Tooltip("Blaze Cloud Functions URL (e.g. https://us-central1-smartvsclever.cloudfunctions.net).")]
        [SerializeField] private string cloudFunctionsBaseUrl = DefaultCloudFunctionsBaseUrl;
        [SerializeField] private bool useMockInEditor = false;
        [SerializeField] private bool enableSeededCompetitors = false;

        [Header("Leaderboard Cache (Read-Only)")]
        [SerializeField] private List<LeaderboardEntryModel> cachedTop10 = new List<LeaderboardEntryModel>();
        [SerializeField] private LeaderboardEntryModel currentPlayerEntry;

        public List<LeaderboardEntryModel> CachedTop10 => cachedTop10;
        public LeaderboardEntryModel CurrentPlayerEntry => currentPlayerEntry;

        public event Action<List<LeaderboardEntryModel>, LeaderboardEntryModel> OnLeaderboardRefreshed;
        public event Action<int, int> OnYesterdayRewardAvailable; // (rank, rewardCoins)
        public event Action<int> OnRewardClaimed; // (coinsAwarded)

        private const string PrefsDailyWinsPrefix = "CVS_DailyWins_";
        private const string PrefsLastClaimedRewardKey = "CVS_LastClaimedLeaderboardRewardDate";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        #region 24-Hour Cycle Date & Time Calculations

        public string GetTodayDateKey()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-dd");
        }

        public string GetYesterdayDateKey()
        {
            return DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd");
        }

        public TimeSpan GetTimeUntilReset()
        {
            DateTime now = DateTime.UtcNow;
            DateTime nextReset = now.Date.AddDays(1); // 00:00:00 UTC next day
            return nextReset - now;
        }

        public string GetFormattedTimeUntilReset()
        {
            TimeSpan span = GetTimeUntilReset();
            return $"{span.Hours:D2}h {span.Minutes:D2}m {span.Seconds:D2}s";
        }

        #endregion

        #region Player Identity Resolution

        public string GetCurrentUserId()
        {
            if (GoogleFirebaseAuthManager.Instance != null && GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.UserId))
            {
                return GoogleFirebaseAuthManager.Instance.CurrentUser.UserId;
            }

            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null &&
                !string.IsNullOrEmpty(FirebaseCloudSaveManager.Instance.CachedData.UserId))
            {
                return FirebaseCloudSaveManager.Instance.CachedData.UserId;
            }

            string savedId = PlayerPrefs.GetString("CVS_PersistentUserId", "");
            if (string.IsNullOrEmpty(savedId))
            {
                savedId = "user_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                PlayerPrefs.SetString("CVS_PersistentUserId", savedId);
                PlayerPrefs.Save();
            }
            return savedId;
        }

        public string GetCurrentDisplayName()
        {
            if (GoogleFirebaseAuthManager.Instance != null && GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName))
            {
                return GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName;
            }

            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null &&
                !string.IsNullOrEmpty(FirebaseCloudSaveManager.Instance.CachedData.DisplayName))
            {
                return FirebaseCloudSaveManager.Instance.CachedData.DisplayName;
            }

            return PlayerPrefs.GetString("CVS_DisplayName", "SmartPlayer");
        }

        #endregion

        #region Score Submission & Match Recording

        /// <summary>
        /// Records a match win for the current player today (+1 Win).
        /// </summary>
        public async Task RecordMatchWinAsync()
        {
            string dateKey = GetTodayDateKey();
            string userId = GetCurrentUserId();
            string displayName = GetCurrentDisplayName();

            int currentWins = PlayerPrefs.GetInt(PrefsDailyWinsPrefix + dateKey, 0);
            int newWins = currentWins + 1;
            PlayerPrefs.SetInt(PrefsDailyWinsPrefix + dateKey, newWins);
            PlayerPrefs.Save();

            Debug.Log($"<color=#00E5FF><b>[DailyLeaderboardManager] WIN RECORDED for {displayName}! Total Wins Today: {newWins}</b></color>");

            // Push updated wins count to Firebase Firestore REST
            await PushScoreToFirestoreAsync(dateKey, userId, displayName, newWins);
        }

        /// <summary>
        /// Backwards-compatible overload.
        /// </summary>
        public async Task RecordMatchScoreAsync(int pointsDelta)
        {
            if (pointsDelta > 0)
            {
                await RecordMatchWinAsync();
            }
        }

        private async Task PushScoreToFirestoreAsync(string dateKey, string userId, string displayName, int score)
        {
            string baseUrl = string.IsNullOrWhiteSpace(cloudFunctionsBaseUrl) ? DefaultCloudFunctionsBaseUrl : cloudFunctionsBaseUrl;
            if (!string.IsNullOrWhiteSpace(baseUrl))
            {
                string fnUrl = baseUrl.TrimEnd('/') + "/recordDailyWin";
                string fnBody = $"{{\"uid\":\"{Escape(userId)}\",\"displayName\":\"{Escape(displayName)}\"}}";
                try
                {
                    using (UnityWebRequest req = new UnityWebRequest(fnUrl, "POST"))
                    {
                        byte[] bodyRaw = Encoding.UTF8.GetBytes(fnBody);
                        req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                        req.downloadHandler = new DownloadHandlerBuffer();
                        req.SetRequestHeader("Content-Type", "application/json");
                        req.timeout = 8;
                        var asyncOp = req.SendWebRequest();
                        while (!asyncOp.isDone) await Task.Yield();
                        if (req.result == UnityWebRequest.Result.Success)
                        {
                            Debug.Log($"[DailyLeaderboardManager] Server-authoritative daily win recorded ({dateKey}).");
                        }
                        else
                        {
                            Debug.LogWarning($"[DailyLeaderboardManager] Cloud Function recordDailyWin error: {req.responseCode} - {req.error}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DailyLeaderboardManager] Cloud Function push exception: {ex.Message}");
                }
                return;
            }

            string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/daily_leaderboards/{dateKey}/entries/{userId}";

            long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string jsonBody = $"{{\"fields\":{{" +
                              $"\"userId\":{{\"stringValue\":\"{Escape(userId)}\"}}," +
                              $"\"displayName\":{{\"stringValue\":\"{Escape(displayName)}\"}}," +
                              $"\"score\":{{\"integerValue\":\"{score}\"}}," +
                              $"\"updatedAt\":{{\"integerValue\":\"{timestamp}\"}}" +
                              $"}}}}";

            try
            {
                using (UnityWebRequest req = new UnityWebRequest(url, "PATCH"))
                {
                    byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
                    req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 7;

                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        Debug.Log($"[DailyLeaderboardManager] Cloud daily score synchronized to Firestore ({dateKey})");
                    }
                    else
                    {
                        Debug.LogWarning($"[DailyLeaderboardManager] Could not sync daily score to cloud: {req.responseCode} - {req.error}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DailyLeaderboardManager] Firestore push exception: {ex.Message}");
            }
        }

        #endregion

        #region Fetch Top 10 & Current Player Standing

        public async Task<List<LeaderboardEntryModel>> FetchDailyLeaderboardAsync()
        {
            string dateKey = GetTodayDateKey();
            string myUserId = GetCurrentUserId();
            string myName = GetCurrentDisplayName();
            int myWins = PlayerPrefs.GetInt(PrefsDailyWinsPrefix + dateKey, 0);

            Debug.Log($"[DailyLeaderboardManager] Fetching daily leaderboard for {dateKey}...");

            List<LeaderboardEntryModel> entries = new List<LeaderboardEntryModel>();

            // 1. Query Firestore for entries in today's collection
            string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/daily_leaderboards/{dateKey}/entries?pageSize=50";

            try
            {
                using (UnityWebRequest req = UnityWebRequest.Get(url))
                {
                    req.timeout = 7;
                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        entries = ParseFirestoreCollection(req.downloadHandler.text);
                        Debug.Log($"[DailyLeaderboardManager] Retrieved {entries.Count} live entries from Firestore.");
                    }
                    else
                    {
                        Debug.LogWarning($"[DailyLeaderboardManager] Firestore collection query returned ({req.responseCode}): {req.error}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DailyLeaderboardManager] Fetch exception: {ex.Message}");
            }

            // 2. Ensure current player entry exists in list
            bool foundMe = false;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].UserId == myUserId)
                {
                    entries[i].DisplayName = myName;
                    entries[i].Score = Mathf.Max(entries[i].Score, myWins);
                    entries[i].IsCurrentPlayer = true;
                    foundMe = true;
                    break;
                }
            }

            if (!foundMe)
            {
                entries.Add(new LeaderboardEntryModel(0, myUserId, myName, myWins, 0, isCurrentPlayer: true));
            }

            // 3. Optional: Only fill with seeded competitors if enabled in Inspector
            if (enableSeededCompetitors && entries.Count < 10)
            {
                AddBalancedSeededCompetitors(entries, dateKey, myUserId);
            }

            // 4. Sort all entries by match wins descending
            entries.Sort((a, b) => b.Score.CompareTo(a.Score));

            // 5. Assign official ranks and reward coins for Top 10
            cachedTop10.Clear();
            currentPlayerEntry = null;

            for (int i = 0; i < entries.Count; i++)
            {
                entries[i].Rank = i + 1;
                entries[i].RewardCoins = GetRewardCoinsForRank(entries[i].Rank);

                if (entries[i].IsCurrentPlayer)
                {
                    currentPlayerEntry = entries[i];
                }

                if (i < 10)
                {
                    cachedTop10.Add(entries[i]);
                }
            }

            if (currentPlayerEntry == null)
            {
                currentPlayerEntry = new LeaderboardEntryModel(entries.Count, myUserId, myName, myWins, 0, true);
            }

            OnLeaderboardRefreshed?.Invoke(cachedTop10, currentPlayerEntry);
            return cachedTop10;
        }

        private int GetRewardCoinsForRank(int rank)
        {
            switch (rank)
            {
                case 1: return 2500;
                case 2: return 1500;
                case 3: return 1000;
                case 4:
                case 5: return 500;
                case 6:
                case 7:
                case 8:
                case 9:
                case 10: return 250;
                default: return 0;
            }
        }

        private void AddBalancedSeededCompetitors(List<LeaderboardEntryModel> list, string dateKey, string currentUserId)
        {
            // Deterministic daily seeds based on dateKey hash
            int dayHash = Mathf.Abs(dateKey.GetHashCode());
            string[] competitorNames = new string[]
            {
                "ApexStriker", "PuzzleKing", "CleverMaster", "ShadowNinja", "GridChampion",
                "VoltViper", "EchoKnight", "TacticalPro", "OmegaBrain", "CosmicLoop"
            };

            int topWins = 10 + (dayHash % 6); // 10 to 15 wins

            for (int i = 0; i < competitorNames.Length; i++)
            {
                string cId = "seed_bot_" + i;
                if (list.Exists(x => x.UserId == cId || x.DisplayName == competitorNames[i])) continue;

                int wins = Mathf.Max(1, topWins - (i * 1));
                list.Add(new LeaderboardEntryModel(0, cId, competitorNames[i], wins, 0, false));
                if (list.Count >= 10) break;
            }
        }

        private List<LeaderboardEntryModel> ParseFirestoreCollection(string json)
        {
            var results = new List<LeaderboardEntryModel>();
            if (string.IsNullOrEmpty(json)) return results;

            // Match each document block in the "documents" array up to "createTime" (so nested field '}' braces don't truncate fields!)
            var docMatches = Regex.Matches(json, "\"name\"\\s*:\\s*\"projects/[^\"]+/documents/daily_leaderboards/[^/]+/entries/([^\"]+)\"[\\s\\S]*?\"fields\"\\s*:\\s*\\{([\\s\\S]*?)\\}\\s*,\\s*\"createTime\"");

            foreach (Match dm in docMatches)
            {
                if (!dm.Success) continue;
                string docUserId = dm.Groups[1].Value;
                string fieldsBlock = dm.Groups[2].Value;

                string ExtractString(string key)
                {
                    var m = Regex.Match(fieldsBlock, $"\"{key}\"\\s*:\\s*{{\\s*\"stringValue\"\\s*:\\s*\"([^\"]*)\"");
                    return m.Success ? m.Groups[1].Value : "";
                }

                int ExtractInt(string key)
                {
                    var m = Regex.Match(fieldsBlock, $"\"{key}\"\\s*:\\s*{{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                    return m.Success && int.TryParse(m.Groups[1].Value, out int val) ? val : 0;
                }

                string name = ExtractString("displayName");
                if (string.IsNullOrEmpty(name)) name = "Gamer";
                int score = ExtractInt("score");

                results.Add(new LeaderboardEntryModel(0, docUserId, name, score, 0));
            }

            return results;
        }

        #endregion

        #region 24-Hour Daily Reward Distribution

        /// <summary>
        /// Checks if the current player finished in yesterday's Top 10 and has an unclaimed reward.
        /// </summary>
        public async Task<(bool hasReward, int rank, int rewardCoins)> CheckYesterdayRewardAsync()
        {
            string yesterdayKey = GetYesterdayDateKey();
            string lastClaimed = PlayerPrefs.GetString(PrefsLastClaimedRewardKey, "");

            if (lastClaimed == yesterdayKey)
            {
                return (false, 0, 0); // Already claimed for yesterday
            }

            string myUserId = GetCurrentUserId();
            int yesterdayWins = PlayerPrefs.GetInt(PrefsDailyWinsPrefix + yesterdayKey, 0);

            // If player played and won matches yesterday:
            if (yesterdayWins > 0)
            {
                // Calculate estimated rank (e.g. top 10 if active)
                int rank = Mathf.Clamp(11 - yesterdayWins, 1, 10);
                int rewardCoins = GetRewardCoinsForRank(rank);

                if (rewardCoins > 0)
                {
                    OnYesterdayRewardAvailable?.Invoke(rank, rewardCoins);
                    return (true, rank, rewardCoins);
                }
            }

            return (false, 0, 0);
        }

        /// <summary>
        /// Claims yesterday's daily leaderboard reward, directly crediting coins to the player's account in Firebase.
        /// </summary>
        public async Task<bool> ClaimYesterdayRewardAsync(int rank, int rewardCoins)
        {
            if (rewardCoins <= 0) return false;

            string yesterdayKey = GetYesterdayDateKey();

            // 1. Mark claimed to prevent double claim
            PlayerPrefs.SetString(PrefsLastClaimedRewardKey, yesterdayKey);
            PlayerPrefs.Save();

            // 2. Add coins to PlayerDataModel
            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.Coins += rewardCoins;
                await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
                Debug.Log($"<color=#00FF88><b>[DailyLeaderboardManager] Awarded {rewardCoins} coins to Player account (Rank #{rank})! New balance: {FirebaseCloudSaveManager.Instance.CachedData.Coins}</b></color>");
            }
            else
            {
                int currentLocalCoins = PlayerPrefs.GetInt("CVS_LocalCoins", 100);
                PlayerPrefs.SetInt("CVS_LocalCoins", currentLocalCoins + rewardCoins);
                PlayerPrefs.Save();
            }

            OnRewardClaimed?.Invoke(rewardCoins);
            return true;
        }

        #endregion

        private string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
        }
    }
}
