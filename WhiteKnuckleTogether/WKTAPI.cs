using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    public sealed class WKTAPI {
        public event Action<WKTPlayer, bool>? PlayerDeathChanged;
        public event Action? RunOver;

        public NetworkMode GetNetworkMode() => WKT.Instance.Network.Mode;

        public IEnumerable<WKTPlayer> GetPlayersEnumerable() => WKT.Instance.Network.GetPlayersEnumerable();

        public bool IsPlayerDead(byte playerId) => WKTPlayerDeaths.IsDead(playerId);

        internal void RaisePlayerDeathChanged(WKTPlayer player, bool dead) => PlayerDeathChanged?.Invoke(player, dead);

        internal void RaiseRunOver() => RunOver?.Invoke();
    }
}
