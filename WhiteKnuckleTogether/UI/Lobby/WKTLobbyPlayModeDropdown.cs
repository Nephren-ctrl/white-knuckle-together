using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyPlayModeDropdown : WKTLobbyDropdownBase {
        public static string[] OptionNames { get; } = { "Co-op", "Race" };

        protected override int LocalValue {
            get => (int)WKT.Instance.Settings.LocalPlayModeId;
            set => WKT.Instance.Settings.LocalPlayModeId = (PlayModeId)value;
        }

        protected override int GetLobbyValue(WKTNetwork network) => (int)network.LobbyPlayMode;

        protected override void SetLobbyValue(WKTNetwork network, int value) => network.SetLobbyPlayMode((PlayModeId)value);

        protected override void SubscribeLobbyValueChanged(WKTNetwork network, Action handler) => network.OnLobbyPlayModeChanged += handler;

        protected override void UnsubscribeLobbyValueChanged(WKTNetwork network, Action handler) => network.OnLobbyPlayModeChanged -= handler;

        protected override void OnLocalValueChanged(int value) => WKTPlayModeDefaults.Apply((PlayModeId)value);
    }
}
