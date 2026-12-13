using System;
using System.Collections;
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
        public bool IsForfeitWin { get; private set; } = false;
        public float RemainingGraceTime => _reconnectionTimer;

        private ushort _moveSequenceId = 0;
        private float _reconnectionTimer = 0f;
        private bool _isClientReadyReceived = false;
        private bool _hasAppliedFullSnapshot = false;
        private byte[] _pendingSnapshotData = null;
        private Coroutine _clientReadyCoroutine = null;

        public void SetMatchSeed(int seed) => CurrentMatchSeed = seed;

        public event Action<TileMoveNetworkData> OnRemoteMoveReceived;
        public event Action<int, int, PlayerId> OnRemoteTileSelected;
        public event Action<PlayerId> OnTurnChanged;
        public event Action<bool, float> OnOpponentConnectionStatusChanged; // (isReconnecting, remainingSeconds)
        public event Action OnBoardSnapshotRestored;
        public event Action<PlayerId, byte> OnQuickEmoteReceived; // (sender, emoteId)
        public event Action<PlayerId, int> OnRemoteBidUpdated; // (sender, previewBid)
        public event Action<PlayerId, int, string, string> OnRemoteBidLocked; // (sender, lockedBid, uid, displayName)
        public event Action<string, int, int> OnBiddingCompleteReceived; // (roomId, p1Bid, p2Bid)
        public event Action OnPlayerProfilesUpdated;

        // Synced Online Player Names & Auto-Detected ISO-2 Country Codes (Smart = Host, Clever = Client)
        public string SmartPlayerName { get; private set; } = "";
        public string SmartCountryCode { get; private set; } = "";
        public string CleverPlayerName { get; private set; } = "";
        public string CleverCountryCode { get; private set; } = "";

        private bool _isSubscribedToConnectionManager = false;

        private void SubscribeToConnectionManager()
        {
            if (_isSubscribedToConnectionManager || ConnectionManager.Instance == null) return;
            ConnectionManager.Instance.OnDataReceived += HandleIncomingPacket;
            ConnectionManager.Instance.OnPeerDisconnected += HandlePeerDisconnected;
            ConnectionManager.Instance.OnPeerConnected += HandlePeerConnected;
            _isSubscribedToConnectionManager = true;
        }

        private void UnsubscribeFromConnectionManager()
        {
            if (!_isSubscribedToConnectionManager || ConnectionManager.Instance == null) return;
            ConnectionManager.Instance.OnDataReceived -= HandleIncomingPacket;
            ConnectionManager.Instance.OnPeerDisconnected -= HandlePeerDisconnected;
            ConnectionManager.Instance.OnPeerConnected -= HandlePeerConnected;
            _isSubscribedToConnectionManager = false;
        }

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

        private void OnEnable()
        {
            SubscribeToConnectionManager();
        }

        private void Start()
        {
            SubscribeToConnectionManager();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            UnsubscribeFromConnectionManager();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            SubscribeToConnectionManager();
            HandleReconnectionTimer();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "MainGameesceeen")
            {
                IsWaitingForHostAck = false;
                IsReconnecting = false;
                IsForfeitWin = false;
                _moveSequenceId = 0;
                _reconnectionTimer = 0f;

                SubscribeToConnectionManager();

                if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                {
                    _hasAppliedFullSnapshot = true; // Host is authoritative master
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

                    // Send seed, turn state, full snapshot, local profile, and initial selection immediately if connection is established
                    if (ConnectionManager.Instance.IsConnected || _isClientReadyReceived)
                    {
                        SendMatchSeed(CurrentMatchSeed);
                        SendTurnStateSync(PlayerId.Smart, 20f, 1);
                        SendFullSnapshot();
                        SendTileSelection(2, 2, PlayerId.Smart);
                        SendLocalPlayerProfile();
                    }
                }
                else
                {
                    Debug.Log($"[NetworkMatchController] Client loaded MainGameesceeen. CurrentMatchSeed: {CurrentMatchSeed}. Starting ready handshake...");
                    _hasAppliedFullSnapshot = false;
                    CurrentActivePlayer = PlayerId.Smart;

                    if (CurrentMatchSeed != -1 && GameManager.Instance != null)
                    {
                        GameManager.Instance.StartNewMatch(CurrentMatchSeed);
                    }

                    SendLocalPlayerProfile();
                    if (_clientReadyCoroutine != null) StopCoroutine(_clientReadyCoroutine);
                    _clientReadyCoroutine = StartCoroutine(ClientReadyRetryRoutine());
                }
            }
        }

        private System.Collections.IEnumerator ClientReadyRetryRoutine()
        {
            while (!_hasAppliedFullSnapshot)
            {
                if (ConnectionManager.Instance != null && ConnectionManager.Instance.PeerConnection.IsCreated)
                {
                    Debug.Log("[NetworkMatchController] Client sending ClientReady to Host...");
                    SendClientReady();
                }
                yield return new WaitForSecondsRealtime(0.25f);
            }
            _clientReadyCoroutine = null;
        }

        #region Packet Reception

        private void HandleIncomingPacket(NetworkMessageType type, DataStreamReader stream)
        {
            switch (type)
            {
                case NetworkMessageType.SceneTransition:
                    Debug.Log("[NetworkMatchController] Received SceneTransition packet -> Ensuring MainGameesceeen loaded...");
                    CleverVsSmart.Presentation.GameManager.IsOnlineMatch = true;
                    if (SceneManager.GetActiveScene().name != "MainGameesceeen")
                    {
                        if (ConnectionManager.Instance != null)
                        {
                            ConnectionManager.Instance.StartCoroutine(ConnectionManager.Instance.LoadSceneAsyncWithDriver("MainGameesceeen"));
                        }
                        else
                        {
                            SceneManager.LoadSceneAsync("MainGameesceeen");
                        }
                    }
                    break;

                case NetworkMessageType.ClientReady:
                    Debug.Log("[NetworkMatchController] Host received ClientReady from Client -> Transmitting authoritative Seed, TurnState, and FullBoardSnapshot...");
                    _isClientReadyReceived = true;
                    if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost)
                    {
                        if (CurrentMatchSeed == -1)
                        {
                            CurrentMatchSeed = UnityEngine.Random.Range(10000, 999999);
                        }
                        SendMatchSeed(CurrentMatchSeed);
                        SendTurnStateSync(CurrentActivePlayer, 20f, 1);
                        SendFullSnapshot();
                        SendTileSelection(2, 2, CurrentActivePlayer);
                        SendLocalPlayerProfile();
                    }
                    break;

                case NetworkMessageType.MatchSeed:
                    if (stream.Length - stream.GetBytesRead() < 4)
                    {
                        Debug.LogWarning("[NetworkMatchController] Insufficient bytes for MatchSeed packet!");
                        return;
                    }
                    int receivedSeed = stream.ReadInt();
                    if (stream.Length - stream.GetBytesRead() >= 4)
                    {
                        float receivedDuration = stream.ReadFloat();
                        if (receivedDuration > 0f)
                        {
                            CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = receivedDuration;
                        }
                    }
                    CurrentMatchSeed = receivedSeed;
                    CurrentActivePlayer = PlayerId.Smart;
                    Debug.Log($"[NetworkMatchController] Client received synced seed: {receivedSeed}, duration: {CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds}s");
                    if (_clientReadyCoroutine != null)
                    {
                        StopCoroutine(_clientReadyCoroutine);
                        _clientReadyCoroutine = null;
                    }
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.StartNewMatch(receivedSeed);
                    }
                    // Guarantee Host receives Client's real Name & Country Code now that Relay link is confirmed live
                    SendLocalPlayerProfile();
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

                case NetworkMessageType.MatchOver:
                    HandleMatchOverPacket(stream);
                    break;

                case NetworkMessageType.TurnStateSync:
                    HandleTurnStateSync(stream);
                    break;

                case NetworkMessageType.VertexUnlocked:
                    HandleVertexUnlocked(stream);
                    break;

                case NetworkMessageType.MatchRematch:
                    HandleMatchRematch(stream);
                    break;

                case NetworkMessageType.QuickEmote:
                    HandleQuickEmote(stream);
                    break;

                case NetworkMessageType.BidUpdate:
                    HandleBidUpdatePacket(stream);
                    break;

                case NetworkMessageType.BidLocked:
                    HandleBidLockedPacket(stream);
                    break;

                case NetworkMessageType.BiddingComplete:
                    HandleBiddingCompletePacket(stream);
                    break;

                case NetworkMessageType.FrozenTileTapped:
                    HandleFrozenTileTapped(stream);
                    break;

                case NetworkMessageType.PlayerProfileSync:
                    HandlePlayerProfileSync(stream);
                    break;
            }
        }

        #endregion

        #region Host-Authoritative Move Resolution

        private Coroutine _ackTimeoutCoroutine;

        public void RequestTileRotation(int x, int y, RotationDirection direction)
        {
            if (IsWaitingForHostAck)
            {
                Debug.LogWarning("[NetworkMatchController] Move ignored: Waiting for Host confirmation!");
                return;
            }

            var player = LocalPlayerId;
            if (CurrentActivePlayer != player && (GameManager.Instance == null || GameManager.Instance.TurnService == null || GameManager.Instance.TurnService.CurrentPlayer != player))
            {
                Debug.LogWarning($"[NetworkMatchController] Cannot move: It is {CurrentActivePlayer}'s turn! (LocalPlayerId={player})");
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
                if (_ackTimeoutCoroutine != null) StopCoroutine(_ackTimeoutCoroutine);
                _ackTimeoutCoroutine = StartCoroutine(HostAckTimeoutRoutine());
                SendTileMoveRequest((byte)x, (byte)y, isClockwise, player);
            }
        }

        private IEnumerator HostAckTimeoutRoutine()
        {
            yield return new WaitForSeconds(3.0f);
            if (IsWaitingForHostAck)
            {
                Debug.LogWarning("[NetworkMatchController] Timed out waiting for Host ACK (3s)! Unlocking client and requesting snapshot...");
                IsWaitingForHostAck = false;
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.OnNetworkTurnSyncReceived(CurrentActivePlayer);
                }
                SendReconnectionRequest();
            }
            _ackTimeoutCoroutine = null;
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
            bool isTurnValid = (CurrentActivePlayer == player) || 
                               (GameManager.Instance != null && GameManager.Instance.TurnService != null && GameManager.Instance.TurnService.CurrentPlayer == player);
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

            // Note: AuthoritativeMove already carries full delta state (tile, scores, multipliers,
            // turn/match timers, moves, boosts, lock). FullBoardSnapshot is reserved for initial sync,
            // rejected-move recovery, and reconnection to avoid double UI rebuilds every turn.
        }

        private void HandleAuthoritativeMoveOnClient(DataStreamReader stream)
        {
            IsWaitingForHostAck = false;
            if (_ackTimeoutCoroutine != null)
            {
                StopCoroutine(_ackTimeoutCoroutine);
                _ackTimeoutCoroutine = null;
            }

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

            // 1. Authoritatively execute tile rotation directly on GridModel & animate view
            if (GameManager.Instance != null)
            {
                GameManager.Instance.ExecuteAuthoritativeTileRotation(x, y, dir, player);
            }

            // 2. Invoke event for session listeners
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
                GameManager.Instance.UpdateVisualFrozenTile();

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

                GameManager.Instance.GridModel?.SetRemainingHiddenBoostsDirect(remainingBoosts);
                GameManager.Instance.OnNetworkTurnSyncReceived(activePlayer);
                CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance?.RefreshAll();
                CleverVsSmart.Presentation.UI.WorldBoardLabelsPresenter.Instance?.RefreshAll();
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

                // Locked Tile & Locked Player
                byte lockedX = 0xFF;
                byte lockedY = 0xFF;
                byte lockedPlayer = 2; // 0=Smart, 1=Clever, 2=None
                if (gm.Context != null && gm.Context.LockedTile.HasValue)
                {
                    lockedX = (byte)gm.Context.LockedTile.Value.x;
                    lockedY = (byte)gm.Context.LockedTile.Value.y;
                    if (gm.Context.LockedByPlayer.HasValue)
                    {
                        lockedPlayer = gm.Context.LockedByPlayer.Value == PlayerId.Smart ? (byte)0 : (byte)1;
                    }
                }
                writer.WriteByte(lockedX);
                writer.WriteByte(lockedY);
                writer.WriteByte(lockedPlayer);

                // Token Counts for Top Radar (4 bytes)
                byte coins = (byte)(gm.GridModel?.CountRemainingHiddenTokens(TokenType.PlusOne) ?? 15);
                byte gems = (byte)(gm.GridModel?.CountRemainingHiddenTokens(TokenType.PlusTwo) ?? 8);
                byte stars = (byte)(gm.GridModel?.CountRemainingHiddenTokens(TokenType.DoubleBonus) ?? 1);
                byte traps = (byte)(gm.GridModel?.CountRemainingHiddenTokens(TokenType.SkullTrap) ?? 1);
                writer.WriteByte(coins);
                writer.WriteByte(gems);
                writer.WriteByte(stars);
                writer.WriteByte(traps);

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

        public void ApplyPendingSnapshotIfAny()
        {
            if (_pendingSnapshotData == null || GameManager.Instance == null || GameManager.Instance.GridModel == null) return;
            Debug.Log("[NetworkMatchController] Applying cached pending FullBoardSnapshot to GameManager...");

            var nativeArray = new NativeArray<byte>(_pendingSnapshotData, Allocator.Persistent);
            try
            {
                var reader = new DataStreamReader(nativeArray);
                HandleFullBoardSnapshot(reader);
            }
            finally
            {
                if (nativeArray.IsCreated)
                {
                    nativeArray.Dispose();
                }
            }
        }

        private void HandleFullBoardSnapshot(DataStreamReader stream)
        {
            if (GameManager.Instance == null || GameManager.Instance.GridModel == null)
            {
                int remaining = stream.Length - stream.GetBytesRead();
                _pendingSnapshotData = new byte[remaining];
                for (int i = 0; i < remaining; i++)
                {
                    _pendingSnapshotData[i] = stream.ReadByte();
                }
                Debug.Log($"[NetworkMatchController] Cached pending FullBoardSnapshot ({remaining} bytes) until GameManager is ready.");
                return;
            }

            var gm = GameManager.Instance;

            if (stream.Length - stream.GetBytesRead() < 80)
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
            byte lockedPlayerByte = stream.ReadByte();
            PlayerId? lockedByPlayer = lockedPlayerByte == 0 ? PlayerId.Smart : (lockedPlayerByte == 1 ? PlayerId.Clever : (PlayerId?)null);

            byte coinCount = stream.ReadByte();
            byte gemCount = stream.ReadByte();
            byte starCount = stream.ReadByte();
            byte trapCount = stream.ReadByte();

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
            if (lockedX != 0xFF && lockedY != 0xFF && lockedByPlayer.HasValue)
            {
                gm.Context?.SetLockedTile(lockedX, lockedY, lockedByPlayer.Value);
            }
            else
            {
                gm.Context?.ClearLockedTile();
            }
            gm.UpdateVisualFrozenTile();
            gm.UpdateRotationButtonStates();

            // Restore Remaining Boosts
            gm.GridModel?.SetRemainingHiddenBoostsDirect(remainingBoosts);

            // Set Token Radar Directly
            if (gm.TokenRadarView != null)
            {
                gm.TokenRadarView.SetTokenCountsDirect(coinCount, gemCount, starCount, trapCount);
            }

            // Trigger full visual refresh
            gm.GridModel.TriggerBoardStateRestored();
            CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance?.RefreshAll();
            CleverVsSmart.Presentation.UI.WorldBoardLabelsPresenter.Instance?.RefreshAll();

            _hasAppliedFullSnapshot = true;
            _pendingSnapshotData = null;

            if (_clientReadyCoroutine != null)
            {
                StopCoroutine(_clientReadyCoroutine);
                _clientReadyCoroutine = null;
            }

            // Clear reconnection overlay
            IsReconnecting = false;
            IsWaitingForHostAck = false;
            OnOpponentConnectionStatusChanged?.Invoke(false, 0f);
            OnBoardSnapshotRestored?.Invoke();

            Debug.Log($"<color=#00FF88><b>[NetworkMatchController] Successfully applied FullBoardSnapshot #{seqId}! Board 100% synchronized! (Coins:{coinCount}, Gems:{gemCount}, Stars:{starCount}, Traps:{trapCount})</b></color>");
        }

        #endregion

        #region Disconnection & Reconnection Grace Period

        private Coroutine _clientReconnectCoroutine;

        private void HandlePeerDisconnected()
        {
            if (SceneManager.GetActiveScene().name != "MainGameesceeen") return;

            Debug.LogWarning("[NetworkMatchController] Opponent disconnected! Entering 30-second Reconnection Grace Window...");
            IsReconnecting = true;
            _reconnectionTimer = ReconnectionGraceDuration;
            OnOpponentConnectionStatusChanged?.Invoke(true, _reconnectionTimer);

            // If we are the Client, actively attempt to reconnect to the Host's Relay allocation
            if (ConnectionManager.Instance != null && !ConnectionManager.Instance.IsHost && !string.IsNullOrEmpty(ConnectionManager.Instance.JoinCode))
            {
                if (_clientReconnectCoroutine != null) StopCoroutine(_clientReconnectCoroutine);
                _clientReconnectCoroutine = StartCoroutine(ClientAutoReconnectRoutine(ConnectionManager.Instance.JoinCode));
            }
        }

        private IEnumerator ClientAutoReconnectRoutine(string relayJoinCode)
        {
            yield return new WaitForSecondsRealtime(1.5f);

            while (IsReconnecting && SceneManager.GetActiveScene().name == "MainGameesceeen")
            {
                if (ConnectionManager.Instance == null || ConnectionManager.Instance.IsConnected)
                {
                    break;
                }

                Debug.Log($"[NetworkMatchController] Client attempting auto-reconnect to Relay [{relayJoinCode}]...");
                var task = ConnectionManager.Instance.StartClientWithRelay(relayJoinCode);
                while (!task.IsCompleted)
                {
                    yield return null;
                }

                if (task.IsCompletedSuccessfully && task.Result)
                {
                    Debug.Log("[NetworkMatchController] Client Relay auto-reconnect initiated! Waiting for Connect event...");
                    yield return new WaitForSecondsRealtime(4.0f);
                }
                else
                {
                    yield return new WaitForSecondsRealtime(3.0f);
                }
            }

            _clientReconnectCoroutine = null;
        }

        private void HandlePeerConnected()
        {
            Debug.Log("[NetworkMatchController] Peer connected via Transport!");
            if (_clientReconnectCoroutine != null)
            {
                StopCoroutine(_clientReconnectCoroutine);
                _clientReconnectCoroutine = null;
            }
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
                if (_clientReconnectCoroutine != null)
                {
                    StopCoroutine(_clientReconnectCoroutine);
                    _clientReconnectCoroutine = null;
                }
                Debug.Log("<color=#FF4444><b>[NetworkMatchController] Reconnection window expired! Opponent forfeited the match.</b></color>");

                OnOpponentConnectionStatusChanged?.Invoke(false, 0f);

                // If match hasn't even had a single move yet, don't declare premature forfeit
                if (_moveSequenceId == 0)
                {
                    Debug.LogWarning("[NetworkMatchController] Peer disconnected before any moves were played. Suppressing premature forfeit.");
                    OnOpponentConnectionStatusChanged?.Invoke(false, 0f);
                    if (GameManager.Instance != null && GameManager.Instance.Context != null)
                    {
                        // Cleanly end match with null winner (draw/aborted) so UI does not show bogus win
                        GameManager.Instance.Context.TriggerMatchOver(null);
                    }
                    return;
                }

                // Declare connected player the winner by forfeit
                if (GameManager.Instance != null && GameManager.Instance.Context != null)
                {
                    IsForfeitWin = true;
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
            float durationSeconds = CleverVsSmart.Presentation.GameManager.GetEffectiveMatchDurationSeconds();

            ConnectionManager.Instance.SendPacket(NetworkMessageType.MatchSeed, (ref DataStreamWriter writer) =>
            {
                writer.WriteInt(seed);
                writer.WriteFloat(durationSeconds);
            });
        }

        public void SendClientReady()
        {
            if (ConnectionManager.Instance == null) return;
            ConnectionManager.Instance.SendPacket(NetworkMessageType.ClientReady, null);
        }

        #region Real-Time Pre-Match Bidding Sync

        public void SendBidUpdate(int bidAmount)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsConnected) return;
            byte senderByte = (byte)LocalPlayerId;
            ConnectionManager.Instance.SendPacket(NetworkMessageType.BidUpdate, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte(senderByte);
                writer.WriteInt(bidAmount);
            }, reliable: false);
        }

        public void SendBidLocked(int bidAmount, string uid, string displayName)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsConnected) return;
            byte senderByte = (byte)LocalPlayerId;
            FixedString64Bytes safeUid = new FixedString64Bytes(string.IsNullOrEmpty(uid) ? "unknown" : (uid.Length > 60 ? uid.Substring(0, 60) : uid));
            FixedString64Bytes safeName = new FixedString64Bytes(string.IsNullOrEmpty(displayName) ? "Player" : (displayName.Length > 60 ? displayName.Substring(0, 60) : displayName));

            ConnectionManager.Instance.SendPacket(NetworkMessageType.BidLocked, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte(senderByte);
                writer.WriteInt(bidAmount);
                writer.WriteFixedString64(safeUid);
                writer.WriteFixedString64(safeName);
            }, reliable: true);
        }

        public void SendBiddingComplete(string roomId, int p1Bid, int p2Bid)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsConnected) return;
            FixedString64Bytes safeRoom = new FixedString64Bytes(string.IsNullOrEmpty(roomId) ? "room" : (roomId.Length > 60 ? roomId.Substring(0, 60) : roomId));

            ConnectionManager.Instance.SendPacket(NetworkMessageType.BiddingComplete, (ref DataStreamWriter writer) =>
            {
                writer.WriteFixedString64(safeRoom);
                writer.WriteInt(p1Bid);
                writer.WriteInt(p2Bid);
            }, reliable: true);
        }

        private void HandleBidUpdatePacket(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 5) return;
            PlayerId sender = (PlayerId)stream.ReadByte();
            int bid = stream.ReadInt();
            OnRemoteBidUpdated?.Invoke(sender, bid);
        }

        private void HandleBidLockedPacket(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 5) return;
            PlayerId sender = (PlayerId)stream.ReadByte();
            int bid = stream.ReadInt();
            string uid = stream.ReadFixedString64().ToString();
            string name = stream.ReadFixedString64().ToString();
            OnRemoteBidLocked?.Invoke(sender, bid, uid, name);
        }

        private void HandleBiddingCompletePacket(DataStreamReader stream)
        {
            string roomId = stream.ReadFixedString64().ToString();
            int p1Bid = stream.ReadInt();
            int p2Bid = stream.ReadInt();
            OnBiddingCompleteReceived?.Invoke(roomId, p1Bid, p2Bid);
        }

        #endregion

        private float _lastTileSelectionSendTime = -1f;
        private const float TileSelectionMinInterval = 0.08f;

        public void SendTileSelection(int x, int y, PlayerId player)
        {
            // Only the active player on their own turn is allowed to transmit tile selections
            if (!IsLocalTurn || player != LocalPlayerId)
            {
                Debug.LogWarning($"[NetworkMatchController] Blocked outgoing TileSelection ({x}, {y}): Not local player's turn! (IsLocalTurn={IsLocalTurn}, Active={CurrentActivePlayer}, Local={LocalPlayerId})");
                return;
            }

            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.Driver.IsCreated || !ConnectionManager.Instance.PeerConnection.IsCreated) return;

            // Throttle rapid taps so cursor updates never saturate the transport queue
            if (Time.unscaledTime - _lastTileSelectionSendTime < TileSelectionMinInterval) return;
            _lastTileSelectionSendTime = Time.unscaledTime;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.TileSelection, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte((byte)x);
                writer.WriteByte((byte)y);
                writer.WriteByte((byte)player);
            }, reliable: false);
            Debug.Log($"[NetworkMatchController] Transmitted TileSelection ({x}, {y}) for {player}");
        }

        private void HandleTileSelection(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 3) return;
            byte x = stream.ReadByte();
            byte y = stream.ReadByte();
            byte playerByte = stream.ReadByte();
            var player = (PlayerId)playerByte;

            // Only accept remote selection if it comes from the current active player
            if (player != CurrentActivePlayer)
            {
                Debug.LogWarning($"[NetworkMatchController] Ignored remote TileSelection from {player}: Not current active player ({CurrentActivePlayer})");
                return;
            }

            Debug.Log($"[NetworkMatchController] Received Remote TileSelection ({x}, {y}) for {player}");
            OnRemoteTileSelected?.Invoke(x, y, player);
        }

        public void SendMatchOver(PlayerId? winner)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsHost) return;

            byte winnerByte = 2; // 2 = Draw
            if (winner.HasValue)
            {
                winnerByte = winner.Value == PlayerId.Smart ? (byte)0 : (byte)1;
            }

            ConnectionManager.Instance.SendPacket(NetworkMessageType.MatchOver, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte(winnerByte);
            });
            Debug.Log($"[NetworkMatchController] Host broadcasted MatchOver packet (Winner: {winner?.ToString() ?? "Draw"})");
        }

        public void SendIntentionalForfeit()
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.Driver.IsCreated || !ConnectionManager.Instance.PeerConnection.IsCreated)
            {
                return;
            }

            PlayerId opponentWinner = (LocalPlayerId == PlayerId.Smart) ? PlayerId.Clever : PlayerId.Smart;
            byte winnerByte = (opponentWinner == PlayerId.Smart) ? (byte)0 : (byte)1;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.MatchOver, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte(winnerByte);
                writer.WriteByte(1); // 1 = intentional forfeit so opponent wins immediately without 30s wait
            });
            ConnectionManager.Instance.FlushDriver();
            Debug.Log($"[NetworkMatchController] Sent intentional forfeit -> Opponent ({opponentWinner}) wins immediately.");
        }

        private void HandleMatchOverPacket(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 1) return;
            byte winnerByte = stream.ReadByte();
            bool isForfeit = (stream.Length - stream.GetBytesRead() >= 1) && (stream.ReadByte() == 1);

            PlayerId? winner = null;
            if (winnerByte == 0) winner = PlayerId.Smart;
            else if (winnerByte == 1) winner = PlayerId.Clever;

            if (isForfeit)
            {
                IsForfeitWin = true;
                IsReconnecting = false;
                OnOpponentConnectionStatusChanged?.Invoke(false, 0f);
            }

            Debug.Log($"[NetworkMatchController] Received MatchOver packet (Winner: {winner?.ToString() ?? "Draw"}, Forfeit: {isForfeit})");
            if (GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.TriggerMatchOver(winner);
            }
        }

        public void SyncActivePlayer(PlayerId activePlayer)
        {
            if (CurrentActivePlayer != activePlayer)
            {
                CurrentActivePlayer = activePlayer;
                OnTurnChanged?.Invoke(CurrentActivePlayer);
            }
        }

        public void SendTurnStateSync(PlayerId activePlayer, float remainingTurnTime, byte remainingMoves)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsHost) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.TurnStateSync, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte((byte)activePlayer);
                writer.WriteFloat(remainingTurnTime);
                writer.WriteByte(remainingMoves);
            });
            Debug.Log($"[NetworkMatchController] Host broadcasted TurnStateSync -> Active: {activePlayer}, Time: {remainingTurnTime:F1}s, Moves: {remainingMoves}");
        }

        private void HandleTurnStateSync(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 6) return;

            if (_ackTimeoutCoroutine != null)
            {
                StopCoroutine(_ackTimeoutCoroutine);
                _ackTimeoutCoroutine = null;
            }
            IsWaitingForHostAck = false;

            byte activePlayerByte = stream.ReadByte();
            float remainingTurnTime = stream.ReadFloat();
            byte remainingMoves = stream.ReadByte();

            var activePlayer = (PlayerId)activePlayerByte;
            SyncActivePlayer(activePlayer);

            if (GameManager.Instance != null && GameManager.Instance.TurnService != null)
            {
                GameManager.Instance.TurnService.SetDirectState(activePlayer, remainingTurnTime, true);
                GameManager.Instance.TurnService.SetRemainingMovesDirect(remainingMoves);
            }

            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnNetworkTurnSyncReceived(activePlayer);
            }

            Debug.Log($"<color=#00E5FF><b>[NetworkMatchController] Client received TurnStateSync -> Active Player: {activePlayer} ({remainingTurnTime:F1}s)</b></color>");
        }

        public void SendVertexUnlocked(byte u, byte v, TokenType token, VertexState state, PlayerId actingPlayer, short pointDelta)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsHost) return;

            ConnectionManager.Instance.SendPacket(NetworkMessageType.VertexUnlocked, (ref DataStreamWriter writer) =>
            {
                writer.WriteByte(u);
                writer.WriteByte(v);
                writer.WriteByte((byte)token);
                writer.WriteByte((byte)state);
                writer.WriteByte((byte)actingPlayer);
                writer.WriteShort(pointDelta);
            });
            Debug.Log($"[NetworkMatchController] Host broadcasted VertexUnlocked at ({u}, {v}) -> {token} for {actingPlayer} (Points: {pointDelta})");
        }

        private void HandleVertexUnlocked(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 7)
            {
                Debug.LogWarning("[NetworkMatchController] Insufficient bytes for VertexUnlocked packet!");
                return;
            }

            byte u = stream.ReadByte();
            byte v = stream.ReadByte();
            byte tokenByte = stream.ReadByte();
            byte stateByte = stream.ReadByte();
            byte actingPlayerByte = stream.ReadByte();
            short pointDelta = stream.ReadShort();

            var token = (TokenType)tokenByte;
            var state = (VertexState)stateByte;
            var actingPlayer = (PlayerId)actingPlayerByte;

            Debug.Log($"<color=#00FF88><b>[NetworkMatchController] Client received VertexUnlocked ({u}, {v}) -> {token} for {actingPlayer} (Points: {pointDelta})</b></color>");

            // 1. Update domain model directly
            if (GameManager.Instance != null && GameManager.Instance.GridModel != null)
            {
                GameManager.Instance.GridModel.SetVertexDirect(u, v, token, state, isClosedSquare: true);
                GameManager.Instance.TokenRadarView?.RefreshRadar();
            }

            // 2. Animate board vertex view & trigger cinematic PowerupCelebrationPresenter pop-up
            if (GameManager.Instance != null && GameManager.Instance.BoardGridView != null)
            {
                GameManager.Instance.BoardGridView.AnimateRemoteVertexReveal(u, v, token, state, actingPlayer, pointDelta);
            }

            CleverVsSmart.Presentation.UI.InGameMatchHUD.Instance?.RefreshAll();
        }

        public void TriggerRematch(int newSeed)
        {
            if (ConnectionManager.Instance == null || !ConnectionManager.Instance.IsHost) return;

            Debug.Log($"<color=#00FF88><b>[NetworkMatchController] Host triggered Rematch on same session! New Seed: {newSeed}</b></color>");

            CurrentMatchSeed = newSeed;
            CurrentActivePlayer = PlayerId.Smart;
            _moveSequenceId = 0;
            IsForfeitWin = false;
            IsWaitingForHostAck = false;

            // 1. Restart Host Match
            if (GameManager.Instance != null)
            {
                GameManager.Instance.StartNewMatch(newSeed);
            }
            if (CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance != null)
            {
                CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance.Hide();
            }

            // 2. Transmit MatchRematch packet to Client (including custom room match duration)
            float durationSeconds = CleverVsSmart.Presentation.GameManager.GetEffectiveMatchDurationSeconds();
            ConnectionManager.Instance.SendPacket(NetworkMessageType.MatchRematch, (ref DataStreamWriter writer) =>
            {
                writer.WriteInt(newSeed);
                writer.WriteFloat(durationSeconds);
            });

            // 3. Transmit initial TurnState, Full Snapshot, and initial tile selection
            SendTurnStateSync(PlayerId.Smart, 20f, 1);
            SendFullSnapshot();
            SendTileSelection(2, 2, PlayerId.Smart);
        }

        private void HandleMatchRematch(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 4) return;
            int newSeed = stream.ReadInt();
            if (stream.Length - stream.GetBytesRead() >= 4)
            {
                float receivedDuration = stream.ReadFloat();
                if (receivedDuration > 0f)
                {
                    CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds = receivedDuration;
                }
            }

            Debug.Log($"<color=#00FF88><b>[NetworkMatchController] Client received Rematch on same session! New Seed: {newSeed}, Duration: {CleverVsSmart.Presentation.GameManager.SelectedMatchDurationSeconds}s</b></color>");

            CurrentMatchSeed = newSeed;
            CurrentActivePlayer = PlayerId.Smart;
            _moveSequenceId = 0;
            IsForfeitWin = false;
            IsWaitingForHostAck = false;

            if (_clientReadyCoroutine != null)
            {
                StopCoroutine(_clientReadyCoroutine);
                _clientReadyCoroutine = null;
            }

            // 1. Restart Client Match with new seed
            if (GameManager.Instance != null)
            {
                GameManager.Instance.StartNewMatch(newSeed);
            }

            // 2. Hide Game Over modal
            if (CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance != null)
            {
                CleverVsSmart.Presentation.UI.MatchGameOverModal.Instance.Hide();
            }
        }

        private float _lastQuickEmoteSendTime = -10f;
        private const float QuickEmoteCooldownSeconds = 1.5f;

        /// <summary>
        /// Broadcasts a preset quick reaction emote (0=Nice Move!, 1=Thinking..., 2=Oops!, 3=GG!).
        /// Uses unreliable transport with a 1.5s spam cooldown.
        /// </summary>
        public bool SendQuickEmote(byte emoteId)
        {
            if (Time.unscaledTime - _lastQuickEmoteSendTime < QuickEmoteCooldownSeconds)
            {
                return false;
            }
            _lastQuickEmoteSendTime = Time.unscaledTime;

            PlayerId sender = LocalPlayerId;
            if (ConnectionManager.Instance != null && ConnectionManager.Instance.Driver.IsCreated && ConnectionManager.Instance.PeerConnection.IsCreated)
            {
                ConnectionManager.Instance.SendPacket(NetworkMessageType.QuickEmote, (ref DataStreamWriter writer) =>
                {
                    writer.WriteByte((byte)sender);
                    writer.WriteByte(emoteId);
                }, reliable: false);
            }

            // Show immediately on local HUD too
            OnQuickEmoteReceived?.Invoke(sender, emoteId);
            return true;
        }

        private void HandleQuickEmote(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 2) return;
            PlayerId sender = (PlayerId)stream.ReadByte();
            byte emoteId = stream.ReadByte();
            OnQuickEmoteReceived?.Invoke(sender, emoteId);
        }

        private float _lastFrozenTapSendTime = -10f;
        private const float FrozenTapSendCooldown = 0.35f;

        /// <summary>
        /// Broadcasts a lightweight unreliable packet when a player taps a frozen tile so the
        /// remote peer also sees the icy rattle animation and hears the freezetile SFX!
        /// </summary>
        public void SendFrozenTileTapped(int x, int y)
        {
            if (Time.unscaledTime - _lastFrozenTapSendTime < FrozenTapSendCooldown) return;
            _lastFrozenTapSendTime = Time.unscaledTime;

            if (ConnectionManager.Instance != null && ConnectionManager.Instance.Driver.IsCreated && ConnectionManager.Instance.PeerConnection.IsCreated)
            {
                byte bx = (byte)Mathf.Clamp(x, 0, GridBoardModel.Width - 1);
                byte by = (byte)Mathf.Clamp(y, 0, GridBoardModel.Height - 1);
                ConnectionManager.Instance.SendPacket(NetworkMessageType.FrozenTileTapped, (ref DataStreamWriter writer) =>
                {
                    writer.WriteByte(bx);
                    writer.WriteByte(by);
                }, reliable: false);
            }
        }

        private void HandleFrozenTileTapped(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 2) return;
            int x = stream.ReadByte();
            int y = stream.ReadByte();

            var gm = GameManager.Instance;
            if (gm != null && gm.BoardGridView != null)
            {
                var tileView = gm.BoardGridView.GetTileView(x, y);
                if (tileView != null)
                {
                    tileView.PlayLockedShake();
                }
            }
        }

        /// <summary>
        /// Broadcasts the local player's DisplayName and auto-detected ISO-2 CountryCode to the remote peer
        /// so both players see each other's name & country code on the SMART / CLEVER shields!
        /// </summary>
        public void SendLocalPlayerProfile()
        {
            string localName = "Player";
            if (CleverVsSmart.Containers.SecureServices.Auth.GoogleFirebaseAuthManager.Instance != null &&
                CleverVsSmart.Containers.SecureServices.Auth.GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(CleverVsSmart.Containers.SecureServices.Auth.GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName))
            {
                localName = CleverVsSmart.Containers.SecureServices.Auth.GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName;
            }
            else
            {
                string cached = PlayerPrefs.GetString("CVS_GooglePlayAccountName", "");
                if (!string.IsNullOrEmpty(cached)) localName = cached;
            }

            string localCountry = CleverVsSmart.Containers.SecureServices.CloudData.PlayerProfileStatsService.Instance != null
                ? CleverVsSmart.Containers.SecureServices.CloudData.PlayerProfileStatsService.Instance.Stats.CountryCode
                : CleverVsSmart.Containers.SecureServices.CloudData.PlayerProfileStatsService.DetectDeviceCountryCode();
            if (string.IsNullOrEmpty(localCountry)) localCountry = "IN";
            localCountry = localCountry.Trim().ToUpperInvariant();
            if (localCountry.Length > 2) localCountry = localCountry.Substring(0, 2);

            PlayerId sender = LocalPlayerId;
            if (sender == PlayerId.Smart)
            {
                SmartPlayerName = localName;
                SmartCountryCode = localCountry;
            }
            else
            {
                CleverPlayerName = localName;
                CleverCountryCode = localCountry;
            }
            OnPlayerProfilesUpdated?.Invoke();

            if (ConnectionManager.Instance != null && ConnectionManager.Instance.Driver.IsCreated && ConnectionManager.Instance.PeerConnection.IsCreated)
            {
                byte[] nameBytes = System.Text.Encoding.UTF8.GetBytes(localName);
                int nameLen = Mathf.Min(nameBytes.Length, 32);
                byte[] ccBytes = System.Text.Encoding.UTF8.GetBytes(localCountry);
                int ccLen = Mathf.Min(ccBytes.Length, 4);

                ConnectionManager.Instance.SendPacket(NetworkMessageType.PlayerProfileSync, (ref DataStreamWriter writer) =>
                {
                    writer.WriteByte((byte)sender);
                    writer.WriteByte((byte)nameLen);
                    for (int i = 0; i < nameLen; i++) writer.WriteByte(nameBytes[i]);
                    writer.WriteByte((byte)ccLen);
                    for (int i = 0; i < ccLen; i++) writer.WriteByte(ccBytes[i]);
                }, reliable: true);
            }
        }

        private void HandlePlayerProfileSync(DataStreamReader stream)
        {
            if (stream.Length - stream.GetBytesRead() < 2) return;
            PlayerId sender = (PlayerId)stream.ReadByte();
            int nameLen = stream.ReadByte();
            if (stream.Length - stream.GetBytesRead() < nameLen + 1) return;

            byte[] nameBuf = new byte[nameLen];
            for (int i = 0; i < nameLen; i++) nameBuf[i] = stream.ReadByte();
            string remoteName = System.Text.Encoding.UTF8.GetString(nameBuf);

            int ccLen = stream.ReadByte();
            if (stream.Length - stream.GetBytesRead() < ccLen) return;
            byte[] ccBuf = new byte[ccLen];
            for (int i = 0; i < ccLen; i++) ccBuf[i] = stream.ReadByte();
            string remoteCountry = System.Text.Encoding.UTF8.GetString(ccBuf).Trim().ToUpperInvariant();

            if (sender == PlayerId.Smart)
            {
                SmartPlayerName = remoteName;
                SmartCountryCode = remoteCountry;
            }
            else
            {
                CleverPlayerName = remoteName;
                CleverCountryCode = remoteCountry;
            }

            Debug.Log($"[NetworkMatchController] Synced remote profile for {sender}: {remoteName} [{remoteCountry}]");
            OnPlayerProfilesUpdated?.Invoke();
        }

        #endregion
    }
}
