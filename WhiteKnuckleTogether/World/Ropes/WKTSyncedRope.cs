using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTSyncedRope {
        public WKTSyncedRope(ENV_Rope rope, int nodeCount) {
            Rope = rope;
            Target = rope.GetTargetRigidbody();
            NodeCount = nodeCount;
            MaxLength = WKTRopeCodec.GetMaxLength(rope.nodeDistance, nodeCount);
            Local = new Vector3[nodeCount];
            Rebuilt = new Vector3[nodeCount];
            Sent = new Vector3[nodeCount];
            Shown = new Vector3[nodeCount];
            Latest = new Vector3[nodeCount];
            Links = new WKTRopeLink[nodeCount - 1];
            Buffer = new WKTRopeSnapshotBuffer(nodeCount);
            RemoteSwings = new RemoteSwing[WKTLobbyConsts.MAX_PLAYERS];
        }

        public ENV_Rope Rope { get; }
        public Rigidbody? Target { get; }
        public int NodeCount { get; }
        public float MaxLength { get; }
        public ulong Key { get; set; }
        public byte Owner { get; set; } = WKTEntityAuthority.HOST;
        public bool IsPuppet { get; set; }
        public bool TargetWasKinematic { get; set; }
        public double HandbackUntil { get; set; }
        public bool HasShown { get; set; }
        public Vector3 ShownVelocity { get; set; }
        public bool LocalHolding { get; set; }
        public double ReleaseAt { get; set; } = double.PositiveInfinity;
        public double LastHoldChange { get; set; } = double.NegativeInfinity;
        public double LastSent { get; set; } = double.NegativeInfinity;
        public Vector3 LocalSwing { get; set; }
        public double LocalSwingTime { get; set; } = double.NegativeInfinity;
        public bool HasLatest { get; set; }
        public Vector3 LatestVelocity { get; set; }
        public Vector3[] Local { get; }
        public Vector3[] Rebuilt { get; }
        public Vector3[] Sent { get; }
        public Vector3[] Shown { get; }
        public Vector3[] Latest { get; }
        public WKTRopeLink[] Links { get; }
        public WKTRopeSnapshotBuffer Buffer { get; }
        public RemoteSwing[] RemoteSwings { get; }

        public struct RemoteSwing {
            public byte Player;
            public Vector3 Force;
            public double Time;
        }
    }
}
