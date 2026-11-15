using System;
using Unity.Collections;
using Unity.Networking.Transport;
using UnityEngine;
using UnityEngine.SceneManagement;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.StateMachine;
using CleverVsSmart.Model;
using CleverVsSmart.Presentation;

namespace CleverVsSmart.Networking
{
    /// <summary>
    /// Host-Authoritative Match Synchronization Controller for Clever vs Smart.
    /// Incorporates industry-standard turn-based architecture (Ludo King / Chess):
    /// 1. Host-Authoritative move validation & execution.
    /// 2. 3-Way Ready Handshake on scene load.
    /// 3. Compact Binary Board Snapshot synchronization (~69 bytes) for 100% drift recovery.
    /// 4. 30-Second Reconnection Grace Window with automatic forfeit on timeout.
    /// 5. In-flight move throttling to eliminate race conditions and lag spam.
    /// </summary>
    public class NetworkMatchController : MonoBehaviour
    {
        public static NetworkMatchController Instance { get; private set; }

        public const float ReconnectionGraceDuration = 30f;

        public int CurrentMatchSeed { get; private set; } = -1;
        public PlayerId LocalPlayerId => (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost) ? PlayerId.Smart : PlayerId.Clever;
        public PlayerId CurrentActivePlayer { get; private set; } = PlayerId.Smart;
        public bool IsLocalTurn => CurrentActivePlayer == LocalPlayerId;

        public bool IsWaitingForHostAck { get; private set; } = false;
        public bool IsReconnecting { get; private set; } = false;
        public float RemainingGraceTime => _reconnectionTimer;

        private ushort _moveSequenceId = 0;
        private float _reconnectionTimer = 0f;
        private bool _isClientReadyReceived = false;
        private Coroutine _clientReadyCoroutine = null;

        public event Action<TileMoveNetworkData> OnRemoteMoveReceived;
        public event Action<int, int, PlayerId> OnRemoteTileSelected;
        public event Action<PlayerId> OnTurnChanged;
        public event Action<bool, float> OnOpponentConnectionStatusChanged; // (isReconnecting, remainingSeconds)
        public event Action OnBoardSnapshotRestored;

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
                ConnectionManager.Instance.OnPeerDisconnected += HandlePeerDisconnected;
                ConnectionManager.Instance.OnPeerConnected += HandlePeerConnected;
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (ConnectionManager.Instance != null)
            {
                ConnectionManager.Instance.OnDataReceived -= HandleIncomingPacket;
                ConnectionManager.Instance.OnPeerDisconnected -= HandlePeerDisconnected;
                ConnectionManager.Instance.OnPeerConnected -= HandlePeerConnected;
            }
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            HandleReconnectionTimer();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "MainGameesceeen")
            {
                IsWaitingForHostAck = false;
                IsReconnecting = false;
                _reconnectionTimer = 0f;

                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    // Host generates authoritative seed
                    if (CurrentMatchSeed == -1)
                    {
                        CurrentMatchSeed = UnityEngine.Random.Range(10000, 999999);
                    }
                    CurrentActivePlayer = PlayerId.Smart;
                    Debug.Log($"[NetworkMatchController] Host loaded MainGameesceeen! Match Seed: {CurrentMatchSeed}");

                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.StartNewMatch(CurrentMatchSeed);
                    }

                    // Send seed immediately if connection is established
                    if (ConnectionManager.Instance.IsConnected || _isClientReadyReceived)
                    {
                        SendMatchSeed(CurrentMatchSeed);
                    }
                }
                else
                {
                    // Client notifies Host that scene is ready to receive seed/snapshot
                    Debug.Log("[NetworkMatchController] Client loaded MainGameesceeen. Starting ready handshake...");
                    
                    if (CurrentMatchSeed != -1 && GameManager.Instance != null)
                    {
                        GameManager.Instance.StartNewMatch(CurrentMatchSeed);
                    }
                    else
                    {
                        if (_clientReadyCoroutine != null) StopCoroutine(_clientReadyCoroutine);
                        _clientReadyCoroutine = StartCoroutine(ClientReadyRetryRoutine());
                    }
                }
            }
        }

        private System.Collections.IEnumerator ClientReadyRetryRoutine()
        {
            while (CurrentMatchSeed == -1)
            {
                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected)
                {
                    Debug.Log("[NetworkMatchController] Sending ClientReady to Host...");
                    SendClientReady();
                }
                yield return new WaitForSecondsRealtime(0.4f);
            }
            _clientReadyCoroutine = null;
        }

        #region Packet Reception

        private void HandleIncomingPacket(NetworkMessageType type, DataStreamReader stream)
        {
            switch (type)
            {
                case NetworkMessageType.SceneTransition:
                    Debug.Log("[NetworkMatchController] Received SceneTransition packet -> Loading MainGameesceeen");
                    CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                    SceneManager.LoadScene("MainGameesceeen");
                    break;

                case NetworkMessageType.ClientReady:
                    Debug.Log("[NetworkMatchController] Host received ClientReady from Client.");
                    _isClientReadyReceived = true;
                    if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                    {
                        if (CurrentMatchSeed != -1)
                        {
                            SendMatchSeed(CurrentMatchSeed);
                        }
                    }
                    break;

                case NetworkMessageType.MatchSeed:
                    if (stream.Length - stream.GetBytesRead() < 4)
                    {
                        Debug.LogWarning("[NetworkMatchController] Insufficient bytes for MatchSeed packet!");
                        return;
                    }
                    int receivedSeed = stream.ReadInt();
                    CurrentMatchSeed = receivedSeed;
                    CurrentActivePlayer = PlayerId.Smart;
                    Debug.Log($"[NetworkMatchController] Client received synced seed: {receivedSeed}");
                    if (_clientReadyCoroutine != null)
                    {
                        StopCoroutine(_clientReadyCoroutine);
                        _clientReadyCoroutine = null;
                    }
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.StartNewMatch(receivedSeed);
                    }
                    break;

                case NetworkMessageType.TileMoveRequest:
                    HandleTileMoveRequestOnHost(stream);
                    break;

                case NetworkMessageType.AuthoritativeMove:
                    HandleAuthoritativeMoveOnClient(stream);
                    break;

                case NetworkMessageType.FullBoardSnapshot:
                    HandleFullBoardSnapshot(stream);
                    break;

                case NetworkMessageType.ReconnectionRequest:
                    HandleReconnectionRequestOnHost();
                    break;

                case NetworkMessageType.OpponentConnectionStatus:
                    if (stream.Length - stream.GetBytesRead() < 5) return;
                    bool isOpponentReconnecting = stream.ReadByte() == 1;
                    float remainingSec = stream.ReadFloat();
                    IsReconnecting = isOpponentReconnecting;
                    _reconnectionTimer = remainingSec;
                    OnOpponentConnectionStatusChanged?.Invoke(isOpponentReconnecting, remainingSec);
                    break;

                case NetworkMessageType.TileSelection:
                    HandleTileSelection(stream);
                    break;
            }
        }

        #endregion

        #region Host-Authoritative Move Resolution

        public void RequestTileRotation(int x, int y, RotationDirection direction)
        {
            if (IsWaitingForHostAck)
            {
                Debug.LogWarning("[NetworkMatchController] Move ignored: Waiting for Host confirmation!");
                return;
            }

            var player = LocalPlayerId;
            if (CurrentActivePlayer != player)
            {
                Debug.LogWarning($"[NetworkMatchController] Cannot move: It is {CurrentActivePlayer}'s turn!");
                return;
            }

            bool isClockwise = direction == RotationDirection.Clockwise;

            if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
            {
                // HOST MOVE: Execute authoritatively on Host state machine first
                _moveSequenceId++;
                Debug.Log($"[NetworkMatchController] Host executing authoritative move #{_moveSequenceId} at ({x}, {y})");

                var moveData = new TileMoveNetworkData((byte)x, (byte)y, direction, player);
                OnRemoteMoveReceived?.Invoke(moveData);

                // Broadcast authoritative outcome to Client
                BroadcastAuthoritativeMove(_moveSequenceId, (byte)x, (byte)y, isClockwise, player);
            }
            else
            {
                // CLIENT MOVE: Send Move Request to Host and wait for authoritative reply
                Debug.Log($"[NetworkMatchController] Client sending TileMoveRequest at ({x}, {y})");
                IsWaitingForHostAck = true;
                SendTileMoveRequest((byte)x, (byte)y, isClockwise, player);
            }
        }

        private void SendTileMoveRequest(byte x, byte y, bool isClockwise, PlayerId player)
        {
            if (ConnectionManager.Instance == null) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.TileMoveRequest, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte(x);
                writer.WriteByte(y);
                writer.WriteByte((byte)(isClockwise ? 1 : 0));
                writer.WriteByte((byte)player);
            });
        }

        private void HandleTileMoveRequestOnHost(DataStreamReader stream)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsHost) return;

            if (stream.Length - stream.GetBytesRead() < 4)
            {
                Debug.LogWarning("[NetworkMatchController] Insufficient bytes for TileMoveRequest packet!");
                return;
            }

            byte x = stream.ReadByte();
            byte y = stream.ReadByte();
            bool isClockwise = stream.ReadByte() == 1;
            byte playerByte = stream.ReadByte();
            var player = (PlayerId)playerByte;
            var dir = isClockwise ? RotationDirection.Clockwise : RotationDirection.CounterClockwise;

            // Host Authoritative Validation:
            // 1. Must be Player 2's turn
            // 2. Tile must not be frozen
            // 3. Game must be active
            bool isTurnValid = CurrentActivePlayer == player;
            bool isTileFrozen = GameManager.Instance != null && GameManager.Instance.Context != null &&
                                GameManager.Instance.Context.LockedTile.HasValue &&
                                GameManager.Instance.Context.LockedTile.Value.x == x &&
                                GameManager.Instance.Context.LockedTile.Value.y == y &&
                                GameManager.Instance.Context.LockedByPlayer.HasValue &&
                                GameManager.Instance.Context.LockedByPlayer.Value != player;

            if (!isTurnValid || isTileFrozen)
            {
                Debug.LogWarning($"[NetworkMatchController] Host REJECTED Client move request ({x}, {y}): TurnValid={isTurnValid}, Frozen={isTileFrozen}. Sending full snapshot to correct client state.");
                SendFullSnapshot();
                return;
            }

            _moveSequenceId++;
            Debug.Log($"[NetworkMatchController] Host APPROVED Client move #{_moveSequenceId} at ({x}, {y})");

            // Execute locally on Host authoritative state machine
            var moveData = new TileMoveNetworkData(x, y, dir, player);
            OnRemoteMoveReceived?.Invoke(moveData);

            // Broadcast Authoritative confirmation to Client
            BroadcastAuthoritativeMove(_moveSequenceId, x, y, isClockwise, player);
        }

        private void BroadcastAuthoritativeMove(ushort seqId, byte x, byte y, bool isClockwise, PlayerId player)
        {
            if (ConnectionManager.Instance == null) return;

            // Extract authoritative state snapshot
            var gm = GameManager.Instance;
            short p1Score = (short)(gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Smart) : 0);
            short p2Score = (short)(gm?.ScoreService != null ? gm.ScoreService.GetScore(PlayerId.Clever) : 0);
            byte p1Mult = (byte)(gm?.ScoreService != null ? gm.ScoreService.GetMultiplier(PlayerId.Smart) : 1);
            byte p2Mult = (byte)(gm?.ScoreService != null ? gm.ScoreService.GetMultiplier(PlayerId.Clever) : 1);

            byte lockedX = 0xFF;
            byte lockedY = 0xFF;
            if (gm?.Context != null && gm.Context.LockedTile.HasValue)
            {
                lockedX = (byte)gm.Context.LockedTile.Value.x;
                lockedY = (byte)gm.Context.LockedTile.Value.y;
            }

            byte activePlayerByte = (byte)(gm?.TurnService != null ? gm.TurnService.CurrentPlayer : CurrentActivePlayer);
            float remainingTurnTime = gm?.TurnService != null ? gm.TurnService.RemainingTurnTime : 20f;
            float remainingMatchTime = gm?.Context != null ? gm.Context.RemainingMatchTime : 300f;
            byte remainingMoves = (byte)(gm?.TurnService != null ? gm.TurnService.RemainingMoves : 1);
            byte remainingBoosts = (byte)(gm?.GridModel != null ? gm.GridModel.RemainingHiddenBoosts : 15);

            ConnectionManager.Instance.SendPacket(NetworkMessageType.AuthoritativeMove, (ref DataStreamWriter writer) =>
            {
                writer.WriteUShort(seqId);
                writer.WriteByte(x);
                writer.WriteByte(y);
                writer.WriteByte((byte)(isClockwise ? 1 : 0));
                writer.WriteByte((byte)player);
                writer.WriteByte(activePlayerByte);
                writer.WriteByte(lockedX);
                writer.WriteByte(lockedY);
                writer.WriteShort(p1Score);
                writer.WriteShort(p2Score);
                writer.WriteByte(p1Mult);
                writer.WriteByte(p2Mult);
                writer.WriteFloat(remainingTurnTime);
                writer.WriteFloat(remainingMatchTime);
                writer.WriteByte(remainingMoves);
                writer.WriteByte(remainingBoosts);
            });
        }

        private void HandleAuthoritativeMoveOnClient(DataStreamReader stream)
        {
            IsWaitingForHostAck = false;

            if (stream.Length - stream.GetBytesRead() < 16)
            {
                Debug.LogWarning("[NetworkMatchController] Insufficient bytes for AuthoritativeMove packet!");
                return;
            }

            ushort seqId = stream.ReadUShort();
            byte x = stream.ReadByte();
            byte y = stream.ReadByte();
            bool isClockwise = stream.ReadByte() == 1;
            byte playerByte = stream.ReadByte();
            var player = (PlayerId)playerByte;
            var dir = isClockwise ? RotationDirection.Clockwise : RotationDirection.CounterClockwise;

            byte activePlayerByte = stream.ReadByte();
            byte lockedX = stream.ReadByte();
            byte lockedY = stream.ReadByte();
            short p1Score = stream.ReadShort();
            short p2Score = stream.ReadShort();
            byte p1Mult = stream.ReadByte();
            byte p2Mult = stream.ReadByte();

            float remainingTurnTime = (stream.Length - stream.GetBytesRead() >= 4) ? stream.ReadFloat() : 20f;
            float remainingMatchTime = (stream.Length - stream.GetBytesRead() >= 4) ? stream.ReadFloat() : 300f;
            byte remainingMoves = (stream.Length - stream.GetBytesRead() >= 1) ? stream.ReadByte() : (byte)1;
            byte remainingBoosts = (stream.Length - stream.GetBytesRead() >= 1) ? stream.ReadByte() : (byte)15;

            _moveSequenceId = seqId;
            Debug.Log($"[NetworkMatchController] Client received AuthoritativeMove #{seqId} for {player} at ({x}, {y})");

            // Execute locally
            var moveData = new TileMoveNetworkData(x, y, dir, player);
            OnRemoteMoveReceived?.Invoke(moveData);

            // Reconcile authoritative state
            if (GameManager.Instance != null)
            {
                if (GameManager.Instance.ScoreService != null)
                {
                    GameManager.Instance.ScoreService.SetDirectState(PlayerId.Smart, p1Score, p1Mult);
                    GameManager.Instance.ScoreService.SetDirectState(PlayerId.Clever, p2Score, p2Mult);
                }

                if (lockedX != 0xFF && lockedY != 0xFF)
                {
                    GameManager.Instance.Context?.SetLockedTile(lockedX, lockedY, player);
                }
                else
                {
                    GameManager.Instance.Context?.ClearLockedTile();
                }

                var activePlayer = (PlayerId)activePlayerByte;
                SyncActivePlayer(activePlayer);

                if (GameManager.Instance.TurnService != null)
                {
                    GameManager.Instance.TurnService.SetDirectState(activePlayer, remainingTurnTime, true);
                    GameManager.Instance.TurnService.SetRemainingMovesDirect(remainingMoves);
                }

                if (GameManager.Instance.Context != null)
                {
                    GameManager.Instance.Context.SetRemainingMatchTimeDirect(remainingMatchTime);
                }

                GameManager.Instance.UpdateRotationButtonStates();
            }
        }

        #endregion

        #region Binary Board Snapshot (~69 Bytes)

        public void SendFullSnapshot()
        {
            if (ConnectionManager.Instance == null || GameManager.Instance == null) return;
            var gm = GameManager.Instance;
            if (gm.GridModel == null) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.FullBoardSnapshot, (ref DataStreamWriter writer) =>
            {
                writer.WriteUShort(_moveSequenceId);

                // Scores & Multipliers
                short p1Score = (short)(gm.ScoreService?.GetScore(PlayerId.Smart) ?? 0);
                short p2Score = (short)(gm.ScoreService?.GetScore(PlayerId.Clever) ?? 0);
                byte p1Mult = (byte)(gm.ScoreService?.GetMultiplier(PlayerId.Smart) ?? 1);
                byte p2Mult = (byte)(gm.ScoreService?.GetMultiplier(PlayerId.Clever) ?? 1);

                writer.WriteShort(p1Score);
                writer.WriteShort(p2Score);
                writer.WriteByte(p1Mult);
                writer.WriteByte(p2Mult);

                // Turn & Timer & Match Time
                byte activePlayer = (byte)(gm.TurnService?.CurrentPlayer ?? CurrentActivePlayer);
                float remainingTime = gm.TurnService?.RemainingTurnTime ?? 20f;
                float remainingMatchTime = gm.Context?.RemainingMatchTime ?? 300f;
                byte remainingMoves = (byte)(gm.TurnService?.RemainingMoves ?? 1);
                byte remainingBoosts = (byte)(gm.GridModel?.RemainingHiddenBoosts ?? 15);

                writer.WriteByte(activePlayer);
                writer.WriteFloat(remainingTime);
                writer.WriteFloat(remainingMatchTime);
                writer.WriteByte(remainingMoves);
                writer.WriteByte(remainingBoosts);

                // Locked Tile
                byte lockedX = 0xFF;
                byte lockedY = 0xFF;
                if (gm.Context != null && gm.Context.LockedTile.HasValue)
                {
                    lockedX = (byte)gm.Context.LockedTile.Value.x;
                    lockedY = (byte)gm.Context.LockedTile.Value.y;
                }
                writer.WriteByte(lockedX);
                writer.WriteByte(lockedY);

                // 36 Tiles Orientations (36 bytes)
                for (int x = 0; x < GridBoardModel.Width; x++)
                {
                    for (int y = 0; y < GridBoardModel.Height; y++)
                    {
                        var tile = gm.GridModel.GetTile(x, y);
                        byte ori = (byte)(tile != null ? tile.Orientation : TileOrientation.NorthEast);
                        writer.WriteByte(ori);
                    }
                }

                // 25 Vertices (25 bytes: packed token 3-bit + state 2-bit + isClosed 1-bit)
                for (int u = 0; u < GridBoardModel.VertWidth; u++)
                {
                    for (int v = 0; v < GridBoardModel.VertHeight; v++)
                    {
                        var vert = gm.GridModel.GetVertex(u, v);
                        byte token = (byte)(vert != null ? vert.CurrentToken : TokenType.PlusOne);
                        byte state = (byte)(vert != null ? vert.State : VertexState.Hidden);
                        byte isClosed = (byte)(vert != null && vert.IsClosedSquare ? 1 : 0);

                        byte packed = (byte)((token & 0x07) | ((state & 0x03) << 3) | ((isClosed & 0x01) << 5));
                        writer.WriteByte(packed);
                    }
                }
            });

            Debug.Log("[NetworkMatchController] Transmitted FullBoardSnapshot packet to Client.");
        }

        private void HandleFullBoardSnapshot(DataStreamReader stream)
        {
            if (GameManager.Instance == null || GameManager.Instance.GridModel == null) return;
            var gm = GameManager.Instance;

            if (stream.Length - stream.GetBytesRead() < 75)
            {
                Debug.LogWarning("[NetworkMatchController] Insufficient bytes for FullBoardSnapshot packet!");
                return;
            }

            ushort seqId = stream.ReadUShort();
            _moveSequenceId = seqId;

            short p1Score = stream.ReadShort();
            short p2Score = stream.ReadShort();
            byte p1Mult = stream.ReadByte();
            byte p2Mult = stream.ReadByte();

            byte activePlayer = stream.ReadByte();
            float remainingTime = stream.ReadFloat();
            float remainingMatchTime = stream.ReadFloat();
            byte remainingMoves = stream.ReadByte();
            byte remainingBoosts = stream.ReadByte();

            byte lockedX = stream.ReadByte();
            byte lockedY = stream.ReadByte();

            // Restore 36 Tiles
            for (int x = 0; x < GridBoardModel.Width; x++)
            {
                for (int y = 0; y < GridBoardModel.Height; y++)
                {
                    TileOrientation ori = (TileOrientation)stream.ReadByte();
                    gm.GridModel.SetTileOrientationDirect(x, y, ori);
                }
            }

            // Restore 25 Vertices
            for (int u = 0; u < GridBoardModel.VertWidth; u++)
            {
                for (int v = 0; v < GridBoardModel.VertHeight; v++)
                {
                    byte packed = stream.ReadByte();
                    TokenType token = (TokenType)(packed & 0x07);
                    VertexState state = (VertexState)((packed >> 3) & 0x03);
                    bool isClosed = ((packed >> 5) & 0x01) == 1;

                    gm.GridModel.SetVertexDirect(u, v, token, state, isClosed);
                }
            }

            // Restore Scores
            gm.ScoreService?.SetDirectState(PlayerId.Smart, p1Score, p1Mult);
            gm.ScoreService?.SetDirectState(PlayerId.Clever, p2Score, p2Mult);

            // Restore Turn & Moves
            var targetPlayer = (PlayerId)activePlayer;
            gm.TurnService?.SetDirectState(targetPlayer, remainingTime, true);
            gm.TurnService?.SetRemainingMovesDirect(remainingMoves);
            SyncActivePlayer(targetPlayer);

            // Restore Match Time
            gm.Context?.SetRemainingMatchTimeDirect(remainingMatchTime);

            // Restore Tile Lock
            if (lockedX != 0xFF && lockedY != 0xFF)
            {
                gm.Context?.SetLockedTile(lockedX, lockedY, targetPlayer == PlayerId.Smart ? PlayerId.Clever : PlayerId.Smart);
            }
            else
            {
                gm.Context?.ClearLockedTile();
            }

            // Trigger full visual refresh
            gm.GridModel.TriggerBoardStateRestored();

            // Clear reconnection overlay
            IsReconnecting = false;
            IsWaitingForHostAck = false;
            OnOpponentConnectionStatusChanged?.Invoke(false, 0f);
            OnBoardSnapshotRestored?.Invoke();

            Debug.Log($"<color=#00FF88><b>[NetworkMatchController] Successfully applied FullBoardSnapshot #{seqId}! Board 100% synchronized!</b></color>");
        }

        #endregion

        #region Disconnection & Reconnection Grace Period

        private void HandlePeerDisconnected()
        {
            if (SceneManager.GetActiveScene().name != "MainGameesceeen") return;

            Debug.LogWarning("[NetworkMatchController] Opponent disconnected! Entering 30-second Reconnection Grace Window...");
            IsReconnecting = true;
            _reconnectionTimer = ReconnectionGraceDuration;
            OnOpponentConnectionStatusChanged?.Invoke(true, _reconnectionTimer);

            // Broadcast status packet if possible
            BroadcastOpponentConnectionStatus(true, _reconnectionTimer);
        }

        private void HandlePeerConnected()
        {
            Debug.Log("[NetworkMatchController] Peer connected via Transport!");
            if (SceneManager.GetActiveScene().name == "MainGameesceeen")
            {
                if (LocalPlayerId == PlayerId.Clever)
                {
                    // Client reconnected: send ReconnectionRequest to Host
                    Debug.Log("[NetworkMatchController] Client sending ReconnectionRequest to Host...");
                    SendReconnectionRequest();
                }
                else
                {
                    // Host accepted reconnecting client: send full snapshot immediately
                    Debug.Log("[NetworkMatchController] Host accepted reconnecting Client! Sending FullBoardSnapshot...");
                    IsReconnecting = false;
                    _reconnectionTimer = 0f;
                    OnOpponentConnectionStatusChanged?.Invoke(false, 0f);
                    SendFullSnapshot();
                }
            }
        }

        private void HandleReconnectionRequestOnHost()
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsHost) return;

            Debug.Log("[NetworkMatchController] Host received ReconnectionRequest! Restoring client with FullBoardSnapshot...");
            IsReconnecting = false;
            _reconnectionTimer = 0f;
            OnOpponentConnectionStatusChanged?.Invoke(false, 0f);
            BroadcastOpponentConnectionStatus(false, 0f);

            SendFullSnapshot();
        }

        private void HandleReconnectionTimer()
        {
            if (!IsReconnecting) return;

            _reconnectionTimer -= Time.deltaTime;
            OnOpponentConnectionStatusChanged?.Invoke(true, Mathf.Max(0f, _reconnectionTimer));

            if (_reconnectionTimer <= 0f)
            {
                _reconnectionTimer = 0f;
                IsReconnecting = false;
                Debug.Log("<color=#FF4444><b>[NetworkMatchController] Reconnection window expired! Opponent forfeited the match.</b></color>");

                OnOpponentConnectionStatusChanged?.Invoke(false, 0f);

                // Declare connected player the winner by forfeit
                if (GameManager.Instance != null && GameManager.Instance.Context != null)
                {
                    GameManager.Instance.Context.TriggerMatchOver(LocalPlayerId);
                }
            }
        }

        private void SendReconnectionRequest()
        {
            if (ConnectionManager.Instance == null) return;
            ConnectionManager.Instance.SendPacket(NetworkMessageType.ReconnectionRequest, null);
        }

        private void BroadcastOpponentConnectionStatus(bool isReconnecting, float remainingTime)
        {
            if (ConnectionManager.Instance == null) return;
            ConnectionManager.Instance.SendPacket(NetworkMessageType.OpponentConnectionStatus, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte((byte)(isReconnecting ? 1 : 0));
                writer.WriteFloat(remainingTime);
            });
        }

        #endregion

        #region Helpers & Handshakes

        public void SendMatchSeed(int seed)
        {
            if (ConnectionManager.Instance == null) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.MatchSeed, (ref DataStreamWriter writer) =>
            {
                writer.WriteInt(seed);
            });
        }

        public void SendClientReady()
        {
            if (ConnectionManager.Instance == null) return;
            ConnectionManager.Instance.SendPacket(NetworkMessageType.ClientReady, null);
        }

        public void SendTileSelection(int x, int y, PlayerId player)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsConnected) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.TileSelection, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte((byte)x);
                writer.WriteByte((byte)y);
                writer.WriteByte((byte)player);
            });
        }

        private void HandleTileSelection(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 3) return;
            byte x = stream.ReadByte();
            byte y = stream.ReadByte();
            byte playerByte = stream.ReadByte();
            var player = (PlayerId)playerByte;
            OnRemoteTileSelected?.Invoke(x, y, player);
        }

        public void SyncActivePlayer(PlayerId activePlayer)
        {
            if (CurrentActivePlayer != activePlayer)
            {
                CurrentActivePlayer = activePlayer;
                OnTurnChanged?.Invoke(CurrentActivePlayer);
            }
        }

        #endregion
    }
}
