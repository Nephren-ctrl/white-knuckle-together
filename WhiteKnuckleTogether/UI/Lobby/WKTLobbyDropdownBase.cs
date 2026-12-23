using System;
using JetBrains.Annotations;
using TMPro;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal abstract class WKTLobbyDropdownBase : MonoBehaviour {
        private TMP_Dropdown? m_dropdown;

        protected abstract int LocalValue { get; set; }

        protected abstract int GetLobbyValue(WKTNetwork network);

        protected abstract void SetLobbyValue(WKTNetwork network, int value);

        protected abstract void SubscribeLobbyValueChanged(WKTNetwork network, Action handler);

        protected abstract void UnsubscribeLobbyValueChanged(WKTNetwork network, Action handler);

        protected virtual void OnLocalValueChanged(int value) { }

        protected virtual bool IsLocked(WKTNetwork network) => false;

        [UsedImplicitly]
        private void Awake() {
            m_dropdown = GetComponent<TMP_Dropdown>();
            m_dropdown.onValueChanged.AddListener(OnValueChanged);
            var network = WKT.Instance.Network;
            network.OnClientStarted += ShowLobbyValue;
            network.OnLobbyModifiersChanged += ShowLobbyValue;
            SubscribeLobbyValueChanged(network, ShowLobbyValue);
            network.OnNetworkStopping += OnNetworkStopping;
            network.OnHostChanged += OnHostChanged;
        }

        [UsedImplicitly]
        private void OnEnable() => ShowLobbyValue();

        [UsedImplicitly]
        private void OnDestroy() {
            m_dropdown.OrNull()?.onValueChanged.RemoveListener(OnValueChanged);
            var wkt = WKT.InstanceOrNull;
            if (wkt == null) return;
            wkt.Network.OnClientStarted -= ShowLobbyValue;
            wkt.Network.OnLobbyModifiersChanged -= ShowLobbyValue;
            UnsubscribeLobbyValueChanged(wkt.Network, ShowLobbyValue);
            wkt.Network.OnNetworkStopping -= OnNetworkStopping;
            wkt.Network.OnHostChanged -= OnHostChanged;
        }

        private void OnValueChanged(int index) {
            LocalValue = index;
            var network = WKT.Instance.Network;
            if (network.Mode == NetworkMode.Host)
                SetLobbyValue(network, index);
            OnLocalValueChanged(index);
        }

        public void SetLocalValue(int value) {
            if (m_dropdown == null || m_dropdown.value == value) return;
            m_dropdown.value = value;
        }

        private void ShowLobbyValue() {
            if (m_dropdown == null) return;
            var network = WKT.Instance.Network;
            switch (network.Mode) {
                case NetworkMode.Client:
                    m_dropdown.interactable = false;
                    m_dropdown.SetValueWithoutNotify(GetLobbyValue(network));
                    break;
                case NetworkMode.Host:
                    m_dropdown.interactable = !IsLocked(network);
                    break;
            }
        }

        private void OnHostChanged() {
            var network = WKT.Instance.Network;
            if (m_dropdown == null || network.Mode != NetworkMode.Host) return;
            LocalValue = GetLobbyValue(network);
            m_dropdown.interactable = !IsLocked(network);
        }

        private void OnNetworkStopping() {
            if (m_dropdown == null || WKT.Instance.Network.Mode != NetworkMode.Client) return;
            m_dropdown.interactable = true;
            m_dropdown.SetValueWithoutNotify(LocalValue);
        }
    }
}
