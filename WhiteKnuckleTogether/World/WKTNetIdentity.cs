using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTNetIdentity : MonoBehaviour {
        public ulong Key { get; set; }
        public ushort Handle { get; set; }
        public WKTNetKind Kind { get; set; }
        public bool IsPuppet { get; set; }
        public byte Owner { get; set; } = WKTEntityAuthority.HOST;
        public bool IsLocalDrop { get; set; }
        public GameEntity? Entity { get; set; }
        public CL_Prop? Prop { get; set; }
        public WKTNetIdentity? NestedIn { get; set; }
        public Item_Object? Item { get; set; }
        public Rigidbody? Body { get; set; }
        public Animator? Animator { get; set; }
        public bool BodyWasKinematic { get; set; }
        public bool KillSent { get; set; }
        public bool ReportedActive { get; set; } = true;
        public bool SelfDriven { get; set; }
        public ulong LevelKey { get; set; }

        [UsedImplicitly]
        private void OnEnable() => WKTWorldSync.Instance?.OnIdentityActivationChanged(this);

        [UsedImplicitly]
        private void OnDisable() => WKTWorldSync.Instance?.OnIdentityActivationChanged(this);

        [UsedImplicitly]
        private void OnDestroy() => WKTWorldSync.Instance?.OnIdentityDestroyed(this);
    }
}
