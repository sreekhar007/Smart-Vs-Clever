using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_ANDROID
using Unity.Notifications.Android;
using UnityEngine.Android;
#endif

namespace CleverVsSmart.Containers.SecureServices.Notifications
{
    /// <summary>
    /// AAA-Standard Daily Retention & Competitive Push Notification Manager.
    /// - Uses lightweight local Android notifications (0 MB APK bloat, $0 server cost, works offline, exact local prime-time delivery).
    /// - 100% live-editable from Firebase Console via O(1) read on app_config/daily_notifications (24h cached).
    /// - Automatically cancels & reschedules 7 days of rotating spicy/competitive nudges whenever the player plays,
    ///   so active players are never spammed and lapsed players get pulled right back in!
    /// </summary>
    public class DailyRetentionNotificationManager : MonoBehaviour
    {
        public static DailyRetentionNotificationManager Instance { get; private set; }

        private const string FirebaseProjectId = "smartvsclever";
        private const string ChannelId = "cvs_daily_challenge";
        private const string PrefsConfigCacheKey = "CVS_DailyNotifConfig_v1";
        private const string PrefsLastFetchUtcKey = "CVS_DailyNotifLastFetchUtc_v1";
        private const long ConfigTtlSeconds = 86400; // 24-hour TTL (1 O(1) read/day/user!)

        private bool _isEnabled = true;
        private int _scheduleHourLocal = 19;   // 7:30 PM player's local prime time
        private int _scheduleMinuteLocal = 30;
        private int _testDelaySeconds = 0;     // Set > 0 (e.g. 15) in Firebase app_config/daily_notifications to fire an instant test push!
        private bool _channelRegistered = false;

        private readonly List<(string Title, string Body)> _messages = new List<(string, string)>
        {
            ("Still scared of a 1v1?",
             "Someone just passed your rank on the Daily Leaderboard. Jump in and take it back!"),
            ("Your 2,500 Coins Are Slipping!",
             "Today's 24H Leaderboard resets soon. Win 1 match right now to climb into the prizes!"),
            ("Think You're Actually Smart?",
             "Bet you can't beat a random rival in a 5-min blitz today. Prove it!"),
            ("500 FREE Coins Waiting!",
             "Your 5 daily free ad rewards just reset. Grab +500 coins before your rival outbids you!"),
            ("Your Win Streak Is Getting Cold",
             "Other players are capturing squares while you're away. Time for a quick comeback!"),
            ("Your Daily Coin Bonus Is Ready!",
             "Don't break your 7-day coin streak! Tap to claim your free coins and play 1 match."),
            ("Clever Players Never Back Down!",
             "A fresh board, 15 mystery boosts, and a live rival are waiting for you right now.")
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<DailyRetentionNotificationManager>() == null)
            {
                var go = new GameObject("[DailyRetentionNotificationManager]");
                go.AddComponent<DailyRetentionNotificationManager>();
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

        private async void Start()
        {
            EnsureAndroidChannelAndPermission();
            await FetchRemoteNotificationConfigAsync();
            RescheduleNext7Days();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            // When player leaves the app, refresh the upcoming 7-day schedule starting tomorrow!
            if (pauseStatus)
            {
                RescheduleNext7Days();
            }
            else
            {
                ClearDeliveredNotifications();
            }
        }

        private void EnsureAndroidChannelAndPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                // Request Android 13+ (API 33+) runtime POST_NOTIFICATIONS permission politely
                if (!Permission.HasUserAuthorizedPermission("android.permission.POST_NOTIFICATIONS"))
                {
                    Permission.RequestUserPermission("android.permission.POST_NOTIFICATIONS");
                }

                if (!_channelRegistered)
                {
                    var channel = new AndroidNotificationChannel
                    {
                        Id = ChannelId,
                        Name = "Daily Challenges & Rewards",
                        Importance = Importance.High,
                        Description = "Daily leaderboard challenges, coin streak reminders, and rival nudges.",
                        EnableVibration = true,
                        EnableLights = true,
                    };
                    AndroidNotificationCenter.RegisterNotificationChannel(channel);
                    _channelRegistered = true;
                }

                ClearDeliveredNotifications();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DailyRetentionNotificationManager] Android channel setup note: {ex.Message}");
            }
#endif
        }

        private void ClearDeliveredNotifications()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                AndroidNotificationCenter.CancelAllDisplayedNotifications();
            }
            catch { }
#endif
        }

        /// <summary>
        /// Cancels old scheduled notifications and queues 7 fresh daily rotating notifications
        /// at the player's local prime-time hour (default 7:30 PM), starting tomorrow.
        /// </summary>
        public void RescheduleNext7Days()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                EnsureAndroidChannelAndPermission();
                AndroidNotificationCenter.CancelAllScheduledNotifications();

                if (!_isEnabled || _messages.Count == 0) return;

                DateTime now = DateTime.Now;
                // Pick a deterministic-random starting offset so returning players don't always see Day 1 first
                int startOffset = UnityEngine.Random.Range(0, _messages.Count);

                // Optional instant test push (strictly off when testDelaySeconds == 0)
                if (_testDelaySeconds > 0)
                {
                    var testMsg = _messages[startOffset % _messages.Count];
                    var testNotif = new AndroidNotification
                    {
                        Title = testMsg.Title,
                        Text = testMsg.Body,
                        FireTime = now.AddSeconds(_testDelaySeconds),
                        SmallIcon = "icon_0",
                        LargeIcon = "icon_1",
                        ShouldAutoCancel = true,
                    };
                    AndroidNotificationCenter.SendNotification(testNotif, ChannelId);
                    Debug.Log($"[DailyRetentionNotificationManager] Scheduled TEST notification in {_testDelaySeconds}s!");
                }

                // Schedule today's slot too if hourLocal:minuteLocal is still in the future today, plus the next 7 days!
                DateTime todayFire = new DateTime(
                    now.Year, now.Month, now.Day,
                    Mathf.Clamp(_scheduleHourLocal, 0, 23),
                    Mathf.Clamp(_scheduleMinuteLocal, 0, 59),
                    0);
                int startDay = (todayFire > now.AddSeconds(20)) ? 0 : 1;

                for (int day = startDay; day <= 7; day++)
                {
                    DateTime targetDate = now.Date.AddDays(day);
                    DateTime fireTime = new DateTime(
                        targetDate.Year, targetDate.Month, targetDate.Day,
                        Mathf.Clamp(_scheduleHourLocal, 0, 23),
                        Mathf.Clamp(_scheduleMinuteLocal, 0, 59),
                        0);

                    var msg = _messages[(startOffset + day - 1) % _messages.Count];
                    var notif = new AndroidNotification
                    {
                        Title = msg.Title,
                        Text = msg.Body,
                        FireTime = fireTime,
                        SmallIcon = "icon_0",
                        LargeIcon = "icon_1",
                        ShouldAutoCancel = true,
                    };

                    AndroidNotificationCenter.SendNotification(notif, ChannelId);
                }

                Debug.Log($"[DailyRetentionNotificationManager] Scheduled 7 daily notifications at {_scheduleHourLocal:D2}:{_scheduleMinuteLocal:D2} local time.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DailyRetentionNotificationManager] Schedule note: {ex.Message}");
            }
#endif
        }

        /// <summary>
        /// O(1) single-doc fetch from Firestore app_config/daily_notifications (cached 24h).
        /// Lets you edit rage-bait titles, bodies, and delivery hour live from Firebase Console!
        /// </summary>
        private async Task FetchRemoteNotificationConfigAsync()
        {
            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long lastFetch = long.TryParse(PlayerPrefs.GetString(PrefsLastFetchUtcKey, "0"), out long p) ? p : 0;

            string cachedJson = PlayerPrefs.GetString(PrefsConfigCacheKey, "");
            if (!string.IsNullOrEmpty(cachedJson))
            {
                ApplyFirestoreJson(cachedJson);
            }

            if ((nowUtc - lastFetch) < ConfigTtlSeconds && !string.IsNullOrEmpty(cachedJson) && _testDelaySeconds == 0)
            {
                return;
            }

            if (Application.internetReachability == NetworkReachability.NotReachable) return;

            try
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/app_config/daily_notifications";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler.text))
                    {
                        string body = req.downloadHandler.text;
                        PlayerPrefs.SetString(PrefsConfigCacheKey, body);
                        PlayerPrefs.SetString(PrefsLastFetchUtcKey, nowUtc.ToString());
                        PlayerPrefs.Save();
                        ApplyFirestoreJson(body);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DailyRetentionNotificationManager] Remote config note: {ex.Message}");
            }
        }

        private void ApplyFirestoreJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return;

            var enabledM = Regex.Match(json, "\"isEnabled\"\\s*:\\s*\\{\\s*\"booleanValue\"\\s*:\\s*(true|false)");
            if (enabledM.Success) _isEnabled = enabledM.Groups[1].Value == "true";

            var hourM = Regex.Match(json, "\"hourLocal\"\\s*:\\s*\\{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
            if (hourM.Success && int.TryParse(hourM.Groups[1].Value, out int h)) _scheduleHourLocal = Mathf.Clamp(h, 0, 23);

            var minM = Regex.Match(json, "\"minuteLocal\"\\s*:\\s*\\{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
            if (minM.Success && int.TryParse(minM.Groups[1].Value, out int m)) _scheduleMinuteLocal = Mathf.Clamp(m, 0, 59);

            var testM = Regex.Match(json, "\"testDelaySeconds\"\\s*:\\s*\\{\\s*\"integerValue\"\\s*:\\s*\"?(\\d+)\"?");
            _testDelaySeconds = (testM.Success && int.TryParse(testM.Groups[1].Value, out int td)) ? Mathf.Clamp(td, 0, 300) : 0;

            // Optional custom overrides: title1..title7 and body1..body7
            var customList = new List<(string, string)>();
            for (int i = 1; i <= 7; i++)
            {
                string t = ExtractString(json, $"title{i}");
                string b = ExtractString(json, $"body{i}");
                if (!string.IsNullOrEmpty(t) && !string.IsNullOrEmpty(b))
                {
                    customList.Add((t, b));
                }
            }
            if (customList.Count > 0)
            {
                _messages.Clear();
                _messages.AddRange(customList);
            }
        }

        private static string ExtractString(string json, string field)
        {
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"stringValue\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\") : "";
        }
    }
}
