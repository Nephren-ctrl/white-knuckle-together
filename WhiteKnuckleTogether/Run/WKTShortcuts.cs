using System;

namespace WhiteKnuckleTogether {
    internal static class WKTShortcuts {
        public const string REDACTED = "[REDACTED]";
        public const string UNLOCK_EVENT = "unlock";
        public static readonly ShortcutId[] All = (ShortcutId[])Enum.GetValues(typeof(ShortcutId));
        public static readonly byte AllMask = BuildAllMask();

        public static byte GetBit(ShortcutId id) => (byte)(1 << (int)id);

        public static bool Has(byte mask, ShortcutId id) => (mask & GetBit(id)) != 0;

        public static string GetName(ShortcutId id) => id switch {
            ShortcutId.TangledSink => "Tangled Sink",
            ShortcutId.ExpulsionChute => "Expulsion Chute",
            ShortcutId.RottenDuct => "Rotten Duct",
            ShortcutId.HadalDiver => "Hadal Diver",
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, null)
        };

        public static string GetShownName(ShortcutId id, byte availableMask) => Has(availableMask, id) ? GetName(id) : REDACTED;

        public static string GetAchievementId(ShortcutId id) => id switch {
            ShortcutId.TangledSink => "ACH_TANGLEDSINK",
            ShortcutId.ExpulsionChute => "ACH_EXPULSIONCHUTE",
            ShortcutId.RottenDuct => "ACH_ROTTENDUCT",
            ShortcutId.HadalDiver => "ACH_HADALDIVER",
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, null)
        };

        public static string GetLevelName(ShortcutId id) => id switch {
            ShortcutId.TangledSink => "M1_Intro_01",
            ShortcutId.ExpulsionChute => "Campaign_Interlude_Silo_To_Pipeworks_01",
            ShortcutId.RottenDuct => "M3_Habitation_Shaft_Intro",
            ShortcutId.HadalDiver => "Campaign_Interlude_Habitation_To_Abyss_01",
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, null)
        };

        public static string? GetTargetPath(ShortcutId id) => id switch {
            ShortcutId.TangledSink => "Entities/Props/Door_Vent_01/Door_Habitation_Room_01",
            ShortcutId.RottenDuct => "Entities/Props/Prop_Door_Habitation_01/Prop_Prison_Door_Root",
            ShortcutId.HadalDiver => "Exterior/HadalDiver/Call Platform/Research Pod/Prop_ComputerConsole_Basic/OS_Computer",
            _ => null
        };

        public static string? GetFlag(ShortcutId id) => id switch {
            ShortcutId.ExpulsionChute => "chutedoorunlocked",
            ShortcutId.HadalDiver => "hadaldiverunlocked",
            _ => null
        };

        public static bool TryGetByFlag(string? flagName, out ShortcutId id) {
            foreach (var shortcut in All) {
                if (GetFlag(shortcut) != flagName || flagName == null) continue;
                id = shortcut;
                return true;
            }
            id = default;
            return false;
        }

        public static bool IsLevel(string levelName, ShortcutId id) {
            var name = GetLevelName(id);
            if (!levelName.StartsWith(name, StringComparison.Ordinal)) return false;
            return levelName.Length == name.Length || levelName[name.Length] == '(';
        }

        public static byte GetAvailableMask(WKTProgressionProfile shared) {
            byte mask = 0;
            foreach (var id in All) {
                if (shared.HasAchievement(GetAchievementId(id)))
                    mask |= GetBit(id);
            }
            return mask;
        }

        public static byte GetOpenMask(byte ticked, byte available, bool ironKnuckle) => ironKnuckle ? (byte)0 : (byte)(ticked & available & AllMask);

        public static byte GetTicked(byte available, byte unticked) => (byte)(available & ~unticked & AllMask);

        public static byte SetUnticked(byte unticked, ShortcutId id, bool ticked) =>
            ticked ? (byte)(unticked & ~GetBit(id)) : (byte)(unticked | GetBit(id));

        private static byte BuildAllMask() {
            byte mask = 0;
            foreach (var id in All)
                mask |= GetBit(id);
            return mask;
        }
    }
}
