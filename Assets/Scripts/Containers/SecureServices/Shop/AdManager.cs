using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CleverVsSmart.Containers.SecureServices.Auth;
using CleverVsSmart.Containers.SecureServices.CloudData;
using UnityEngine;
using UnityEngine.Networking;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    public enum PlayerBehaviorSegment
    {
        NoAdsVIP,
        PayerSupporter,
        NewPlayerOnboarding,
        AtRiskChurn,
        SeriousCompetitive,
        CasualTimePass
    }

    public enum AdDecisionReason
    {
        BypassedNoAdsVIP,          // Player owns permanent No-Ads VIP pack
        SupporterPostPurchaseGrace,// Within 24h ad-free grace after buying IAP or donating
        NewPlayerGracePeriod,      // Within first 3 lifetime matches or < 10 min playtime
        AtRiskPlayerProtection,    // Returning after >24h gap, quit mid-match, or churn buffer active
        LossStreakProtection,      // Player lost 2+ matches in a row (rage-quit prevention)
        RewardedAdImmunity,        // Player voluntarily watched a rewarded ad within last 3 minutes
        IntervalNotMet,            // Segment's match interval not reached yet
        CooldownNotMet,            // Segment's minimum cooldown seconds not met yet
        ShowAd                     // All behavioral & cadence checks satisfied
    }

    /// <summary>
    /// Full Behavior-Adaptive Ad Engine & Real-Time Firebase Telemetry Synchronizer.
    /// Automatically classifies every player into 6 live behavioral segments based on:
    /// - Playtime, session frequency & return gaps
    /// - Match seriousness (online play ratio, average coin bid, forfeits, loss streaks)
    /// - Monetization & Support (No-Ads VIP, Coin IAP buyers, Settings Donations, Rewarded Ad watchers)
    /// Syncs behavioral metrics and itemized purchase/donation history directly to Firebase Blaze Cloud Functions.
    /// </summary>
    public static class AdManager
    {
        private const string CloudFunctionsBaseUrl = "https://us-central1-smartvsclever.cloudfunctions.net";
        private const string FirebaseProjectId = "smartvsclever";

        public const string PrefsKeyLifetimeMatches = "CVS_LifetimeMatches";
        public const string PrefsKeyOnlineMatches = "CVS_OnlineMatches";
        public const string PrefsKeyOfflineMatches = "CVS_OfflineMatches";
        public const string PrefsKeyMatchesSinceAd = "CVS_MatchesSinceAd";
        public const string PrefsKeyLossStreak = "CVS_LossStreak";
        public const string PrefsKeyAtRiskBuffer = "CVS_AtRiskBuffer";
        public const string PrefsKeyLastSessionTime = "CVS_LastSessionTime";
        public const string PrefsKeyLastSessionMatches = "CVS_LastSessionMatches";
        public const string PrefsKeyTotalSessions = "CVS_TotalSessions";
        public const string PrefsKeyTotalPlayMinutes = "CVS_TotalPlayMinutes";
        public const string PrefsKeyTotalBidsCount = "CVS_TotalBidsCount";
        public const string PrefsKeyTotalBidsSum = "CVS_TotalBidsSum";
        public const string PrefsKeyHighestBid = "CVS_HighestBid";
        public const string PrefsKeyForfeitCount = "CVS_ForfeitCount";
        public const string PrefsKeyRewardedAdsWatched = "CVS_RewardedAdsWatched";
        public const string PrefsKeyInterstitialsShown = "CVS_InterstitialsShown";
        public const string PrefsKeyIsSupporter = "CVS_IsSupporter";
        public const string PrefsKeyLastPurchaseUtc = "CVS_LastPurchaseUtc";

        private static int _sessionMatches = 0;
        private static float _sessionStartRealtime = 0f;
        private static float _lastCommittedRealtime = 0f;
        private static float _lastAdShownTime = -9999f;
        private static float _lastRewardedAdTime = -9999f;
        private static float _lastBehaviorSyncTime = -9999f;

        private const float RewardedAdImmunitySeconds = 180f;   // 3 min interstitial immunity after voluntary rewarded ad
        private const long SupporterGraceSeconds = 86400;       // 24h ad-free grace after any IAP or donation

        public static bool HasRemovedAds => FreeAdsManager.IsAdRemovalActive();
        public static bool IsSupporter => PlayerPrefs.GetInt(PrefsKeyIsSupporter, 0) == 1 || HasRemovedAds;
        public static int LifetimeMatchesCompleted => PlayerPrefs.GetInt(PrefsKeyLifetimeMatches, 0);
        public static int OnlineMatchesCompleted => PlayerPrefs.GetInt(PrefsKeyOnlineMatches, 0);
        public static int OfflineMatchesCompleted => PlayerPrefs.GetInt(PrefsKeyOfflineMatches, 0);
        public static int SessionMatchesCompleted => _sessionMatches;
        public static int MatchesSinceLastAd => PlayerPrefs.GetInt(PrefsKeyMatchesSinceAd, 0);
        public static int LossStreak => PlayerPrefs.GetInt(PrefsKeyLossStreak, 0);
        public static int AtRiskBufferRemaining => PlayerPrefs.GetInt(PrefsKeyAtRiskBuffer, 0);
        public static int TotalSessions => PlayerPrefs.GetInt(PrefsKeyTotalSessions, 1);
        public static float TotalPlayMinutes => PlayerPrefs.GetFloat(PrefsKeyTotalPlayMinutes, 0f) + Mathf.Max(0f, (Time.realtimeSinceStartup - _lastCommittedRealtime) / 60f);
        public static float AvgSessionMinutes => TotalSessions > 0 ? TotalPlayMinutes / TotalSessions : TotalPlayMinutes;
        public static int AvgBidCoins
        {
            get
            {
                int count = PlayerPrefs.GetInt(PrefsKeyTotalBidsCount, 0);
                return count > 0 ? PlayerPrefs.GetInt(PrefsKeyTotalBidsSum, 0) / count : 0;
            }
        }
        public static int HighestBidCoins => PlayerPrefs.GetInt(PrefsKeyHighestBid, 0);
        public static int ForfeitCount => PlayerPrefs.GetInt(PrefsKeyForfeitCount, 0);
        public static int RewardedAdsWatched => PlayerPrefs.GetInt(PrefsKeyRewardedAdsWatched, 0);
        public static int InterstitialsShown => PlayerPrefs.GetInt(PrefsKeyInterstitialsShown, 0);

        public static PlayerBehaviorSegment CurrentSegment => ClassifyPlayerSegment();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitLifecycle()
        {
            _sessionMatches = 0;
            _sessionStartRealtime = Time.realtimeSinceStartup;
            _lastCommittedRealtime = _sessionStartRealtime;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long lastSessionTime = GetLong(PrefsKeyLastSessionTime, 0);
            int prevSessionMatches = PlayerPrefs.GetInt(PrefsKeyLastSessionMatches, 0);

            int sessions = PlayerPrefs.GetInt(PrefsKeyTotalSessions, 0) + 1;
            PlayerPrefs.SetInt(PrefsKeyTotalSessions, sessions);

            bool isLongGap = (lastSessionTime > 0 && (now - lastSessionTime) > 86400);
            bool isShortSessionChurn = (prevSessionMatches <= 1 && LifetimeMatchesCompleted > 0);

            if (isLongGap || isShortSessionChurn)
            {
                PlayerPrefs.SetInt(PrefsKeyAtRiskBuffer, 2);
                Debug.Log($"<color=#FFCC00>[AdManager] At-Risk behavior detected (Gap={isLongGap}, PrevMatches={prevSessionMatches}). Granted 2-match protection buffer.</color>");
            }

            SetLong(PrefsKeyLastSessionTime, now);
            PlayerPrefs.Save();

            var go = new GameObject("[AdManagerLifecycle]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<AdManagerLifecycleHook>();
        }

        public static void CommitElapsedPlaytime()
        {
            float deltaMin = Mathf.Max(0f, (Time.realtimeSinceStartup - _lastCommittedRealtime) / 60f);
            _lastCommittedRealtime = Time.realtimeSinceStartup;
            if (deltaMin > 0.01f)
            {
                float updated = PlayerPrefs.GetFloat(PrefsKeyTotalPlayMinutes, 0f) + deltaMin;
                PlayerPrefs.SetFloat(PrefsKeyTotalPlayMinutes, updated);
            }
        }

        public static void OnSessionEnd()
        {
            CommitElapsedPlaytime();
            PlayerPrefs.SetInt(PrefsKeyLastSessionMatches, _sessionMatches);
            SetLong(PrefsKeyLastSessionTime, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            PlayerPrefs.Save();
            _ = SyncBehaviorToFirebaseAsync(0, 0);
            Debug.Log($"[AdManager] Session paused/ended. Segment={CurrentSegment}, PlayMinutes={TotalPlayMinutes:F1}, Matches={_sessionMatches}");
        }

        /// <summary>
        /// Hydrates permanent No-Ads VIP & Supporter entitlements from Firebase users/{uid}
        /// so reinstalls immediately restore ad immunity.
        /// </summary>
        public static async Task SyncEntitlementsFromFirebaseAsync()
        {
            string uid = ResolveUid();
            if (string.IsNullOrEmpty(uid)) return;

            string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/users/{Uri.EscapeDataString(uid)}";
            try
            {
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();
                    if (req.result != UnityWebRequest.Result.Success) return;

                    string json = req.downloadHandler.text;
                    if (Regex.IsMatch(json, "\"hasRemovedAds\"\\s*:\\s*\\{\\s*\"booleanValue\"\\s*:\\s*true", RegexOptions.IgnoreCase))
                    {
                        PlayerPrefs.SetInt(FreeAdsManager.PrefsKeyHasRemovedAds, 1);
                        PlayerPrefs.SetInt(PrefsKeyIsSupporter, 1);
                    }
                    if (Regex.IsMatch(json, "\"isSupporter\"\\s*:\\s*\\{\\s*\"booleanValue\"\\s*:\\s*true", RegexOptions.IgnoreCase))
                    {
                        PlayerPrefs.SetInt(PrefsKeyIsSupporter, 1);
                    }
                    var mLastPur = Regex.Match(json, "\"lastPurchaseUtc\"\\s*:\\s*\\{\\s*\"integerValue\"\\s*:\\s*\"(\\d+)\"");
                    if (mLastPur.Success && long.TryParse(mLastPur.Groups[1].Value, out long lpUtc))
                    {
                        SetLong(PrefsKeyLastPurchaseUtc, lpUtc);
                    }
                    PlayerPrefs.Save();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AdManager] Entitlement hydration warning: {ex.Message}");
            }
        }

        /// <summary>
        /// Records a player's pre-match coin bid so the Behavioral Engine knows whether they play competitively or casually.
        /// </summary>
        public static void RecordMatchBid(int bidCoins)
        {
            if (bidCoins <= 0) return;
            PlayerPrefs.SetInt(PrefsKeyTotalBidsCount, PlayerPrefs.GetInt(PrefsKeyTotalBidsCount, 0) + 1);
            PlayerPrefs.SetInt(PrefsKeyTotalBidsSum, PlayerPrefs.GetInt(PrefsKeyTotalBidsSum, 0) + bidCoins);
            if (bidCoins > HighestBidCoins)
            {
                PlayerPrefs.SetInt(PrefsKeyHighestBid, bidCoins);
            }
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Records match completion, updates behavioral profile, and syncs live telemetry to Firebase.
        /// </summary>
        public static void RecordMatchFinished(bool isWinner, bool isOnline = false, bool wasForfeit = false)
        {
            CommitElapsedPlaytime();

            int lifetime = LifetimeMatchesCompleted + 1;
            PlayerPrefs.SetInt(PrefsKeyLifetimeMatches, lifetime);

            if (isOnline) PlayerPrefs.SetInt(PrefsKeyOnlineMatches, OnlineMatchesCompleted + 1);
            else PlayerPrefs.SetInt(PrefsKeyOfflineMatches, OfflineMatchesCompleted + 1);

            _sessionMatches++;
            PlayerPrefs.SetInt(PrefsKeyLastSessionMatches, _sessionMatches);
            PlayerPrefs.SetInt(PrefsKeyMatchesSinceAd, MatchesSinceLastAd + 1);

            if (wasForfeit)
            {
                PlayerPrefs.SetInt(PrefsKeyForfeitCount, ForfeitCount + 1);
                PlayerPrefs.SetInt(PrefsKeyAtRiskBuffer, Mathf.Max(AtRiskBufferRemaining, 2));
            }

            if (isWinner)
            {
                PlayerPrefs.SetInt(PrefsKeyLossStreak, 0);
            }
            else
            {
                PlayerPrefs.SetInt(PrefsKeyLossStreak, LossStreak + 1);
            }

            int buffer = AtRiskBufferRemaining;
            if (buffer > 0 && !wasForfeit)
            {
                PlayerPrefs.SetInt(PrefsKeyAtRiskBuffer, buffer - 1);
            }

            PlayerPrefs.Save();

            Debug.Log($"<color=#00FF88>[AdManager] Match Recorded | Segment={CurrentSegment} | Lifetime={lifetime} (Online={OnlineMatchesCompleted}) | PlayMin={TotalPlayMinutes:F1} | AvgBid={AvgBidCoins} | LossStreak={LossStreak}</color>");
            _ = SyncBehaviorToFirebaseAsync(0, 0);
        }

        /// <summary>
        /// Called whenever a player voluntarily finishes a Rewarded Video Ad.
        /// Grants 3-minute interstitial immunity and syncs to Firebase.
        /// </summary>
        public static void RecordRewardedAdWatched()
        {
            _lastRewardedAdTime = Time.realtimeSinceStartup;
            PlayerPrefs.SetInt(PrefsKeyMatchesSinceAd, 0);
            PlayerPrefs.SetInt(PrefsKeyRewardedAdsWatched, RewardedAdsWatched + 1);
            PlayerPrefs.Save();

            Debug.Log($"<color=#FFD700>[AdManager] Voluntary Rewarded Ad recorded (Total={RewardedAdsWatched}). Granted 3-min interstitial immunity.</color>");
            _ = SyncBehaviorToFirebaseAsync(deltaInterstitials: 0, deltaRewarded: 1);
        }

        /// <summary>
        /// Logs any IAP Coin purchase, No-Ads VIP unlock, or Settings Donation directly to Firebase
        /// (users/{uid}/purchase_history + users/{uid} + analytics/revenue_summary) and grants Supporter Shield / VIP.
        /// </summary>
        public static async Task<bool> RecordPurchaseOrDonationAsync(
            string productId,
            string purchaseType,
            float amountUsd,
            int coinsGranted = 0,
            bool grantsNoAds = false,
            string transactionId = "",
            string currency = "USD")
        {
            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            PlayerPrefs.SetInt(PrefsKeyIsSupporter, 1);
            SetLong(PrefsKeyLastPurchaseUtc, nowUtc);
            if (grantsNoAds || purchaseType == "no_ads_vip")
            {
                PlayerPrefs.SetInt(FreeAdsManager.PrefsKeyHasRemovedAds, 1);
            }
            PlayerPrefs.Save();

            string uid = ResolveUid();
            string displayName = ResolveDisplayName();
            string txId = string.IsNullOrEmpty(transactionId) ? $"tx_{nowUtc}_{UnityEngine.Random.Range(1000, 9999)}" : transactionId;

            string url = $"{CloudFunctionsBaseUrl}/recordPurchaseHistory";
            string json = $"{{\"uid\":\"{EscapeJson(uid)}\",\"displayName\":\"{EscapeJson(displayName)}\",\"productId\":\"{EscapeJson(productId)}\"," +
                          $"\"purchaseType\":\"{EscapeJson(purchaseType)}\",\"amountUsd\":{amountUsd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}," +
                          $"\"currency\":\"{EscapeJson(currency)}\",\"coinsGranted\":{coinsGranted},\"grantsNoAds\":{(grantsNoAds ? "true" : "false")}," +
                          $"\"transactionId\":\"{EscapeJson(txId)}\",\"platform\":\"{EscapeJson(Application.platform.ToString())}\"}}";

            var (ok, resp) = await SendJsonPostAsync(url, json);
            if (ok)
            {
                var mCoins = Regex.Match(resp, "\"coins\"\\s*:\\s*(-?\\d+)");
                if (mCoins.Success && int.TryParse(mCoins.Groups[1].Value, out int serverCoins))
                {
                    FirebaseEconomyService.Instance?.ApplyServerCoinsUpdate(serverCoins);
                }
                Debug.Log($"<color=#33FF99>[AdManager] Purchase/Donation logged to Firebase! Product={productId}, Type={purchaseType}, USD={amountUsd:F2}, Coins=+{coinsGranted}</color>");
                _ = SyncBehaviorToFirebaseAsync(0, 0);
                return true;
            }

            Debug.LogWarning($"[AdManager] Failed to log purchase to Firebase: {resp}");
            return false;
        }

        /// <summary>
        /// Dynamically classifies the player into one of 6 live behavioral segments.
        /// </summary>
        public static PlayerBehaviorSegment ClassifyPlayerSegment()
        {
            if (HasRemovedAds) return PlayerBehaviorSegment.NoAdsVIP;
            if (IsSupporter) return PlayerBehaviorSegment.PayerSupporter;
            if (LifetimeMatchesCompleted <= 3 || TotalPlayMinutes < 10f) return PlayerBehaviorSegment.NewPlayerOnboarding;
            if (AtRiskBufferRemaining > 0 || LossStreak >= 2) return PlayerBehaviorSegment.AtRiskChurn;

            int total = Mathf.Max(1, LifetimeMatchesCompleted);
            float onlineRatio = (float)OnlineMatchesCompleted / total;
            bool isSerious = TotalPlayMinutes >= 15f && (AvgBidCoins >= 50 || onlineRatio >= 0.5f || AvgSessionMinutes >= 8f);
            return isSerious ? PlayerBehaviorSegment.SeriousCompetitive : PlayerBehaviorSegment.CasualTimePass;
        }

        /// <summary>
        /// Evaluates live behavioral segment and pacing rules to decide if a post-match interstitial should show.
        /// </summary>
        public static bool ShouldShowPostMatchAd(out AdDecisionReason reason)
        {
            if (HasRemovedAds)
            {
                reason = AdDecisionReason.BypassedNoAdsVIP;
                return false;
            }

            long lastPurUtc = GetLong(PrefsKeyLastPurchaseUtc, 0);
            if (lastPurUtc > 0 && (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - lastPurUtc) < SupporterGraceSeconds)
            {
                reason = AdDecisionReason.SupporterPostPurchaseGrace;
                return false;
            }

            if (LifetimeMatchesCompleted <= 3 || TotalPlayMinutes < 10f)
            {
                reason = AdDecisionReason.NewPlayerGracePeriod;
                return false;
            }

            if (AtRiskBufferRemaining > 0)
            {
                reason = AdDecisionReason.AtRiskPlayerProtection;
                return false;
            }

            if (LossStreak >= 2)
            {
                reason = AdDecisionReason.LossStreakProtection;
                return false;
            }

            if (Time.realtimeSinceStartup - _lastRewardedAdTime < RewardedAdImmunitySeconds)
            {
                reason = AdDecisionReason.RewardedAdImmunity;
                return false;
            }

            // Dynamic cadence & cooldown tailored to the player's live behavioral segment
            int requiredMatches;
            float requiredCooldownSec;
            switch (ClassifyPlayerSegment())
            {
                case PlayerBehaviorSegment.PayerSupporter:
                    requiredMatches = 4;
                    requiredCooldownSec = 300f; // 5 min
                    break;
                case PlayerBehaviorSegment.SeriousCompetitive:
                    requiredMatches = 3;
                    requiredCooldownSec = 180f; // 3 min
                    break;
                default: // CasualTimePass
                    requiredMatches = 2;
                    requiredCooldownSec = 120f; // 2 min
                    break;
            }

            if (MatchesSinceLastAd < requiredMatches)
            {
                reason = AdDecisionReason.IntervalNotMet;
                return false;
            }

            if (Time.realtimeSinceStartup - _lastAdShownTime < requiredCooldownSec)
            {
                reason = AdDecisionReason.CooldownNotMet;
                return false;
            }

            reason = AdDecisionReason.ShowAd;
            return true;
        }

        /// <summary>
        /// Attempts to show a behaviorally-paced post-match interstitial ad.
        /// </summary>
        public static void TryShowPostMatchAd(Action onTransitionNext)
        {
            if (ShouldShowPostMatchAd(out var reason))
            {
                Debug.Log($"<color=#FFD700><b>[AdManager] Showing post-match Interstitial! Segment={CurrentSegment}, Reason={reason}</b></color>");
                _lastAdShownTime = Time.realtimeSinceStartup;
                PlayerPrefs.SetInt(PrefsKeyMatchesSinceAd, 0);
                PlayerPrefs.SetInt(PrefsKeyInterstitialsShown, InterstitialsShown + 1);
                PlayerPrefs.Save();

                _ = SyncBehaviorToFirebaseAsync(deltaInterstitials: 1, deltaRewarded: 0);
                ShowInterstitialIfAllowed("post_match", onTransitionNext);
            }
            else
            {
                Debug.Log($"<color=#00E5FF>[AdManager] Post-match ad skipped | Segment={CurrentSegment} | Reason={reason}</color>");
                onTransitionNext?.Invoke();
            }
        }

        public static void ShowInterstitialIfAllowed(string placementTag = "general", Action onClosed = null)
        {
            if (HasRemovedAds)
            {
                onClosed?.Invoke();
                return;
            }

            if (LevelPlayMediationService.Instance != null)
            {
                LevelPlayMediationService.Instance.ShowInterstitialAd(placementTag, onClosed);
            }
            else
            {
                onClosed?.Invoke();
            }
        }

        /// <summary>
        /// Pushes the player's live behavioral metrics & segment to Firebase Cloud Functions (player_analytics/{uid} + users/{uid}).
        /// </summary>
        public static async Task SyncBehaviorToFirebaseAsync(int deltaInterstitials, int deltaRewarded)
        {
            // Smart 30s debounce for routine syncs (always flush immediately when an ad event occurred)
            if (deltaInterstitials == 0 && deltaRewarded == 0 && (Time.realtimeSinceStartup - _lastBehaviorSyncTime) < 30f)
            {
                return;
            }
            _lastBehaviorSyncTime = Time.realtimeSinceStartup;

            string uid = ResolveUid();
            if (string.IsNullOrEmpty(uid)) return;

            string displayName = ResolveDisplayName();
            string tz = TimeZoneInfo.Local.Id;
            string url = $"{CloudFunctionsBaseUrl}/syncPlayerBehavior";

            string json = $"{{\"uid\":\"{EscapeJson(uid)}\",\"displayName\":\"{EscapeJson(displayName)}\"," +
                          $"\"behaviorSegment\":\"{CurrentSegment}\"," +
                          $"\"totalSessions\":{TotalSessions}," +
                          $"\"totalPlayMinutes\":{TotalPlayMinutes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}," +
                          $"\"avgSessionMinutes\":{AvgSessionMinutes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}," +
                          $"\"lifetimeMatches\":{LifetimeMatchesCompleted}," +
                          $"\"onlineMatches\":{OnlineMatchesCompleted}," +
                          $"\"offlineMatches\":{OfflineMatchesCompleted}," +
                          $"\"avgBidCoins\":{AvgBidCoins}," +
                          $"\"highestBidCoins\":{HighestBidCoins}," +
                          $"\"forfeitCount\":{ForfeitCount}," +
                          $"\"lossStreak\":{LossStreak}," +
                          $"\"rewardedAdsWatched\":{RewardedAdsWatched}," +
                          $"\"interstitialAdsShown\":{InterstitialsShown}," +
                          $"\"deltaInterstitials\":{deltaInterstitials}," +
                          $"\"deltaRewarded\":{deltaRewarded}," +
                          $"\"timezone\":\"{EscapeJson(tz)}\"," +
                          $"\"platform\":\"{EscapeJson(Application.platform.ToString())}\"}}";

            await SendJsonPostAsync(url, json);
        }

        private static string ResolveUid()
        {
            if (FirebaseEconomyService.Instance != null)
                return FirebaseEconomyService.Instance.ResolvePlayerUid();
            if (GoogleFirebaseAuthManager.Instance?.CurrentUser != null && !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.UserId))
                return GoogleFirebaseAuthManager.Instance.CurrentUser.UserId;
            return "";
        }

        private static string ResolveDisplayName()
        {
            if (FirebaseEconomyService.Instance != null)
                return FirebaseEconomyService.Instance.ResolveDisplayName();
            return GoogleFirebaseAuthManager.Instance?.CurrentUser?.DisplayName ?? "Player";
        }

        private static async Task<(bool, string)> SendJsonPostAsync(string url, string jsonBody)
        {
            try
            {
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
                        return (true, req.downloadHandler.text);
                    return (false, req.error);
                }
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", " ");
        }

        private static long GetLong(string key, long fallback)
        {
            string val = PlayerPrefs.GetString(key, "");
            return long.TryParse(val, out long result) ? result : fallback;
        }

        private static void SetLong(string key, long value)
        {
            PlayerPrefs.SetString(key, value.ToString());
        }
    }

    public class AdManagerLifecycleHook : MonoBehaviour
    {
        private bool _syncedEntitlements = false;

        private async void Start()
        {
            await Task.Delay(2500);
            if (!_syncedEntitlements)
            {
                _syncedEntitlements = true;
                await AdManager.SyncEntitlementsFromFirebaseAsync();
            }
        }

        private void OnApplicationQuit()
        {
            AdManager.OnSessionEnd();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                AdManager.OnSessionEnd();
            }
        }
    }
}
