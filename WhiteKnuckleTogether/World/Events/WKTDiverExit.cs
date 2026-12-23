using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTDiverExit {
        private static readonly AccessTools.FieldRef<UT_ChamberLoader, M_Chamber?> s_spawnedChamber = AccessTools.FieldRefAccess<UT_ChamberLoader, M_Chamber?>("spawnedChamber");
        private static readonly AccessTools.FieldRef<UT_ChamberLoader, Vector3> s_exitPosition = AccessTools.FieldRefAccess<UT_ChamberLoader, Vector3>("exitPlayerPosition");
        private static readonly AccessTools.FieldRef<UT_ChamberLoader, Quaternion> s_exitRotation = AccessTools.FieldRefAccess<UT_ChamberLoader, Quaternion>("exitPlayerRotation");

        public static bool IsApplying { get; private set; }

        public static Vector3 GetExit(DEN_HadalDiver diver) {
            if (diver.TryGetComponent<UT_ChamberLoader>(out var loader) && s_spawnedChamber(loader) != null) return s_exitPosition(loader);
            return ENT_Player.playerObject != null ? ENT_Player.playerObject.transform.position : diver.transform.position;
        }

        public static bool IsPartOfDiver(Component component) {
            var diver = DEN_HadalDiver.instance;
            return diver != null && component.transform.IsChildOf(diver.transform);
        }

        public static void EndLocalRide(Vector3 exit) {
            var diver = DEN_HadalDiver.instance;
            if (diver == null) return;
            if (diver.TryGetComponent<UT_ChamberLoader>(out var loader) && s_spawnedChamber(loader) == null && ENT_Player.playerObject is { } player) {
                loader.LoadChamber();
                s_exitPosition(loader) = exit;
                s_exitRotation(loader) = player.transform.rotation;
                WKT.Instance.Logger.LogInfo("Not on the Hadal Diver: brought along to where the group got on.");
            }
            IsApplying = true;
            try {
                diver.ExitDiver();
            }
            finally {
                IsApplying = false;
            }
            WKT.Instance.Logger.LogInfo("Ended the Hadal Diver's ride with the group.");
        }
    }
}
