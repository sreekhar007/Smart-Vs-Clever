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
        private const float LeaderboardCacheTtlSeconds = 60f; // 60s client TTL (~80% read savings, invalidated immediately on win!)
        private float _lastLeaderboardFetchTime = -9999f;
        private string _lastLeaderboardFetchDateKey = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<DailyLeaderboardManager>() == null)
            {
                var go = new GameObject("[DailyLeaderboardManager]");
                go.AddComponent<DailyLeaderboardManager>();
            }
        }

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
            if (FirebaseEconomyService.Instance != null)
            {
                string econUid = FirebaseEconomyService.Instance.ResolvePlayerUid();
                if (!string.IsNullOrEmpty(econUid)) return econUid;
            }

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
        /// Pass pushToServer: false when settleMatchRoom already atomically incremented the server leaderboard.
        /// </summary>
        public async Task RecordMatchWinAsync(bool pushToServer = true)
        {
            string dateKey = GetTodayDateKey();
            string userId = GetCurrentUserId();
            string displayName = GetCurrentDisplayName();

            int currentWins = PlayerPrefs.GetInt(PrefsDailyWinsPrefix + dateKey, 0);
            int newWins = currentWins + 1;
            PlayerPrefs.SetInt(PrefsDailyWinsPrefix + dateKey, newWins);
            PlayerPrefs.Save();

            // Invalidate 60s cache so opening Leaderboard immediately reflects the player's new win!
            _lastLeaderboardFetchTime = -9999f;

            Debug.Log($"<color=#00E5FF><b>[DailyLeaderboardManager] WIN RECORDED for {displayName}! Total Wins Today: {newWins}</b></color>");

            if (pushToServer)
            {
                await PushScoreToFirestoreAsync(dateKey, userId, displayName, newWins);
            }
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

        public async Task<List<LeaderboardEntryModel>> FetchDailyLeaderboardAsync(bool forceRefresh = false)
        {
            string dateKey = GetTodayDateKey();
            string myUserId = GetCurrentUserId();
            string myName = GetCurrentDisplayName();
            int myWins = PlayerPrefs.GetInt(PrefsDailyWinsPrefix + dateKey, 0);

            // Serve fresh 60s in-memory cache (0 Firestore reads!) unless forced, day changed, or player won a match
            if (!forceRefresh && cachedTop10 != null && cachedTop10.Count > 0 &&
                _lastLeaderboardFetchDateKey == dateKey &&
                (Time.realtimeSinceStartup - _lastLeaderboardFetchTime) < LeaderboardCacheTtlSeconds)
            {
                OnLeaderboardRefreshed?.Invoke(cachedTop10, currentPlayerEntry);
                return cachedTop10;
            }

            Debug.Log($"[DailyLeaderboardManager] Fetching daily leaderboard for {dateKey}...");

            List<LeaderboardEntryModel> entries = new List<LeaderboardEntryModel>();

            // 1. Query Firestore for entries in today's daily leaderboard collection (tightened to pageSize=30 for Top 10)
            string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/daily_leaderboards/{dateKey}/entries?pageSize=30";

            try
            {
                using (UnityWebRequest req = UnityWebRequest.Get(url))
                {
                    req.timeout = 8;
                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        entries = ParseFirestoreCollection(req.downloadHandler.text);
                        Debug.Log($"[DailyLeaderboardManager] Retrieved {entries.Count} live daily entries from Firestore.");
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

            // 1b. If today's 24h board has fewer than 10 players (e.g. fresh UTC day), fill remaining slots with real top winners from Firebase users!
            if (entries.Count < 10)
            {
                try
                {
                    string usersUrl = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/users?pageSize=30";
                    using (UnityWebRequest uReq = UnityWebRequest.Get(usersUrl))
                    {
                        uReq.timeout = 8;
                        var uOp = uReq.SendWebRequest();
                        while (!uOp.isDone) await Task.Yield();

                        if (uReq.result == UnityWebRequest.Result.Success)
                        {
                            var userWinners = ParseUsersCollectionFallback(uReq.downloadHandler.text);
                            foreach (var uw in userWinners)
                            {
                                if (entries.Exists(e => string.Equals(e.UserId, uw.UserId, StringComparison.OrdinalIgnoreCase)))
                                    continue;
                                entries.Add(uw);
                            }
                            Debug.Log($"[DailyLeaderboardManager] Supplemented daily board with {userWinners.Count} real Firebase users (total={entries.Count}).");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DailyLeaderboardManager] Users fallback fetch note: {ex.Message}");
                }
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

            _lastLeaderboardFetchTime = Time.realtimeSinceStartup;
            _lastLeaderboardFetchDateKey = dateKey;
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

        private List<LeaderboardEntryModel> ParseUsersCollectionFallback(string json)
        {
            var results = new List<LeaderboardEntryModel>();
            if (string.IsNullOrEmpty(json)) return results;

            var docMatches = Regex.Matches(json, "\"name\"\\s*:\\s*\"projects/[^\"]+/documents/users/([^\"]+)\"[\\s\\S]*?\"fields\"\\s*:\\s*\\{([\\s\\S]*?)\\}\\s*,\\s*\"createTime\"");
            foreach (Match dm in docMatches)
            {
                if (!dm.Success) continue;
                string docUserId = dm.Groups[1].Value;
                if (docUserId.StartsWith("bot_", StringComparison.OrdinalIgnoreCase)) continue;

                string fieldsBlock = dm.Groups[2].Value;
                var nameM = Regex.Match(fieldsBlock, "\"displayName\"\\s*:\\s*\\{\\s*\"stringValue\"\\s*:\\s*\"([^\"]*)\"");
                string name = nameM.Success && !string.IsNullOrEmpty(nameM.Groups[1].Value) ? nameM.Groups[1].Value : "";
                if (string.IsNullOrEmpty(name)) continue;

                var winsM = Regex.Match(fieldsBlock, "\"matchesWon\"\\s*:\\s*\\{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                int wins = winsM.Success && int.TryParse(winsM.Groups[1].Value, out int w) ? w : 0;

                results.Add(new LeaderboardEntryModel(0, docUserId, name, wins, 0));
            }

            results.Sort((a, b) => b.Score.CompareTo(a.Score));
            return results;
        }

        #endregion

        #region 24-Hour Daily Reward Distribution (Server-Authoritative Firebase)

        [Serializable]
        private class LeaderboardRewardResponse
        {
            public bool eligible;
            public bool alreadyClaimed;
            public int rank;
            public int awarded;
            public int coins;
            public string dateKey;
        }

        private bool _isClaimingLeaderboardReward = false;

        private void Start()
        {
            // Automatically check & credit yesterday's Top-10 leaderboard prize once online on launch
            _ = CheckAndAutoClaimYesterdayPrizeAsync();
        }

        /// <summary>
        /// Server-authoritatively checks yesterday's real UTC Top-10 leaderboard rankings in Firebase
        /// and atomically credits the player's prize (+2500 / +1500 / +1000 / +500 / +250) once per day.
        /// </summary>
        public async Task<(bool hasReward, int rank, int rewardCoins)> CheckAndAutoClaimYesterdayPrizeAsync()
        {
            if (_isClaimingLeaderboardReward) return (false, 0, 0);
            if (Application.internetReachability == NetworkReachability.NotReachable) return (false, 0, 0);

            string yesterdayKey = GetYesterdayDateKey();
            if (PlayerPrefs.GetString(PrefsLastClaimedRewardKey, "") == yesterdayKey)
            {
                return (false, 0, 0);
            }

            _isClaimingLeaderboardReward = true;
            try
            {
                string uid = FirebaseEconomyService.Instance != null
                    ? FirebaseEconomyService.Instance.ResolvePlayerUid()
                    : GetCurrentUserId();
                string name = FirebaseEconomyService.Instance != null
                    ? FirebaseEconomyService.Instance.ResolveDisplayName()
                    : GetCurrentDisplayName();

                string url = $"{cloudFunctionsBaseUrl.TrimEnd('/')}/claimDailyLeaderboardReward";
                string body = $"{{\"uid\":\"{Escape(uid)}\",\"displayName\":\"{Escape(name)}\"}}";

                using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 8;

                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var res = JsonUtility.FromJson<LeaderboardRewardResponse>(req.downloadHandler.text);
                        if (res != null)
                        {
                            if (res.alreadyClaimed || !res.eligible)
                            {
                                // Cache checked/claimed for yesterday so we don't spam the function every open
                                PlayerPrefs.SetString(PrefsLastClaimedRewardKey, yesterdayKey);
                                PlayerPrefs.Save();
                                return (false, res.rank, 0);
                            }

                            if (res.awarded > 0)
                            {
                                PlayerPrefs.SetString(PrefsLastClaimedRewardKey, yesterdayKey);
                                PlayerPrefs.Save();

                                if (FirebaseEconomyService.Instance != null && res.coins > 0)
                                {
                                    FirebaseEconomyService.Instance.ApplyServerCoinsUpdate(res.coins);
                                }

                                Debug.Log($"<color=#FFD700><b>[DailyLeaderboardManager] SERVER CREDITED Rank #{res.rank} Prize: +{res.awarded:N0} Coins! New Balance: {res.coins:N0}</b></color>");
                                OnYesterdayRewardAvailable?.Invoke(res.rank, res.awarded);
                                OnRewardClaimed?.Invoke(res.awarded);
                                CleverVsSmart.Presentation.UI.OfflineConnectionGuard.EnsureInstance()?.ShowStatusToast(
                                    $"DAILY LEADERBOARD RANK #{res.rank}! +{res.awarded:N0} COINS CREDITED!");
                                return (true, res.rank, res.awarded);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DailyLeaderboardManager] Prize check warning: {ex.Message}");
            }
            finally
            {
                _isClaimingLeaderboardReward = false;
            }

            return (false, 0, 0);
        }

        public Task<(bool hasReward, int rank, int rewardCoins)> CheckYesterdayRewardAsync()
        {
            return CheckAndAutoClaimYesterdayPrizeAsync();
        }

        public async Task<bool> ClaimYesterdayRewardAsync(int rank, int rewardCoins)
        {
            var res = await CheckAndAutoClaimYesterdayPrizeAsync();
            return res.hasReward;
        }

        #endregion

        private string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
        }
    }
}
