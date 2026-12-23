using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyPlayerCollisionDropdown : WKTLobbyDropdownBase {
        public static string[] OptionNames { get; } = { "No Collisions", "Soft Collisions", "Hard Collisions" };

        protected override int LocalValue {
            get => (int)WKT.Instance.Settings.LocalPlayerCollisionId;
            set => WKT.Instance.Settings.LocalPlayerCollisionId = (PlayerCollisionId)value;
        }

        protected override int GetLobbyValue(WKTNetwork network) => (int)network.LobbyPlayerCollision;

        protected override void SetLobbyValue(WKTNetwork network, int value) => network.SetLobbyPlayerCollision((PlayerCollisionId)value);

        protected override void SubscribeLobbyValueChanged(WKTNetwork network, Action handler) => network.OnLobbyPlayerCollisionChanged += handler;

        protected override void UnsubscribeLobbyValueChanged(WKTNetwork network, Action handler) => network.OnLobbyPlayerCollisionChanged -= handler;

        protected override bool IsLocked(WKTNetwork network) => network.HasLobbyModifier(ModifierId.Instanced);
    }
}
