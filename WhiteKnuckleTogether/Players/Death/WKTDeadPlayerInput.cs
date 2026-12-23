using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTDeadPlayerInput {
        private const int c_left_hand = 0;
        private const int c_right_hand = 1;
        private const string c_focus = "Focus";
        private static int s_cycle;

        public static bool IsActive { get; set; }
        public static Vector2 Look { get; private set; }
        public static bool FocusHeld { get; private set; }

        public static int TakeCycle() {
            var cycle = s_cycle;
            s_cycle = 0;
            return cycle;
        }

        public static void Filter(InputManager input) {
            if (!IsActive) {
                Look = Vector2.zero;
                FocusHeld = false;
                s_cycle = 0;
                return;
            }
            FocusHeld = InputManager.GetButton(c_focus).Pressed && !WKTChat.IsTyping;
            if (WKTMultiplayerPause.IsOpen) {
                Look = Vector2.zero;
                return;
            }
            Look = InputManager.GetLookVector();
            var player = ENT_Player.playerObject;
            if (player != null) {
                if (IsDown(player, c_left_hand))
                    s_cycle = -1;
                if (IsDown(player, c_right_hand))
                    s_cycle = 1;
            }
            WKTMultiplayerPause.ClearGameplayInput(input);
        }

        public static void Reset() {
            IsActive = false;
            Look = Vector2.zero;
            FocusHeld = false;
            s_cycle = 0;
        }

        private static bool IsDown(ENT_Player player, int hand) {
            var hands = player.hands;
            if (hands == null || hand >= hands.Length || hands[hand] == null) return false;
            var button = InputManager.GetButton(hands[hand].fireButton);
            return button != null && button.Down;
        }
    }
}
