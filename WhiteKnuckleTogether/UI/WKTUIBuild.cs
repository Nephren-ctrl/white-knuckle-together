using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WhiteKnuckleTogether {
    internal static class WKTUIBuild {
        private static readonly Color s_fallbackBackground = new(0f, 0f, 0f, 0.35f);

        public static RectTransform CreateRect(string objectName, Transform parent) {
            var rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        public static void CopyBackground(Image target, Image? style) {
            if (style == null) {
                target.color = s_fallbackBackground;
                return;
            }
            target.sprite = style.sprite;
            target.type = style.type;
            target.color = style.color;
            target.pixelsPerUnitMultiplier = style.pixelsPerUnitMultiplier;
        }

        public static TMP_Text CreateText(string objectName, Transform parent, float fontSize, Color color, HorizontalAlignmentOptions alignment) {
            var text = CreateRect(objectName, parent).gameObject.AddComponent<TextMeshProUGUI>();
            WKTGameFont.Adopt(text);
            text.fontSize = fontSize;
            text.color = color;
            text.horizontalAlignment = alignment;
            text.verticalAlignment = VerticalAlignmentOptions.Middle;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = false;
            text.raycastTarget = false;
            return text;
        }
    }
}
