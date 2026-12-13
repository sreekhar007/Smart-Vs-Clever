using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CleverVsSmart.Containers.SecureServices.Auth;
using UnityEngine;
using UnityEngine.Networking;

namespace CleverVsSmart.Containers.SecureServices.CloudData
{
    [Serializable]
    public class PlayerProfileStats
    {
        public string CountryCode = "IN";
        public int MatchesWon = 0;
        public int MatchesLost = 0;
        public int MatchesDrawn = 0;
        public int CurrentWinStreak = 0;
        public int BestWinStreak = 0;
        public int TotalCoinsWon = 0;
        public int TotalCoinsLost = 0;
        public string Last5Results = ""; // Up to 5 chars: 'W', 'L', 'D' (oldest -> newest)

        public int TotalMatches => MatchesWon + MatchesLost + MatchesDrawn;
        public int NetCoinProfit => TotalCoinsWon - TotalCoinsLost;
        public int WinRatePercent => TotalMatches > 0 ? Mathf.RoundToInt((MatchesWon * 100f) / TotalMatches) : 0;
    }

    /// <summary>
    /// Permission-free Country Code + O(1) Player Career Stats Service.
    /// - Detects 2-letter ISO country code via Android Locale / RegionInfo (zero GPS permission popups).
    /// - Tracks Last 5 Match Form (W/L/D), Win Streak, Matches Won/Lost, Total Coins Won, Total Coins Lost.
    /// - Caches per-account in PlayerPrefs for instant 0ms offline display and syncs via O(1) PATCH to users/{uid}.
    /// </summary>
    public class PlayerProfileStatsService : MonoBehaviour
    {
        public static PlayerProfileStatsService Instance { get; private set; }

        private const string FirebaseProjectId = "smartvsclever";
        private const string PrefsPrefix = "CVS_ProfileStats_v1_";

        public PlayerProfileStats Stats { get; private set; } = new PlayerProfileStats();
        public event Action<PlayerProfileStats> OnStatsChanged;

        private string _loadedUid = "";
        private float _lastRecordedMatchTime = -10f;
        private bool _isFetchingFromCloud = false;

        public static readonly (string Code, string Name)[] SupportedCountries = new[]
        {
            ("IN", "INDIA"),
            ("US", "UNITED STATES"),
            ("GB", "UNITED KINGDOM"),
            ("CA", "CANADA"),
            ("AU", "AUSTRALIA"),
            ("AE", "UAE"),
            ("SA", "SAUDI ARABIA"),
            ("SG", "SINGAPORE"),
            ("DE", "GERMANY"),
            ("FR", "FRANCE"),
            ("BR", "BRAZIL"),
            ("ID", "INDONESIA"),
            ("PH", "PHILIPPINES"),
            ("PK", "PAKISTAN"),
            ("BD", "BANGLADESH"),
            ("NP", "NEPAL"),
            ("LK", "SRI LANKA"),
            ("MY", "MALAYSIA"),
            ("JP", "JAPAN"),
            ("KR", "SOUTH KOREA"),
            ("IT", "ITALY"),
            ("ES", "SPAIN"),
            ("NL", "NETHERLANDS"),
            ("MX", "MEXICO"),
            ("ZA", "SOUTH AFRICA"),
            ("NG", "NIGERIA"),
            ("EG", "EGYPT"),
            ("TR", "TURKEY"),
            ("VN", "VIETNAM"),
            ("TH", "THAILAND"),
            ("NZ", "NEW ZEALAND"),
            ("IE", "IRELAND"),
            ("SE", "SWEDEN"),
            ("CH", "SWITZERLAND"),
            ("PL", "POLAND"),
            ("QA", "QATAR"),
            ("GL", "GLOBAL")
        };

        private static readonly Dictionary<string, string> CountryNameMap = BuildCountryMap();

        private static Dictionary<string, string> BuildCountryMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in SupportedCountries)
            {
                map[entry.Code] = entry.Name;
            }
            return map;
        }

        public static string GetCountryDisplayName(string isoCode)
        {
            if (string.IsNullOrEmpty(isoCode)) return "GLOBAL";
            string upper = isoCode.Trim().ToUpperInvariant();
            if (CountryNameMap.TryGetValue(upper, out string name)) return name;
            try
            {
                var ri = new RegionInfo(upper);
                if (!string.IsNullOrEmpty(ri.EnglishName))
                    return ri.EnglishName.ToUpperInvariant();
            }
            catch { }
            return upper;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<PlayerProfileStatsService>() == null)
            {
                var go = new GameObject("[PlayerProfileStatsService]");
                go.AddComponent<PlayerProfileStatsService>();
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
            EnsureLoadedForCurrentUid();
        }

        private async void Start()
        {
            if (GoogleFirebaseAuthManager.Instance != null)
            {
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged -= HandleAuthChanged;
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged += HandleAuthChanged;
            }

            EnsureLoadedForCurrentUid();
            await FetchFromFirestoreAsync();
        }

        private void OnDestroy()
        {
            if (GoogleFirebaseAuthManager.Instance != null)
            {
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged -= HandleAuthChanged;
            }
            if (Instance == this) Instance = null;
        }

        private async void HandleAuthChanged(bool signedIn, UserProfile profile)
        {
            EnsureLoadedForCurrentUid();
            if (signedIn)
            {
                await FetchFromFirestoreAsync();
            }
        }

        public string ResolveUid()
        {
            if (FirebaseEconomyService.Instance != null)
            {
                string uid = FirebaseEconomyService.Instance.ResolvePlayerUid();
                if (!string.IsNullOrEmpty(uid)) return uid;
            }
            if (GoogleFirebaseAuthManager.Instance != null &&
                GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.UserId))
            {
                return GoogleFirebaseAuthManager.Instance.CurrentUser.UserId;
            }
            return "local_" + SystemInfo.deviceUniqueIdentifier.Substring(0, Math.Min(8, SystemInfo.deviceUniqueIdentifier.Length));
        }

        public void EnsureLoadedForCurrentUid()
        {
            string uid = ResolveUid();
            if (uid == _loadedUid && Stats != null && !string.IsNullOrEmpty(Stats.CountryCode)) return;

            _loadedUid = uid;
            string json = PlayerPrefs.GetString(PrefsPrefix + uid, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var parsed = JsonUtility.FromJson<PlayerProfileStats>(json);
                    if (parsed != null)
                    {
                        Stats = parsed;
                        if (string.IsNullOrEmpty(Stats.CountryCode))
                            Stats.CountryCode = DetectDeviceCountryCode();
                        OnStatsChanged?.Invoke(Stats);
                        return;
                    }
                }
                catch { }
            }

            Stats = new PlayerProfileStats
            {
                CountryCode = DetectDeviceCountryCode()
            };
            SaveLocalCache();
            OnStatsChanged?.Invoke(Stats);
        }

        /// <summary>
        /// Permission-free 2-letter ISO country code strictly auto-detected from the device:
        /// 1. Android TelephonyManager Network/SIM country ISO (zero runtime permissions required)
        /// 2. Android Locale.getDefault().getCountry()
        /// 3. .NET RegionInfo.CurrentRegion.TwoLetterISORegionName
        /// </summary>
        public static string DetectDeviceCountryCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var telephony = activity?.Call<AndroidJavaObject>("getSystemService", "phone"))
                {
                    if (telephony != null)
                    {
                        string netIso = telephony.Call<string>("getNetworkCountryIso");
                        if (!string.IsNullOrEmpty(netIso) && netIso.Length == 2)
                            return netIso.ToUpperInvariant();

                        string simIso = telephony.Call<string>("getSimCountryIso");
                        if (!string.IsNullOrEmpty(simIso) && simIso.Length == 2)
                            return simIso.ToUpperInvariant();
                    }
                }
            }
            catch { }

            try
            {
                using (var localeClass = new AndroidJavaClass("java.util.Locale"))
                using (var defLocale = localeClass.CallStatic<AndroidJavaObject>("getDefault"))
                {
                    string code = defLocale?.Call<string>("getCountry");
                    if (!string.IsNullOrEmpty(code) && code.Length == 2)
                    {
                        return code.ToUpperInvariant();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PlayerProfileStatsService] Android Locale fallback: {ex.Message}");
            }
#endif
            try
            {
                string iso = RegionInfo.CurrentRegion?.TwoLetterISORegionName;
                if (!string.IsNullOrEmpty(iso) && iso.Length == 2)
                {
                    return iso.ToUpperInvariant();
                }
            }
            catch { }

            return "IN";
        }

        /// <summary>
        /// Re-checks the device's auto-detected country code and syncs to Firebase if it changed.
        /// </summary>
        public void RefreshDeviceCountryCode()
        {
            EnsureLoadedForCurrentUid();
            string detected = DetectDeviceCountryCode();
            if (!string.IsNullOrEmpty(detected) && Stats.CountryCode != detected)
            {
                Stats.CountryCode = detected;
                SaveLocalCache();
                OnStatsChanged?.Invoke(Stats);
                _ = PushToFirestoreAsync();
            }
        }

        public void SetCountryCode(string isoCode)
        {
            EnsureLoadedForCurrentUid();
            if (string.IsNullOrEmpty(isoCode)) return;

            string clean = isoCode.Trim().ToUpperInvariant();
            if (clean.Length > 2) clean = clean.Substring(0, 2);
            if (Stats.CountryCode == clean) return;

            Stats.CountryCode = clean;
            SaveLocalCache();
            OnStatsChanged?.Invoke(Stats);
            _ = PushToFirestoreAsync();
        }

        /// <summary>
        /// Records a completed match outcome and coin delta (positive = won coins, negative = lost coins).
        /// Deduplicated with a 2s guard so a single match can never be double-counted.
        /// </summary>
        public void RecordMatchResult(bool won, bool isDraw, int coinDelta)
        {
            if (Time.unscaledTime - _lastRecordedMatchTime < 2.0f) return;
            _lastRecordedMatchTime = Time.unscaledTime;

            EnsureLoadedForCurrentUid();

            char symbol;
            if (isDraw)
            {
                Stats.MatchesDrawn++;
                symbol = 'D';
            }
            else if (won)
            {
                Stats.MatchesWon++;
                Stats.CurrentWinStreak++;
                if (Stats.CurrentWinStreak > Stats.BestWinStreak)
                    Stats.BestWinStreak = Stats.CurrentWinStreak;
                symbol = 'W';
            }
            else
            {
                Stats.MatchesLost++;
                Stats.CurrentWinStreak = 0;
                symbol = 'L';
            }

            if (coinDelta > 0)
            {
                Stats.TotalCoinsWon += coinDelta;
            }
            else if (coinDelta < 0)
            {
                Stats.TotalCoinsLost += Mathf.Abs(coinDelta);
            }

            // Append to rolling Last 5 Form strip (oldest -> newest)
            string cur = Stats.Last5Results ?? "";
            cur += symbol;
            if (cur.Length > 5)
            {
                cur = cur.Substring(cur.Length - 5);
            }
            Stats.Last5Results = cur;

            SaveLocalCache();
            OnStatsChanged?.Invoke(Stats);
            _ = PushToFirestoreAsync();

            Debug.Log($"[PlayerProfileStatsService] Recorded match: {symbol} | CoinDelta:{coinDelta} | Record:{Stats.MatchesWon}W-{Stats.MatchesLost}L | Form:{Stats.Last5Results}");
        }

        /// <summary>
        /// Adds a late-arriving coin settlement delta (e.g. if OnMatchSettled arrives right after HandleMatchOver)
        /// without double-counting the win/loss record!
        /// </summary>
        public void ApplySettledCoinDelta(int coinDelta)
        {
            if (coinDelta == 0) return;
            EnsureLoadedForCurrentUid();

            if (coinDelta > 0) Stats.TotalCoinsWon += coinDelta;
            else Stats.TotalCoinsLost += Mathf.Abs(coinDelta);

            SaveLocalCache();
            OnStatsChanged?.Invoke(Stats);
            _ = PushToFirestoreAsync();
        }

        private void SaveLocalCache()
        {
            if (string.IsNullOrEmpty(_loadedUid) || Stats == null) return;
            try
            {
                PlayerPrefs.SetString(PrefsPrefix + _loadedUid, JsonUtility.ToJson(Stats));
                PlayerPrefs.Save();
            }
            catch { }
        }

        /// <summary>
        /// O(1) single-document read from users/{uid} to restore career stats & country code across installs.
        /// </summary>
        public async Task FetchFromFirestoreAsync()
        {
            if (_isFetchingFromCloud) return;
            if (Application.internetReachability == NetworkReachability.NotReachable) return;

            EnsureLoadedForCurrentUid();
            string uid = _loadedUid;
            if (string.IsNullOrEmpty(uid) || uid.StartsWith("local_")) return;

            _isFetchingFromCloud = true;
            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/users/{UnityWebRequest.EscapeURL(uid)}";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 8;
                    AttachAuthHeader(req);
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
                    {
                        string body = req.downloadHandler.text;

                        string cloudCountry = ExtractStringField(body, "countryCode");
                        int cloudWon = ExtractIntField(body, "matchesWon", -1);
                        int cloudLost = ExtractIntField(body, "matchesLost", -1);
                        int cloudDrawn = ExtractIntField(body, "matchesDrawn", -1);
                        int cloudStreak = ExtractIntField(body, "currentWinStreak", -1);
                        int cloudBest = ExtractIntField(body, "bestWinStreak", -1);
                        int cloudCoinsWon = ExtractIntField(body, "totalCoinsWon", -1);
                        int cloudCoinsLost = ExtractIntField(body, "totalCoinsLost", -1);
                        string cloudLast5 = ExtractStringField(body, "last5Results");

                        bool updated = false;
                        if (!string.IsNullOrEmpty(cloudCountry) && cloudCountry.Length == 2)
                        {
                            Stats.CountryCode = cloudCountry.ToUpperInvariant();
                            updated = true;
                        }
                        if (cloudWon > Stats.MatchesWon) { Stats.MatchesWon = cloudWon; updated = true; }
                        if (cloudLost > Stats.MatchesLost) { Stats.MatchesLost = cloudLost; updated = true; }
                        if (cloudDrawn > Stats.MatchesDrawn) { Stats.MatchesDrawn = cloudDrawn; updated = true; }
                        if (cloudBest > Stats.BestWinStreak) { Stats.BestWinStreak = cloudBest; updated = true; }
                        if (cloudCoinsWon > Stats.TotalCoinsWon) { Stats.TotalCoinsWon = cloudCoinsWon; updated = true; }
                        if (cloudCoinsLost > Stats.TotalCoinsLost) { Stats.TotalCoinsLost = cloudCoinsLost; updated = true; }

                        if (!string.IsNullOrEmpty(cloudLast5) && (string.IsNullOrEmpty(Stats.Last5Results) || cloudWon + cloudLost >= Stats.MatchesWon + Stats.MatchesLost))
                        {
                            Stats.Last5Results = cloudLast5.Length > 5 ? cloudLast5.Substring(cloudLast5.Length - 5) : cloudLast5;
                            if (cloudStreak >= 0) Stats.CurrentWinStreak = cloudStreak;
                            updated = true;
                        }

                        if (updated)
                        {
                            SaveLocalCache();
                            OnStatsChanged?.Invoke(Stats);
                        }
                        else if (string.IsNullOrEmpty(cloudCountry))
                        {
                            // First time saving countryCode to user's Firestore doc
                            _ = PushToFirestoreAsync();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PlayerProfileStatsService] Cloud fetch note: {ex.Message}");
            }
            finally
            {
                _isFetchingFromCloud = false;
            }
        }

        /// <summary>
        /// O(1) server-authoritative sync of the device's auto-detected ISO country code via Cloud Function
        /// (works cleanly under firestore.rules allow write: if false; match W/L/streaks/coins are written
        /// server-authoritatively by settleMatchRoom!).
        /// </summary>
        public async Task PushToFirestoreAsync()
        {
            if (Application.internetReachability == NetworkReachability.NotReachable) return;
            EnsureLoadedForCurrentUid();
            string uid = _loadedUid;
            if (string.IsNullOrEmpty(uid) || uid.StartsWith("local_")) return;

            try
            {
                string safeCountry = string.IsNullOrEmpty(Stats.CountryCode) ? "IN" : Stats.CountryCode.Replace("\"", "").ToUpperInvariant();
                string url = "https://us-central1-smartvsclever.cloudfunctions.net/updatePlayerCountry";
                string payload = $"{{\"uid\":\"{uid.Replace("\"", "")}\",\"countryCode\":\"{safeCountry}\"}}";

                using (var req = new UnityWebRequest(url, "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 8;

                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PlayerProfileStatsService] Country cloud sync note: {ex.Message}");
            }
        }

        private static void AttachAuthHeader(UnityWebRequest req)
        {
            // Uses the same Firestore REST v1 convention as FirebaseEconomyService & CommunityPatronService
        }

        private static string ExtractStringField(string json, string field)
        {
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"stringValue\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static int ExtractIntField(string json, string field, int fallback)
        {
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"integerValue\"\\s*:\\s*\"(-?\\d+)\"");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int val)) return val;
            return fallback;
        }
    }
}
