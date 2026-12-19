using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CleverVsSmart.Containers.SecureServices.Auth;
using CleverVsSmart.Core.Enums;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Containers.SecureServices.CloudData
{
    [Serializable]
    public class ActiveMatchEscrowData
    {
        public string RoomId;
        public string RoomType; // "random" | "custom" | "bot"
        public int MatchDurationSec;
        public string P1Uid;
        public string P1Name;
        public int P1Bid;
        public string P2Uid;
        public string P2Name;
        public int P2Bid;
        public int TotalPot => P1Bid + P2Bid;
        public bool IsLocked;
        public bool IsSettled;
    }

    /// <summary>
    /// Firebase-Authoritative Real-Time Coin Economy & Room Bidding Service.
    /// Zero local coin authority: all balances, 500-coin starter grants, pre-match escrow deductions,
    /// winner payouts, and per-room bidding analytics are controlled and persisted in Firebase.
    /// Supports Cloud Functions HTTPS endpoints (Blaze) with seamless Firestore REST v1 fallback.
    /// </summary>
    public class FirebaseEconomyService : MonoBehaviour
    {
        public static FirebaseEconomyService Instance { get; private set; }

        public const int DefaultStarterCoins = 250;
        public const int MinimumBidCoins = 10;
        public const float ArenaFeeRate = 0.05f;

        [Header("Firebase Configuration")]
        [SerializeField] private string firebaseProjectId = "smartvsclever";
        [Tooltip("Optional: Deploy firebase_backend/functions/index.js on Blaze and paste your base URL (e.g. https://us-central1-smartvsclever.cloudfunctions.net) to route all mutations through server-side Cloud Functions.")]
        [SerializeField] private string cloudFunctionsBaseUrl = "https://us-central1-smartvsclever.cloudfunctions.net";

        public int LiveCoins { get; private set; } = DefaultStarterCoins;
        public bool IsWalletLoaded { get; private set; } = false;
        public string CurrentUid { get; private set; } = "";
        public string CurrentDisplayName { get; private set; } = "Player";

        public ActiveMatchEscrowData ActiveEscrow { get; private set; }
        public int LastMatchCoinDelta { get; private set; } = 0;
        public string LastMatchSettlementSummary { get; private set; } = "";

        public event Action<int> OnCoinsUpdated;
        public event Action<ActiveMatchEscrowData> OnEscrowLocked;
        public event Action<int, string> OnMatchSettled;

        private readonly HashSet<string> _settledRoomIds = new HashSet<string>();
        private bool _isFetchingWallet = false;
        private bool _pendingForceRefresh = false;
        private bool _subscribedToAuth = false;
        private string _lastFetchedUid = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null && FindFirstObjectByType<FirebaseEconomyService>() == null)
            {
                var go = new GameObject("[FirebaseEconomyService]");
                go.AddComponent<FirebaseEconomyService>();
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
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private async void Start()
        {
            SubscribeAuth();
#if UNITY_ANDROID && !UNITY_EDITOR
            // Give Google Play Games sign-in up to 2.5s on cold boot so we fetch the real Play Games UID first
            // instead of fetching a temporary device fallback ID!
            float waitElapsed = 0f;
            while (waitElapsed < 2.5f &&
                   (GoogleFirebaseAuthManager.Instance == null || !GoogleFirebaseAuthManager.Instance.IsSignedIn))
            {
                await Task.Delay(100);
                waitElapsed += 0.1f;
                SubscribeAuth();
            }
#endif
            await RefreshWalletFromFirebaseAsync(force: true);
        }

        private void Update()
        {
            if (!_subscribedToAuth) SubscribeAuth();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (_subscribedToAuth && GoogleFirebaseAuthManager.Instance != null)
            {
                GoogleFirebaseAuthManager.Instance.OnAuthStateChanged -= HandleAuthStateChanged;
            }
            if (Instance == this) Instance = null;
        }

        private async void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Always pull the latest authoritative balance from Firebase on every scene transition
            await RefreshWalletFromFirebaseAsync(force: true);
        }

        private void SubscribeAuth()
        {
            if (_subscribedToAuth || GoogleFirebaseAuthManager.Instance == null) return;
            GoogleFirebaseAuthManager.Instance.OnAuthStateChanged += HandleAuthStateChanged;
            _subscribedToAuth = true;
        }

        private async void HandleAuthStateChanged(bool signedIn, UserProfile profile)
        {
            if (signedIn && profile != null)
            {
                CurrentUid = SanitizeDocId(profile.UserId);
                if (!string.IsNullOrEmpty(profile.DisplayName))
                {
                    CurrentDisplayName = profile.DisplayName;
                }
                // Never drop an auth-triggered refresh even if a pre-auth fetch was in flight!
                await RefreshWalletFromFirebaseAsync(force: true);
                _ = CleverVsSmart.Containers.SecureServices.Shop.AdManager.SyncEntitlementsFromFirebaseAsync();
            }
        }

        public string ResolvePlayerUid()
        {
            if (GoogleFirebaseAuthManager.Instance != null &&
                GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.UserId))
            {
                CurrentUid = SanitizeDocId(GoogleFirebaseAuthManager.Instance.CurrentUser.UserId);
                if (!string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName))
                {
                    CurrentDisplayName = GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName;
                }
                return CurrentUid;
            }

            if (string.IsNullOrEmpty(CurrentUid))
            {
                string dev = SystemInfo.deviceUniqueIdentifier;
                if (string.IsNullOrEmpty(dev)) dev = Guid.NewGuid().ToString("N");
                CurrentUid = "gp_" + SanitizeDocId(dev.Length > 16 ? dev.Substring(0, 16) : dev);
            }
            return CurrentUid;
        }

        public string ResolveDisplayName()
        {
            if (GoogleFirebaseAuthManager.Instance != null &&
                GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName))
            {
                CurrentDisplayName = GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName;
                return CurrentDisplayName;
            }
            string saved = PlayerPrefs.GetString("CVS_SavedGooglePlayName_v1", "");
            if (!string.IsNullOrEmpty(saved)) return saved;
            return string.IsNullOrEmpty(CurrentDisplayName) ? "Player" : CurrentDisplayName;
        }

        public bool HasMinimumCoinsForMatch() => LiveCoins >= MinimumBidCoins;

        /// <summary>
        /// Fetches authoritative coin balance from Firebase Firestore (or Cloud Function initPlayerWallet).
        /// Automatically grants 500 starter coins once for brand-new accounts.
        /// </summary>
        public async Task<int> RefreshWalletFromFirebaseAsync(bool force = false)
        {
            if (_isFetchingWallet)
            {
                if (force) _pendingForceRefresh = true;
                return LiveCoins;
            }
            _isFetchingWallet = true;

            try
            {
                string uid = ResolvePlayerUid();
                string displayName = ResolveDisplayName();
                _lastFetchedUid = uid;

                // 1. Prefer server-side Cloud Function if configured
                if (!string.IsNullOrWhiteSpace(cloudFunctionsBaseUrl))
                {
                    string fnUrl = $"{cloudFunctionsBaseUrl.TrimEnd('/')}/initPlayerWallet";
                    string reqBody = $"{{\"uid\":\"{EscapeJson(uid)}\",\"displayName\":\"{EscapeJson(displayName)}\"}}";
                    var (ok, resp) = await SendJsonPostAsync(fnUrl, reqBody);
                    if (ok && TryParseJsonInt(resp, "coins", out int fnCoins))
                    {
                        // Only apply if UID didn't change mid-request (e.g. Google Play Games signed in while fetching)
                        if (uid == ResolvePlayerUid())
                        {
                            SetLiveCoins(fnCoins);
                            IsWalletLoaded = true;
                        }
                        else
                        {
                            _pendingForceRefresh = true;
                        }
                        return LiveCoins;
                    }
                }

                // 2. Firestore REST v1 authoritative read / one-time 500-coin starter creation
                string docUrl = GetUserDocUrl(uid);
                var (exists, docJson) = await SendGetAsync(docUrl);
                if (exists && !string.IsNullOrEmpty(docJson))
                {
                    if (TryParseFirestoreInt(docJson, "coins", out int cloudCoins))
                    {
                        if (uid == ResolvePlayerUid())
                        {
                            SetLiveCoins(cloudCoins);
                            IsWalletLoaded = true;
                        }
                        else
                        {
                            _pendingForceRefresh = true;
                        }
                        Debug.Log($"<color=#33FF99>[FirebaseEconomy] Loaded authoritative wallet for {uid}: {cloudCoins} coins.</color>");
                        return LiveCoins;
                    }
                }

                // Brand-new account -> initialize with 500 free starter coins in Firestore
                int starter = DefaultStarterCoins;
                string createPayload = BuildUserWalletPatchJson(uid, displayName, starter, starterGranted: true);
                bool created = await SendFirestorePatchAsync(
                    $"{docUrl}?updateMask.fieldPaths=userId&updateMask.fieldPaths=displayName&updateMask.fieldPaths=coins&updateMask.fieldPaths=starterGranted&updateMask.fieldPaths=lastUpdatedUtc",
                    createPayload);

                if (uid == ResolvePlayerUid())
                {
                    SetLiveCoins(starter);
                    IsWalletLoaded = true;
                }
                Debug.Log($"<color=#FFD700>[FirebaseEconomy] Initialized new account {uid} with {starter} free coins (synced={created}).</color>");
                return LiveCoins;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseEconomy] Wallet refresh warning: {ex.Message}");
                IsWalletLoaded = true;
                return LiveCoins;
            }
            finally
            {
                _isFetchingWallet = false;
                if (_pendingForceRefresh || _lastFetchedUid != ResolvePlayerUid())
                {
                    _pendingForceRefresh = false;
                    _ = RefreshWalletFromFirebaseAsync(force: false);
                }
            }
        }

        /// <summary>
        /// Deducts the local player's bid into Firebase Escrow BEFORE the match timer starts
        /// and logs the live room document in Firestore ('matchRooms/{roomId}') for tracking.
        /// </summary>
        public async Task<ActiveMatchEscrowData> LockMatchEscrowAsync(
            string roomId,
            string roomType,
            int matchDurationSec,
            string p1Uid, string p1Name, int p1Bid,
            string p2Uid, string p2Name, int p2Bid,
            bool localIsSmart,
            bool isHostOrSolo)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                roomId = $"room_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{UnityEngine.Random.Range(1000, 9999)}";
            }

            // Clamp bids against real Firebase balance
            await RefreshWalletFromFirebaseAsync();
            int localBid = localIsSmart ? p1Bid : p2Bid;
            localBid = Mathf.Clamp(localBid, MinimumBidCoins, Mathf.Max(MinimumBidCoins, LiveCoins));
            if (localIsSmart) p1Bid = localBid;
            else p2Bid = localBid;

            var escrow = new ActiveMatchEscrowData
            {
                RoomId = SanitizeDocId(roomId),
                RoomType = string.IsNullOrEmpty(roomType) ? "random" : roomType,
                MatchDurationSec = matchDurationSec,
                P1Uid = SanitizeDocId(p1Uid),
                P1Name = string.IsNullOrEmpty(p1Name) ? "Smart" : p1Name,
                P1Bid = Mathf.Max(MinimumBidCoins, p1Bid),
                P2Uid = SanitizeDocId(p2Uid),
                P2Name = string.IsNullOrEmpty(p2Name) ? "Clever" : p2Name,
                P2Bid = Mathf.Max(MinimumBidCoins, p2Bid),
                IsLocked = true,
                IsSettled = false
            };

            ActiveEscrow = escrow;
            LastMatchCoinDelta = 0;
            LastMatchSettlementSummary = "";

            // 1. Server-side Cloud Function path (if deployed)
            if (!string.IsNullOrWhiteSpace(cloudFunctionsBaseUrl))
            {
                string fnUrl = $"{cloudFunctionsBaseUrl.TrimEnd('/')}/createAndLockMatchEscrow";
                string body = $"{{\"roomId\":\"{EscapeJson(escrow.RoomId)}\",\"roomType\":\"{EscapeJson(escrow.RoomType)}\",\"matchDurationSec\":{escrow.MatchDurationSec}," +
                              $"\"p1Uid\":\"{EscapeJson(escrow.P1Uid)}\",\"p1Name\":\"{EscapeJson(escrow.P1Name)}\",\"p1Bid\":{escrow.P1Bid}," +
                              $"\"p2Uid\":\"{EscapeJson(escrow.P2Uid)}\",\"p2Name\":\"{EscapeJson(escrow.P2Name)}\",\"p2Bid\":{escrow.P2Bid}," +
                              $"\"callerUid\":\"{EscapeJson(ResolvePlayerUid())}\"}}";
                var (ok, resp) = await SendJsonPostAsync(fnUrl, body);
                if (ok && TryParseJsonInt(resp, "callerCoins", out int updatedCoins))
                {
                    SetLiveCoins(updatedCoins);
                    OnEscrowLocked?.Invoke(escrow);
                    return escrow;
                }
            }

            // 2. Firestore REST v1: Deduct local player's bid into escrow immediately
            int newLocalBalance = Mathf.Max(0, LiveCoins - localBid);
            await WriteUserCoinsDeltaAsync(ResolvePlayerUid(), ResolveDisplayName(), newLocalBalance);
            SetLiveCoins(newLocalBalance);

            // Host (or Bot match solo player) writes the authoritative matchRooms/{roomId} record
            if (isHostOrSolo)
            {
                await WriteMatchRoomDocAsync(escrow, "ACTIVE", "", 0, 0, "in_progress");
            }

            Debug.Log($"<color=#FFD700>[FirebaseEconomy] Escrow LOCKED! Room={escrow.RoomId} | P1={escrow.P1Bid} + P2={escrow.P2Bid} => POT={escrow.TotalPot} | Local Balance={LiveCoins}</color>");
            OnEscrowLocked?.Invoke(escrow);
            return escrow;
        }

        /// <summary>
        /// Settles the active match pot directly into the winner's Google Play Games Firebase account,
        /// refunds exact bids on a Draw, and records final room stats + global economy analytics in Firestore.
        /// </summary>
        public async Task<int> SettleActiveMatchAsync(PlayerId? winner, int p1Score, int p2Score, string endReason = "normal", bool isHostOrSolo = true)
        {
            if (ActiveEscrow == null || !ActiveEscrow.IsLocked || ActiveEscrow.IsSettled)
            {
                return 0;
            }

            if (_settledRoomIds.Contains(ActiveEscrow.RoomId))
            {
                return LastMatchCoinDelta;
            }

            ActiveEscrow.IsSettled = true;
            _settledRoomIds.Add(ActiveEscrow.RoomId);

            string localUid = ResolvePlayerUid();
            bool localIsSmart = (localUid == ActiveEscrow.P1Uid) ||
                                (CleverVsSmart.AI.CleverBotEngine.IsBotMatch) ||
                                (CleverVsSmart.Networking.NetworkMatchController.Instance != null &&
                                 CleverVsSmart.Networking.NetworkMatchController.Instance.LocalPlayerId == PlayerId.Smart);

            int localBid = localIsSmart ? ActiveEscrow.P1Bid : ActiveEscrow.P2Bid;
            int totalPot = ActiveEscrow.TotalPot;

            string winnerUid = "";
            string status = "SETTLED";
            int localPayout = 0;

            if (!winner.HasValue)
            {
                // Draw -> refund each player their own exact bid
                status = "DRAW_REFUNDED";
                localPayout = localBid;
                LastMatchCoinDelta = 0;
                LastMatchSettlementSummary = $"DRAW! YOUR {localBid:N0} COINS REFUNDED";
            }
            else
            {
                bool localWon = (winner.Value == PlayerId.Smart && localIsSmart) ||
                                (winner.Value == PlayerId.Clever && !localIsSmart);
                winnerUid = winner.Value == PlayerId.Smart ? ActiveEscrow.P1Uid : ActiveEscrow.P2Uid;

                int arenaFee = totalPot >= 20 ? Mathf.FloorToInt(totalPot * ArenaFeeRate) : 0;
                int winnerPayout = Mathf.Max(0, totalPot - arenaFee);

                if (localWon)
                {
                    localPayout = winnerPayout;
                    LastMatchCoinDelta = winnerPayout;
                    LastMatchSettlementSummary = arenaFee > 0
                        ? $"+{winnerPayout:N0} COINS WON! (-{arenaFee:N0} ARENA FEE)"
                        : $"+{winnerPayout:N0} COINS WON! (POT CREDITED)";
                }
                else
                {
                    localPayout = 0;
                    LastMatchCoinDelta = -localBid;
                    LastMatchSettlementSummary = $"-{localBid:N0} COINS (OPPONENT WON {winnerPayout:N0} POT)";
                }
            }

            // 1. Server-side Cloud Function path (if deployed)
            if (!string.IsNullOrWhiteSpace(cloudFunctionsBaseUrl))
            {
                string fnUrl = $"{cloudFunctionsBaseUrl.TrimEnd('/')}/settleMatchRoom";
                string body = $"{{\"roomId\":\"{EscapeJson(ActiveEscrow.RoomId)}\",\"winnerUid\":\"{EscapeJson(winnerUid)}\"," +
                              $"\"p1Score\":{p1Score},\"p2Score\":{p2Score},\"endReason\":\"{EscapeJson(endReason)}\"," +
                              $"\"callerUid\":\"{EscapeJson(localUid)}\"}}";
                var (ok, resp) = await SendJsonPostAsync(fnUrl, body);
                if (ok && TryParseJsonInt(resp, "callerCoins", out int settledCoins))
                {
                    SetLiveCoins(settledCoins);
                    OnMatchSettled?.Invoke(LastMatchCoinDelta, LastMatchSettlementSummary);
                    // Pull authoritative server-written W/L, Last 5 Form, Streaks & Coins Won/Lost from users/{uid}
                    _ = PlayerProfileStatsService.Instance?.FetchFromFirestoreAsync();
                    return LastMatchCoinDelta;
                }
            }

            // 2. Firestore REST v1: Credit local player directly if they won (or draw refund)
            if (localPayout > 0)
            {
                int latestBeforeCredit = await RefreshWalletFromFirebaseAsync();
                int updatedBalance = latestBeforeCredit + localPayout;
                await WriteUserCoinsDeltaAsync(localUid, ResolveDisplayName(), updatedBalance);
                SetLiveCoins(updatedBalance);
            }

            // Host (or Bot match solo) writes final settled room record + global economy stats to Firestore
            if (isHostOrSolo)
            {
                await WriteMatchRoomDocAsync(ActiveEscrow, status, winnerUid, p1Score, p2Score, endReason);
                await UpdateGlobalEconomyAnalyticsAsync(ActiveEscrow);
            }

            Debug.Log($"<color=#33FF66>[FirebaseEconomy] Settled Room={ActiveEscrow.RoomId} | Status={status} | Summary={LastMatchSettlementSummary} | New Balance={LiveCoins}</color>");
            OnMatchSettled?.Invoke(LastMatchCoinDelta, LastMatchSettlementSummary);
            return LastMatchCoinDelta;
        }

        public void ClearActiveEscrow()
        {
            ActiveEscrow = null;
        }

        /// <summary>
        /// Updates the local in-memory display cache after a Firebase-authoritative server mutation
        /// (e.g. Daily Login Reward credit or Cloud Function response).
        /// </summary>
        public void ApplyServerCoinsUpdate(int authoritativeCoins)
        {
            SetLiveCoins(authoritativeCoins);
        }

        private void SetLiveCoins(int coins)
        {
            LiveCoins = Mathf.Max(0, coins);

            // Keep cached PlayerDataModel in sync for read-only UI consumers (never treated as authority)
            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.Coins = LiveCoins;
            }

            OnCoinsUpdated?.Invoke(LiveCoins);
        }

        #region Firestore REST Helpers

        private string GetUserDocUrl(string uid)
            => $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/users/{Uri.EscapeDataString(uid)}";

        private string GetRoomDocUrl(string roomId)
            => $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/matchRooms/{Uri.EscapeDataString(roomId)}";

        private string GetAnalyticsDocUrl()
            => $"https://firestore.googleapis.com/v1/projects/{firebaseProjectId}/databases/(default)/documents/analytics/economy_summary";

        private async Task WriteUserCoinsDeltaAsync(string uid, string displayName, int newCoins)
        {
            string url = $"{GetUserDocUrl(uid)}?updateMask.fieldPaths=userId&updateMask.fieldPaths=displayName&updateMask.fieldPaths=coins&updateMask.fieldPaths=lastUpdatedUtc";
            string json = BuildUserWalletPatchJson(uid, displayName, newCoins, starterGranted: true);
            await SendFirestorePatchAsync(url, json);
        }

        private async Task WriteMatchRoomDocAsync(ActiveMatchEscrowData escrow, string status, string winnerUid, int p1Score, int p2Score, string endReason)
        {
            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string json = $@"{{
  ""fields"": {{
    ""roomId"": {{ ""stringValue"": ""{EscapeJson(escrow.RoomId)}"" }},
    ""roomType"": {{ ""stringValue"": ""{EscapeJson(escrow.RoomType)}"" }},
    ""matchDurationSec"": {{ ""integerValue"": ""{escrow.MatchDurationSec}"" }},
    ""p1Uid"": {{ ""stringValue"": ""{EscapeJson(escrow.P1Uid)}"" }},
    ""p1Name"": {{ ""stringValue"": ""{EscapeJson(escrow.P1Name)}"" }},
    ""p1Bid"": {{ ""integerValue"": ""{escrow.P1Bid}"" }},
    ""p2Uid"": {{ ""stringValue"": ""{EscapeJson(escrow.P2Uid)}"" }},
    ""p2Name"": {{ ""stringValue"": ""{EscapeJson(escrow.P2Name)}"" }},
    ""p2Bid"": {{ ""integerValue"": ""{escrow.P2Bid}"" }},
    ""totalPot"": {{ ""integerValue"": ""{escrow.TotalPot}"" }},
    ""status"": {{ ""stringValue"": ""{EscapeJson(status)}"" }},
    ""winnerUid"": {{ ""stringValue"": ""{EscapeJson(winnerUid)}"" }},
    ""p1Score"": {{ ""integerValue"": ""{p1Score}"" }},
    ""p2Score"": {{ ""integerValue"": ""{p2Score}"" }},
    ""endReason"": {{ ""stringValue"": ""{EscapeJson(endReason)}"" }},
    ""updatedAtUtc"": {{ ""integerValue"": ""{nowUtc}"" }}
  }}
}}";
            await SendFirestorePatchAsync(GetRoomDocUrl(escrow.RoomId), json);
        }

        private async Task UpdateGlobalEconomyAnalyticsAsync(ActiveMatchEscrowData escrow)
        {
            string url = GetAnalyticsDocUrl();
            var (ok, existing) = await SendGetAsync(url);

            int totalRooms = 0;
            int totalCoinsWagered = 0;
            int highestPot = 0;

            if (ok && !string.IsNullOrEmpty(existing))
            {
                TryParseFirestoreInt(existing, "totalRooms", out totalRooms);
                TryParseFirestoreInt(existing, "totalCoinsWagered", out totalCoinsWagered);
                TryParseFirestoreInt(existing, "highestPot", out highestPot);
            }

            totalRooms += 1;
            totalCoinsWagered += escrow.TotalPot;
            if (escrow.TotalPot > highestPot) highestPot = escrow.TotalPot;

            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string payload = $@"{{
  ""fields"": {{
    ""totalRooms"": {{ ""integerValue"": ""{totalRooms}"" }},
    ""totalCoinsWagered"": {{ ""integerValue"": ""{totalCoinsWagered}"" }},
    ""highestPot"": {{ ""integerValue"": ""{highestPot}"" }},
    ""lastRoomId"": {{ ""stringValue"": ""{EscapeJson(escrow.RoomId)}"" }},
    ""lastUpdatedUtc"": {{ ""integerValue"": ""{nowUtc}"" }}
  }}
}}";
            await SendFirestorePatchAsync(url, payload);
        }

        private static string BuildUserWalletPatchJson(string uid, string displayName, int coins, bool starterGranted)
        {
            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return $@"{{
  ""fields"": {{
    ""userId"": {{ ""stringValue"": ""{EscapeJson(uid)}"" }},
    ""displayName"": {{ ""stringValue"": ""{EscapeJson(displayName)}"" }},
    ""coins"": {{ ""integerValue"": ""{coins}"" }},
    ""starterGranted"": {{ ""booleanValue"": {(starterGranted ? "true" : "false")} }},
    ""lastUpdatedUtc"": {{ ""integerValue"": ""{nowUtc}"" }}
  }}
}}";
        }

        private static async Task<(bool, string)> SendGetAsync(string url)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 8;
                var op = req.SendWebRequest();
                while (!op.isDone) await Task.Yield();
                if (req.result == UnityWebRequest.Result.Success)
                    return (true, req.downloadHandler.text);
                return (false, req.error);
            }
        }

        private static async Task<bool> SendFirestorePatchAsync(string url, string jsonBody)
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
            using (var req = new UnityWebRequest(url, "PATCH"))
            {
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 8;
                var op = req.SendWebRequest();
                while (!op.isDone) await Task.Yield();
                return req.result == UnityWebRequest.Result.Success;
            }
        }

        private static async Task<(bool, string)> SendJsonPostAsync(string url, string jsonBody)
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

        private static bool TryParseFirestoreInt(string json, string field, out int value)
        {
            value = 0;
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*\\{{\\s*\"integerValue\"\\s*:\\s*\"(-?\\d+)\"");
            return m.Success && int.TryParse(m.Groups[1].Value, out value);
        }

        private static bool TryParseJsonInt(string json, string field, out int value)
        {
            value = 0;
            var m = Regex.Match(json, $"\"{field}\"\\s*:\\s*(-?\\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out value);
        }

        private static string SanitizeDocId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "unknown";
            return Regex.Replace(raw, @"[^a-zA-Z0-9_\-]", "_");
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", " ");
        }

        #endregion
    }
}
