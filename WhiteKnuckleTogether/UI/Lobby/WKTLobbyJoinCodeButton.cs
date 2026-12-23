using JetBrains.Annotations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyJoinCodeButton : MonoBehaviour {
        public const string LABEL = "Code";
        private TMP_Text? m_label;
        private CanvasGroup? m_group;
        private LayoutElement? m_layout;

        [UsedImplicitly]
        private void Awake() {
            m_label = GetComponentInChildren<TMP_Text>(true);
            m_group = gameObject.AddComponent<CanvasGroup>();
            m_layout = gameObject.AddComponent<LayoutElement>();
            GetComponent<Button>().onClick.AddListener(OnClick);
            var network = WKT.Instance.Network;
            network.OnHostStarted += Show;
            network.OnClientStarted += Show;
            network.OnLobbyJoinCodeChanged += Show;
            network.OnNetworkStopping += Show;
            network.OnHostChanged += Show;
        }

        [UsedImplicitly]
        private void OnEnable() => Show();

        [UsedImplicitly]
        private void OnDestroy() {
            var wkt = WKT.InstanceOrNull;
            if (wkt == null) return;
            wkt.Network.OnHostStarted -= Show;
            wkt.Network.OnClientStarted -= Show;
            wkt.Network.OnLobbyJoinCodeChanged -= Show;
            wkt.Network.OnNetworkStopping -= Show;
            wkt.Network.OnHostChanged -= Show;
        }

        private void Show() {
            var code = WKT.Instance.Network.LobbyJoinCode;
            var shown = code.Length > 0;
            if (m_label != null)
                m_label.text = LABEL + " " + code;
            if (m_group != null) {
                m_group.alpha = shown ? 1f : 0f;
                m_group.interactable = shown;
                m_group.blocksRaycasts = shown;
            }
            if (m_layout != null)
                m_layout.ignoreLayout = !shown;
        }

        private static void OnClick() {
            var code = WKT.Instance.Network.LobbyJoinCode;
            if (code.Length == 0) return;
            GUIUtility.systemCopyBuffer = code;
            WKTToast.Show($"Copied the lobby code {code}.");
        }
    }
}
