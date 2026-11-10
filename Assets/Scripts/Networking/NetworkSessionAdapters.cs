using System;
using CleverVsSmart.Commands;
using CleverVsSmart.Core.Enums;

namespace CleverVsSmart.Networking
{
    public struct TileMoveNetworkData
    {
        public byte TileX;
        public byte TileY;
        public bool IsClockwise;
        public byte PlayerId;

        public TileMoveNetworkData(int x, int y, RotationDirection direction, PlayerId player)
        {
            TileX = (byte)x;
            TileY = (byte)y;
            IsClockwise = direction == RotationDirection.Clockwise;
            PlayerId = (byte)player;
        }

        public RotationDirection GetDirection() => IsClockwise ? RotationDirection.Clockwise : RotationDirection.CounterClockwise;
    }

    public interface INetworkSessionAdapter
    {
        bool IsMultiplayerOnline { get; }
        PlayerId LocalPlayerId { get; }
        event Action<TileMoveNetworkData> OnRemoteMoveReceived;
        void SendMove(TileMoveNetworkData move);
    }

    public class LocalPassAndPlaySession : INetworkSessionAdapter
    {
        public bool IsMultiplayerOnline => false;
        public PlayerId LocalPlayerId => PlayerId.Smart;

        public event Action<TileMoveNetworkData> OnRemoteMoveReceived;

        public void SendMove(TileMoveNetworkData move)
        {
            // In local pass & play, moves execute immediately without network transmission
            OnRemoteMoveReceived?.Invoke(move);
        }
    }

    /// <summary>
    /// Bridges the core game loop with the live Netcode NetworkMatchController.
    /// </summary>
    public class OnlineMultiplayerSession : INetworkSessionAdapter
    {
        private readonly NetworkMatchController _controller;

        public bool IsMultiplayerOnline => true;
        public PlayerId LocalPlayerId => _controller != null ? _controller.LocalPlayerId : PlayerId.Smart;

        public event Action<TileMoveNetworkData> OnRemoteMoveReceived;

        public OnlineMultiplayerSession(NetworkMatchController controller)
        {
            _controller = controller;
            if (_controller != null)
            {
                _controller.OnRemoteMoveReceived += HandleRemoteMove;
            }
        }

        private void HandleRemoteMove(TileMoveNetworkData move)
        {
            OnRemoteMoveReceived?.Invoke(move);
        }

        public void SendMove(TileMoveNetworkData move)
        {
            if (_controller != null)
            {
                _controller.RequestTileRotation(move.TileX, move.TileY, move.GetDirection());
            }
        }
    }
}
