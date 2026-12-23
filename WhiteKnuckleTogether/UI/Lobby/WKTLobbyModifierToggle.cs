using System.Collections.Generic;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.UI;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyModifierToggle : MonoBehaviour {
        private static readonly List<WKTLobbyModifierToggle> s_toggles = new();
        public ModifierId modifierId;
        public bool defaultValue;
        public bool hasDisabledBy;
        public ModifierId disabledBy;
        private const float c_disabled_alpha = 0.4f;
        private Toggle? m_toggle;
        private CanvasGroup? m_group;

        public void Configure(ModifierId modifier, bool isOnByDefault) {
            modifierId = modifier;
            defaultValue = isOnByDefault;
            GetComponent<Toggle>().SetIsOnWithoutNotify(isOnByDefault);
        }

        [UsedImplicitly]
        private void Awake() {
            s_toggles.Add(this);
            m_toggle = GetComponent<Toggle>();
            m_group = TryGetComponent<CanvasGroup>(out var group) ? group : gameObject.AddComponent<CanvasGroup>();
            var network = WKT.Instance.Network;
            network.OnHostStarted += OnHostStarted;
            network.OnClientStarted += ShowLobbyModifier;
            network.OnLobbyModifiersChanged += ShowLobbyModifier;
            network.OnNetworkStopping += OnNetworkStopping;
            network.OnHostChanged += OnHostChanged;
        }

        [UsedImplicitly]
        private void Start() => GetComponent<WKTToggleBinder>().Bind(OnValueChanged);

        [UsedImplicitly]
        private void OnEnable() => ShowLobbyModifier();

        [UsedImplicitly]
        private void OnDestroy() {
            s_toggles.Remove(this);
            GetComponent<WKTToggleBinder>().Unbind(OnValueChanged);
            var wkt = WKT.InstanceOrNull;
            if (wkt == null) return;
            wkt.Network.OnHostStarted -= OnHostStarted;
            wkt.Network.OnClientStarted -= ShowLobbyModifier;
            wkt.Network.OnLobbyModifiersChanged -= ShowLobbyModifier;
            wkt.Network.OnNetworkStopping -= OnNetworkStopping;
            wkt.Network.OnHostChanged -= OnHostChanged;
        }

        public static void ApplyDefaults(PlayModeId mode) {
            if (WKT.Instance.Network.Mode == NetworkMode.Client) return;
            foreach (var toggle in s_toggles) {
                var value = WKTPlayModeDefaults.GetDefault(mode, toggle.modifierId, out var hasDefault);
                if (!hasDefault || toggle.m_toggle == null || toggle.m_toggle.isOn == value) continue;
                toggle.m_toggle.isOn = value;
            }
        }

        private void OnValueChanged(bool value) {
            if (WKT.Instance.Network.Mode != NetworkMode.Host) return;
            if (value)
                WKT.Instance.Network.AddLobbyModifier(modifierId);
            else
                WKT.Instance.Network.RemoveLobbyModifier(modifierId);
        }

        private void OnHostStarted() {
            if (m_toggle != null)
                OnValueChanged(m_toggle.isOn);
        }

        private void ShowLobbyModifier() {
            if (m_toggle == null) return;
            var network = WKT.Instance.Network;
            switch (network.Mode) {
                case NetworkMode.Client:
                    m_toggle.interactable = false;
                    m_toggle.SetIsOnWithoutNotify(network.HasLobbyModifier(modifierId));
                    break;
                case NetworkMode.Host:
                    m_toggle.interactable = !IsDisabledByOtherModifier(network);
                    break;
            }
            ShowDisabled(IsDisabledByOtherModifier(network));
        }

        private void ShowDisabled(bool disabled) {
            if (m_group != null)
                m_group.alpha = disabled ? c_disabled_alpha : 1f;
        }

        private void OnHostChanged() {
            if (m_toggle == null || WKT.Instance.Network.Mode != NetworkMode.Host) return;
            m_toggle.SetIsOnWithoutNotify(WKT.Instance.Network.HasLobbyModifier(modifierId));
            var disabled = IsDisabledByOtherModifier(WKT.Instance.Network);
            m_toggle.interactable = !disabled;
            ShowDisabled(disabled);
        }

        private void OnNetworkStopping() {
            if (m_toggle == null || WKT.Instance.Network.Mode != NetworkMode.Client) return;
            m_toggle.interactable = true;
            m_toggle.SetIsOnWithoutNotify(defaultValue);
            ShowDisabled(false);
        }

        private bool IsDisabledByOtherModifier(WKTNetwork network) => hasDisabledBy && network.HasLobbyModifier(disabledBy);
    }
}
