using System.Text;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTChatText {
        public const int MAX_LENGTH = 200;
        private static readonly StringBuilder s_sb = new(MAX_LENGTH);

        public static string Sanitize(string? text) {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            s_sb.Clear();
            var pendingSpace = false;
            foreach (var c in text) {
                if (char.IsControl(c) || char.IsWhiteSpace(c)) {
                    pendingSpace = s_sb.Length > 0;
                    continue;
                }
                if (pendingSpace) {
                    if (s_sb.Length + 1 >= MAX_LENGTH) break;
                    s_sb.Append(' ');
                    pendingSpace = false;
                }
                if (s_sb.Length >= MAX_LENGTH) break;
                if (char.IsHighSurrogate(c) && s_sb.Length + 2 > MAX_LENGTH) break;
                s_sb.Append(c);
            }
            var result = s_sb.ToString();
            s_sb.Clear();
            return result;
        }

        public static string Escape(string text) {
            if (text.IndexOf('<') >= 0)
                text = text.Replace("<", "<​");
            if (text.IndexOf('{') >= 0)
                text = text.Replace("{", "{​");
            return text;
        }

        public static string PlayerName(byte playerId, string name) => $"<color=#{WKTPlayerColors.GetHex(playerId)}><b>{Escape(name)}</b></color>";

        public static string Highlight(string text) => $"<b>{Escape(text)}</b>";

        public static string Colored(string text, Color color) => $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{Escape(text)}</color>";
    }
}
