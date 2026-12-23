using System;
using System.Globalization;

namespace WhiteKnuckleTogether {
    internal static class WKTSharedDate {
        public static float Check(string? start, string? end, DateTime now, float trueValue, float falseValue) =>
            TryResolve(start, now, out var from) && TryResolve(end, now, out var to) && now >= from && now <= to ? trueValue : falseValue;

        public static bool TryResolve(string? text, DateTime now, out DateTime result) {
            result = default;
            if (string.IsNullOrEmpty(text) ||
                !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault | DateTimeStyles.AllowWhiteSpaces, out var parsed)) return false;
            if (parsed.Date == DateTime.MinValue.Date) {
                result = now.Date + parsed.TimeOfDay;
                return true;
            }
            if (HasYear(text!)) {
                result = parsed;
                return true;
            }
            if (parsed.Month == 2 && parsed.Day == 29 && !DateTime.IsLeapYear(now.Year)) return false;
            result = new DateTime(now.Year, parsed.Month, parsed.Day) + parsed.TimeOfDay;
            return true;
        }

        private static bool HasYear(string text) {
            var run = 0;
            foreach (var character in text) {
                run = char.IsDigit(character) ? run + 1 : 0;
                if (run == 4) return true;
            }
            return false;
        }
    }
}
