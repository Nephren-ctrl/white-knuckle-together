using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTEntitySoundRules {
        public static WKTSoundRoute Decide(bool isReplicatedEntity, bool isPuppet, bool localScope) {
            if (!isReplicatedEntity || localScope) return WKTSoundRoute.Play;
            return isPuppet ? WKTSoundRoute.Mute : WKTSoundRoute.PlayAndSend;
        }

        public static bool TryFind(IReadOnlyList<UT_AudioClipHandler.AudioGroup>? groups, string? sound, out byte group, out byte set) {
            group = 0;
            set = 0;
            if (groups == null || sound == null) return false;
            var colon = sound.IndexOf(':');
            if (colon <= 0 || colon >= sound.Length - 1) return false;
            var groupName = sound.AsSpan(0, colon);
            var setName = sound.AsSpan(colon + 1);
            var groupCount = Math.Min(groups.Count, byte.MaxValue + 1);
            for (var g = 0; g < groupCount; g++) {
                var audioGroup = groups[g];
                if (audioGroup?.name == null || audioGroup.audioSets == null || !groupName.SequenceEqual(audioGroup.name.AsSpan())) continue;
                var setCount = Math.Min(audioGroup.audioSets.Count, byte.MaxValue + 1);
                for (var s = 0; s < setCount; s++) {
                    var audioSet = audioGroup.audioSets[s];
                    if (audioSet?.name == null || !setName.SequenceEqual(audioSet.name.AsSpan())) continue;
                    group = (byte)g;
                    set = (byte)s;
                    return true;
                }
                return false;
            }
            return false;
        }

        public static UT_AudioClipHandler.AudioSet? Get(IReadOnlyList<UT_AudioClipHandler.AudioGroup>? groups, byte group, byte set) {
            if (groups == null || group >= groups.Count) return null;
            var sets = groups[group]?.audioSets;
            return sets == null || set >= sets.Count ? null : sets[set];
        }
    }
}
