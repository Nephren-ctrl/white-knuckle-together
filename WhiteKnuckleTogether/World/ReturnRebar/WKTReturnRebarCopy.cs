using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTReturnRebarCopy : MonoBehaviour {
        public uint Id { get; set; }
        public Projectile_ReturnRebar Rebar { get; set; } = null!;
        public byte Recaller { get; set; } = WKTReturnRebarRegistry.NOBODY;
        public float ReturnStartTime { get; set; }
        public double ClaimPendingUntil { get; set; }
        public bool Removing { get; set; }

        [UsedImplicitly]
        private void OnDestroy() => WKTWorldSync.Instance?.ReturnRebars.OnCopyDestroyed(this);
    }
}
