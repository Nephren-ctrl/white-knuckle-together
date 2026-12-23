using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyPopup : MonoBehaviour {
        [UsedImplicitly]
        private void Awake() => WKT.Instance.Network.OnNetworkStopping += Hide;

        [UsedImplicitly]
        private void OnDestroy() {
            var wkt = WKT.InstanceOrNull;
            if (wkt != null)
                wkt.Network.OnNetworkStopping -= Hide;
        }

        public void Show() {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide() => gameObject.SetActive(false);
    }
}
