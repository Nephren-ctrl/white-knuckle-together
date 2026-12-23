using System.Collections.Generic;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.UI;

namespace WhiteKnuckleTogether {
    internal sealed class WKTLobbyModeVisibility : MonoBehaviour {
        [SerializeField] private List<GameObject> m_coopOnly = new();

        public void AddCoopOnly(GameObject row) => m_coopOnly.Add(row);

        [UsedImplicitly]
        private void Awake() {
            var network = WKT.Instance.Network;
            network.OnLobbyPlayModeChanged += Refresh;
            network.OnClientStarted += Refresh;
            network.OnHostChanged += Refresh;
            network.OnNetworkStopping += Refresh;
        }

        [UsedImplicitly]
        private void OnEnable() => Refresh();

        [UsedImplicitly]
        private void OnDestroy() {
            var wkt = WKT.InstanceOrNull;
            if (wkt == null) return;
            wkt.Network.OnLobbyPlayModeChanged -= Refresh;
            wkt.Network.OnClientStarted -= Refresh;
            wkt.Network.OnHostChanged -= Refresh;
            wkt.Network.OnNetworkStopping -= Refresh;
        }

        public void Refresh() {
            var mode = WKT.Instance.Network.LobbyPlayMode;
            if (!SetShown(m_coopOnly, mode == PlayModeId.Coop)) return;
            var grid = (RectTransform)transform;
            if (!TryGetComponent<GridLayoutGroup>(out _)) return;
            WKTMainMenuUI.SizeGrid(grid);
            LayoutRebuilder.MarkLayoutForRebuild(grid);
        }

        private static bool SetShown(List<GameObject> rows, bool shown) {
            var changed = false;
            foreach (var row in rows) {
                if (row == null || row.activeSelf == shown) continue;
                row.SetActive(shown);
                changed = true;
            }
            return changed;
        }
    }
}
