using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    public enum AdDecisionReason
    {
        BypassedNoAdsVIP,          // Player purchased No-Ads VIP pack
        NewPlayerGracePeriod,      // Within first 3 lifetime matches (Day 0 onboarding)
        AtRiskPlayerProtection,    // Player frequently quits or is inactive; buffer active to retain them
        LossStreakProtection,      // Player lost 2+ matches in a row (rage-quit prevention)
        IntervalNotMet,            // Not yet 2 matches since last ad
        CooldownNotMet,            // Less than cooldown seconds since last ad
        ShowAd                     // All behavioral and cadence checks satisfied
    }

    /// <summary>
    /// Behavior-Adaptive Ad Mediation Controller for Clever vs Smart.
    /// Implements smart, player-centric ad pacing:
    /// 1. New Player Grace: 0 ads for first 3 room matches after installation.
    /// 2. Engaged Player Cadence: Shows interstitial every 2 completed matches.
    /// 3. At-Risk / Churn Protection: Detects early quitting, long absences, or loss streaks,
    ///    and temporarily suppresses ads to protect retention.
    /// 4. VIP Immunity: Players with No-Ads pack bypass 100% of interstitial and banner ads.
    /// </summary>
    public static class AdManager
    {
        public const string PrefsKeyLifetimeMatches = "CVS_LifetimeMatches";
        public const string PrefsKeyMatchesSinceAd = "CVS_MatchesSinceAd";
        public const string PrefsKeyLossStreak = "CVS_LossStreak";
        public const string PrefsKeyAtRiskBuffer = "CVS_AtRiskBuffer";
        public const string PrefsKeyLastSessionTime = "CVS_LastSessionTime";
        public const string PrefsKeyLastSessionMatches = "CVS_LastSessionMatches";

        private static int _sessionMatches = 0;
        private static float _lastAdShownTime = -9999f;
        private const float MinCooldownSeconds = 120f; // 2 minutes minimum between interstitials

        public static bool HasRemovedAds => FreeAdsManager.IsAdRemovalActive();
        public static int LifetimeMatchesCompleted => PlayerPrefs.GetInt(PrefsKeyLifetimeMatches, 0);
        public static int SessionMatchesCompleted => _sessionMatches;
        public static int MatchesSinceLastAd => PlayerPrefs.GetInt(PrefsKeyMatchesSinceAd, 0);
        public static int LossStreak => PlayerPrefs.GetInt(PrefsKeyLossStreak, 0);
        public static int AtRiskBufferRemaining => PlayerPrefs.GetInt(PrefsKeyAtRiskBuffer, 0);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitLifecycle()
        {
            _sessionMatches = 0;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long lastSessionTime = GetLong(PrefsKeyLastSessionTime, 0);
            int prevSessionMatches = PlayerPrefs.GetInt(PrefsKeyLastSessionMatches, 0);

            // Detect if player is returning after long gap (> 24 hours) or previously quit after 1 match
            bool isLongGap = (lastSessionTime > 0 && (now - lastSessionTime) > 86400);
            bool isShortSessionChurn = (prevSessionMatches <= 1 && LifetimeMatchesCompleted > 0);

            if (isLongGap || isShortSessionChurn)
            {
                // Give a 2-match buffer to nurture the player back into the game
                PlayerPrefs.SetInt(PrefsKeyAtRiskBuffer, 2);
                Debug.Log($"<color=#FFCC00>[AdManager] At-Risk / Casual behavior detected (Gap={isLongGap}, PrevMatches={prevSessionMatches}). Granted 2-match ad protection buffer.</color>");
            }

            SetLong(PrefsKeyLastSessionTime, now);
            PlayerPrefs.Save();

            // Spawn background lifecycle monitor
            var go = new GameObject("[AdManagerLifecycle]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<AdManagerLifecycleHook>();
        }

        public static void OnSessionEnd()
        {
            PlayerPrefs.SetInt(PrefsKeyLastSessionMatches, _sessionMatches);
            SetLong(PrefsKeyLastSessionTime, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            PlayerPrefs.Save();
            Debug.Log($"[AdManager] Session ended. Recorded {_sessionMatches} matches played.");
        }

        /// <summary>
        /// Records match completion and updates behavioral profiles.
        /// </summary>
        public static void RecordMatchFinished(bool isWinner)
        {
            int lifetime = LifetimeMatchesCompleted + 1;
            PlayerPrefs.SetInt(PrefsKeyLifetimeMatches, lifetime);

            _sessionMatches++;
            PlayerPrefs.SetInt(PrefsKeyLastSessionMatches, _sessionMatches);

            int sinceAd = MatchesSinceLastAd + 1;
            PlayerPrefs.SetInt(PrefsKeyMatchesSinceAd, sinceAd);

            if (isWinner)
            {
                PlayerPrefs.SetInt(PrefsKeyLossStreak, 0);
            }
            else
            {
                int currentLoss = LossStreak + 1;
                PlayerPrefs.SetInt(PrefsKeyLossStreak, currentLoss);
            }

            // Decrement at-risk protection buffer if currently active
            int buffer = AtRiskBufferRemaining;
            if (buffer > 0)
            {
                PlayerPrefs.SetInt(PrefsKeyAtRiskBuffer, buffer - 1);
            }

            PlayerPrefs.Save();

            Debug.Log($"<color=#00FF88>[AdManager] Match Recorded. Lifetime={lifetime}, Session={_sessionMatches}, SinceAd={sinceAd}, LossStreak={LossStreak}, AtRiskBuffer={AtRiskBufferRemaining}</color>");
        }

        /// <summary>
        /// Evaluates player behavior and rules to decide if an interstitial ad should be shown.
        /// </summary>
        public static bool ShouldShowPostMatchAd(out AdDecisionReason reason)
        {
            // 1. VIP No-Ads pack owner
            if (HasRemovedAds)
            {
                reason = AdDecisionReason.BypassedNoAdsVIP;
                return false;
            }

            // 2. New Player Grace Period (First 3 matches)
            if (LifetimeMatchesCompleted <= 3)
            {
                reason = AdDecisionReason.NewPlayerGracePeriod;
                return false;
            }

            // 3. At-Risk / Casual Player Buffer Protection
            if (AtRiskBufferRemaining > 0)
            {
                reason = AdDecisionReason.AtRiskPlayerProtection;
                return false;
            }

            // 4. Loss Streak Protection (Avoid rage-quits)
            if (LossStreak >= 2)
            {
                reason = AdDecisionReason.LossStreakProtection;
                return false;
            }

            // 5. Cadence for Engaged Players: Every 2 matches
            if (MatchesSinceLastAd < 2)
            {
                reason = AdDecisionReason.IntervalNotMet;
                return false;
            }

            // 6. Minimum Cooldown timer
            if (Time.realtimeSinceStartup - _lastAdShownTime < MinCooldownSeconds)
            {
                reason = AdDecisionReason.CooldownNotMet;
                return false;
            }

            reason = AdDecisionReason.ShowAd;
            return true;
        }

        /// <summary>
        /// Attempts to display a post-match interstitial ad.
        /// If the player's behavior warrants an ad, plays it and invokes onTransitionNext after close.
        /// If suppressed, executes onTransitionNext immediately.
        /// </summary>
        public static void TryShowPostMatchAd(Action onTransitionNext)
        {
            if (ShouldShowPostMatchAd(out var reason))
            {
                Debug.Log($"<color=#FFD700><b>[AdManager] Showing post-match Interstitial Ad! Reason: {reason}</b></color>");
                _lastAdShownTime = Time.realtimeSinceStartup;
                PlayerPrefs.SetInt(PrefsKeyMatchesSinceAd, 0);
                PlayerPrefs.Save();

                ShowInterstitialIfAllowed("post_match", onTransitionNext);
            }
            else
            {
                Debug.Log($"<color=#00E5FF>[AdManager] Post-match ad bypassed. Reason: {reason}</color>");
                onTransitionNext?.Invoke();
            }
        }

        /// <summary>
        /// Shows an interstitial popup ad via Unity LevelPlay Mediation (or interactive simulation in Editor/Dev mode).
        /// </summary>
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
                ShowSimulatedAdOverlay(placementTag, onClosed);
            }
        }

        private static void ShowSimulatedAdOverlay(string placementTag, Action onClosed)
        {
            var canvasGo = new GameObject("[SimulatedInterstitialAdCanvas]", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            // Black Backdrop
            var bgGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(canvasGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.sizeDelta = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.04f, 0.04f, 0.06f, 0.98f);

            // Container Box
            var boxGo = new GameObject("Box", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(bgGo.transform, false);
            var bRt = boxGo.GetComponent<RectTransform>();
            bRt.sizeDelta = new Vector2(760, 480);
            bRt.anchoredPosition = Vector2.zero;
            boxGo.GetComponent<Image>().color = new Color(0.12f, 0.08f, 0.05f, 1f);

            var outline = boxGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.9f, 0.7f, 0.2f, 1f);
            outline.effectDistance = new Vector2(4f, -4f);

            // Ad Label
            CreateOverlayText(boxGo.transform, "<color=#FFD700><b>INTERSTITIAL AD BREAK</b></color>", 32, new Vector2(0, 150));
            CreateOverlayText(boxGo.transform, "Thanks for playing Clever vs Smart!\nTake a breath between matches.", 22, new Vector2(0, 70));
            CreateOverlayText(boxGo.transform, "<color=#888888>Support indie development or remove all ads via Store!</color>", 18, new Vector2(0, 0));

            // Close / Resume Button
            var closeBtnGo = new GameObject("CloseAdBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeBtnGo.transform.SetParent(boxGo.transform, false);
            var cBtnRt = closeBtnGo.GetComponent<RectTransform>();
            cBtnRt.sizeDelta = new Vector2(280, 60);
            cBtnRt.anchoredPosition = new Vector2(0, -140);
            closeBtnGo.GetComponent<Image>().color = new Color(0.15f, 0.65f, 0.3f, 1f);

            var cBtnOutline = closeBtnGo.AddComponent<Outline>();
            cBtnOutline.effectColor = new Color(0.4f, 1f, 0.6f, 1f);
            cBtnOutline.effectDistance = new Vector2(2f, -2f);

            var btn = closeBtnGo.GetComponent<Button>();
            CreateOverlayText(closeBtnGo.transform, "<b>RESUME GAME ></b>", 22, Vector2.zero);

            btn.onClick.AddListener(() =>
            {
                UnityEngine.Object.Destroy(canvasGo);
                onClosed?.Invoke();
            });
        }

        private static GameObject CreateOverlayText(Transform parent, string text, float size, Vector2 pos)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(700, 60);
            rt.anchoredPosition = pos;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            return go;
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

    /// <summary>
    /// Helper component to track application pause and quit events for player retention analytics.
    /// </summary>
    public class AdManagerLifecycleHook : MonoBehaviour
    {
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
