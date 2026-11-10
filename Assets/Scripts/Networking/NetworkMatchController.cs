using System;
using Unity.Collections;
using Unity.Networking.Transport;
using UnityEngine;
using UnityEngine.SceneManagement;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Presentation;

namespace CleverVsSmart.Networking
{
    /// <summary>
    /// Synchronizes match seed, turns, moves, and board state deterministically
    /// over high-speed Unity Transport packets without Netcode bloat or compiler errors.
    /// </summary>
    public class NetworkMatchController : MonoBehaviour
    {
        public static NetworkMatchController Instance { get; private set; }

        public int CurrentMatchSeed { get; private set; } = -1;
        public PlayerId LocalPlayerId => (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost) ? PlayerId.Smart : PlayerId.Clever;
        public PlayerId CurrentActivePlayer { get; private set; } = PlayerId.Smart;
        public bool IsLocalTurn => CurrentActivePlayer == LocalPlayerId;

        public event Action<TileMoveNetworkData> OnRemoteMoveReceived;
        public event Action<PlayerId> OnTurnChanged;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            else
            {
                Destroy(gameObject);
                return;
            }
        }

        private void Start()
        {
            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.OnDataReceived += HandleIncomingPacket;
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.OnDataReceived -= HandleIncomingPacket;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "MainGameesceeen")
            {
                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    // Host generates authoritative seed and sends to Client
                    int seed = UnityEngine.Random.Range(10000, 999999);
                    CurrentMatchSeed = seed;
                    CurrentActivePlayer = PlayerId.Smart;
                    Debug.Log($"[NetworkMatchController] Host loaded MainGameesceeen! Generated seed: {seed}");
                    SendMatchSeed(seed);
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.StartNewMatch(seed);
                    }
                }
                else
                {
                    Debug.Log("[NetworkMatchController] Client loaded MainGameesceeen. Waiting for Host seed...");
                }
            }
        }

        #region Packet Reception

        private void HandleIncomingPacket(NetworkMessageType type, DataStreamReader stream)
        {
            switch (type)
            {
                case NetworkMessageType.SceneTransition:
                    Debug.Log("[NetworkMatchController] Received SceneTransition packet -> Loading MainGameesceeen");
                    SceneManager.LoadScene("MainGameesceeen");
                    break;

                case NetworkMessageType.MatchSeed:
                    int receivedSeed = stream.ReadInt();
                    CurrentMatchSeed = receivedSeed;
                    CurrentActivePlayer = PlayerId.Smart;
                    Debug.Log($"[NetworkMatchController] Client received synced seed: {receivedSeed}");
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.StartNewMatch(receivedSeed);
                    }
                    break;

                case NetworkMessageType.TileMove:
                    byte x = stream.ReadByte();
                    byte y = stream.ReadByte();
                    bool isClockwise = stream.ReadByte() == 1;
                    byte playerByte = stream.ReadByte();
                    var player = (PlayerId)playerByte;
                    var dir = isClockwise ? RotationDirection.Clockwise : RotationDirection.CounterClockwise;

                    Debug.Log($"[NetworkMatchController] Synced move packet received: {player} at ({x}, {y}) {dir}");

                    // Notify game adapter (state machine handles turn switching / bonus turns deterministically)
                    var moveData = new TileMoveNetworkData(x, y, dir, player);
                    OnRemoteMoveReceived?.Invoke(moveData);
                    break;
            }
        }

        #endregion

        #region Packet Transmission

        public void SendMatchSeed(int seed)
        {
            if (ConnectionManager.Instance == null) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.MatchSeed, writer =>
            {
                writer.WriteInt(seed);
            });
        }

        public void RequestTileRotation(int x, int y, RotationDirection direction)
        {
            bool isClockwise = direction == RotationDirection.Clockwise;
            var player = LocalPlayerId;

            if (CurrentActivePlayer != player)
            {
                Debug.LogWarning($"[NetworkMatchController] Cannot move: It is {CurrentActivePlayer}'s turn!");
                return;
            }

            Debug.Log($"[NetworkMatchController] Local player {player} requesting tile rotation at ({x}, {y})");

            // Transmit packet over Relay
            BroadcastTileMove((byte)x, (byte)y, isClockwise, player);

            // Execute locally (state machine resolves moves and bonus turns deterministically)
            var moveData = new TileMoveNetworkData((byte)x, (byte)y, direction, player);
            OnRemoteMoveReceived?.Invoke(moveData);
        }

        public void SyncActivePlayer(PlayerId activePlayer)
        {
            if (CurrentActivePlayer != activePlayer)
            {
                CurrentActivePlayer = activePlayer;
                OnTurnChanged?.Invoke(CurrentActivePlayer);
            }
        }

        private void BroadcastTileMove(byte x, byte y, bool isClockwise, PlayerId player)
        {
            if (ConnectionManager.Instance == null) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.TileMove, writer =>
            {
                writer.WriteByte(x);
                writer.WriteByte(y);
                writer.WriteByte((byte)(isClockwise ? 1 : 0));
                writer.WriteByte((byte)player);
            });
        }

        #endregion
    }
}
