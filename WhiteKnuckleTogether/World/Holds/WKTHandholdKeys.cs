namespace WhiteKnuckleTogether {
    internal static class WKTHandholdKeys {
        public static readonly ulong PitonSalt = WKTStableHash.Of("WKT.Handhold.Piton");
        public static readonly ulong PlacedRopeSalt = WKTStableHash.Of("WKT.Handhold.PlacedRope");
        public static readonly ulong ReturnRebarSalt = WKTStableHash.Of("WKT.Handhold.ReturnRebar");
        public static readonly ulong IdentitySalt = WKTStableHash.Of("WKT.Handhold.Identity");
        public static readonly ulong EnemyShotSalt = WKTStableHash.Of("WKT.Handhold.EnemyShot");

        public static ulong GetRootKey(ulong salt, ulong id) => WKTStableHash.Mix(salt, id);

        public static ulong GetChildKey(ulong rootKey, int index) => WKTStableHash.Mix(rootKey, (ulong)index);
    }
}
