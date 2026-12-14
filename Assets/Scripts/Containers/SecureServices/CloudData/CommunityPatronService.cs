using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace CleverVsSmart.Containers.SecureServices.CloudData
{
    /// <summary>
    /// Service that synchronizes community contributors & patrons with Firebase Firestore.
    /// Manages live dynamic supporters list, instant search, and real-time contributor registration.
    /// </summary>
    public class CommunityPatronService : MonoBehaviour
    {
        public static CommunityPatronService Instance { get; private set; }

        [Header("Firebase Configuration")]
        [SerializeField] private string firebaseProjectId = "smartvsclever";

        private List<CommunityPatronModel> _cachedPatrons = new List<CommunityPatronModel>();
        public IReadOnlyList<CommunityPatronModel> CachedPatrons => _cachedPatrons;

        public bool IsPatron(string userId, string displayName = null)
        {
            if (_cachedPatrons == null || _cachedPatrons.Count == 0) return false;
            for (int i = 0; i < _cachedPatrons.Count; i++)
            {
                var p = _cachedPatrons[i];
                if (p == null) continue;
                if (!string.IsNullOrEmpty(userId) && string.Equals(p.UserId, userId, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(displayName) && string.Equals(p.DisplayName, displayName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public event Action<List<CommunityPatronModel>> OnPatronsUpdated;

        private const string PrefsCacheKey = "CVS_CommunityPatrons_Cache_v1";
        private const string PrefsLastFetchUtcKey = "CVS_CommunityPatrons_LastFetchUtc_v1";
        private const long CacheTtlSeconds = 3600; // 1-hour persistent TTL across restarts (~90% Firestore read savings!)
        private Task<List<CommunityPatronModel>> _inFlightFetchTask = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[CommunityPatronService]");
                go.AddComponent<CommunityPatronService>();
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                LoadLocalCache();
                _ = FetchPatronsFromCloudAsync();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        #region Cloud Sync Pipeline

        public Task<List<CommunityPatronModel>> FetchPatronsFromCloudAsync(bool forceRefresh = false)
        {
            // If a fetch is already in flight, await the SAME task instead of returning an empty cache!
            if (_inFlightFetchTask != null && !_inFlightFetchTask.IsCompleted)
            {
                return _inFlightFetchTask;
            }

            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long lastFetchUtc = long.TryParse(PlayerPrefs.GetString(PrefsLastFetchUtcKey, "0"), out long parsed) ? parsed : 0;

            if (!forceRefresh && _cachedPatrons != null && _cachedPatrons.Count > 0 &&
                (nowUtc - lastFetchUtc) < CacheTtlSeconds)
            {
                OnPatronsUpdated?.Invoke(_cachedPatrons);
                return Task.FromResult(_cachedPatrons);
            }

            _inFlightFetchTask = FetchPatronsInternalAsync();
            return _inFlightFetchTask;
        }

        private async Task<List<CommunityPatronModel>> FetchPatronsInternalAsync()
        {
            Debug.Log("[CommunityPatronService] Fetching dynamic community patrons from Firebase Firestore...");
            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/community_patrons?pageSize=100";
                using (UnityWebRequest req = UnityWebRequest.Get(url))
                {
                    req.timeout = 10;
                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        string json = req.downloadHandler.text;
                        var fetched = ParseFirestoreCollection(json);
                        if (fetched != null && fetched.Count > 0)
                        {
                            _cachedPatrons = fetched;
                            PlayerPrefs.SetString(PrefsLastFetchUtcKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
                            SaveLocalCache();
                            Debug.Log($"<color=#33FF33>[CommunityPatronService] Successfully loaded {_cachedPatrons.Count} patrons from Firebase!</color>");
                            OnPatronsUpdated?.Invoke(_cachedPatrons);
                            return _cachedPatrons;
                        }
                    }
                    else
                    {
                        Debug.LogWarning($"[CommunityPatronService] Firestore query returned ({req.responseCode}: {req.error}). Using local cache.");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CommunityPatronService] Cloud fetch exception: {ex.Message}");
            }
            finally
            {
                _inFlightFetchTask = null;
            }

            if (_cachedPatrons == null)
            {
                _cachedPatrons = new List<CommunityPatronModel>();
            }

            OnPatronsUpdated?.Invoke(_cachedPatrons);
            return _cachedPatrons;
        }

        public async Task<bool> RegisterPatronAsync(string userId, string displayName, string tierTitle, string priceFormatted)
        {
            if (string.IsNullOrEmpty(userId)) userId = "guest_" + UnityEngine.Random.Range(1000, 9999);
            if (string.IsNullOrEmpty(displayName)) displayName = "Supporter";

            // Every supporter is treated 100% equally regardless of contribution amount
            var patron = new CommunityPatronModel
            {
                UserId = userId,
                DisplayName = displayName,
                Tier = "Official Supporter",
                Amount = priceFormatted,
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            // Prepend locally for immediate UI update
            _cachedPatrons.Insert(0, patron);
            SaveLocalCache();
            OnPatronsUpdated?.Invoke(_cachedPatrons);

            Debug.Log($"<color=#FFD700><b>[CommunityPatronService] Registering new Official Supporter '{displayName}' to Firebase...</b></color>");

            try
            {
                string docId = $"{userId}_{patron.Timestamp}";
                string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/community_patrons/{docId}";
                string jsonBody = BuildFirestoreDocumentJson(patron);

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
                        Debug.Log($"<color=#33FF33>[CommunityPatronService] Patron successfully immortalized in Firebase Firestore!</color>");
                        return true;
                    }
                    else
                    {
                        Debug.LogWarning($"[CommunityPatronService] Firestore write failed ({req.responseCode}: {req.error}). Saved locally.");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CommunityPatronService] Patron registration exception: {ex.Message}");
            }

            return false;
        }

        #endregion

        #region Search & Filtering

        public List<CommunityPatronModel> SearchPatrons(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return new List<CommunityPatronModel>(_cachedPatrons);
            }

            string cleanQuery = query.Trim().ToLowerInvariant();
            var filtered = new List<CommunityPatronModel>();

            for (int i = 0; i < _cachedPatrons.Count; i++)
            {
                var p = _cachedPatrons[i];
                if (!string.IsNullOrEmpty(p.DisplayName) &&
                    p.DisplayName.ToLowerInvariant().Contains(cleanQuery))
                {
                    filtered.Add(p);
                }
            }

            return filtered;
        }

        #endregion

        #region Local Cache & Helpers

        private void LoadLocalCache()
        {
            _cachedPatrons = new List<CommunityPatronModel>();
            string json = PlayerPrefs.GetString(PrefsCacheKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var wrapper = JsonUtility.FromJson<PatronListWrapper>(json);
                    if (wrapper != null && wrapper.Items != null)
                    {
                        bool removedSeeds = false;
                        foreach (var item in wrapper.Items)
                        {
                            if (item == null) continue;
                            // Purge any legacy mock/seeded entries so only real supporters appear
                            if (!string.IsNullOrEmpty(item.UserId) && item.UserId.StartsWith("seed_"))
                            {
                                removedSeeds = true;
                                continue;
                            }
                            item.Tier = "Official Supporter";
                            _cachedPatrons.Add(item);
                        }
                        if (removedSeeds) SaveLocalCache();
                    }
                }
                catch { }
            }
        }

        private void SaveLocalCache()
        {
            try
            {
                var wrapper = new PatronListWrapper { Items = _cachedPatrons };
                string json = JsonUtility.ToJson(wrapper);
                PlayerPrefs.SetString(PrefsCacheKey, json);
                PlayerPrefs.Save();
            }
            catch { }
        }

        private List<CommunityPatronModel> ParseFirestoreCollection(string json)
        {
            var list = new List<CommunityPatronModel>();
            if (string.IsNullOrEmpty(json)) return list;

            // Match each document's fields block cleanly up to "createTime" (bulletproof against nested braces & pretty-printing)
            var fieldMatches = Regex.Matches(json, "\"fields\"\\s*:\\s*\\{([\\s\\S]*?)\\}\\s*,\\s*\"createTime\"");
            if (fieldMatches.Count == 0)
            {
                fieldMatches = Regex.Matches(json, "\"fields\"\\s*:\\s*\\{([\\s\\S]*?)\\}\\s*\\}");
            }

            for (int i = 0; i < fieldMatches.Count; i++)
            {
                string block = fieldMatches[i].Groups[1].Value;

                string ExtractString(string fieldName)
                {
                    var m = Regex.Match(block, $"\"{fieldName}\"\\s*:\\s*{{\\s*\"stringValue\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    return m.Success ? m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\") : "";
                }

                long ExtractInteger(string fieldName)
                {
                    var m = Regex.Match(block, $"\"{fieldName}\"\\s*:\\s*{{\\s*\"(?:integerValue|doubleValue)\"\\s*:\\s*\"?(\\d+)(?:\\.\\d+)?\"?");
                    return m.Success && long.TryParse(m.Groups[1].Value, out long val) ? val : 0;
                }

                string uid = !string.IsNullOrEmpty(ExtractString("UserId")) ? ExtractString("UserId") : ExtractString("userId");
                string displayName = !string.IsNullOrEmpty(ExtractString("DisplayName")) ? ExtractString("DisplayName") : ExtractString("displayName");
                if (string.IsNullOrEmpty(displayName)) continue;

                var patron = new CommunityPatronModel
                {
                    UserId = uid,
                    DisplayName = displayName,
                    Tier = "Official Supporter",
                    Amount = !string.IsNullOrEmpty(ExtractString("Amount")) ? ExtractString("Amount") : ExtractString("amount"),
                    Timestamp = ExtractInteger("Timestamp") > 0 ? ExtractInteger("Timestamp") : ExtractInteger("timestamp")
                };

                list.Add(patron);
            }

            // Sort newest contributors first so the latest supporters always shine at the top!
            list.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
            return list;
        }

        private string BuildFirestoreDocumentJson(CommunityPatronModel p)
        {
            var sb = new StringBuilder();
            sb.Append("{\"fields\":{");
            sb.Append($"\"UserId\":{{\"stringValue\":\"{Escape(p.UserId)}\"}},");
            sb.Append($"\"DisplayName\":{{\"stringValue\":\"{Escape(p.DisplayName)}\"}},");
            sb.Append($"\"Tier\":{{\"stringValue\":\"{Escape(p.Tier)}\"}},");
            sb.Append($"\"Amount\":{{\"stringValue\":\"{Escape(p.Amount)}\"}},");
            sb.Append($"\"Timestamp\":{{\"integerValue\":\"{p.Timestamp}\"}}");
            sb.Append("}}");
            return sb.ToString();
        }

        private string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        [Serializable]
        private class PatronListWrapper
        {
            public List<CommunityPatronModel> Items;
        }

        #endregion
    }
}
