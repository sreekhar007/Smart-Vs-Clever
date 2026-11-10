using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using CleverVsSmart.Containers.SecureServices.Model;

namespace CleverVsSmart.Containers.SecureServices.CloudData
{
    /// <summary>
    /// Manages player data synchronization with Firebase Firestore and AES-256 encrypted local cache.
    /// Provides SHA-256 integrity verification to detect and prevent memory tampering.
    /// </summary>
    public class FirebaseCloudSaveManager : MonoBehaviour, ICloudSaveService
    {
        public static FirebaseCloudSaveManager Instance { get; private set; }

        [Header("Configuration")]
        [SerializeField] private string firebaseProjectId = "smartvsclever";
        [SerializeField] private bool useMockInEditor = false;
        [SerializeField] private bool autoSaveOnApplicationPause = true;

        [Header("Runtime State (Read Only)")]
        [SerializeField] private PlayerDataModel cachedData;

        public PlayerDataModel CachedData => cachedData;

        public event Action<PlayerDataModel> OnDataLoaded;
        public event Action<bool, string> OnDataSaved;
        public event Action<string> OnTamperDetected;

        private const string PrefsEncryptedSaveKey = "CVS_Encrypted_CloudCache_v1";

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

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && autoSaveOnApplicationPause && cachedData != null)
            {
                Debug.Log("[FirebaseCloudSaveManager] Application paused: Auto-saving local encrypted cache...");
                SaveLocalEncryptedCache(cachedData);
            }
        }

        public async Task<PlayerDataModel> LoadPlayerDataAsync(string userId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                userId = "guest_" + SystemInfo.deviceUniqueIdentifier.Substring(0, 6);
            }

            Debug.Log($"[FirebaseCloudSaveManager] Loading data from Firestore for User: {userId}...");

#if UNITY_EDITOR
            if (useMockInEditor)
            {
                await Task.Delay(400);
                cachedData = LoadFromLocalEncryptedCache(userId);
                if (cachedData == null)
                {
                    Debug.Log("[FirebaseCloudSaveManager] [MOCK] Creating fresh profile.");
                    cachedData = CreateDefaultProfile(userId);
                    cachedData.StampChecksum();
                    SaveLocalEncryptedCache(cachedData);
                }
                OnDataLoaded?.Invoke(cachedData);
                return cachedData;
            }
#endif

            // Cloud Load Pipeline (Firestore REST v1)
            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/users/{userId}";
                using (UnityWebRequest req = UnityWebRequest.Get(url))
                {
                    req.timeout = 7;
                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        string jsonResponse = req.downloadHandler.text;
                        Debug.Log($"<color=#33FF33>[FirebaseCloudSaveManager] Firestore document retrieved successfully!</color>");
                        cachedData = ParseFirestoreJson(jsonResponse, userId);
                    }
                    else
                    {
                        Debug.LogWarning($"[FirebaseCloudSaveManager] Cloud document not found or offline ({req.responseCode}: {req.error}). Loading local cache.");
                        cachedData = LoadFromLocalEncryptedCache(userId);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[FirebaseCloudSaveManager] Cloud load exception: {ex.Message}. Using local cache.");
                cachedData = LoadFromLocalEncryptedCache(userId);
            }

            if (cachedData == null)
            {
                cachedData = CreateDefaultProfile(userId);
                cachedData.StampChecksum();
                SaveLocalEncryptedCache(cachedData);
            }
            else
            {
                if (!cachedData.ValidateChecksum())
                {
                    string warn = "[FirebaseCloudSaveManager] Warning: Checksum mismatch on loaded data.";
                    Debug.LogWarning(warn);
                    OnTamperDetected?.Invoke(warn);
                }
            }

            OnDataLoaded?.Invoke(cachedData);
            return cachedData;
        }

        public async Task<bool> SavePlayerDataAsync(PlayerDataModel data)
        {
            if (data == null)
            {
                Debug.LogError("[FirebaseCloudSaveManager] Cannot save null PlayerDataModel.");
                return false;
            }

            // 1. Check for in-memory tampering before stamping new hash
            if (!string.IsNullOrEmpty(data.TamperChecksum) && !data.ValidateChecksum())
            {
                string tamperMsg = $"[TAMPER DETECTED] Data checksum mismatch! In-memory data was modified illegally. Coins: {data.Coins}, Hash: {data.TamperChecksum}";
                Debug.LogError(tamperMsg);
                OnTamperDetected?.Invoke(tamperMsg);
                OnDataSaved?.Invoke(false, "Save aborted due to integrity check failure!");
                return false;
            }

            // 2. Authoritatively stamp new timestamp and SHA-256 checksum
            data.StampChecksum();
            cachedData = data;

            // 3. Save to AES-256 Encrypted local storage immediately
            SaveLocalEncryptedCache(data);

#if UNITY_EDITOR
            if (useMockInEditor)
            {
                await Task.Delay(300);
                Debug.Log($"[FirebaseCloudSaveManager] [MOCK] Saved locally & simulated cloud sync.");
                OnDataSaved?.Invoke(true, "Cloud save synchronized successfully (Mock).");
                return true;
            }
#endif

            // 4. Cloud Upload Pipeline (Firestore REST v1 PATCH)
            try
            {
                string firestorePayload = BuildFirestoreJson(data);
                string url = $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/users/{data.UserId}";

                using (UnityWebRequest req = new UnityWebRequest(url, "PATCH"))
                {
                    byte[] bodyRaw = Encoding.UTF8.GetBytes(firestorePayload);
                    req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 8;

                    var asyncOp = req.SendWebRequest();
                    while (!asyncOp.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        Debug.Log("<color=#33FF33><b>[FirebaseCloudSaveManager] Player data successfully written to Firebase Firestore!</b></color>");
                        OnDataSaved?.Invoke(true, "Successfully saved to Firebase Firestore Cloud!");
                        return true;
                    }
                    else
                    {
                        Debug.LogWarning($"[FirebaseCloudSaveManager] Cloud sync returned ({req.responseCode}: {req.error}), saved to local AES cache.");
                        OnDataSaved?.Invoke(true, "Saved offline (Cached).");
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[FirebaseCloudSaveManager] Save exception: {ex.Message}");
                OnDataSaved?.Invoke(false, ex.Message);
                return false;
            }
        }

        public void ClearLocalCache()
        {
            PlayerPrefs.DeleteKey(PrefsEncryptedSaveKey);
            PlayerPrefs.Save();
            cachedData = null;
            Debug.Log("[FirebaseCloudSaveManager] Local encrypted cache cleared. Resetting profile.");
        }

        public void SimulateMemoryTampering(int hackedCoinAmount)
        {
            if (cachedData == null) return;
            Debug.LogWarning($"[FirebaseCloudSaveManager] [TAMPER TEST] Injecting illegal coin value {hackedCoinAmount} (Original: {cachedData.Coins}) without updating SHA-256 checksum!");
            cachedData.Coins = hackedCoinAmount;
        }

        private void SaveLocalEncryptedCache(PlayerDataModel data)
        {
            string plainJson = JsonUtility.ToJson(data);
            string encryptedCipher = AESEncryptionUtility.Encrypt(plainJson);
            PlayerPrefs.SetString(PrefsEncryptedSaveKey, encryptedCipher);
            PlayerPrefs.Save();
        }

        private PlayerDataModel LoadFromLocalEncryptedCache(string userId)
        {
            if (!PlayerPrefs.HasKey(PrefsEncryptedSaveKey)) return null;

            string cipher = PlayerPrefs.GetString(PrefsEncryptedSaveKey);
            string plainJson = AESEncryptionUtility.Decrypt(cipher);

            if (string.IsNullOrEmpty(plainJson)) return null;

            try
            {
                return JsonUtility.FromJson<PlayerDataModel>(plainJson);
            }
            catch
            {
                return null;
            }
        }

        private PlayerDataModel CreateDefaultProfile(string userId)
        {
            return new PlayerDataModel
            {
                UserId = userId,
                DisplayName = "Player_" + UnityEngine.Random.Range(1000, 9999),
                Coins = 150,
                MatchesWon = 0,
                MatchesLost = 0,
                HasRemovedAds = false,
                Inventory = new System.Collections.Generic.List<string> { "DefaultWoodTheme" }
            };
        }

        #region Firestore Document JSON Helpers

        private string BuildFirestoreJson(PlayerDataModel d)
        {
            var sb = new StringBuilder();
            sb.Append("{\"fields\":{");
            sb.Append($"\"UserId\":{{\"stringValue\":\"{Escape(d.UserId)}\"}},");
            sb.Append($"\"DisplayName\":{{\"stringValue\":\"{Escape(d.DisplayName)}\"}},");
            sb.Append($"\"Email\":{{\"stringValue\":\"{Escape(d.Email)}\"}},");
            sb.Append($"\"Coins\":{{\"integerValue\":\"{d.Coins}\"}},");
            sb.Append($"\"MatchesWon\":{{\"integerValue\":\"{d.MatchesWon}\"}},");
            sb.Append($"\"MatchesLost\":{{\"integerValue\":\"{d.MatchesLost}\"}},");
            sb.Append($"\"HasRemovedAds\":{{\"booleanValue\":{(d.HasRemovedAds ? "true" : "false")}}},");
            sb.Append($"\"LastUpdatedTimestampUtc\":{{\"integerValue\":\"{d.LastUpdatedTimestampUtc}\"}},");
            sb.Append($"\"TamperChecksum\":{{\"stringValue\":\"{Escape(d.TamperChecksum)}\"}}");
            sb.Append("}}");
            return sb.ToString();
        }

        private PlayerDataModel ParseFirestoreJson(string json, string fallbackUserId)
        {
            if (string.IsNullOrEmpty(json)) return null;

            try
            {
                var model = new PlayerDataModel { UserId = fallbackUserId };

                string ExtractString(string fieldName)
                {
                    var m = Regex.Match(json, $"\"{fieldName}\"\\s*:\\s*{{\\s*\"stringValue\"\\s*:\\s*\"([^\"]*)\"");
                    return m.Success ? m.Groups[1].Value : "";
                }

                long ExtractInteger(string fieldName, long fallback = 0)
                {
                    var m = Regex.Match(json, $"\"{fieldName}\"\\s*:\\s*{{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                    return m.Success && long.TryParse(m.Groups[1].Value, out long val) ? val : fallback;
                }

                bool ExtractBool(string fieldName, bool fallback = false)
                {
                    var m = Regex.Match(json, $"\"{fieldName}\"\\s*:\\s*{{\\s*\"booleanValue\"\\s*:\\s*(true|false)");
                    return m.Success ? m.Groups[1].Value == "true" : fallback;
                }

                model.UserId = ExtractString("UserId");
                if (string.IsNullOrEmpty(model.UserId)) model.UserId = fallbackUserId;

                model.DisplayName = ExtractString("DisplayName");
                if (string.IsNullOrEmpty(model.DisplayName)) model.DisplayName = "Player";

                model.Email = ExtractString("Email");
                model.Coins = (int)ExtractInteger("Coins", 150);
                model.MatchesWon = (int)ExtractInteger("MatchesWon", 0);
                model.MatchesLost = (int)ExtractInteger("MatchesLost", 0);
                model.HasRemovedAds = ExtractBool("HasRemovedAds", false);
                model.LastUpdatedTimestampUtc = ExtractInteger("LastUpdatedTimestampUtc", 0);
                model.TamperChecksum = ExtractString("TamperChecksum");

                return model;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseCloudSaveManager] Firestore JSON parse fallback error: {ex.Message}");
                return null;
            }
        }

        private string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        #endregion
    }
}
