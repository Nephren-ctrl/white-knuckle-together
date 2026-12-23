using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyGooFollowDropdown : WKTLobbyDropdownBase {
        public static string[] OptionNames { get; } = { "Average", "Lowest Player", "Highest Player" };

        protected override int LocalValue {
            get => (int)WKT.Instance.Settings.LocalGooFollowId;
            set => WKT.Instance.Settings.LocalGooFollowId = (GooFollowId)value;
        }

        protected override int GetLobbyValue(WKTNetwork network) => (int)network.LobbyGooFollow;

        protected override void SetLobbyValue(WKTNetwork network, int value) => network.SetLobbyGooFollow((GooFollowId)value);

        protected override void SubscribeLobbyValueChanged(WKTNetwork network, Action handler) => network.OnLobbyGooFollowChanged += handler;

        protected override void UnsubscribeLobbyValueChanged(WKTNetwork network, Action handler) => network.OnLobbyGooFollowChanged -= handler;

        protected override bool IsLocked(WKTNetwork network) => network.HasLobbyModifier(ModifierId.Instanced);
    }
}
