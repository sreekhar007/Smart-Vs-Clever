using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Networking
{
    /// <summary>
    /// Standardized Lobby and Matchmaking Manager for Clever vs Smart.
    /// Handles Room Codes (Friend Match), Quick Matchmaking (Random Match worldwide),
    /// Heartbeat pings, and Relay metadata exchange.
    /// </summary>
    public class LobbyManager : MonoBehaviour
    {
        public static LobbyManager Instance { get; private set; }

        public Lobby CurrentLobby { get; private set; }
        public string CurrentLobbyCode => CurrentLobby?.LobbyCode;
        public bool IsLobbyHost => CurrentLobby != null && 
                                   AuthenticationService.Instance != null && 
                                   CurrentLobby.HostId == AuthenticationService.Instance.PlayerId;

        public event Action<Lobby> OnLobbyCreated;
        public event Action<Lobby> OnLobbyJoined;
        public event Action<string> OnLobbyStatus;
        public event Action<string> OnLobbyError;

        private const float HeartbeatInterval = 15f;
        private float _heartbeatTimer;
        private bool _isHeartbeatInFlight = false;

        private const float LobbyPollInterval = 1.8f;
        private float _pollTimer;
        private bool _isPollingForOpponent = false;
        private bool _isPollInFlight = false;
        private int _quickMatchSessionId = 0;

        public void CancelQuickMatch()
        {
            _quickMatchSessionId++;
            LeaveOrDeleteLobby();
        }

        public event Action OnOpponentJoined;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void Update()
        {
            HandleHeartbeat();
            HandleLobbyPolling();
        }

        private async void HandleHeartbeat()
        {
            if (_isHeartbeatInFlight) return;
            if (SceneManager.GetActiveScene().name == "MainGameesceeen") return;

            if (IsLobbyHost && CurrentLobby != null)
            {
                _heartbeatTimer -= Time.deltaTime;
                if (_heartbeatTimer <= 0f)
                {
                    _heartbeatTimer = HeartbeatInterval;
                    _isHeartbeatInFlight = true;
                    try
                    {
                        await LobbyService.Instance.SendHeartbeatPingAsync(CurrentLobby.Id);
                    }
                    catch (LobbyServiceException e)
                    {
                        Debug.LogWarning($"[LobbyManager] Heartbeat ping failed: {e.Message}");
                    }
                    finally
                    {
                        _isHeartbeatInFlight = false;
                    }
                }
            }
        }

        private async void HandleLobbyPolling()
        {
            if (CurrentLobby == null || _isPollInFlight) return;
            if (SceneManager.GetActiveScene().name == "MainGameesceeen") return;

            _pollTimer -= Time.deltaTime;
            if (_pollTimer <= 0f)
            {
                _pollTimer = LobbyPollInterval;
                _isPollInFlight = true;
                try
                {
                    var updatedLobby = await LobbyService.Instance.GetLobbyAsync(CurrentLobby.Id);
                    CurrentLobby = updatedLobby;

                    // When 2 players are present (Host + Client)
                    if (updatedLobby.Players != null && updatedLobby.Players.Count >= 2 && _isPollingForOpponent)
                    {
                        _isPollingForOpponent = false;
                        Debug.Log("[LobbyManager] Opponent joined the lobby! Match ready to start.");
                        OnLobbyStatus?.Invoke("Opponent found! Match ready.");
                        OnOpponentJoined?.Invoke();
                    }

                    // Fail-safe Client Transition: If Host marked GameStarted = true in Lobby Data
                    if (!IsLobbyHost && updatedLobby.Data != null &&
                        updatedLobby.Data.TryGetValue("GameStarted", out var startedData) &&
                        startedData.Value == "true")
                    {
                        int lobbySeed = -1;
                        if (updatedLobby.Data.TryGetValue("MatchSeed", out var seedData) && int.TryParse(seedData.Value, out int parsedSeed))
                        {
                            lobbySeed = parsedSeed;
                            NetworkMatchController.Instance?.SetMatchSeed(lobbySeed);
                        }
                        Debug.Log($"[LobbyManager] Host started the game (detected via Lobby)! MatchSeed: {lobbySeed}. Loading MainGameesceeen...");
                        CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                        if (SceneManager.GetActiveScene().name != "MainGameesceeen")
                        {
                            if (ConnectionManager.Instance != null)
                            {
                                if (!ConnectionManager.Instance.IsLoadingScene)
                                {
                                    ConnectionManager.Instance.StartCoroutine(ConnectionManager.Instance.LoadSceneAsyncWithDriver("MainGameesceeen"));
                                }
                            }
                            else
                            {
                                SceneManager.LoadSceneAsync("MainGameesceeen");
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LobbyManager] Lobby polling warning: {ex.Message}");
                }
                finally
                {
                    _isPollInFlight = false;
                }
            }
        }

        public async Task SetLobbyGameStarted(int seed = -1)
        {
            if (CurrentLobby != null && IsLobbyHost)
            {
                try
                {
                    var dataDict = new Dictionary<string, DataObject>
                    {
                        { "GameStarted", new DataObject(DataObject.VisibilityOptions.Member, "true") }
                    };
                    if (seed != -1)
                    {
                        dataDict["MatchSeed"] = new DataObject(DataObject.VisibilityOptions.Member, seed.ToString());
                    }

                    var options = new UpdateLobbyOptions
                    {
                        IsLocked = true,
                        Data = dataDict
                    };
                    CurrentLobby = await LobbyService.Instance.UpdateLobbyAsync(CurrentLobby.Id, options);
                    Debug.Log($"[LobbyManager] Marked lobby as GameStarted = true with MatchSeed: {seed}");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LobbyManager] Failed to update lobby GameStarted: {ex.Message}");
                }
            }
        }

        #region Create Lobby (Host)

        public async Task<string> CreateLobby(string relayJoinCode, bool isPrivate = false, int matchDurationSeconds = 300)
        {
            try
            {
                OnLobbyStatus?.Invoke("Creating multiplayer lobby...");
                string lobbyName = "CleverVsSmart_" + UnityEngine.Random.Range(1000, 9999);
                int maxPlayers = 2; // Smart (P1) vs Clever (P2)
                if (matchDurationSeconds <= 0) matchDurationSeconds = 300;
                CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = matchDurationSeconds;

                var options = new CreateLobbyOptions
                {
                    IsPrivate = isPrivate,
                    Data = new Dictionary<string, DataObject>
                    {
                        { "RelayCode", new DataObject(DataObject.VisibilityOptions.Member, relayJoinCode) },
                        { "MatchDurationSeconds", new DataObject(DataObject.VisibilityOptions.Member, matchDurationSeconds.ToString()) },
                        { "MatchMode", new DataObject(DataObject.VisibilityOptions.Public, isPrivate ? "Private" : "QuickMatch", DataObject.IndexOptions.S1) },
                        { "CreatedAtUtc", new DataObject(DataObject.VisibilityOptions.Public, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString()) }
                    }
                };

                CurrentLobby = await LobbyService.Instance.CreateLobbyAsync(lobbyName, maxPlayers, options);
                Debug.Log($"[LobbyManager] Lobby Created! Name: {CurrentLobby.Name}, Room Code: {CurrentLobby.LobbyCode}");
                CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;

                _isPollingForOpponent = true;
                _pollTimer = LobbyPollInterval;
                _heartbeatTimer = HeartbeatInterval;

                OnLobbyCreated?.Invoke(CurrentLobby);
                OnLobbyStatus?.Invoke($"Room Created! Code: {CurrentLobby.LobbyCode}");
                return CurrentLobby.LobbyCode;
            }
            catch (Exception ex)
            {
                string msg = $"Failed to create lobby: {ex.Message}";
                Debug.LogError($"[LobbyManager] {msg}");
                OnLobbyError?.Invoke(msg);
                return null;
            }
        }

        #endregion

        #region Join Lobby by Room Code (Friend Match)

        public async Task<bool> JoinLobbyByCode(string lobbyCode)
        {
            if (string.IsNullOrWhiteSpace(lobbyCode))
            {
                OnLobbyError?.Invoke("Please enter a valid room code.");
                return false;
            }

            lobbyCode = lobbyCode.Trim().ToUpper();

            try
            {
                OnLobbyStatus?.Invoke($"Searching for Room [{lobbyCode}]...");
                CurrentLobby = await LobbyService.Instance.JoinLobbyByCodeAsync(lobbyCode);
                Debug.Log($"[LobbyManager] Joined Lobby: {CurrentLobby.Name}");

                if (CurrentLobby.Data != null && CurrentLobby.Data.ContainsKey("RelayCode"))
                {
                    string relayCode = CurrentLobby.Data["RelayCode"].Value;
                    Debug.Log($"[LobbyManager] Found Relay code in metadata: {relayCode}");

                    // Read host's selected match duration (5m / 7m / 10m)
                    float parsedDuration = 300f;
                    if (CurrentLobby.Data.ContainsKey("MatchDurationSeconds") &&
                        float.TryParse(CurrentLobby.Data["MatchDurationSeconds"].Value, out float lobbyDur) &&
                        lobbyDur > 0f)
                    {
                        parsedDuration = lobbyDur;
                    }
                    CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = parsedDuration;
                    Debug.Log($"[LobbyManager] Applied room match duration: {parsedDuration}s");

                    OnLobbyStatus?.Invoke("Connecting to Host via Relay...");
                    bool success = await ConnectionManager.Instance.StartClientWithRelay(relayCode);
                    if (success)
                    {
                        CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                        OnLobbyJoined?.Invoke(CurrentLobby);
                    }
                    return success;
                }
                else
                {
                    string err = "Lobby does not contain valid Relay metadata.";
                    Debug.LogError($"[LobbyManager] {err}");
                    OnLobbyError?.Invoke(err);
                    return false;
                }
            }
            catch (Exception ex)
            {
                // Fallback: If code is not found in Lobby, test if it's a direct Relay join code
                Debug.LogWarning($"[LobbyManager] Lobby join failed: {ex.Message}. Testing direct Relay connection with [{lobbyCode}]...");
                bool relaySuccess = await ConnectionManager.Instance.StartClientWithRelay(lobbyCode);
                if (relaySuccess)
                {
                    CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                    return true;
                }

                string msg = $"Room does not exist for code [{lobbyCode}]: {ex.Message}";
                Debug.LogWarning($"[LobbyManager] {msg}");
                OnLobbyError?.Invoke(msg);
                return false;
            }
        }

        #endregion

        #region Random Matchmaking (Quick Match)

        /// <summary>
        /// Looks for an open public lobby worldwide. If found, joins as Client.
        /// If none exists, creates a new public lobby with Relay as Host and waits for a match.
        /// </summary>
        public async Task<bool> QuickMatch()
        {
            int mySession = ++_quickMatchSessionId;
            CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = 300f;
            OnLobbyStatus?.Invoke("Searching for available matches worldwide...");

            // 0. Guarantee UGS Auth is signed in BEFORE calling QuickJoinLobbyAsync!
            if (ConnectionManager.Instance != null && !ConnectionManager.Instance.IsSignedIn)
            {
                bool signedIn = await ConnectionManager.Instance.InitializeServicesAsync();
                if (!signedIn || mySession != _quickMatchSessionId) return false;
            }

            // Small random jitter (50-500ms)
            int jitterMs = UnityEngine.Random.Range(50, 500);
            await Task.Delay(jitterMs);
            if (mySession != _quickMatchSessionId) return false;

            // 1. Try to quick-join an existing open public QuickMatch lobby
            if (await TryQuickJoinExistingAsync(mySession))
            {
                return true;
            }

            if (mySession != _quickMatchSessionId) return false;

            // 2. No open lobby yet -> host a new public lobby so other waiting random players can join us
            OnLobbyStatus?.Invoke("No active rooms found. Waiting for opponent...");
            string relayCodeHost = await ConnectionManager.Instance.StartHostWithRelay();
            if (mySession != _quickMatchSessionId)
            {
                ConnectionManager.Instance?.Disconnect();
                return false;
            }

            if (!string.IsNullOrEmpty(relayCodeHost))
            {
                string lobbyCode = await CreateLobby(relayCodeHost, isPrivate: false);
                if (mySession != _quickMatchSessionId)
                {
                    LeaveOrDeleteLobby();
                    ConnectionManager.Instance?.Disconnect();
                    return false;
                }

                if (!string.IsNullOrEmpty(lobbyCode))
                {
                    // 3. Simultaneous-Host Tie-Breaker Merge:
                    //    If 2+ players tapped Random Match at the exact same second and both hosted separate lobbies,
                    //    the lobby with the lexicographically LARGER ID automatically leaves its empty lobby
                    //    and joins the SMALLER ID lobby so they pair up 100% deterministically!
                    _ = SimultaneousHostMergeLoopAsync(mySession);
                    return true;
                }
            }

            return false;
        }

        private async Task<bool> TryQuickJoinExistingAsync(int mySession)
        {
            try
            {
                // Query the newest live, unlocked public QuickMatch lobbies first (avoids dead/stale ghost lobbies!)
                var queryOpts = new QueryLobbiesOptions
                {
                    Count = 10,
                    Filters = new List<QueryFilter>
                    {
                        new QueryFilter(QueryFilter.FieldOptions.AvailableSlots, "0", QueryFilter.OpOptions.GT),
                        new QueryFilter(QueryFilter.FieldOptions.IsLocked, "0", QueryFilter.OpOptions.EQ)
                    },
                    Order = new List<QueryOrder>
                    {
                        new QueryOrder(asc: false, field: QueryOrder.FieldOptions.Created)
                    }
                };

                var queryRes = await LobbyService.Instance.QueryLobbiesAsync(queryOpts);
                if (mySession != _quickMatchSessionId) return false;

                long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (queryRes?.Results != null && queryRes.Results.Count > 0)
                {
                    foreach (var candidate in queryRes.Results)
                    {
                        if (mySession != _quickMatchSessionId) return false;
                        if (candidate == null || candidate.IsLocked || candidate.AvailableSlots <= 0) continue;

                        // Skip stale/ghost lobbies older than 30 seconds (e.g. from a crashed app)
                        if (candidate.Data != null &&
                            candidate.Data.TryGetValue("CreatedAtUtc", out var tsObj) &&
                            long.TryParse(tsObj.Value, out long createdUtc) &&
                            (nowUtc - createdUtc) > 30)
                        {
                            continue;
                        }

                        try
                        {
                            var joined = await LobbyService.Instance.JoinLobbyByIdAsync(candidate.Id);
                            if (mySession != _quickMatchSessionId)
                            {
                                await SafeRemoveSelfFromLobbyAsync(joined.Id);
                                return false;
                            }

                            if (await ConnectToJoinedLobbyAsync(joined, mySession))
                            {
                                return true;
                            }
                        }
                        catch (Exception joinEx)
                        {
                            Debug.Log($"[LobbyManager] Skipped candidate lobby {candidate.Id}: {joinEx.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.Log($"[LobbyManager] QueryLobbies fallback note ({ex.Message}).");
            }

            return false;
        }

        private async Task SimultaneousHostMergeLoopAsync(int mySession)
        {
            // Continuously check every 2.0s throughout the live search window (rate-limit safe for UGS Lobby!)
            for (int attempt = 0; attempt < 5; attempt++)
            {
                await Task.Delay(2000);
                if (mySession != _quickMatchSessionId) return;
                if (CurrentLobby == null || !IsLobbyHost) return;
                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected) return;
                if (CurrentLobby.Players != null && CurrentLobby.Players.Count >= 2) return;

                try
                {
                    var queryOpts = new QueryLobbiesOptions
                    {
                        Count = 10,
                        Filters = new List<QueryFilter>
                        {
                            new QueryFilter(QueryFilter.FieldOptions.AvailableSlots, "0", QueryFilter.OpOptions.GT),
                            new QueryFilter(QueryFilter.FieldOptions.IsLocked, "0", QueryFilter.OpOptions.EQ)
                        },
                        Order = new List<QueryOrder>
                        {
                            new QueryOrder(asc: false, field: QueryOrder.FieldOptions.Created)
                        }
                    };
                    var response = await LobbyService.Instance.QueryLobbiesAsync(queryOpts);
                    if (mySession != _quickMatchSessionId || CurrentLobby == null) return;
                    if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected) return;
                    if (CurrentLobby.Players != null && CurrentLobby.Players.Count >= 2) return;

                    string myLobbyId = CurrentLobby.Id;
                    long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    Lobby bestTarget = null;

                    if (response?.Results != null)
                    {
                        foreach (var candidate in response.Results)
                        {
                            if (candidate == null || candidate.Id == myLobbyId || candidate.IsLocked || candidate.AvailableSlots <= 0)
                                continue;

                            // Skip stale/ghost lobbies older than 30s
                            if (candidate.Data != null &&
                                candidate.Data.TryGetValue("CreatedAtUtc", out var tsObj) &&
                                long.TryParse(tsObj.Value, out long createdUtc) &&
                                (nowUtc - createdUtc) > 30)
                            {
                                continue;
                            }

                            // Deterministic tie-breaker: only merge INTO a lobby whose ID is smaller than ours
                            // (guarantees the smaller-ID Host stays put while the larger-ID Host joins it!)
                            if (string.CompareOrdinal(candidate.Id, myLobbyId) < 0)
                            {
                                if (bestTarget == null || string.CompareOrdinal(candidate.Id, bestTarget.Id) < 0)
                                {
                                    bestTarget = candidate;
                                }
                            }
                        }
                    }

                    if (bestTarget != null)
                    {
                        Debug.Log($"<color=#00E5FF><b>[LobbyManager] Simultaneous-Host Merge! Leaving empty lobby {myLobbyId} to join waiting player {bestTarget.Id}...</b></color>");

                        // Delete our empty hosted lobby & disconnect empty Relay host first
                        string oldId = myLobbyId;
                        CurrentLobby = null;
                        _isPollingForOpponent = false;
                        try { await LobbyService.Instance.DeleteLobbyAsync(oldId); } catch { }
                        ConnectionManager.Instance?.Disconnect();

                        if (mySession != _quickMatchSessionId) return;

                        // Join the other waiting player's lobby directly!
                        var joined = await LobbyService.Instance.JoinLobbyByIdAsync(bestTarget.Id);
                        if (mySession != _quickMatchSessionId)
                        {
                            await SafeRemoveSelfFromLobbyAsync(joined.Id);
                            return;
                        }

                        bool connected = await ConnectToJoinedLobbyAsync(joined, mySession);
                        if (connected) return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LobbyManager] SimultaneousHostMerge check note: {ex.Message}");
                }
            }
        }

        private async Task<bool> ConnectToJoinedLobbyAsync(Lobby joined, int mySession)
        {
            if (joined == null) return false;
            Debug.Log($"[LobbyManager] Found match! Joined: {joined.Name}");

            if (joined.Data != null && joined.Data.ContainsKey("RelayCode"))
            {
                string relayCode = joined.Data["RelayCode"].Value;
                OnLobbyStatus?.Invoke("Connecting to opponent...");
                bool success = await ConnectionManager.Instance.StartClientWithRelay(relayCode);
                if (mySession != _quickMatchSessionId)
                {
                    ConnectionManager.Instance?.Disconnect();
                    await SafeRemoveSelfFromLobbyAsync(joined.Id);
                    CurrentLobby = null;
                    return false;
                }
                if (success)
                {
                    CurrentLobby = joined;
                    CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                    OnLobbyJoined?.Invoke(CurrentLobby);
                    return true;
                }

                // Relay connection failed (stale/dead host) -> clean up immediately so we NEVER get stuck on a dead lobby!
                Debug.LogWarning($"[LobbyManager] Relay join failed for lobby {joined.Id}. Leaving stale lobby...");
                await SafeRemoveSelfFromLobbyAsync(joined.Id);
                CurrentLobby = null;
                return false;
            }

            Debug.LogWarning("[LobbyManager] Joined lobby missing RelayCode. Leaving...");
            await SafeRemoveSelfFromLobbyAsync(joined.Id);
            CurrentLobby = null;
            return false;
        }

        private async Task SafeRemoveSelfFromLobbyAsync(string lobbyId)
        {
            try
            {
                if (AuthenticationService.Instance != null && AuthenticationService.Instance.IsSignedIn)
                {
                    await LobbyService.Instance.RemovePlayerAsync(lobbyId, AuthenticationService.Instance.PlayerId);
                }
            }
            catch { }
        }

        #endregion

        #region Clipboard & Share Helpers

        public void CopyRoomCodeToClipboard()
        {
            if (string.IsNullOrEmpty(CurrentLobbyCode)) return;
            GUIUtility.systemCopyBuffer = CurrentLobbyCode;
            Debug.Log($"[LobbyManager] Room Code copied to clipboard: {CurrentLobbyCode}");
            OnLobbyStatus?.Invoke($"Room Code [{CurrentLobbyCode}] copied to clipboard!");
        }

        public void CopyRoomShareLinkToClipboard()
        {
            if (string.IsNullOrEmpty(CurrentLobbyCode)) return;
            string shareText = $"Join my Clever vs Smart match! Room Code: {CurrentLobbyCode}";
            GUIUtility.systemCopyBuffer = shareText;
            Debug.Log($"[LobbyManager] Share message copied: {shareText}");
            OnLobbyStatus?.Invoke("Invite link copied to clipboard!");
        }

        #endregion

        #region Cleanup

        public async void LeaveOrDeleteLobby()
        {
            _isPollingForOpponent = false;

            if (CurrentLobby != null)
            {
                try
                {
                    if (IsLobbyHost)
                    {
                        await LobbyService.Instance.DeleteLobbyAsync(CurrentLobby.Id);
                        Debug.Log("[LobbyManager] Deleted hosted lobby.");
                    }
                    else if (AuthenticationService.Instance != null && AuthenticationService.Instance.IsSignedIn)
                    {
                        await LobbyService.Instance.RemovePlayerAsync(CurrentLobby.Id, AuthenticationService.Instance.PlayerId);
                        Debug.Log("[LobbyManager] Left lobby.");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LobbyManager] Leave/Delete exception: {ex.Message}");
                }
                finally
                {
                    CurrentLobby = null;
                }
            }
        }

        private void OnDisable()
        {
            LeaveOrDeleteLobby();
        }

        private void OnDestroy()
        {
            LeaveOrDeleteLobby();
        }

        #endregion
    }
}
