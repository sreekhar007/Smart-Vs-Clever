using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using CleverVsSmart.Containers.SecureServices.CloudData;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    [Serializable]
    public class FreeAdTier
    {
        public int TierIndex;
        public int CoinReward;
        public int AdsRequired;

        public FreeAdTier(int index, int coins, int ads)
        {
            TierIndex = index;
            CoinReward = coins;
            AdsRequired = ads;
        }
    }

    /// <summary>
    /// Manages the 5 Daily Rewarded Video Ads (40 Coins per Ad = 200 Coins/day — Anti-Inflation Economy).
    /// Resets daily at 00:00 UTC and credits coins server-authoritatively via Firebase Cloud Functions.
    /// </summary>
    public class FreeAdsManager : MonoBehaviour
    {
        public static FreeAdsManager Instance { get; private set; }

        public static readonly FreeAdTier[] Tiers = new FreeAdTier[]
        {
            new FreeAdTier(0, 40, 1),
            new FreeAdTier(1, 40, 1),
            new FreeAdTier(2, 40, 1),
            new FreeAdTier(3, 40, 1),
            new FreeAdTier(4, 40, 1)
        };

        public event Action<int, int> OnTierProgressUpdated; // (tierIndex, adsWatched)
        public event Action<int, int> OnTierClaimed; // (tierIndex, coinsAwarded)
        public event Action OnCloudSyncCompleted;

        public int LifetimeAdsWatched { get; private set; } = 0;
        public int LifetimeFreeAdCoins { get; private set; } = 0;

        private const string FirebaseProjectId = "smartvsclever";
        private const string PrefsPrefixProgress = "CVS_FreeAd_Progress_";
        private const string PrefsPrefixClaimed = "CVS_FreeAd_Claimed_";
        private const string CloudFunctionsBaseUrl = "https://us-central1-smartvsclever.cloudfunctions.net";
        private bool _isSyncingFromCloud = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<FreeAdsManager>() == null)
            {
                var go = new GameObject("[FreeAdsManager]");
                go.AddComponent<FreeAdsManager>();
            }
        }

        private async void Start()
        {
            await SyncDailyAdsFromFirebaseAsync();
        }

        /// <summary>
        /// O(1) single-document fetch from Firebase users/{uid} so daily claimed ad slots,
        /// today's ad count, and lifetime free-ad coins are 100% authoritative across reinstalls & devices!
        /// </summary>
        public async Task SyncDailyAdsFromFirebaseAsync()
        {
            if (_isSyncingFromCloud) return;
            if (Application.internetReachability == NetworkReachability.NotReachable) return;

            string uid = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.ResolvePlayerUid() : "";
            if (string.IsNullOrEmpty(uid)) return;

            _isSyncingFromCloud = true;
            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/users/{UnityWebRequest.EscapeURL(uid)}";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
                    {
                        string body = req.downloadHandler.text;
                        string todayUtc = GetTodayDateKey();

                        var dateMatch = Regex.Match(body, "\"lastRewardedAdDate\"\\s*:\\s*\\{\\s*\"stringValue\"\\s*:\\s*\"([^\"]*)\"");
                        string cloudDate = dateMatch.Success ? dateMatch.Groups[1].Value : "";

                        var lifeAdsM = Regex.Match(body, "\"rewardedAdsClaimed\"\\s*:\\s*\\{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                        if (lifeAdsM.Success && int.TryParse(lifeAdsM.Groups[1].Value, out int la)) LifetimeAdsWatched = la;

                        var lifeCoinsM = Regex.Match(body, "\"totalRewardedCoinsClaimed\"\\s*:\\s*\\{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                        if (lifeCoinsM.Success && int.TryParse(lifeCoinsM.Groups[1].Value, out int lc)) LifetimeFreeAdCoins = lc;

                        if (cloudDate == todayUtc)
                        {
                            // Extract rewardedTiersClaimedToday array values from Firestore REST JSON
                            var arrMatch = Regex.Match(body, "\"rewardedTiersClaimedToday\"\\s*:\\s*\\{\\s*\"arrayValue\"\\s*:\\s*\\{([\\s\\S]*?)\\}\\s*\\}");
                            if (arrMatch.Success)
                            {
                                var numMatches = Regex.Matches(arrMatch.Groups[1].Value, "\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
                                foreach (Match nm in numMatches)
                                {
                                    if (int.TryParse(nm.Groups[1].Value, out int tIdx) && tIdx >= 0 && tIdx < Tiers.Length)
                                    {
                                        PlayerPrefs.SetInt(PrefsPrefixProgress + todayUtc + "_" + tIdx, Tiers[tIdx].AdsRequired);
                                        PlayerPrefs.SetInt(PrefsPrefixClaimed + todayUtc + "_" + tIdx, 1);
                                    }
                                }
                                PlayerPrefs.Save();
                            }
                        }

                        OnCloudSyncCompleted?.Invoke();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FreeAdsManager] Cloud daily ads sync note: {ex.Message}");
            }
            finally
            {
                _isSyncingFromCloud = false;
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

        public string GetTodayDateKey()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-dd");
        }

        public int GetAdsWatched(int tierIndex)
        {
            string key = PrefsPrefixProgress + GetTodayDateKey() + "_" + tierIndex;
            return PlayerPrefs.GetInt(key, 0);
        }

        public bool IsTierClaimed(int tierIndex)
        {
            string key = PrefsPrefixClaimed + GetTodayDateKey() + "_" + tierIndex;
            return PlayerPrefs.GetInt(key, 0) == 1;
        }

        public bool CanClaim(int tierIndex)
        {
            if (tierIndex < 0 || tierIndex >= Tiers.Length) return false;
            if (IsTierClaimed(tierIndex)) return false;
            return GetAdsWatched(tierIndex) >= Tiers[tierIndex].AdsRequired;
        }

        /// <summary>
        /// Simulates or executes watching a rewarded ad for the specified tier.
        /// </summary>
        public void WatchAd(int tierIndex)
        {
            if (tierIndex < 0 || tierIndex >= Tiers.Length) return;
            if (IsTierClaimed(tierIndex)) return;

            string dateKey = GetTodayDateKey();
            string progressKey = PrefsPrefixProgress + dateKey + "_" + tierIndex;

            int current = PlayerPrefs.GetInt(progressKey, 0);
            int updated = Mathf.Min(current + 1, Tiers[tierIndex].AdsRequired);
            PlayerPrefs.SetInt(progressKey, updated);
            PlayerPrefs.Save();

            Debug.Log($"<color=#00FF88><b>[FreeAdsManager] Watched Ad for Tier {tierIndex + 1}! Progress: {updated}/{Tiers[tierIndex].AdsRequired}</b></color>");
            AdManager.RecordRewardedAdWatched();
            OnTierProgressUpdated?.Invoke(tierIndex, updated);
        }

        /// <summary>
        /// Claims the reward coins for a completed tier and credits the player's account via Firebase Blaze Cloud Functions.
        /// </summary>
        public async Task<bool> ClaimRewardAsync(int tierIndex)
        {
            if (!CanClaim(tierIndex)) return false;

            string dateKey = GetTodayDateKey();
            string claimedKey = PrefsPrefixClaimed + dateKey + "_" + tierIndex;
            int rewardCoins = Tiers[tierIndex].CoinReward;

            string uid = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.ResolvePlayerUid() : "";
            string displayName = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.ResolveDisplayName() : "Player";

            bool serverSuccess = false;
            if (!string.IsNullOrEmpty(uid))
            {
                try
                {
                    string url = $"{CloudFunctionsBaseUrl}/claimRewardedAdReward";
                    string safeUid = uid.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    string safeName = displayName.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    string jsonBody = $"{{\"uid\":\"{safeUid}\",\"displayName\":\"{safeName}\",\"tierIndex\":{tierIndex}}}";

                    byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
                    using (var req = new UnityWebRequest(url, "POST"))
                    {
                        req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                        req.downloadHandler = new DownloadHandlerBuffer();
                        req.SetRequestHeader("Content-Type", "application/json");
                        req.timeout = 8;
                        var op = req.SendWebRequest();
                        while (!op.isDone) await Task.Yield();
                        if (req.result == UnityWebRequest.Result.Success)
                        {
                            var mCoins = Regex.Match(req.downloadHandler.text, "\"coins\"\\s*:\\s*(-?\\d+)");
                            if (mCoins.Success && int.TryParse(mCoins.Groups[1].Value, out int serverCoins))
                            {
                                FirebaseEconomyService.Instance?.ApplyServerCoinsUpdate(serverCoins);
                            }
                            serverSuccess = true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[FreeAdsManager] Cloud rewarded claim warning: {ex.Message}");
                }
            }

            if (!serverSuccess)
            {
                Debug.LogWarning("[FreeAdsManager] Could not reach Firebase to claim rewarded ad coins. Please check internet connection.");
                return false;
            }

            PlayerPrefs.SetInt(claimedKey, 1);
            PlayerPrefs.Save();

            Debug.Log($"<color=#FFD700><b>[FreeAdsManager] CLAIMED Tier {tierIndex + 1} via Firebase! Awarded +{rewardCoins} Coins!</b></color>");
            OnTierClaimed?.Invoke(tierIndex, rewardCoins);
            return true;
        }

        /// <summary>
        /// Credits purchased coins and logs itemized IAP purchase history to Firebase Blaze.
        /// </summary>
        public async Task AddCoinsAsync(int coinsToAdd, string productId = "", float amountUsd = 0f, string purchaseType = "iap")
        {
            if (coinsToAdd <= 0) return;

            string pid = string.IsNullOrEmpty(productId) ? $"coins_pack_{coinsToAdd}" : productId;
            await AdManager.RecordPurchaseOrDonationAsync(pid, purchaseType, amountUsd, coinsGranted: coinsToAdd, grantsNoAds: false);
            Debug.Log($"<color=#00FF88><b>[FreeAdsManager] Server credited +{coinsToAdd:N0} Coins & logged purchase history ({pid})!</b></color>");
        }

        #region No-Ads & VIP Entitlements

        public const string PrefsKeyHasRemovedAds = "CVS_HasRemovedAds";

        public static bool IsAdRemovalActive()
        {
            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                if (FirebaseCloudSaveManager.Instance.CachedData.HasRemovedAds) return true;
            }
            return PlayerPrefs.GetInt(PrefsKeyHasRemovedAds, 0) == 1;
        }

        public bool HasRemovedAds => IsAdRemovalActive();

        public event Action OnNoAdsPurchased;

        /// <summary>
        /// Activates permanent No-Ads VIP status, grants optional bonus coins,
        /// and logs the transaction into Firebase users/{uid}/purchase_history + users/{uid}.
        /// </summary>
        public async Task<bool> PurchaseNoAdsAsync(int bonusCoins = 2500)
        {
            PlayerPrefs.SetInt(PrefsKeyHasRemovedAds, 1);
            PlayerPrefs.Save();

            await AdManager.RecordPurchaseOrDonationAsync(
                productId: "remove_ads_vip",
                purchaseType: "no_ads_vip",
                amountUsd: 2.99f,
                coinsGranted: bonusCoins,
                grantsNoAds: true);

            Debug.Log($"<color=#FFD700><b>[FreeAdsManager] No-Ads VIP activated in Firebase! Removed ads permanently + awarded {bonusCoins:N0} bonus coins!</b></color>");
            OnNoAdsPurchased?.Invoke();
            return true;
        }

        /// <summary>
        /// Restores previous non-consumable purchases (No-Ads VIP & Supporter status) directly from Firebase users/{uid}.
        /// </summary>
        public async Task<bool> RestorePurchasesAsync()
        {
            Debug.Log("[FreeAdsManager] Restoring VIP & Supporter entitlements from Firebase...");
            await AdManager.SyncEntitlementsFromFirebaseAsync();
            if (IsAdRemovalActive())
            {
                OnNoAdsPurchased?.Invoke();
                return true;
            }
            return false;
        }

        #endregion
    }
}
