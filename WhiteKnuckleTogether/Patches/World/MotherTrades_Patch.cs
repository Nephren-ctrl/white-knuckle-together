using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(DEN_Mother), nameof(DEN_Mother.Update))]
    internal sealed class MotherOffer_Patch {
        [UsedImplicitly]
        private static void Postfix(DEN_Mother __instance) => WKTMotherTrades.AfterMotherUpdate(__instance);
    }

    [HarmonyPatch(typeof(UT_ItemInteractor), nameof(UT_ItemInteractor.Interact))]
    internal sealed class MotherHandIn_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_ItemInteractor __instance, Clickable.InteractionInfo __0) => WKTMotherTrades.BeforeInteract(__instance, __0);
    }

    [HarmonyPatch(typeof(DEN_Mother), nameof(DEN_Mother.GrabItem))]
    internal sealed class MotherGrab_Patch {
        [UsedImplicitly]
        private static void Prefix(DEN_Mother __instance) => WKTMotherTrades.OnGrabbed(__instance);
    }

    [HarmonyPatch]
    internal sealed class MotherRelease_Patch {
        [UsedImplicitly]
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods() {
            yield return AccessTools.Method(typeof(DEN_Mother), nameof(DEN_Mother.RemoveItem));
            yield return AccessTools.Method(typeof(DEN_Mother), nameof(DEN_Mother.DestroyItem));
        }

        [UsedImplicitly]
        private static void Postfix(DEN_Mother __instance) => WKTMotherTrades.OnReleased(__instance);
    }

    [HarmonyPatch(typeof(ENT_Player), nameof(ENT_Player.AddPerk))]
    internal sealed class MotherRewardPerk_Patch {
        [UsedImplicitly]
        private static bool Prefix(Perk __0, ref Perk? __result) {
            if (WKTMotherTrades.BeforeAddPerk(__0)) return true;
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.SetGameFlag))]
    internal sealed class MotherRewardFlag_Patch {
        [UsedImplicitly]
        private static void Postfix(string __0, bool __1, string __2) {
            if (WKTMotherTrades.IsRemoteTrade)
                WKTMotherTrades.OnFlagSet(__0, __1, __2);
        }
    }

    [HarmonyPatch(typeof(ENT_Player), nameof(ENT_Player.HasPerk))]
    internal sealed class MotherTraderPerk_Patch {
        [UsedImplicitly]
        private static bool Prefix(string __0, ref bool __result) {
            if (!WKTMotherTrades.IsRemoteTrade || !WKTMotherTrades.TryGetTraderPerk(__0, out var has)) return true;
            __result = has;
            return false;
        }
    }
}
