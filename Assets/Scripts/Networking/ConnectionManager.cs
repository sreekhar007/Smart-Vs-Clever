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
        TileSelection            = 0x0B  // Host <-> Client: Live tile cursor selection sync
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
        private const float PingInterval = 2.0f;

        public event Action OnServicesReady;
        public event Action<string> OnStatusChanged;
        public event Action<string> OnError;
        public event Action OnPeerConnected;
        public event Action OnPeerDisconnected;
        public event Action<int> OnPingUpdated;
        public event Action<NetworkMessageType, DataStreamReader> OnDataReceived;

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

            // Accept incoming connections on Host
            if (IsHost && IsListening)
            {
                NetworkConnection incoming;
                while ((incoming = Driver.Accept()) != default)
                {
                    PeerConnection = incoming;
                    IsConnected = true;
                    Debug.Log("[ConnectionManager] Player 2 (Clever) connected to Host via Relay!");
                    OnStatusChanged?.Invoke("Player 2 connected! Match ready.");
                    OnPeerConnected?.Invoke();
                }
            }

            // Continuous Ping Heartbeat
            if (IsConnected && PeerConnection.IsCreated)
            {
                _pingTimer -= Time.deltaTime;
                if (_pingTimer <= 0f)
                {
                    _pingTimer = PingInterval;
                    SendPacket(NetworkMessageType.Ping, (ref DataStreamWriter writer) =>
                    {
                        writer.WriteFloat(Time.realtimeSinceStartup);
                    });
                }
            }

            // Process all network events using Driver.PopEvent
            NetworkEvent.Type cmd;
            DataStreamReader stream;
            NetworkConnection eventConn;

            while (Driver.IsCreated && (cmd = Driver.PopEvent(out eventConn, out stream)) != NetworkEvent.Type.Empty)
            {
                if (cmd == NetworkEvent.Type.Connect)
                {
                    PeerConnection = eventConn;
                    IsConnected = true;
                    Debug.Log($"[ConnectionManager] {(IsHost ? "Player 2 (Clever)" : "Host")} connected via Relay!");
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
                        });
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
                        Debug.Log("[ConnectionManager] Received SceneTransition packet! Transitioning client to MainGameesceeen...");
                        CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                        if (SceneManager.GetActiveScene().name != "MainGameesceeen")
                        {
                            SceneManager.LoadScene("MainGameesceeen");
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
                        // Relay allocation timed out due to inactivity on server side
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

                var serverData = new RelayServerData(
                    allocation.RelayServer.IpV4,
                    (ushort)allocation.RelayServer.Port,
                    allocation.AllocationIdBytes,
                    allocation.ConnectionData,
                    allocation.ConnectionData,
                    allocation.Key,
                    false
                );

                var settings = new NetworkSettings();
                settings.WithRelayParameters(ref serverData);

                Driver = NetworkDriver.Create(settings);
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

                var serverData = new RelayServerData(
                    joinAllocation.RelayServer.IpV4,
                    (ushort)joinAllocation.RelayServer.Port,
                    joinAllocation.AllocationIdBytes,
                    joinAllocation.ConnectionData,
                    joinAllocation.HostConnectionData,
                    joinAllocation.Key,
                    false
                );

                var settings = new NetworkSettings();
                settings.WithRelayParameters(ref serverData);

                Driver = NetworkDriver.Create(settings);
                ReliablePipeline = Driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));

                Driver.Bind(NetworkEndpoint.AnyIpv4);
                PeerConnection = Driver.Connect(serverData.Endpoint);

                IsHost = false;
                IsListening = false;
                Debug.Log($"[ConnectionManager] Client connecting to Relay server at {serverData.Endpoint}...");
                return true;
            }
            catch (Exception ex)
            {
                string msg = $"Relay Join Failed: {ex.Message}";
                Debug.LogError($"[ConnectionManager] {msg}");
                OnError?.Invoke(msg);
                return false;
            }
        }

        #endregion

        #region Session & Packet Transmission

        public void SendPacket(NetworkMessageType type, PacketWriter payloadWriter = null)
        {
            if (!Driver.IsCreated || !PeerConnection.IsCreated) return;

            Driver.BeginSend(ReliablePipeline, PeerConnection, out var writer);
            writer.WriteByte((byte)type);
            payloadWriter?.Invoke(ref writer);
            Driver.EndSend(writer);

            // Immediately flush outgoing transport pipeline to socket
            try
            {
                Driver.ScheduleUpdate().Complete();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ConnectionManager] Send flush warning: {ex.Message}");
            }
        }

        public void StartGame()
        {
            if (IsHost)
            {
                Debug.Log("[ConnectionManager] Host starting game -> notifying client & loading MainGameesceeen");

                // 1. Send SceneTransition packet over Reliable Relay pipeline
                SendPacket(NetworkMessageType.SceneTransition, null);

                // 2. Dual-redundancy: Update Lobby Data with GameStarted = true
                if (LobbyManager.Instance != null && LobbyManager.Instance.IsLobbyHost)
                {
                    _ = LobbyManager.Instance.SetLobbyGameStarted();
                }

                CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                SceneManager.LoadScene("MainGameesceeen");
            }
        }

        public void Disconnect()
        {
            ShutdownDriver();
            JoinCode = null;
            OnStatusChanged?.Invoke("Disconnected.");
        }

        private void ShutdownDriver()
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
                IsHost = false;
                IsListening = false;
                IsConnected = false;
            }
        }

        private void OnDisable()
        {
            ShutdownDriver();
        }

        private void OnDestroy()
        {
            ShutdownDriver();
        }

        #endregion
    }
}
