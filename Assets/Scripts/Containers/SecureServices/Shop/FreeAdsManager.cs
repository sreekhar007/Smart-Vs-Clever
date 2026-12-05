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
    /// Manages the 5-Tier Daily Rewarded Video Ad progression and coin payouts.
    /// Resets daily at 00:00 UTC.
    /// Tiers:
    /// 1. 100 Coins - 1 Ad
    /// 2. 150 Coins - 2 Ads
    /// 3. 200 Coins - 2 Ads
    /// 4. 250 Coins - 3 Ads
    /// 5. 300 Coins - 4 Ads
    /// </summary>
    public class FreeAdsManager : MonoBehaviour
    {
        public static FreeAdsManager Instance { get; private set; }

        public static readonly FreeAdTier[] Tiers = new FreeAdTier[]
        {
            new FreeAdTier(0, 100, 1),
            new FreeAdTier(1, 150, 2),
            new FreeAdTier(2, 200, 2),
            new FreeAdTier(3, 250, 3),
            new FreeAdTier(4, 300, 4)
        };

        public event Action<int, int> OnTierProgressUpdated; // (tierIndex, adsWatched)
        public event Action<int, int> OnTierClaimed; // (tierIndex, coinsAwarded)

        private const string PrefsPrefixProgress = "CVS_FreeAd_Progress_";
        private const string PrefsPrefixClaimed = "CVS_FreeAd_Claimed_";
        private const string CloudFunctionsBaseUrl = "https://us-central1-smartvsclever.cloudfunctions.net";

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
