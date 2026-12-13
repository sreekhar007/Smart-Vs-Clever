using System;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Networking
{
    public enum NetworkMessageType : byte
    {
        SceneTransition          = 0x01, // Host -> Client: Load MainGameesceeen
        MatchSeed                = 0x02, // Host -> Client: Initial match seed
        ClientReady              = 0x03, // Client -> Host: Scene loaded & ready for seed/snapshot
        TileMoveRequest          = 0x04, // Client -> Host: Request tile rotation
        AuthoritativeMove        = 0x05, // Host -> Client: Authoritative move confirmation & state delta
        FullBoardSnapshot        = 0x06, // Host -> Client: Complete packed board state
        Ping                     = 0x07, // Host <-> Client: RTT latency measurement
        Pong                     = 0x08, // Host <-> Client: Echo timestamp
        ReconnectionRequest      = 0x09, // Client -> Host: Rejoining player handshake
        OpponentConnectionStatus = 0x0A, // Host <-> Client: Reconnecting overlay & grace countdown
        TileSelection            = 0x0B, // Host <-> Client: Live tile cursor selection sync
        MatchOver                = 0x0C, // Host -> Client: Authoritative 5:00/Match completion & winner sync
        TurnStateSync            = 0x0D, // Host -> Client: Authoritative turn change sync
        VertexUnlocked           = 0x0E, // Host -> Client: Synced popup & celebration animation for unlocked vertex
        MatchRematch             = 0x0F, // Host -> Client: Rematch on same session with new randomized layout & seed
        QuickEmote               = 0x10, // Host <-> Client: Preset quick reaction bubble (zero-toxicity social emote)
        BidUpdate                = 0x11, // Host <-> Client: Live pre-match bid amount preview
        BidLocked                = 0x12, // Host <-> Client: Final locked bid + Firebase UID + display name
        BiddingComplete          = 0x13, // Host -> Client: Authoritative escrow locked; match timer & gameplay start!
        FrozenTileTapped         = 0x14, // Host <-> Client: Synced icy rattle animation + freezetile SFX when tapping a frozen tile
        PlayerProfileSync        = 0x15  // Host <-> Client: Synced DisplayName + ISO-2 CountryCode for in-game shield nameplates
    }

    public delegate void PacketWriter(ref DataStreamWriter writer);

    /// <summary>
    /// High-performance Connection & Transport Manager for Clever vs Smart.
    /// Utilizes Unity Gaming Services (UGS) Anonymous Authentication, Unity Relay,
    /// and Unity Transport (ReliableSequenced UDP Pipeline) with zero Netcode bloat or compiler version conflicts.
    /// </summary>
    public class ConnectionManager : MonoBehaviour
    {
        public static ConnectionManager Instance { get; private set; }

        public string JoinCode { get; private set; }
        public string CurrentJoinCode => JoinCode;
        public bool IsServicesInitialized { get; private set; }
        public bool IsSignedIn => AuthenticationService.Instance != null && AuthenticationService.Instance.IsSignedIn;

        public NetworkDriver Driver;
        public NetworkPipeline ReliablePipeline;
        public NetworkConnection PeerConnection;

        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public bool IsListening { get; private set; }

        public int CurrentPingMs { get; private set; } = 0;
        private float _pingTimer = 0f;
        private const float PingInterval = 1.0f; // 1-second keepalive heartbeat to prevent Relay timeout
        private bool _isLoadingScene = false;
        public bool IsLoadingScene => _isLoadingScene;

        public event Action OnServicesReady;
        public event Action<string> OnStatusChanged;
        public event Action<string> OnError;
        public event Action OnPeerConnected;
        public event Action OnPeerDisconnected;
        public event Action<int> OnPingUpdated;
        public event Action<NetworkMessageType, DataStreamReader> OnDataReceived;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ForceRunInBackground()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
        }

        private void Awake()
        {
            Application.runInBackground = true; // Crucial: prevents Relay inactivity disconnect when window loses focus
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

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

        private async void Start()
        {
            await InitializeServicesAsync();
        }

        private void Update()
        {
            if (!Driver.IsCreated) return;

            try
            {
                Driver.ScheduleUpdate().Complete();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ConnectionManager] Driver update failed, shutting down driver: {ex.Message}");
                ShutdownDriver();
                return;
            }

            // Detect if Relay allocation timed out or was invalidated
            if (Driver.IsCreated && Driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid)
            {
                Debug.LogWarning("[ConnectionManager] Relay allocation is invalid or has timed out due to inactivity!");
                ShutdownDriver();
                OnStatusChanged?.Invoke("Room connection timed out. Please host or join a new match.");
                OnError?.Invoke("Room connection timed out due to inactivity.");
                OnPeerDisconnected?.Invoke();
                return;
            }

            // 1. Host incoming connection acceptance
            // In Unity Transport, a listening server MUST call Driver.Accept() to accept incoming connections!
            if (IsHost && IsListening)
            {
                NetworkConnection incoming;
                while (Driver.IsCreated && (incoming = Driver.Accept()) != default(NetworkConnection))
                {
                    PeerConnection = incoming;
                    IsConnected = true;
                    Debug.Log($"<color=#00FF88><b>[ConnectionManager] Host ACCEPTED incoming connection from Client: {incoming}</b></color>");
                    OnStatusChanged?.Invoke("Player 2 connected! Match ready.");
                    OnPeerConnected?.Invoke();
                }
            }

            // 2. Continuous Ping Heartbeat (unreliable datagram to keep Relay connection alive)
            if (IsConnected && PeerConnection.IsCreated)
            {
                _pingTimer -= Time.deltaTime;
                if (_pingTimer <= 0f)
                {
                    _pingTimer = PingInterval;
                    SendPacket(NetworkMessageType.Ping, (ref DataStreamWriter writer) =>
                    {
                        writer.WriteFloat(Time.realtimeSinceStartup);
                    }, reliable: false);
                }
            }

            // 3. Process all network events using Driver.PopEvent
            NetworkEvent.Type cmd;
            DataStreamReader stream;
            NetworkConnection eventConn;

            while (Driver.IsCreated && (cmd = Driver.PopEvent(out eventConn, out stream)) != NetworkEvent.Type.Empty)
            {
                if (cmd == NetworkEvent.Type.Connect)
                {
                    PeerConnection = eventConn;
                    IsConnected = true;
                    Debug.Log($"<color=#00FF88><b>[ConnectionManager] Connect event received for: {eventConn} (IsHost={IsHost})</b></color>");
                    OnStatusChanged?.Invoke(IsHost ? "Player 2 connected! Match ready." : "Connected to Host! Syncing match...");
                    OnPeerConnected?.Invoke();
                }
                else if (cmd == NetworkEvent.Type.Data)
                {
                    byte msgTypeByte = stream.ReadByte();
                    var msgType = (NetworkMessageType)msgTypeByte;

                    if (msgType == NetworkMessageType.Ping)
                    {
                        float sendTime = stream.ReadFloat();
                        SendPacket(NetworkMessageType.Pong, (ref DataStreamWriter writer) =>
                        {
                            writer.WriteFloat(sendTime);
                        }, reliable: false);
                    }
                    else if (msgType == NetworkMessageType.Pong)
                    {
                        float sendTime = stream.ReadFloat();
                        float rtt = Time.realtimeSinceStartup - sendTime;
                        CurrentPingMs = Mathf.RoundToInt(Mathf.Max(1f, rtt * 1000f));
                        OnPingUpdated?.Invoke(CurrentPingMs);
                    }
                    else if (msgType == NetworkMessageType.SceneTransition)
                    {
                        int receivedSeed = -1;
                        if (stream.Length - stream.GetBytesRead() >= 4)
                        {
                            receivedSeed = stream.ReadInt();
                        }
                        Debug.Log($"[ConnectionManager] Received SceneTransition packet! MatchSeed: {receivedSeed}. Transitioning to MainGameesceeen...");
                        CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                        if (receivedSeed != -1 && NetworkMatchController.Instance != null)
                        {
                            NetworkMatchController.Instance.SetMatchSeed(receivedSeed);
                        }
                        if (SceneManager.GetActiveScene().name != "MainGameesceeen" && !_isLoadingScene)
                        {
                            StartCoroutine(LoadSceneAsyncWithDriver("MainGameesceeen"));
                        }
                        OnDataReceived?.Invoke(msgType, stream);
                    }
                    else
                    {
                        OnDataReceived?.Invoke(msgType, stream);
                    }
                }
                else if (cmd == NetworkEvent.Type.Disconnect)
                {
                    Debug.LogWarning($"[ConnectionManager] Disconnect event received for connection: {eventConn}");
                    
                    if (PeerConnection.IsCreated && eventConn == PeerConnection)
                    {
                        IsConnected = false;
                        PeerConnection = default;
                        OnStatusChanged?.Invoke("Opponent disconnected.");
                        OnPeerDisconnected?.Invoke();
                    }
                    else if (IsHost && !IsConnected)
                    {
                        Debug.LogWarning("[ConnectionManager] Relay server connection closed or timed out due to inactivity.");
                        ShutdownDriver();
                        OnStatusChanged?.Invoke("Room timed out due to inactivity.");
                        OnError?.Invoke("Room timed out due to inactivity. Please create a new room.");
                        break;
                    }
                }
            }
        }

        public async Task<bool> InitializeServicesAsync()
        {
            if (IsServicesInitialized && IsSignedIn) return true;

            try
            {
                OnStatusChanged?.Invoke("Connecting to Unity Gaming Services...");
                await UnityServices.InitializeAsync();

                if (!AuthenticationService.Instance.IsSignedIn)
                {
                    OnStatusChanged?.Invoke("Signing in anonymously...");
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                    Debug.Log($"[ConnectionManager] Signed in! Player ID: {AuthenticationService.Instance.PlayerId}");
                }

                IsServicesInitialized = true;
                OnServicesReady?.Invoke();
                OnStatusChanged?.Invoke($"Signed in as {AuthenticationService.Instance.PlayerId.Substring(0, Mathf.Min(8, AuthenticationService.Instance.PlayerId.Length))}...");
                return true;
            }
            catch (Exception ex)
            {
                string msg = $"UGS Initialization Failed: {ex.Message}";
                Debug.LogWarning($"[ConnectionManager] {msg}. (Link project in Project Settings > Services to test live Relay).");
                OnError?.Invoke(msg);
                return false;
            }
        }

        #region Host (Player 1 - Smart)

        public static RelayServerData CreateRelayServerData(Allocation allocation, string connectionType = "udp")
        {
            RelayServerEndpoint endpoint = null;
            if (allocation.ServerEndpoints != null)
            {
                endpoint = allocation.ServerEndpoints.Find(e => e.ConnectionType.Equals(connectionType, StringComparison.OrdinalIgnoreCase));
                if (endpoint == null && allocation.ServerEndpoints.Count > 0)
                {
                    endpoint = allocation.ServerEndpoints[0];
                }
            }

            string host = endpoint != null ? endpoint.Host : allocation.RelayServer.IpV4;
            ushort port = endpoint != null ? (ushort)endpoint.Port : (ushort)allocation.RelayServer.Port;
            bool isSecure = endpoint != null ? endpoint.Secure : connectionType.Equals("dtls", StringComparison.OrdinalIgnoreCase);

            return new RelayServerData(
                host,
                port,
                allocation.AllocationIdBytes,
                allocation.ConnectionData,
                allocation.ConnectionData,
                allocation.Key,
                isSecure
            );
        }

        public static RelayServerData CreateJoinRelayServerData(JoinAllocation joinAllocation, string connectionType = "udp")
        {
            RelayServerEndpoint endpoint = null;
            if (joinAllocation.ServerEndpoints != null)
            {
                endpoint = joinAllocation.ServerEndpoints.Find(e => e.ConnectionType.Equals(connectionType, StringComparison.OrdinalIgnoreCase));
                if (endpoint == null && joinAllocation.ServerEndpoints.Count > 0)
                {
                    endpoint = joinAllocation.ServerEndpoints[0];
                }
            }

            string host = endpoint != null ? endpoint.Host : joinAllocation.RelayServer.IpV4;
            ushort port = endpoint != null ? (ushort)endpoint.Port : (ushort)joinAllocation.RelayServer.Port;
            bool isSecure = endpoint != null ? endpoint.Secure : connectionType.Equals("dtls", StringComparison.OrdinalIgnoreCase);

            return new RelayServerData(
                host,
                port,
                joinAllocation.AllocationIdBytes,
                joinAllocation.ConnectionData,
                joinAllocation.HostConnectionData,
                joinAllocation.Key,
                isSecure
            );
        }

        public async Task<string> StartHostWithRelay()
        {
            ShutdownDriver();

            if (!IsSignedIn)
            {
                bool signedIn = await InitializeServicesAsync();
                if (!signedIn)
                {
                    OnError?.Invoke("Cannot create room: Not signed into Gaming Services.");
                    return null;
                }
            }

            try
            {
                OnStatusChanged?.Invoke("Allocating Relay server...");
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(1);

                JoinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                Debug.Log($"[ConnectionManager] Relay Host Allocation created! Code: {JoinCode}");

                var serverData = CreateRelayServerData(allocation, "dtls");

                var settings = new NetworkSettings();
                try
                {
                    settings.WithRelayParameters(ref serverData);
                    Driver = NetworkDriver.Create(settings);
                }
                finally
                {
                    settings.Dispose();
                }

                ReliablePipeline = Driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));

                int bindResult = Driver.Bind(NetworkEndpoint.AnyIpv4);
                if (bindResult != 0)
                {
                    OnError?.Invoke($"Driver bind failed: {bindResult}");
                    return null;
                }

                int listenResult = Driver.Listen();
                if (listenResult != 0)
                {
                    OnError?.Invoke($"Driver listen failed: {listenResult}");
                    return null;
                }

                IsHost = true;
                IsListening = true;
                IsConnected = false;
                Debug.Log($"<color=#00FF88><b>[ConnectionManager] Host bound and listening on Relay server {serverData.Endpoint} (RelayStatus: {Driver.GetRelayConnectionStatus()})</b></color>");
                OnStatusChanged?.Invoke($"Room Created! Code: {JoinCode}");
                return JoinCode;
            }
            catch (Exception ex)
            {
                string msg = $"Relay Host Failed: {ex.Message}";
                Debug.LogError($"[ConnectionManager] {msg}");
                OnError?.Invoke(msg);
                return null;
            }
        }

        #endregion

        #region Client (Player 2 - Clever)

        public async Task<bool> StartClientWithRelay(string relayJoinCode)
        {
            ShutdownDriver();

            if (!IsSignedIn)
            {
                bool signedIn = await InitializeServicesAsync();
                if (!signedIn)
                {
                    OnError?.Invoke("Cannot join room: Not signed into Gaming Services.");
                    return false;
                }
            }

            try
            {
                OnStatusChanged?.Invoke($"Connecting to Relay [{relayJoinCode}]...");
                JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(relayJoinCode);
                JoinCode = relayJoinCode; // Enforce JoinCode persistence on Client!

                var serverData = CreateJoinRelayServerData(joinAllocation, "dtls");

                var settings = new NetworkSettings();
                try
                {
                    settings.WithRelayParameters(ref serverData);
                    Driver = NetworkDriver.Create(settings);
                }
                finally
                {
                    settings.Dispose();
                }

                ReliablePipeline = Driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));

                int bindResult = Driver.Bind(NetworkEndpoint.AnyIpv4);
                if (bindResult != 0)
                {
                    Debug.LogWarning($"[ConnectionManager] Client bind failed: {bindResult}");
                }

                // In Unity Transport with Relay, Connect() takes NO arguments!
                // Passing serverData.Endpoint bypasses Relay packet routing and causes "allocation ID not found".
                PeerConnection = Driver.Connect();

                IsHost = false;
                IsListening = false;
                Debug.Log($"<color=#00FF88><b>[ConnectionManager] Client connecting to Relay via Driver.Connect() (RelayStatus: {Driver.GetRelayConnectionStatus()})...</b></color>");
                return true;
            }
            catch (Exception ex)
            {
                string msg = $"Relay Join Failed: {ex.Message}";
                Debug.LogWarning($"[ConnectionManager] {msg}");
                OnError?.Invoke(msg);
                return false;
            }
        }

        #endregion

        #region Session & Packet Transmission

        public void SendPacket(NetworkMessageType type, PacketWriter payloadWriter = null, bool reliable = true)
        {
            if (!Driver.IsCreated || !PeerConnection.IsCreated)
            {
                Debug.LogWarning($"[ConnectionManager] Cannot send {type}: Driver.IsCreated={Driver.IsCreated}, PeerConnection.IsCreated={PeerConnection.IsCreated}");
                return;
            }

            try
            {
                int beginResult = -1;
                DataStreamWriter writer = default;

                if (reliable && ReliablePipeline != NetworkPipeline.Null)
                {
                    beginResult = Driver.BeginSend(ReliablePipeline, PeerConnection, out writer);
                    if (beginResult != 0)
                    {
                        // Flush pending transport queue once and retry reliable send before giving up
                        FlushDriver();
                        beginResult = Driver.BeginSend(ReliablePipeline, PeerConnection, out writer);
                    }
                }
                else
                {
                    beginResult = Driver.BeginSend(NetworkPipeline.Null, PeerConnection, out writer);
                }

                if (beginResult != 0)
                {
                    Debug.LogWarning($"[ConnectionManager] BeginSend error {beginResult} for {type} (reliable={reliable})!");
                    return;
                }

                writer.WriteByte((byte)type);
                payloadWriter?.Invoke(ref writer);

                int endResult = Driver.EndSend(writer);
                if (endResult < 0)
                {
                    Debug.LogWarning($"[ConnectionManager] EndSend error {endResult} for {type}!");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ConnectionManager] SendPacket failed for {type}: {ex.Message}");
            }
        }

        public void FlushDriver()
        {
            if (Driver.IsCreated)
            {
                try
                {
                    Driver.ScheduleUpdate().Complete();
                }
                catch { }
            }
        }

        public void StartGame()
        {
            if (IsHost)
            {
                Debug.Log("[ConnectionManager] Host starting game -> notifying client & loading MainGameesceeen");
                StartCoroutine(HostStartGameRoutine());
            }
        }

        private System.Collections.IEnumerator HostStartGameRoutine()
        {
            // 0. Host generates the authoritative match seed before transitioning
            int seed = NetworkMatchController.Instance != null && NetworkMatchController.Instance.CurrentMatchSeed != -1
                ? NetworkMatchController.Instance.CurrentMatchSeed
                : UnityEngine.Random.Range(10000, 999999);
            NetworkMatchController.Instance?.SetMatchSeed(seed);

            // 1. Send SceneTransition packet multiple times with seed embedded to guarantee delivery over Relay
            for (int i = 0; i < 3; i++)
            {
                SendPacket(NetworkMessageType.SceneTransition, (ref DataStreamWriter writer) =>
                {
                    writer.WriteInt(seed);
                });
                yield return new WaitForSecondsRealtime(0.04f);
            }

            // 2. Dual-redundancy: Update Lobby Data with GameStarted = true and MatchSeed
            if (LobbyManager.Instance != null && LobbyManager.Instance.IsLobbyHost)
            {
                var task = LobbyManager.Instance.SetLobbyGameStarted(seed);
                while (!task.IsCompleted)
                {
                    yield return null;
                }
            }

            CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
            yield return StartCoroutine(LoadSceneAsyncWithDriver("MainGameesceeen"));
        }

        public System.Collections.IEnumerator LoadSceneAsyncWithDriver(string sceneName)
        {
            if (_isLoadingScene || SceneManager.GetActiveScene().name == sceneName)
            {
                yield break;
            }

            _isLoadingScene = true;
            try
            {
                var asyncOp = SceneManager.LoadSceneAsync(sceneName);
                while (asyncOp != null && !asyncOp.isDone)
                {
                    yield return null;
                }
            }
            finally
            {
                _isLoadingScene = false;
            }
        }

        public void Disconnect()
        {
            ShutdownDriver();
            JoinCode = null;
            OnStatusChanged?.Invoke("Disconnected.");
        }

        public void ShutdownDriver()
        {
            try
            {
                if (Driver.IsCreated)
                {
                    if (PeerConnection.IsCreated)
                    {
                        Driver.Disconnect(PeerConnection);
                        PeerConnection = default;
                    }

                    Driver.Dispose();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ConnectionManager] Exception during ShutdownDriver: {ex.Message}");
            }
            finally
            {
                PeerConnection = default;
                IsHost = false;
                IsListening = false;
                IsConnected = false;
            }
        }

        private void OnApplicationQuit()
        {
            ShutdownDriver();
        }

        private void OnDisable()
        {
            // Keep driver alive on disable to prevent premature teardown during scene swaps
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                ShutdownDriver();
            }
        }

        #endregion
    }
}
 