using System;

namespace WhiteKnuckleTogether {
    internal static class WKTPlayerRooms {
        public const ulong UNKNOWN = 0;
        public const ulong CHAMBER = ulong.MaxValue;
        public const float RESEND_SECONDS = 3f;
        private static readonly ulong[] s_rooms = new ulong[byte.MaxValue + 1];

        public static ulong Get(byte playerId) => s_rooms[playerId];

        public static void Set(byte playerId, ulong room) => s_rooms[playerId] = room;

        public static void Reset() => Array.Clear(s_rooms, 0, s_rooms.Length);

        public static bool IsPresent(ulong room, bool roomLoaded) => room == UNKNOWN || roomLoaded;

        public static ulong GetLocalRoom() {
            if (IsInChamber()) return CHAMBER;
            var loader = WorldLoader.instance;
            var level = loader != null && loader.GetCurrentBranch() != null ? loader.GetCurrentLevel()?.GetLevel() : null;
            return level != null && WKTContentSeeding.TryGetLevelKey(level, out var key) ? key : UNKNOWN;
        }

        public static bool IsLoadedHere(ulong room) => room == CHAMBER
            ? IsInChamber() || (DEN_HadalDiver.instance != null && ENT_Player.playerObject is { dead: true })
            : room != UNKNOWN && WKTContentSeeding.TryGetLevel(room, out var level) && level != null && level.gameObject.activeInHierarchy;

        public static bool IsInChamber() {
            var parent = WorldLoader.GetCurrentLevelParentRoot();
            return parent != null && parent.TryGetComponent<M_Chamber>(out _);
        }
    }
}
