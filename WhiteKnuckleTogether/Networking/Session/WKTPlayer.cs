using System;
using Steamworks;
using Steamworks.Data;

namespace WhiteKnuckleTogether {
    public sealed class WKTPlayer : IEquatable<WKTPlayer> {
        public readonly Friend friend;

        public byte Id { get; }
        public bool IsHost { get; internal set; }
        public Connection Connection { get; private set; }
        public ConnectionInfo Info { get; private set; }
        internal WKTProgressionProfile Profile { get; } = new();
        public UnityEngine.Color32 Color => WKTPlayerColors.Get(Id);
        public string ColorHex => WKTPlayerColors.GetHex(Id);

        public WKTPlayer(Connection connection, ConnectionInfo info, Friend friend, byte id, bool isHost) {
            Connection = connection;
            Info = info;
            this.friend = friend;
            Id = id;
            IsHost = isHost;
        }

        public bool Equals(WKTPlayer? other) {
            if (other is null) return false;
            if (ReferenceEquals(this, other)) return true;
            return Id == other.Id;
        }

        public override bool Equals(object? obj) => ReferenceEquals(this, obj) || obj is WKTPlayer other && Equals(other);

        public override int GetHashCode() => Id;

        internal void Rebind(Connection connection, ConnectionInfo info) {
            Connection = connection;
            Info = info;
        }
    }
}
