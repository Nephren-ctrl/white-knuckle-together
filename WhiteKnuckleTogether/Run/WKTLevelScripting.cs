using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTLevelScripting {
        private static readonly AccessTools.FieldRef<M_Level, bool> s_isPausingGeneration = AccessTools.FieldRefAccess<M_Level, bool>("isPausingGeneration");

        public static bool TryContinueGeneration(M_Level level) {
            if (!WKTPlayerPositions.IsSharedWorld || WorldLoader.instance is not { } loader) return false;
            var info = loader.GetBranchOfLevel(level)?.GetLevelInfoFromLevel(level);
            if (info == null) return false;
            level.lastLevel = false;
            s_isPausingGeneration(level) = false;
            info.stopLevel = false;
            return true;
        }

        public static void KeepOwnBranch(UT_WorldLoaderController controller) {
            if (!WKTPlayerPositions.IsSharedWorld || WorldLoader.instance is not { } loader) return;
            var level = controller.GetComponentInParent<M_Level>(true);
            if (level == null) return;
            var branch = loader.GetBranchOfLevel(level);
            if (branch == null || branch == loader.GetCurrentBranch()) return;
            WKT.Instance.Logger.LogInfo($"Deleting the other branches from {level.name}: keeping its branch {branch.id}, not this player's.");
            loader.ChangeToLevelBranch(level);
        }

        public static bool AllowMoveIntoBranch(M_Level level) {
            if (!WKTPlayerPositions.IsSharedWorld || ENT_Player.playerObject is not { dead: false } local) return true;
            return level.GetLocalBounds().Contains(level.transform.worldToLocalMatrix.MultiplyPoint(local.transform.position));
        }

        public static string? GetBranchId(Component owner) {
            var level = owner.GetComponentInParent<M_Level>(true);
            return level != null && WorldLoader.instance is { } loader ? loader.GetBranchOfLevel(level)?.id : null;
        }
    }
}
