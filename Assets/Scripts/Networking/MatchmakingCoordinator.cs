using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using CleverVsSmart.AI;
using CleverVsSmart.Presentation.UI;

namespace CleverVsSmart.Networking
{
    /// <summary>
    /// Coordinates Hybrid Matchmaking for Clever vs Smart:
    /// 1. Searches for a real human player via UGS Lobby for a realistic window (6.0s - 7.5s).
    /// 2. If a real human connects, seamlessly transitions into a standard online Relay match.
    /// 3. If no player is found within the window, triggers the "Ghost Match" fallback:
    ///    Presents a realistic opponent profile (Name, Flag, Level, Ping) with a "MATCH FOUND!" card,
    ///    silently cleans up the waiting lobby, and loads MainGameesceeen where CleverBotEngine plays as Player 2.
    /// </summary>
    public class MatchmakingCoordinator : MonoBehaviour
    {
        public static MatchmakingCoordinator Instance { get; private set; }

        public const float MaxSetupWaitSeconds = 12.0f;   // Mobile 4G/5G-safe cap for UGS Auth + Relay + Lobby creation
        public const float LiveLobbyWaitSeconds = 12.0f;  // Full 12s of real worldwide human discovery AFTER room is live!
        private Coroutine _matchmakingCoroutine;
        private bool _isCancelled = false;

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

        public void StartRandomMatchmaking()
        {
            // Strictly block Random Matchmaking (and never fall back to a bot) when offline!
            if (!OfflineConnectionGuard.EnsureOnlineOrShowPopup("Random Match"))
            {
                return;
            }

            if (_matchmakingCoroutine != null) StopCoroutine(_matchmakingCoroutine);
            _isCancelled = false;
            _matchmakingCoroutine = StartCoroutine(MatchmakingRoutine());
        }

        public void CancelMatchmaking()
        {
            _isCancelled = true;
            if (_matchmakingCoroutine != null)
            {
                StopCoroutine(_matchmakingCoroutine);
                _matchmakingCoroutine = null;
            }

            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.HideMatchmakingOverlay();
                MultiplayerRoomModals.Instance.ShowToast("Matchmaking cancelled.");
            }

            if (LobbyManager.Instance != null) LobbyManager.Instance.CancelQuickMatch();
            if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
        }

        private IEnumerator MatchmakingRoutine()
        {
            Debug.Log("<color=#00FF88><b>[MatchmakingCoordinator] Starting Hybrid Matchmaking...</b></color>");

            // 1. Show UI Overlay
            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ResetMatchmakingDetails();
                MultiplayerRoomModals.Instance.ShowMatchmakingOverlay();
                MultiplayerRoomModals.Instance.UpdateMatchmakingStatus("Searching for opponent worldwide...");
            }

            // 2. Start UGS Lobby QuickMatch in background
            if (LobbyManager.Instance != null)
            {
                _ = LobbyManager.Instance.QuickMatch();
            }

            float setupTimer = 0f;
            float liveWaitTimer = 0f;
            bool isLobbyLive = false;
            int dotCount = 0;
            float dotTimer = 0f;
            bool realPlayerFound = false;

            // 3. Two-Stage Search Loop:
            //    Stage A (Setup): Wait for QuickJoin or Lobby creation (capped at MaxSetupWaitSeconds if offline)
            //    Stage B (Live):  Once room is live, wait a FULL LiveLobbyWaitSeconds (8s) for worldwide players!
            while (true)
            {
                if (_isCancelled) yield break;

                // If internet drops mid-search, abort immediately — NEVER fall back to a bot while offline!
                if (!OfflineConnectionGuard.IsOnline)
                {
                    if (MultiplayerRoomModals.Instance != null) MultiplayerRoomModals.Instance.HideMatchmakingOverlay();
                    if (LobbyManager.Instance != null) LobbyManager.Instance.CancelQuickMatch();
                    if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();
                    OfflineConnectionGuard.ShowOfflinePopup("Random Match");
                    _matchmakingCoroutine = null;
                    yield break;
                }

                float dt = Time.unscaledDeltaTime;
                dotTimer += dt;

                var conn = ConnectionManager.Instance;
                var lobby = LobbyManager.Instance;

                if (!isLobbyLive && lobby != null && lobby.CurrentLobby != null)
                {
                    isLobbyLive = true;
                    Debug.Log($"<color=#00E5FF>[MatchmakingCoordinator] Global lobby is LIVE after {setupTimer:F1}s! Waiting full {LiveLobbyWaitSeconds}s for worldwide opponent...</color>");
                }

                if (isLobbyLive)
                {
                    liveWaitTimer += dt;
                    if (liveWaitTimer >= LiveLobbyWaitSeconds) break;
                }
                else
                {
                    setupTimer += dt;
                    if (setupTimer >= MaxSetupWaitSeconds) break;
                }

                if (dotTimer >= 0.35f)
                {
                    dotTimer = 0f;
                    dotCount = (dotCount + 1) % 4;
                    string dots = new string('.', dotCount);
                    if (MultiplayerRoomModals.Instance != null)
                    {
                        string statusMsg = isLobbyLive
                            ? $"Searching for opponent worldwide{dots}"
                            : $"Connecting to global matchmaking{dots}";
                        MultiplayerRoomModals.Instance.UpdateMatchmakingStatus(statusMsg);
                    }
                }

                // Check if a real human connected via Relay transport OR joined Lobby
                bool isTransportReady = conn != null && (conn.IsConnected || conn.PeerConnection.IsCreated);
                bool isLobbyReady = lobby != null && lobby.CurrentLobby != null &&
                                    lobby.CurrentLobby.Players != null && lobby.CurrentLobby.Players.Count >= 2;

                if (isTransportReady || isLobbyReady)
                {
                    realPlayerFound = true;
                    Debug.Log("<color=#00FF88><b>[MatchmakingCoordinator] Real human player found! Transitioning to live 1v1 match...</b></color>");
                    break;
                }

                yield return null;
            }

            // 4A. Real Human Found: Wait briefly for Relay UDP handshake before Host launches scene!
            if (realPlayerFound)
            {
                CleverBotEngine.IsBotMatch = false;
                CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                if (MultiplayerRoomModals.Instance != null)
                {
                    MultiplayerRoomModals.Instance.UpdateMatchmakingStatus("Opponent connected! Syncing Relay...", new Color(0.2f, 1f, 0.45f));
                }

                // Wait up to 3.5s for Relay transport handshake so Client never misses the SceneTransition packet!
                float relaySyncWait = 0f;
                while (relaySyncWait < 3.5f)
                {
                    if (_isCancelled) yield break;
                    var c = ConnectionManager.Instance;
                    if (c != null && c.IsConnected) break;
                    relaySyncWait += Time.unscaledDeltaTime;
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(0.45f);

                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    if (MultiplayerRoomModals.Instance != null)
                    {
                        MultiplayerRoomModals.Instance.HideMatchmakingOverlay();
                    }
                    ConnectionManager.Instance.StartGame();
                }
                else
                {
                    // Client: keep overlay visible until Host's SceneTransition loads MainGameesceeen
                    if (MultiplayerRoomModals.Instance != null)
                    {
                        MultiplayerRoomModals.Instance.UpdateMatchmakingStatus("Opponent found! Starting match...", new Color(0.2f, 1f, 0.45f));
                    }
                }
                yield break;
            }

            // 4B. Timeout reached: Trigger Seamless Ghost Match with Bot Opponent!
            Debug.Log("<color=#FFCC00><b>[MatchmakingCoordinator] Search window elapsed. Triggering seamless Bot Match Fallback...</b></color>");

            // Silently disband/leave the empty public lobby in the background
            if (LobbyManager.Instance != null) LobbyManager.Instance.CancelQuickMatch();
            if (ConnectionManager.Instance != null) ConnectionManager.Instance.Disconnect();

            // Generate realistic Opponent Persona
            var persona = BotPersonaDatabase.GenerateRandomPersona();
            CleverBotEngine.CurrentPersona = persona;
            CleverBotEngine.IsBotMatch = true;
            CleverVsSmart.Presentation.GameManager.IsOnlineMatch = false; // Runs authoritative local match with 100% online disguise!

            // Update UI with "MATCH FOUND!" card
            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.ShowMatchFoundCard(persona.DisplayName, persona.CountryFlag, persona.Level, persona.BasePingMs);
            }

            // Countdown: 3, 2, 1...
            for (int countdown = 3; countdown >= 1; countdown--)
            {
                if (_isCancelled) yield break;
                if (MultiplayerRoomModals.Instance != null)
                {
                    MultiplayerRoomModals.Instance.UpdateMatchmakingStatus($"Match starting in {countdown}...", new Color(0.2f, 1f, 0.45f));
                }
                yield return new WaitForSecondsRealtime(1.0f);
            }

            if (MultiplayerRoomModals.Instance != null)
            {
                MultiplayerRoomModals.Instance.HideMatchmakingOverlay();
            }

            // Load Game Scene
            SceneManager.LoadScene("MainGameesceeen");
        }
    }
}
