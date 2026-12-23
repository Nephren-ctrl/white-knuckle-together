using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(UT_SeamlessTeleporter), nameof(UT_SeamlessTeleporter.InstantTeleport))]
    internal sealed class SeamlessTeleporter_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_SeamlessTeleporter __instance) {
            var sync = WKTWorldSync.Instance;
            if (sync == null || __instance.destinationTransform == null) return true;
            Move(__instance, sync, false);
            sync.OnLocalSeamlessTeleport(__instance);
            return false;
        }

        public static void Move(UT_SeamlessTeleporter teleporter, WKTWorldSync sync, bool forRemote) {
            var source = teleporter.transform;
            var destination = teleporter.destinationTransform;
            foreach (var entity in GameEntity.entities) {
                if (entity == null || !entity.gameObject.activeSelf || entity is WKTPlayerProxy || !teleporter.IsPositionInBounds(entity.transform.position)) continue;
                if (entity is ENT_Player ? forRemote : !sync.IsHost && !sync.SimulatesHere(entity)) continue;
                var position = destination.TransformPoint(source.InverseTransformPoint(entity.transform.position));
                var rotation = source.rotation * Quaternion.Inverse(destination.rotation) * entity.transform.rotation;
                entity.Teleport(position, rotation, keepVelocity: true);
            }
        }
    }
}
