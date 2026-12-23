using System;
using UnityEngine;
using UnityEngine.UI;

namespace WhiteKnuckleTogether {
    internal static class WKTAlert {
        private const string c_alert_root_locator = "UI_Alert_Root";
        private const string c_notice_popup = "Popup-Notice-Generic";
        private const string c_cancel_label = "Cancel";
        private const int c_sorting_order = 30000;

        public static void ShowNotice(string title, string description) {
            var data = new UI_Popup_Alert.PopupData {
                title = title,
                desc = description,
                leftButtonDesc = "OK",
                rightButtonDesc = string.Empty
            };
            if (TryShow(data)) return;
            WKT.Instance.Logger.LogError($"Cannot show the \"{title}\" popup. Showing a notification instead.");
            WKTToast.Show(description);
        }

        public static bool ShowConfirm(string title, string description, string confirmLabel, Action confirm) {
            var data = new UI_Popup_Alert.PopupData {
                title = title,
                desc = description,
                leftButtonDesc = confirmLabel,
                rightButtonDesc = c_cancel_label,
                leftButtonAction = confirm
            };
            if (TryShow(data)) return true;
            WKT.Instance.Logger.LogError($"Cannot show the \"{title}\" popup.");
            return false;
        }

        private static bool TryShow(UI_Popup_Alert.PopupData data) {
            var root = UT_Locator.GetLocator(c_alert_root_locator);
            if (root == null) return false;
            var popup = CL_UIManager.CreatePopup(c_notice_popup, data, root.transform);
            if (popup == null) return false;
            var canvas = popup.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = c_sorting_order;
            popup.gameObject.AddComponent<GraphicRaycaster>();
            return true;
        }
    }
}
