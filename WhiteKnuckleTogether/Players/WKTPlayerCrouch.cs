using HarmonyLib;

namespace WhiteKnuckleTogether {
    internal static class WKTPlayerCrouch {
        private const string c_change_height = "ChangeHeight";

        public static void Crouch(ENT_Player player) {
            if (player.IsCrouching()) return;
            Fields.Crouching(player) = true;
            var controller = player.cCon;
            var standing = controller.height;
            controller.height = player.crouchHeight;
            controller.center = player.GetPlayerUpVector() * ((player.crouchHeight - standing) * 0.5f);
            player.StopCoroutine(c_change_height);
            player.StartCoroutine(c_change_height, player.crouchHeight);
        }

        private static class Fields {
            public static readonly AccessTools.FieldRef<ENT_Player, bool> Crouching = AccessTools.FieldRefAccess<ENT_Player, bool>("crouching");
        }
    }
}
