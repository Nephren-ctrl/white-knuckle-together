using System;
using HarmonyLib;
using JetBrains.Annotations;
using AttackClass = DenizenAttackModule_Basic.AttackClass;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(AttackClass), nameof(AttackClass.MeleeHitCheck))]
    internal sealed class EnemyMeleeHitCheck_Patch {
        [UsedImplicitly]
        private static bool Prefix(AttackClass __instance) {
            var sync = WKTWorldSync.Instance;
            if (sync == null) return true;
            if (!WKTEnemyHits.AllowPuppetAttack(__instance)) return false;
            sync.EnemyHits.OnLocalMeleeHitCheck(__instance);
            return true;
        }

        [UsedImplicitly]
        private static Exception? Finalizer(Exception? __exception, AttackClass __instance) {
            if (__exception != null)
                WKTEnemyHits.ResetAttack(__instance);
            return __exception;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_Crawler), "OnAttackHit")]
    internal sealed class CrawlerAttackHitProxy_Patch {
        [UsedImplicitly]
        private static Exception? Finalizer(Exception? __exception, GameEntity __0) =>
            __exception is NullReferenceException && __0 is WKTPlayerProxy ? null : __exception;
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(AttackClass), nameof(AttackClass.AttackActivate))]
    internal sealed class EnemyAttackActivate_Patch {
        [UsedImplicitly]
        private static bool Prefix(AttackClass __instance) => WKTEnemyHits.AllowPuppetAttack(__instance);
    }
}
