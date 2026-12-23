using System;

namespace WhiteKnuckleTogether {
    internal static class WKTWorldWiring {
        public static readonly string[] PersonalInteractables = {
            nameof(ENV_VendingMachine), nameof(ENV_RationVendor), nameof(ENV_RoachTrader), nameof(ENV_Barterer), nameof(ENV_RhoAltar),
            nameof(ENV_EquipmentLocker), nameof(ENV_ArtifactDevice), nameof(ENV_ItemRecoverer)
        };
        private const string c_spawn = "Spawn";
        private static readonly string[] s_localTypeNames = {
            nameof(ENT_Player), nameof(Inventory), nameof(CL_UIManager), nameof(CL_CameraControl), nameof(FXManager),
            nameof(UT_ZoneTitler), nameof(UT_AudioActivationZone), nameof(UT_CameraTakeover), nameof(UT_ItemDumper),
            nameof(UT_Teleport), nameof(UT_SeamlessTeleporter), nameof(ENV_JumpPad),
            nameof(UT_AddForceToPlayer), nameof(UT_DamagePlayer), nameof(UT_PerkGiver), nameof(UT_BuffPlayer), nameof(UT_PlayerController),
            nameof(UT_PlayerTakeOver),
            nameof(UT_GameStateController)
        };
        private static readonly string[] s_localPrefixes = { "UI_", "Hand_", "HandItem", "OS_" };
        private static readonly string[] s_presentationTypeNames = {
            "AudioSource", "ParticleSystem", "Light", "Animator", "Renderer", nameof(CL_Lamp), nameof(UT_AudioClipHandler), nameof(UT_LightGroupController)
        };

        public static bool IsLocalTarget(Type? targetType) {
            if (targetType == null) return false;
            for (var type = targetType; type != null && type != typeof(object); type = type.BaseType) {
                var name = type.Name;
                if (Array.IndexOf(s_localTypeNames, name) >= 0 || Array.IndexOf(PersonalInteractables, name) >= 0) return true;
                foreach (var prefix in s_localPrefixes) {
                    if (name.StartsWith(prefix, StringComparison.Ordinal)) return true;
                }
            }
            return false;
        }

        public static bool IsGooTarget(Type? targetType) =>
            targetType != null && (typeof(UT_GooController).IsAssignableFrom(targetType) || typeof(DEN_DeathFloor).IsAssignableFrom(targetType));

        public static bool IsEntityLocalTarget(Type? targetType, bool insideEntity) {
            if (targetType == null) return false;
            for (var type = targetType; type != null && type != typeof(object); type = type.BaseType) {
                if (type.Name.IndexOf(c_spawn, StringComparison.Ordinal) >= 0) return false;
            }
            if (IsLocalTarget(targetType)) return true;
            if (typeof(GameEntity).IsAssignableFrom(targetType)) return false;
            if (insideEntity) return true;
            for (var type = targetType; type != null && type != typeof(object); type = type.BaseType) {
                if (Array.IndexOf(s_presentationTypeNames, type.Name) >= 0) return true;
            }
            return false;
        }

        public static bool IsGateWiring(bool doorStartsOpen, string methodName, bool triggeredByPlayers, bool triggerOpensIt) =>
            doorStartsOpen && triggeredByPlayers && !triggerOpensIt && methodName is nameof(UT_Door.Close) or nameof(UT_Door.Toggle) or nameof(UT_Door.Deactivate)
                or nameof(UT_Door.ToggleActivated);

        public static bool IsDoorOpenWiring(string methodName) => methodName is nameof(UT_Door.Open) or nameof(UT_Door.Activate);

        public static bool ToggleRuns(string methodName, bool deactivates) => methodName switch {
            nameof(UT_Toggle.Deactivate) => deactivates,
            nameof(UT_Toggle.Activate) => !deactivates,
            nameof(UT_Toggle.Toggle) or nameof(UT_Toggle.ToggleActivated) or nameof(UT_Toggle.SetState) => true,
            _ => false
        };

        public static readonly string[] ReversibleDoorAnimators = { "SiloDoor" };

        public static bool IsAnimatorBoolWiring(Type targetType, string methodName) =>
            targetType.Name == nameof(UT_SimpleAnimatorController) && methodName == nameof(UT_SimpleAnimatorController.SetAnimatorBool);

        public static bool IsReversibleDoorAnimator(string? controllerName) =>
            controllerName != null && Array.IndexOf(ReversibleDoorAnimators, controllerName) >= 0;

        public static bool TryParseAnimatorBool(string? argument, out string parameter, out bool value) {
            parameter = string.Empty;
            value = false;
            if (string.IsNullOrEmpty(argument)) return false;
            var separator = argument!.IndexOf(':');
            if (separator <= 0 || argument.IndexOf(':', separator + 1) >= 0 || !bool.TryParse(argument.Substring(separator + 1), out value)) return false;
            parameter = argument.Substring(0, separator);
            return true;
        }

        public static bool IsTriggeredByPlayers(string[]? tags) => tags != null && Array.IndexOf(tags, "Player") >= 0;
    }
}
