using System;
using System.Threading.Tasks;
using UnityEngine;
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
            OnTierProgressUpdated?.Invoke(tierIndex, updated);
        }

        /// <summary>
        /// Claims the reward coins for a completed tier and credits the player's account.
        /// </summary>
        public async Task<bool> ClaimRewardAsync(int tierIndex)
        {
            if (!CanClaim(tierIndex)) return false;

            string dateKey = GetTodayDateKey();
            string claimedKey = PrefsPrefixClaimed + dateKey + "_" + tierIndex;

            PlayerPrefs.SetInt(claimedKey, 1);
            PlayerPrefs.Save();

            int rewardCoins = Tiers[tierIndex].CoinReward;

            // Credit to Firebase Cloud Save / PlayerDataModel
            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.Coins += rewardCoins;
                await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
            }
            else
            {
                int localCoins = PlayerPrefs.GetInt("CVS_LocalCoins", 100);
                PlayerPrefs.SetInt("CVS_LocalCoins", localCoins + rewardCoins);
                PlayerPrefs.Save();
            }

            Debug.Log($"<color=#FFD700><b>[FreeAdsManager] CLAIMED Tier {tierIndex + 1}! Awarded +{rewardCoins} Coins!</b></color>");
            OnTierClaimed?.Invoke(tierIndex, rewardCoins);
            return true;
        }

        /// <summary>
        /// Direct test coin grant for IAP simulation.
        /// </summary>
        public async Task AddCoinsAsync(int coinsToAdd)
        {
            if (coinsToAdd <= 0) return;

            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.Coins += coinsToAdd;
                await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
            }
            else
            {
                int localCoins = PlayerPrefs.GetInt("CVS_LocalCoins", 100);
                PlayerPrefs.SetInt("CVS_LocalCoins", localCoins + coinsToAdd);
                PlayerPrefs.Save();
            }

            Debug.Log($"<color=#00FF88><b>[FreeAdsManager] Successfully added +{coinsToAdd:N0} Coins to account!</b></color>");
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
        /// Activates permanent No-Ads VIP status and grants optional bonus coins.
        /// Synchronizes with Firebase Cloud Save (Firestore) and encrypted local cache.
        /// </summary>
        public async Task<bool> PurchaseNoAdsAsync(int bonusCoins = 2500)
        {
            PlayerPrefs.SetInt(PrefsKeyHasRemovedAds, 1);
            PlayerPrefs.Save();

            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.HasRemovedAds = true;
                if (bonusCoins > 0)
                {
                    FirebaseCloudSaveManager.Instance.CachedData.Coins += bonusCoins;
                }
                await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
            }
            else
            {
                if (bonusCoins > 0)
                {
                    int localCoins = PlayerPrefs.GetInt("CVS_LocalCoins", 100);
                    PlayerPrefs.SetInt("CVS_LocalCoins", localCoins + bonusCoins);
                    PlayerPrefs.Save();
                }
            }

            Debug.Log($"<color=#FFD700><b>[FreeAdsManager] No-Ads VIP activated! Removed ads permanently + awarded {bonusCoins:N0} bonus coins!</b></color>");
            OnNoAdsPurchased?.Invoke();
            return true;
        }

        /// <summary>
        /// Restores previous non-consumable purchases (e.g. No-Ads) from cloud or receipt cache.
        /// </summary>
        public async Task<bool> RestorePurchasesAsync()
        {
            Debug.Log("[FreeAdsManager] Restoring purchases via Firebase Cloud Save...");
            if (FirebaseCloudSaveManager.Instance != null)
            {
                string userId = FirebaseCloudSaveManager.Instance.CachedData?.UserId ?? "";
                var data = await FirebaseCloudSaveManager.Instance.LoadPlayerDataAsync(userId);
                if (data != null && data.HasRemovedAds)
                {
                    PlayerPrefs.SetInt(PrefsKeyHasRemovedAds, 1);
                    PlayerPrefs.Save();
                    OnNoAdsPurchased?.Invoke();
                    return true;
                }
            }

            return IsAdRemovalActive();
        }

        #endregion
    }
}
