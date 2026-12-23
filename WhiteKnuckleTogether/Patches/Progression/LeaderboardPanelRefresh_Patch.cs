using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(Leaderboard_Panel), nameof(Leaderboard_Panel.Refresh))]
    public sealed class LeaderboardPanelRefresh_Patch {
        [UsedImplicitly]
        public static bool Prefix(Leaderboard_Panel __instance) => __instance.GetComponent<WKTDisabledLeaderboard>() == null;
    }
}
