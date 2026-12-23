using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTSharedMotion {
        private static readonly AccessTools.FieldRef<UT_PathMover, int> s_moverIndex = AccessTools.FieldRefAccess<UT_PathMover, int>("currentPointIndex");
        private static readonly AccessTools.FieldRef<UT_PathMover, float> s_moverLerp = AccessTools.FieldRefAccess<UT_PathMover, float>("currentLerpTime");
        private static readonly AccessTools.FieldRef<UT_PathMover, float> s_moverWait = AccessTools.FieldRefAccess<UT_PathMover, float>("currentWaitTime");
        private static readonly AccessTools.FieldRef<UT_PathMover, float> s_moverDistance = AccessTools.FieldRefAccess<UT_PathMover, float>("currentSegmentDistance");
        private static readonly AccessTools.FieldRef<UT_PathMover, Vector3> s_moverStart = AccessTools.FieldRefAccess<UT_PathMover, Vector3>("segmentStartPosition");
        private static readonly AccessTools.FieldRef<UT_PathMover, Quaternion> s_moverStartRotation =
            AccessTools.FieldRefAccess<UT_PathMover, Quaternion>("segmentStartRotation");
        private static readonly AccessTools.FieldRef<UT_PathMover, bool> s_moverStarted = AccessTools.FieldRefAccess<UT_PathMover, bool>("hasPlayedStartSound");
        private static readonly AccessTools.FieldRef<UT_Spin, Vector3> s_spinRate = AccessTools.FieldRefAccess<UT_Spin, Vector3>("curRotate");
        private static readonly AccessTools.FieldRef<UT_Spin, Quaternion> s_spinStart = AccessTools.FieldRefAccess<UT_Spin, Quaternion>("initialRotation");
        private static readonly AccessTools.FieldRef<UT_Spin, int> s_spinDirection = AccessTools.FieldRefAccess<UT_Spin, int>("dir");
        private static readonly AccessTools.FieldRef<UT_Spline_ArrayMover, float> s_splineOffset = AccessTools.FieldRefAccess<UT_Spline_ArrayMover, float>("curOffset");
        private static readonly AccessTools.FieldRef<UT_Spline_ArrayMover, float> s_splineLength = AccessTools.FieldRefAccess<UT_Spline_ArrayMover, float>("splineLength");
        private const string c_security_field_mover = "MovingSecurityZone";
        private static readonly HashSet<UT_PathMover> s_unphased = new();
        private static readonly Dictionary<int, Quaternion> s_gearStarts = new();
        private static readonly HashSet<int> s_freeSpinners = new();
        private static float[] s_waits = new float[8];
        private static float[] s_travelTimes = new float[8];

        private static bool IsActive => WKTWorldSync.Instance != null;

        public static void Reset() {
            s_unphased.Clear();
            s_gearStarts.Clear();
            s_freeSpinners.Clear();
        }

        public static bool IsFieldReachingEnd(UT_PathMover mover) =>
            IsActive && s_moverIndex(mover) == mover.pathPoints.Count - 1 && mover.name.EndsWith(c_security_field_mover, StringComparison.Ordinal);

        public static void OnFieldReachedEnd(UT_PathMover mover) {
            mover.active = false;
            if (mover.moveObject != null)
                mover.moveObject.gameObject.SetActive(false);
        }

        public static void OnDoorStarted(UT_Door door) {
            if (IsActive && door.TryGetComponent<UT_InstantDeath>(out _))
                door.finishOpenEvent.AddListener(() => door.gameObject.SetActive(false));
        }

        public static void AfterMoverAwake(UT_PathMover mover) {
            if (!IsActive || !mover.loop || !mover.active) return;
            if (!WKTSharedClock.IsReady) {
                s_unphased.Add(mover);
                return;
            }
            Phase(mover);
        }

        public static void Update() {
            if (s_unphased.Count == 0 || !WKTSharedClock.IsReady) return;
            foreach (var mover in s_unphased) {
                if (mover != null && mover.active)
                    Phase(mover);
            }
            s_unphased.Clear();
        }

        private static void Phase(UT_PathMover mover) {
            var points = mover.pathPoints;
            if (points == null || points.Count == 0 || mover.moveObject == null) return;
            var count = points.Count;
            if (s_waits.Length < count) {
                s_waits = new float[count * 2];
                s_travelTimes = new float[count * 2];
            }
            for (var i = 0; i < count; i++) {
                var from = points[i];
                var to = points[(i + 1) % count];
                if (from?.node == null || to?.node == null) return;
                var rate = mover.speed * to.speed;
                if (rate <= 0f) return;
                s_waits[i] = from.waitTime;
                s_travelTimes[i] = Vector3.Distance(from.node.position, to.node.position) / rate;
            }
            if (!WKTPathPhase.TryFind(s_waits.AsSpan(0, count), s_travelTimes.AsSpan(0, count), (double)mover.offset + WKTSharedClock.GetTime(), out var phase))
                return;
            var origin = points[phase.From];
            var target = points[(phase.From + 1) % count];
            var eased = phase.IsWaiting ? 0f : (target.useCustomCurve ? target.movementCurve : mover.movementCurve).Evaluate(phase.Progress);
            var moveObject = mover.moveObject;
            moveObject.position = Vector3.Lerp(origin.node.position, target.node.position, eased);
            moveObject.rotation = Quaternion.Lerp(origin.node.rotation, target.node.rotation, eased);
            s_moverIndex(mover) = (phase.From + 1) % count;
            s_moverLerp(mover) = phase.Progress;
            s_moverWait(mover) = phase.WaitLeft;
            s_moverDistance(mover) = Vector3.Distance(origin.node.position, target.node.position);
            s_moverStart(mover) = origin.node.position;
            s_moverStartRotation(mover) = origin.node.rotation;
            s_moverStarted(mover) = !phase.IsWaiting;
        }

        public static void OnSpinToggled(UT_Spin spin) {
            if (IsActive)
                s_freeSpinners.Add(spin.GetInstanceID());
        }

        public static bool TrySpin(UT_Spin spin) {
            if (!IsActive || CL_GameManager.gMan == null || CL_GameManager.gMan.isPaused) return false;
            if (!spin.spinning) {
                s_freeSpinners.Add(spin.GetInstanceID());
                return false;
            }
            if (s_freeSpinners.Contains(spin.GetInstanceID())) return false;
            var full = spin.rotate * spin.multiplier;
            if (full.sqrMagnitude < 1e-6f || (s_spinRate(spin) - full).sqrMagnitude > full.sqrMagnitude * 1e-4f) return false;
            s_spinRate(spin) = full;
            var rotation = s_spinStart(spin) * Quaternion.Euler(AngleAt(full * s_spinDirection(spin), WKTSharedClock.GetTime()));
            if (spin.local)
                spin.transform.localRotation = rotation;
            else
                spin.transform.rotation = rotation;
            return true;
        }

        public static bool TryMoveSpline(UT_Spline_ArrayMover mover) {
            if (!IsActive || CL_GameManager.gMan == null || CL_GameManager.gMan.isPaused) return false;
            var length = s_splineLength(mover);
            if (length <= 0f) return false;
            s_splineOffset(mover) = Mathf.Repeat(WKTSharedClock.GetTime() * mover.speed / length, 1f);
            return true;
        }

        public static bool TryTurnGear(UT_Gear gear) {
            if (!IsActive || CL_GameManager.gMan == null || CL_GameManager.gMan.isPaused || gear.rotateSpeed.sqrMagnitude < 1e-6f) return false;
            var id = gear.GetInstanceID();
            if (!s_gearStarts.TryGetValue(id, out var start)) {
                start = gear.transform.localRotation;
                s_gearStarts[id] = start;
            }
            gear.transform.localRotation = start * Quaternion.Euler(AngleAt(gear.rotateSpeed, WKTSharedClock.GetTime()));
            return true;
        }

        public static Vector3 AngleAt(Vector3 degreesPerSecond, float time) =>
            new(Mathf.Repeat(degreesPerSecond.x * time, 360f), Mathf.Repeat(degreesPerSecond.y * time, 360f), Mathf.Repeat(degreesPerSecond.z * time, 360f));
    }
}
