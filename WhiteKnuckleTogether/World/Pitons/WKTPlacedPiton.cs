using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPlacedPiton : MonoBehaviour {
        public uint Id { get; set; }
        public CL_Handhold? Handhold { get; set; }
        public bool RemovedRemotely { get; set; }
        public bool Taken { get; set; }

        [UsedImplicitly]
        private void OnDestroy() => WKTWorldSync.Instance?.Pitons.OnPitonDestroyed(this);
    }
}
