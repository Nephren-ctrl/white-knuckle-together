using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;
using Random = UnityEngine.Random;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// Session events (random fog, toxic fog that makes players cough, enemy drops, greyscale whispers) roll whether they
    /// start when the local player enters a level, subregion or region, and every second while there. Since v0.70 each event
    /// rolls from its own seeded random, which every check moves on. In a multiplayer run:
    /// <list type="bullet">
    /// <item>On entering a place, each event's random starts over from that level and the event, so every player who enters
    /// the same place gets the same outcome there, fog and coughing included, each on their own screen while they are in it,
    /// as in singleplayer. Enemies such an event spawns are keyed from that level's own stream
    /// (<see cref="WKTContentSeeding.EnterLevelStream"/>).</item>
    /// <item>Rolls every second are each player's own scares (whispers, flashes, knocks), so one player's checks never shift
    /// anyone else's.</item>
    /// </list>
    /// </summary>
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

        /// <summary>The seed an event's random starts from on entering the level keyed <paramref name="levelKey"/>. Pure.</summary>
        public static ulong GetEnterSeed(ulong levelKey, string? eventId) => WKTStableHash.Mix(WKTStableHash.Mix(levelKey, s_salt), WKTStableHash.Of(eventId));
    }
}
