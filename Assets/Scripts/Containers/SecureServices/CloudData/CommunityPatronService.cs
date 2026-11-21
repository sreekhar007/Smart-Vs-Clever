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

        public event Action<List<CommunityPatronModel>> OnPatronsUpdated;

        private const string PrefsCacheKey = "CVS_CommunityPatrons_Cache_v1";
        private const float CacheTtlSeconds = 300f; // 5-minute TTL to minimize Firestore read costs at global scale
        private float _lastCloudFetchTime = -9999f;
        private bool _isFetching = false;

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

        public async Task<List<CommunityPatronModel>> FetchPatronsFromCloudAsync(bool forceRefresh = false)
        {
            if (_isFetching) return _cachedPatrons;

            if (!forceRefresh && _cachedPatrons != null && _cachedPatrons.Count > 0 &&
                (Time.realtimeSinceStartup - _lastCloudFetchTime) < CacheTtlSeconds)
            {
                OnPatronsUpdated?.Invoke(_cachedPatrons);
                return _cachedPatrons;
            }

            _isFetching = true;
            Debug.Log("[CommunityPatronService] Fetching dynamic community patrons from Firebase Firestore...");
            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/community_patrons?pageSize=50";
                using (UnityWebRequest req = UnityWebRequest.Get(url))
                {
                    req.timeout = 7;
                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        string json = req.downloadHandler.text;
                        var fetched = ParseFirestoreCollection(json);
                        if (fetched != null && fetched.Count > 0)
                        {
                            _cachedPatrons = fetched;
                            _lastCloudFetchTime = Time.realtimeSinceStartup;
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
                _isFetching = false;
            }

            if (_cachedPatrons == null || _cachedPatrons.Count == 0)
            {
                SeedFoundingPatrons();
            }

            OnPatronsUpdated?.Invoke(_cachedPatrons);
            return _cachedPatrons;
        }

        public async Task<bool> RegisterPatronAsync(string userId, string displayName, string tierTitle, string priceFormatted)
        {
            if (string.IsNullOrEmpty(userId)) userId = "guest_" + UnityEngine.Random.Range(1000, 9999);
            if (string.IsNullOrEmpty(displayName)) displayName = "Generous Player";

            var patron = new CommunityPatronModel
            {
                UserId = userId,
                DisplayName = displayName,
                Tier = tierTitle,
                Amount = priceFormatted,
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            // Prepend locally for immediate UI update
            _cachedPatrons.Insert(0, patron);
            SaveLocalCache();
            OnPatronsUpdated?.Invoke(_cachedPatrons);

            Debug.Log($"<color=#FFD700><b>[CommunityPatronService] Registering new Patron '{displayName}' ({tierTitle}) to Firebase...</b></color>");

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
                if (p.DisplayName.ToLowerInvariant().Contains(cleanQuery) ||
                    p.Tier.ToLowerInvariant().Contains(cleanQuery))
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
            string json = PlayerPrefs.GetString(PrefsCacheKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var wrapper = JsonUtility.FromJson<PatronListWrapper>(json);
                    if (wrapper != null && wrapper.Items != null && wrapper.Items.Count > 0)
                    {
                        _cachedPatrons = wrapper.Items;
                        return;
                    }
                }
                catch { }
            }

            SeedFoundingPatrons();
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

        private void SeedFoundingPatrons()
        {
            _cachedPatrons = new List<CommunityPatronModel>
            {
                new CommunityPatronModel { UserId = "seed_1", DisplayName = "Aarav_Sharma", Tier = "PATRON", Amount = "$9.99 / ₹799", Timestamp = 1795230000 },
                new CommunityPatronModel { UserId = "seed_2", DisplayName = "Priya_Nair", Tier = "BENEFACTOR", Amount = "$4.99 / ₹399", Timestamp = 1795220000 },
                new CommunityPatronModel { UserId = "seed_3", DisplayName = "Rohan_Verma", Tier = "SERVER FUEL", Amount = "$2.99 / ₹249", Timestamp = 1795210000 },
                new CommunityPatronModel { UserId = "seed_4", DisplayName = "Aditi_Patel", Tier = "SERVER FUEL", Amount = "$2.99 / ₹249", Timestamp = 1795200000 },
                new CommunityPatronModel { UserId = "seed_5", DisplayName = "Vikram_Raj", Tier = "CHAI TIP", Amount = "$0.99 / ₹79", Timestamp = 1795190000 },
                new CommunityPatronModel { UserId = "seed_6", DisplayName = "Karthik_M", Tier = "CHAI TIP", Amount = "$0.99 / ₹79", Timestamp = 1795180000 }
            };
            SaveLocalCache();
        }

        private List<CommunityPatronModel> ParseFirestoreCollection(string json)
        {
            var list = new List<CommunityPatronModel>();
            if (string.IsNullOrEmpty(json)) return list;

            var docMatches = Regex.Matches(json, "\"name\"\\s*:\\s*\"projects/[^\"]+/documents/community_patrons/([^\"]+)\"");
            var fieldMatches = Regex.Matches(json, "\"fields\"\\s*:\\s*\\{([\\s\\S]*?)\\}\\}");

            for (int i = 0; i < fieldMatches.Count; i++)
            {
                string block = fieldMatches[i].Groups[1].Value;

                string ExtractString(string fieldName)
                {
                    var m = Regex.Match(block, $"\"{fieldName}\"\\s*:\\s*{{\\s*\"stringValue\"\\s*:\\s*\"([^\"]*)\"");
                    return m.Success ? m.Groups[1].Value : "";
                }

                long ExtractInteger(string fieldName)
                {
                    var m = Regex.Match(block, $"\"{fieldName}\"\\s*:\\s*{{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                    return m.Success && long.TryParse(m.Groups[1].Value, out long val) ? val : 0;
                }

                var patron = new CommunityPatronModel
                {
                    UserId = ExtractString("UserId"),
                    DisplayName = ExtractString("DisplayName"),
                    Tier = ExtractString("Tier"),
                    Amount = ExtractString("Amount"),
                    Timestamp = ExtractInteger("Timestamp")
                };

                if (string.IsNullOrEmpty(patron.DisplayName)) patron.DisplayName = "Anonymous Supporter";
                if (string.IsNullOrEmpty(patron.Tier)) patron.Tier = "CHAI TIP";

                list.Add(patron);
            }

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
