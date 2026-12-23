using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.UI;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyPopupButton : MonoBehaviour {
        public WKTLobbyPopup? popup;
        public bool opens;

        [UsedImplicitly]
        private void Awake() => GetComponent<Button>().onClick.AddListener(OnClick);

        private void OnClick() {
            if (popup == null) return;
            if (opens)
                popup.Show();
            else
                popup.Hide();
        }
    }
}
