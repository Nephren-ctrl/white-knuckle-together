using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;
using Random = UnityEngine.Random;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(CL_EventManager), nameof(CL_EventManager.CheckEventList))]
    internal sealed class EventManagerCheckEventList_Patch {
        private static readonly ulong s_salt = WKTStableHash.Of("CL_EventManager.CheckEventList");

        [UsedImplicitly]
        private static void Prefix(List<SessionEvent>? eventList, out WKTRandomStreams<Random.State>.Token __state) {
            __state = default;
            if (eventList == null || eventList.Count == 0 || !WKTContentSeeding.IsActive) return;
            var level = CL_EventManager.currentLevel;
            var levelKey = 0UL;
            var keyed = level != null && WKTContentSeeding.TryGetLevelKey(level, out levelKey);
            var entered = false;
            foreach (var sessionEvent in eventList) {
                if (sessionEvent == null || sessionEvent.startCheck == SessionEvent.EventStart.checkEverySecond) continue;
                entered = true;
                if (keyed)
                    CL_EventManager.GetSessionEventRng(sessionEvent) = new PcgRandom { inc = GetEnterSeed(levelKey, sessionEvent.id) };
            }
            if (entered)
                __state = WKTContentSeeding.EnterLevelStream(level, s_salt);
        }

        [UsedImplicitly]
        private static void Finalizer(WKTRandomStreams<Random.State>.Token __state) => WKTContentSeeding.Exit(__state);

        public static ulong GetEnterSeed(ulong levelKey, string? eventId) => WKTStableHash.Mix(WKTStableHash.Mix(levelKey, s_salt), WKTStableHash.Of(eventId));
    }
}
