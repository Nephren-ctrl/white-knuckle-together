using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTBearTraps {
        public const string HOLDING_PARAMETER = "Holding";
        private static readonly AccessTools.FieldRef<ENV_BearTrap, float> s_recoveryTimer = AccessTools.FieldRefAccess<ENV_BearTrap, float>("recoveryTimer");
        private static readonly HashSet<ushort> s_caught = new();

        public static bool PuppetMayGrab(bool local, bool shut, float recovery, bool dead) => local && !shut && recovery <= 0f && !dead;

        public static bool TryCatch(ENV_BearTrap trap, Transform target) {
            var sync = WKTWorldSync.Instance;
            if (sync == null || !WKTWorldSync.IsPuppet(trap)) return true;
            if (trap.grabbedEntity != null || !trap.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return false;
            var local = target.TryGetComponent<Hitbox>(out var hitbox) && hitbox.GetGameEntity() == ENT_Player.playerObject;
            var shut = trap.animator != null && trap.animator.GetBool(HOLDING_PARAMETER);
            if (!PuppetMayGrab(local, shut, s_recoveryTimer(trap), trap.dead)) return false;
            sync.Authority.OnLocalGrab(identity, 0, Vector3.zero);
            s_caught.Add(identity.Handle);
            return true;
        }

        public static void OnLateUpdate(ENV_BearTrap trap) {
            var sync = WKTWorldSync.Instance;
            if (sync == null || s_caught.Count == 0 || trap.grabbedEntity != null || !trap.TryGetComponent<WKTNetIdentity>(out var identity) ||
                !s_caught.Remove(identity.Handle) || trap.dead) return;
            sync.Authority.OnLocalRelease(identity);
            if (!sync.IsHost)
                WKTWorldSync.MakePuppet(identity);
        }

        public static void OnStopSimulating(WKTNetIdentity identity) {
            if (identity.Entity is ENV_BearTrap { grabbedEntity: not null } trap)
                trap.ReleaseGrapple();
        }

        public static void OnTakenOver(WKTNetIdentity identity) {
            if (identity.Entity is ENV_BearTrap { grabbedEntity: null } trap)
                trap.ReleaseAnimation();
        }

        public static void Clear() => s_caught.Clear();
    }
}
