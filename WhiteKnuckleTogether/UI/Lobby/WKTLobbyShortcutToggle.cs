using JetBrains.Annotations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyShortcutToggle : MonoBehaviour {
        public ShortcutId shortcutId;
        private Toggle? m_toggle;
        private TMP_Text? m_label;

        public void Configure(ShortcutId id) => shortcutId = id;

        [UsedImplicitly]
        private void Awake() {
            m_toggle = GetComponent<Toggle>();
            m_label = GetComponentInChildren<TMP_Text>(true);
            var network = WKT.Instance.Network;
            network.OnHostStarted += Show;
            network.OnClientStarted += Show;
            network.OnLobbyShortcutsChanged += Show;
            network.OnLobbyModifiersChanged += Show;
            network.OnNetworkStopping += Show;
            network.OnHostChanged += Show;
        }

        [UsedImplicitly]
        private void Start() => GetComponent<WKTToggleBinder>().Bind(OnValueChanged);

        [UsedImplicitly]
        private void OnEnable() => Show();

        [UsedImplicitly]
        private void OnDestroy() {
            GetComponent<WKTToggleBinder>().Unbind(OnValueChanged);
            var wkt = WKT.InstanceOrNull;
            if (wkt == null) return;
            wkt.Network.OnHostStarted -= Show;
            wkt.Network.OnClientStarted -= Show;
            wkt.Network.OnLobbyShortcutsChanged -= Show;
            wkt.Network.OnLobbyModifiersChanged -= Show;
            wkt.Network.OnNetworkStopping -= Show;
            wkt.Network.OnHostChanged -= Show;
        }

        private void OnValueChanged(bool value) {
            var network = WKT.Instance.Network;
            if (network.Mode != NetworkMode.Host || m_toggle == null || !m_toggle.interactable) return;
            network.SetLobbyShortcutTicked(shortcutId, value);
            Show();
        }

        private void Show() {
            if (m_toggle == null) return;
            var network = WKT.Instance.Network;
            var available = network.LobbyShortcutsAvailable;
            var ironKnuckle = network.HasLobbyModifier(ModifierId.IronKnuckle);
            if (m_label != null)
                m_label.text = WKTShortcuts.GetShownName(shortcutId, available);
            m_toggle.interactable = network.Mode == NetworkMode.Host && WKTShortcuts.Has(available, shortcutId) && !ironKnuckle;
            m_toggle.SetIsOnWithoutNotify(WKTShortcuts.Has(WKTShortcuts.GetOpenMask(network.LobbyShortcutsTicked, available, ironKnuckle), shortcutId));
        }
    }
}
