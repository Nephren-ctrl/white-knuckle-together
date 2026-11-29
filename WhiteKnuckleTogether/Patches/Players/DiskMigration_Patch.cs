using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// Since v0.70 a save computer moves stored disks between computers for roaches, or recycles them into roaches. In a
    /// multiplayer run disks revive instead of being stored (see <see cref="WKTDiskRevives"/>), so there is nothing to move and
    /// moving would only cost roaches: both are refused.
    /// </summary>
    [HarmonyPatch(typeof(App_SavePage))]
    internal sealed class DiskMigration_Patch {
        private const string c_refused = "Save disks revive players in multiplayer, so there are none stored to move.";

        [UsedImplicitly, HarmonyPatch(nameof(App_SavePage.MigrateFromSaveState)), HarmonyPrefix]
        private static bool Migrate() => Allow();

        [UsedImplicitly, HarmonyPatch(nameof(App_SavePage.RecycleSaveState)), HarmonyPrefix]
        private static bool Recycle() => Allow();

        private static bool Allow() {
            if (WKTDiskRevives.Instance == null) return true;
            WKTToast.Show(c_refused);
            return false;
        }
    }
}
