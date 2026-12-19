using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CleverVsSmart.Containers.SecureServices.CloudData;
using UnityEngine;
using UnityEngine.Networking;

namespace CleverVsSmart.Containers.SecureServices.Rewards
{
    [Serializable]
    public class DailyLoginStatus
    {
        public bool IsLoaded;
        public bool CanClaimToday;
        public int CurrentStreakDay; // 1..7 (the day currently available to claim, or last claimed day if already claimed today)
        public int TodayRewardCoins;
        public string TodayDateKey; // YYYY-MM-DD in player's local timezone anchored to server UTC
        public string LastClaimDateKey;
        public DateTime NextMidnightLocal;
    }

    /// <summary>
    /// Firebase-Authoritative 7-Day Weekly Daily Login Reward Service (Anti-Inflation Rebalance: 700 Coins/Week).
    /// - Rewards: Day 1 = 20, Day 2 = 40, Day 3 = 60, Day 4 = 80, Day 5 = 100, Day 6 = 150, Day 7 = 250 coins.
    /// - Resets after 12:00 AM local midnight in every country (anchored to HTTP Date UTC to resist clock tampering).
    /// - Full Firebase control: persists lastDailyClaimDateKey, dailyStreakDay, and credits coins directly to users/{uid}.
    /// - If closed via 'X' without claiming, CanClaimToday stays true so it pops up again until claimed that day.
    /// </summary>
    public class DailyLoginRewardService : MonoBehaviour
    {
        public static DailyLoginRewardService Instance { get; private set; }

        public static readonly int[] WeeklyRewards = { 20, 40, 60, 80, 100, 150, 250 };

        [Header("Firebase Configuration")]
        [SerializeField] private string firebaseProjectId = "smartvsclever";
        [Tooltip("Optional Blaze Cloud Functions URL (same as FirebaseEconomyService). Leave blank to use Firestore REST v1.")]
        [SerializeField] private string cloudFunctionsBaseUrl = "https://us-central1-smartvsclever.cloudfunctions.net";

        public DailyLoginStatus Status { get; private set; } = new DailyLoginStatus();
        public event Action<DailyLoginStatus> OnStatusLoaded;
        public event Action<int, int> OnDailyRewardClaimed; // (dayIndex 1..7, coinsAwarded)

        private bool _isLoading = false;
        private bool _isClaiming = false;
        private double _serverUtcOffsetSeconds = 0; // serverUtc - deviceUtc

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<DailyLoginRewardService>() == null)
            {
                var go = new GameObject("[DailyLoginRewardService]");
                go.AddComponent<DailyLoginRewardService>();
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

        public DateTime GetTrustedLocalNow()
        {
            DateTime trustedUtc = DateTime.UtcNow.AddSeconds(_serverUtcOffsetSeconds);
            TimeSpan localOffset = TimeZoneInfo.Local.GetUtcOffset(trustedUtc);
            // Clamp timezone offset to valid world range [-12h, +14h]
            double hours = Mathf.Clamp((float)localOffset.TotalHours, -12f, 14f);
            return trustedUtc.AddHours(hours);
        }

        public TimeSpan GetTimeUntilNextMidnight()
        {
            DateTime localNow = GetTrustedLocalNow();
            DateTime nextMidnight = localNow.Date.AddDays(1);
            TimeSpan rem = nextMidnight - localNow;
            return rem.TotalSeconds > 0 ? rem : TimeSpan.Zero;
        }

        public async Task<DailyLoginStatus> CheckDailyStatusFromFirebaseAsync()
        {
            if (_isLoading) return Status;
            _isLoading = true;

            try
            {
                if (FirebaseEconomyService.Instance == null)
                {
                    new GameObject("[FirebaseEconomyService]").AddComponent<FirebaseEconomyService>();
                }
                string uid = FirebaseEconomyService.Instance.ResolvePlayerUid();
                string docUrl = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/users/{Uri.EscapeDataString(uid)}";

                int savedStreak = 0;
                string lastClaimDate = "";
                bool serverConfirmed = false;

                using (var req = UnityWebRequest.Get(docUrl))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    // Capture authoritative Google Server UTC from HTTP Date header (resists local device clock cheats!)
                    string dateHeader = req.GetResponseHeader("Date");
                    if (!string.IsNullOrEmpty(dateHeader) && DateTime.TryParse(dateHeader, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTime serverUtc))
                    {
                        _serverUtcOffsetSeconds = (serverUtc - DateTime.UtcNow).TotalSeconds;
                    }

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        serverConfirmed = true;
                        string json = req.downloadHandler.text;
                        TryParseFirestoreInt(json, "dailyStreakDay", out savedStreak);
                        TryParseFirestoreString(json, "lastDailyClaimDateKey", out lastClaimDate);
                    }
                    else if (req.responseCode == 404)
                    {
                        // Genuine brand-new account (no Firestore doc yet)
                        serverConfirmed = true;
                    }
                    else
                    {
                        // Network/server error -> NEVER assume unclaimed or pop up the modal!
                        Debug.LogWarning($"[DailyLoginReward] Firebase check failed ({req.responseCode}: {req.error}). Skipping popup.");
                        Status = new DailyLoginStatus { IsLoaded = false, CanClaimToday = false };
                        return Status;
                    }
                }

                if (!serverConfirmed)
                {
                    Status = new DailyLoginStatus { IsLoaded = false, CanClaimToday = false };
                    return Status;
                }

                DateTime localNow = GetTrustedLocalNow();
                string todayKey = localNow.ToString("yyyy-MM-dd");
                string yesterdayKey = localNow.AddDays(-1).ToString("yyyy-MM-dd");

                // Also guard against race between Cloud Function write & immediate scene reload
                string localClaimKey = $"CVS_DailyClaimed_{uid}";
                string localSavedDate = PlayerPrefs.GetString(localClaimKey, "");
                bool alreadyClaimedToday = string.Equals(lastClaimDate, todayKey, StringComparison.Ordinal) ||
                                           string.Equals(localSavedDate, todayKey, StringComparison.Ordinal);
                if (string.Equals(lastClaimDate, todayKey, StringComparison.Ordinal) && localSavedDate != todayKey)
                {
                    PlayerPrefs.SetString(localClaimKey, todayKey);
                    PlayerPrefs.Save();
                }

                int nextDayToClaim;
                if (alreadyClaimedToday)
                {
                    nextDayToClaim = Mathf.Clamp(savedStreak, 1, 7);
                }
                else if (string.Equals(lastClaimDate, yesterdayKey, StringComparison.Ordinal))
                {
                    // Consecutive daily login -> advance streak (7 wraps back to 1)
                    nextDayToClaim = (savedStreak >= 7 || savedStreak < 1) ? 1 : (savedStreak + 1);
                }
                else
                {
                    // First login or missed a day -> start fresh at Day 1 (50 coins)
                    nextDayToClaim = 1;
                }

                Status = new DailyLoginStatus
                {
                    IsLoaded = true,
                    CanClaimToday = !alreadyClaimedToday,
                    CurrentStreakDay = nextDayToClaim,
                    TodayRewardCoins = WeeklyRewards[Mathf.Clamp(nextDayToClaim - 1, 0, WeeklyRewards.Length - 1)],
                    TodayDateKey = todayKey,
                    LastClaimDateKey = lastClaimDate,
                    NextMidnightLocal = localNow.Date.AddDays(1)
                };

                Debug.Log($"<color=#FFD700>[DailyLoginReward] UID={uid} | Today={todayKey} | LastClaim={lastClaimDate} | CanClaim={Status.CanClaimToday} | Day={Status.CurrentStreakDay} (+{Status.TodayRewardCoins} coins)</color>");
                OnStatusLoaded?.Invoke(Status);
                return Status;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DailyLoginReward] Status check warning: {ex.Message}");
                return Status;
            }
            finally
            {
                _isLoading = false;
            }
        }

        public async Task<(bool success, int coinsAwarded, string message)> ClaimTodayRewardAsync()
        {
            if (_isClaiming) return (false, 0, "Claim in progress...");
            if (!Status.IsLoaded) await CheckDailyStatusFromFirebaseAsync();
            if (!Status.CanClaimToday) return (false, 0, "Already claimed today!");

            _isClaiming = true;
            try
            {
                string uid = FirebaseEconomyService.Instance.ResolvePlayerUid();
                string displayName = FirebaseEconomyService.Instance.ResolveDisplayName();
                int dayToClaim = Mathf.Clamp(Status.CurrentStreakDay, 1, 7);
                int rewardCoins = WeeklyRewards[dayToClaim - 1];
                string todayKey = Status.TodayDateKey;

                // 1. Server-side Cloud Function path (if deployed on Blaze)
                if (!string.IsNullOrWhiteSpace(cloudFunctionsBaseUrl))
                {
                    string fnUrl = $"{cloudFunctionsBaseUrl.TrimEnd('/')}/claimDailyLoginReward";
                    int tzOffsetMinutes = Mathf.RoundToInt((float)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalMinutes);
                    string reqBody = $"{{\"uid\":\"{EscapeJson(uid)}\",\"displayName\":\"{EscapeJson(displayName)}\",\"tzOffsetMinutes\":{tzOffsetMinutes}}}";
                    using (var req = new UnityWebRequest(fnUrl, "POST"))
                    {
                        req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(reqBody));
                        req.downloadHandler = new DownloadHandlerBuffer();
                        req.SetRequestHeader("Content-Type", "application/json");
                        req.timeout = 8;
                        var op = req.SendWebRequest();
                        while (!op.isDone) await Task.Yield();
                        if (req.result == UnityWebRequest.Result.Success)
                        {
                            string resp = req.downloadHandler.text;
                            if (TryParseJsonInt(resp, "coins", out int serverCoins))
                            {
                                FirebaseEconomyService.Instance.ApplyServerCoinsUpdate(serverCoins);
                            }
                            bool serverAlreadyClaimed = resp.IndexOf("\"alreadyClaimed\":true", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (TryParseJsonInt(resp, "awarded", out int awarded) && awarded > 0)
                            {
                                rewardCoins = awarded;
                            }
                            Status.CanClaimToday = false;
                            Status.LastClaimDateKey = todayKey;
                            PlayerPrefs.SetString($"CVS_DailyClaimed_{uid}", todayKey);
                            PlayerPrefs.Save();

                            if (serverAlreadyClaimed)
                            {
                                return (false, 0, "ALREADY CLAIMED TODAY!");
                            }
                            OnDailyRewardClaimed?.Invoke(dayToClaim, rewardCoins);
                            return (true, rewardCoins, $"+{rewardCoins} COINS CREDITED TO YOUR ACCOUNT!");
                        }
                    }
                }

                // 2. Firestore REST v1 authoritative read-verify-credit
                int latestCoins = await FirebaseEconomyService.Instance.RefreshWalletFromFirebaseAsync();
                int newCoins = latestCoins + rewardCoins;
                long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

                string patchUrl = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/users/{Uri.EscapeDataString(uid)}" +
                                  "?updateMask.fieldPaths=userId&updateMask.fieldPaths=displayName&updateMask.fieldPaths=coins" +
                                  "&updateMask.fieldPaths=dailyStreakDay&updateMask.fieldPaths=lastDailyClaimDateKey&updateMask.fieldPaths=lastDailyClaimUtc&updateMask.fieldPaths=lastUpdatedUtc";

                string payload = $@"{{
  ""fields"": {{
    ""userId"": {{ ""stringValue"": ""{EscapeJson(uid)}"" }},
    ""displayName"": {{ ""stringValue"": ""{EscapeJson(displayName)}"" }},
    ""coins"": {{ ""integerValue"": ""{newCoins}"" }},
    ""dailyStreakDay"": {{ ""integerValue"": ""{dayToClaim}"" }},
    ""lastDailyClaimDateKey"": {{ ""stringValue"": ""{EscapeJson(todayKey)}"" }},
    ""lastDailyClaimUtc"": {{ ""integerValue"": ""{nowUtc}"" }},
    ""lastUpdatedUtc"": {{ ""integerValue"": ""{nowUtc}"" }}
  }}
}}";

                using (var req = new UnityWebRequest(patchUrl, "PATCH"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        Status.CanClaimToday = false;
                        Status.LastClaimDateKey = todayKey;
                        FirebaseEconomyService.Instance.ApplyServerCoinsUpdate(newCoins);
                        OnDailyRewardClaimed?.Invoke(dayToClaim, rewardCoins);
                        Debug.Log($"<color=#33FF66>[DailyLoginReward] Claimed Day {dayToClaim}: +{rewardCoins} coins! New Balance: {newCoins}</color>");
                        return (true, rewardCoins, $"+{rewardCoins} COINS CREDITED TO YOUR ACCOUNT!");
                    }
                    else
                    {
                        return (false, 0, "Network error. Please try again.");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[DailyLoginReward] Claim error: {ex.Message}");
                return (false, 0, "Could not reach Firebase.");
            }
            finally
            {
                _isClaiming = false;
            }
        }

        private static bool TryParseFirestoreInt(string json, string field, out int value)
        {
            value = 0;
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"integerValue\"\\s*:\\s*\"(-?\\d+)\"");
            return m.Success && int.TryParse(m.Groups[1].Value, out value);
        }

        private static bool TryParseFirestoreString(string json, string field, out string value)
        {
            value = "";
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"stringValue\"\\s*:\\s*\"([^\"]*)\"");
            if (m.Success)
            {
                value = m.Groups[1].Value;
                return true;
            }
            return false;
        }

        private static bool TryParseJsonInt(string json, string field, out int value)
        {
            value = 0;
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*(-?\\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out value);
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", " ");
        }
    }
}
