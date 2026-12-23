using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine.EventSystems;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(EventSystem), "Update")]
    internal sealed class EventSystemUpdate_Patch {
        [UsedImplicitly]
        private static void Prefix(EventSystem __instance) => WKTChat.BeforeEventSystemUpdate(__instance);
    }
}
