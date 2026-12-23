using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace WhiteKnuckleTogether {
    internal static class WKTGatherCheck {
        public const float RADIUS = 5f;
        public const float LEAVE_RADIUS = 10f;
        public const float ZONE_MARGIN = 0.5f;
        public const float PANEL_MARGIN = 4f;
        public const float SHAFT_ZONE_BELOW = 13f;
        public const float CHUTE_SEAL_ZONE_BELOW = 9.5f;
        public const float PULL_SPOT_RADIUS = 0.6f;
        public const float PULL_LIMIT = 2f * RADIUS;
        public const string WAIT_IN_ROOM = "Waiting for everyone to get in here";
        public const string WAIT_NEAR = "Waiting for everyone to come close";
        public const float BUTTON_RADIUS = 15f;
        public const float PERK_BUTTON_RADIUS = 3f;
        public const string WAIT_PERK = "Waiting for everyone to pick a perk";
        public const float PASS_BUTTON_BELOW = 3f;
        public const float PASS_ZONE_BELOW = 1f;
        private const float c_capsule_radius = 0.3f;
        private const float c_capsule_height = 1.6f;
        private const string c_generate = nameof(UT_BranchGenerator.Generate);
        private static readonly (Type Target, string Method)[] s_loaders = {
            (typeof(UT_WorldLoaderController), nameof(UT_WorldLoaderController.UnloadPreviousLevels)),
            (typeof(UT_WorldLoaderController), nameof(UT_WorldLoaderController.DeleteOtherBranches)),
            (typeof(UT_WorldLoaderController), nameof(UT_WorldLoaderController.SendToWorldLoader)),
            (typeof(M_Level), nameof(M_Level.ContinueGeneration)),
            (typeof(M_Level), nameof(M_Level.MovePlayerIntoLevelBranch))
        };
        private static readonly (string Level, string Path, string? Event, bool InZone, float Below, string? Zone, bool Above)[] s_groupStarts = {
            ("Campaign_Interlude_Habitation_To_Abyss", "Call Platform", null, false, 0f, null, false),
            ("Campaign_Interlude_Habitation_To_Abyss", "Prop_Lever_01_Flip", null, false, 0f, null, false),
            ("M3_Habitation_Shaft_Intro", "Entities/Trigger-CenterRoom", null, true, 0f, null, false),
            ("M3_Habitation_Shaft_Intro", "Entities/Trigger-RoomEnter", null, true, 0f, null, false),
            ("M3_Habitation_Shaft_Intro", "Entities/Trigger-EnterShaft", null, true, SHAFT_ZONE_BELOW, null, false),
            ("M3_Habitation_Shaft_To_Pier", "Scripting/Trigger-ElevatorFall", null, true, 0f, null, false),
            ("M3_Habitation_Shaft_To_Pier", "Scripting/Trigger-VentDoor", null, true, 0f, "Scripting/Trigger-ElevatorEvacuate", true),
            ("M3_Habitation_Pier_Entrance", "Scripting/Trigger-FirstBayOpen", nameof(UT_TriggerZone.onEnter), true, 0f, null, false),
            ("M3_Habitation_Pier_Entrance", "Scripting/Trigger-FirstBayOpen", nameof(UT_TriggerZone.onExit), true, 0f, "Scripting/Trigger-FirstBaySeal", false),
            ("M3_Habitation_Pier_Entrance", "Scripting/Trigger-FirstBaySeal", null, true, 0f, null, false),
            ("Campaign_Interlude_Sink_To_Pipeworks", "Exit Trigger", null, true, 0f, null, false),
            ("Campaign_Interlude_Chute_To_Habitation", "Entities/Seal Door/Door Seal", null, true, CHUTE_SEAL_ZONE_BELOW, null, false),
            ("Campaign_Interlude_Chute_To_Habitation", "Entities/Trigger-EnterShaft", null, true, SHAFT_ZONE_BELOW, null, false),
            ("Campaign_Interlude_Duct_To_Abyss", "Scripting/Trigger - Lock and Despawn Remains", null, true, 0f, null, false),
            ("Campaign_Interlude_Diver_To_Nest_SafeArea", "ENV_Hunter_StopperDoor/Close Trigger", null, true, 0f, null, false),
            ("M5_Nest_EndEscape_01", "Entities/Denizens/Mass/Hall/Trigger_Hall_DoorClose", null, true, 0f, null, false),
            ("M5_Nest_EndEscape_01", "Entities/Denizens/Mass/Hall/Trigger_Hall_02", null, true, 0f, null, false),
            ("M5_Nest_EndEscape_01", "M5_Nest_EndEscape_01/Level_GEO_Root/L_Akiravator_01/Trigger -Elevator", null, true, 0f, null, false),
            ("Campaign_Interlude_Nest_To_Core_01_SafeArea", "Scripting/Levers/Prop_Lever_01_Flip", null, false, 0f, null, false),
            ("M6_Core_Interrupt_Intro_01", "Scripting/Trigger - Mass Remover", null, true, 0f, null, false),
            ("M6_Core_Interrupt_Intro_01", "Scripting/Trigger - Player Enter", null, true, 0f, null, false),
            ("M6_Core_Interrupt_Intro_01", "Scripting/Trigger - Mass Speedup", null, true, 0f, null, false),
            ("M6_Core_Outro_Start_01", "Entities/Props/Prop_Lever_01_Flip", null, false, 0f, null, false),
            ("M6_Core_Outro_Start_01", "Scripting/Trigger_Deathwall_Activator", null, true, 0f, null, false),
            ("M6_Core_Outro_Start_01", "Scripting/Trigger_Deathwall_Activator.01", null, true, 0f, null, false),
            ("M6_Core_Endless_Break_01", "Scripting/Trigger - DoorClose", null, true, 0f, null, false)
        };

        private static readonly (string Level, string Path, float Radius, string? Zone, bool Above, string? Computer)[] s_gatheredButtons = {
            ("M3_Habitation_Pier_Entrance", "Scripting/Prop_Button_02_Switch", 0f, "Scripting/Trigger-FirstBaySeal", false, null),
            ("Campaign_Interlude_Habitation_To_Abyss", "Scripting/Prop_Button_03", BUTTON_RADIUS, null, false, null),
            ("Campaign_Interlude_Habitation_To_Abyss", "Exterior/M4_Interlude_Collapse_Anim.01/Tram_Interfacility_Offline_Front_01/Prop_Button_03.01", BUTTON_RADIUS, null, false,
                null),
            ("Campaign_Interlude_Sink_To_Pipeworks", "Scripting/Buttons/Button_Main_Seal", 0f, "UT_SpeedrunTracker", false, null),
            ("Campaign_Interlude_Silo_To_Pipeworks", "M1_Campaign_Silo_To_Pipeworks_01/Level_Hull/Button.002", PERK_BUTTON_RADIUS, null, false, "PIPE"),
            ("M3_Habitation_Shaft_To_Pier", "Service Elevator/Elevator_Service_01/Brake Counter/Prop_Button_04", 0f, "Scripting/Trigger-ElevatorEvacuate", true, null),
            ("M3_Habitation_Shaft_To_Pier", "Service Elevator/Elevator_Service_01/Brake Counter/Prop_Button_04.01", 0f, "Scripting/Trigger-ElevatorEvacuate", true, null),
            ("Campaign_Interlude_Pipeworks_To_Habitation_01", "Sections/Interlude 2/M2_Campaign_Pipeworks_To_Habitation_01/Level_Hull/Elevator_Button_Main-SewerDoor",
                BUTTON_RADIUS, null, false, null),
            ("Campaign_Interlude_Pipeworks_To_Habitation_02", "Structure_I2_Campaign_Pipeworks_To_Habitation_02/Buttons/Elevator_Button_Main-SewerDoor", BUTTON_RADIUS, null,
                false, null),
            ("Campaign_Interlude_Pipeworks_To_Habitation_02",
                "Structure_I2_Campaign_Pipeworks_To_Habitation_02/Interlude 2/M2_Campaign_Pipeworks_To_Habitation_01/Level_Hull/Elevator_Button_Main-SewerDoor", BUTTON_RADIUS,
                null, false, null),
            ("Campaign_Interlude_Pipeworks_To_Habitation_03", "Structure_I2_Campaign_Pipeworks_To_Habitation_03/Buttons/Elevator_Button_Main-SewerDoor", BUTTON_RADIUS, null,
                false, null)
        };

        private static readonly (string Level, string Path)[] s_passStarts = {
            ("M3_Habitation_Lab_03", "Hardmode_Event_MovingSecurityZone"),
            ("M3_Habitation_Lab_05", "Hardmode_Event_MovingSecurityZone"),
            ("M3_Habitation_Lab_08", "Security Zone/Prop_Button_03_Start")
        };

        public static bool IsPassStart(string levelName, string inputPath) {
            foreach (var (level, path) in s_passStarts) {
                if (levelName.StartsWith(level, StringComparison.Ordinal) && inputPath == path) return true;
            }
            return false;
        }

        public static float GetPassHeight(Component input) {
            if (input is UT_TriggerZone && input.TryGetComponent<BoxCollider>(out var box))
                return GetFloor(box);
            return input.transform.position.y - PASS_BUTTON_BELOW;
        }

        public static float GetFloor(BoxCollider box) => box.transform.TransformPoint(box.center - new Vector3(0f, box.size.y * 0.5f, 0f)).y - PASS_ZONE_BELOW;

        public static bool AllAbove(float height) => AllAbove(height, out _, out _);

        public static bool AllAbove(float height, out int above, out int living) {
            Span<Vector3> positions = stackalloc Vector3[WKTLobbyConsts.MAX_PLAYERS + 1];
            living = LivingPositions(positions);
            above = WKTOneWayDoors.CountAbove(positions.Slice(0, living), height);
            return above >= living;
        }

        public static void CollectGatheredButtons(string levelName, List<(string Path, float Radius, string? Zone, bool Above, string? Computer)> buttons) {
            foreach (var (level, path, radius, zone, above, computer) in s_gatheredButtons) {
                if (levelName.StartsWith(level, StringComparison.Ordinal))
                    buttons.Add((path, radius, zone, above, computer));
            }
        }

        public static bool WaitsForGroup(bool listed, bool buildsBranch, WKTListenerMasks masks) => buildsBranch || (listed && masks.HasWorld);

        public static int CountNear(ReadOnlySpan<Vector3> positions, Vector3 center, float radius) {
            var near = 0;
            var radiusSquared = radius * radius;
            foreach (var position in positions) {
                if ((position - center).sqrMagnitude <= radiusSquared)
                    near++;
            }
            return near;
        }

        public static int LivingPositions(Span<Vector3> positions) {
            var count = 0;
            if (ENT_Player.playerObject is { dead: false } local && count < positions.Length)
                positions[count++] = local.transform.position;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount && count < positions.Length; i++) {
                if (!WKTPlayerPositions.IsRemoteDead(i))
                    positions[count++] = WKTPlayerPositions.GetRemotePosition(i);
            }
            return count;
        }

        public static bool AllNearLocal(out int near, out int living) {
            if (ENT_Player.playerObject is not { dead: false } local) {
                near = 0;
                living = 0;
                return false;
            }
            return AllNear(local.transform.position, out near, out living);
        }

        public static bool AllNear(Vector3 center, out int near, out int living) => AllNear(center, RADIUS, out near, out living);

        public static bool AllNear(Vector3 center, float radius, out int near, out int living) {
            Span<Vector3> positions = stackalloc Vector3[WKTLobbyConsts.MAX_PLAYERS + 1];
            living = LivingPositions(positions);
            near = CountNear(positions.Slice(0, living), center, radius);
            return near >= living;
        }

        public static bool IsGroupStart(string levelName, string inputPath, string eventName, out bool inZone, out float below, out string? zonePath, out bool above) {
            foreach (var (level, path, onlyEvent, zone, zoneBelow, otherZone, zoneAbove) in s_groupStarts) {
                if (!levelName.StartsWith(level, StringComparison.Ordinal) ||
                    (zone ? inputPath != path : inputPath.IndexOf(path, StringComparison.Ordinal) < 0) ||
                    (onlyEvent != null && onlyEvent != eventName)) continue;
                inZone = zone;
                below = zoneBelow;
                zonePath = otherZone;
                above = zoneAbove;
                return true;
            }
            inZone = false;
            below = 0f;
            zonePath = null;
            above = false;
            return false;
        }

        public static bool IsInBox(Vector3 local, Vector3 center, Vector3 size, Vector3 margin, float below = 0f) {
            var offset = local - center;
            var halfHeight = size.y * 0.5f;
            return Mathf.Abs(offset.x) <= size.x * 0.5f + margin.x && offset.y <= halfHeight + margin.y && offset.y >= -halfHeight - margin.y - below &&
                   Mathf.Abs(offset.z) <= size.z * 0.5f + margin.z;
        }

        public static bool IsInZone(BoxCollider box, Vector3 position, float below = 0f, float outside = ZONE_MARGIN) {
            var transform = box.transform;
            var scale = transform.lossyScale;
            var scaleY = Mathf.Max(Mathf.Abs(scale.y), 1e-4f);
            var margin = new Vector3(outside / Mathf.Max(Mathf.Abs(scale.x), 1e-4f), outside / scaleY, outside / Mathf.Max(Mathf.Abs(scale.z), 1e-4f));
            return IsInBox(transform.InverseTransformPoint(position), box.center, box.size, margin, below / scaleY);
        }

        public static bool AllInZone(BoxCollider box, float below, out int inside, out int living) {
            Span<Vector3> positions = stackalloc Vector3[WKTLobbyConsts.MAX_PLAYERS + 1];
            living = LivingPositions(positions);
            inside = 0;
            for (var i = 0; i < living; i++) {
                if (IsInZone(box, positions[i], below))
                    inside++;
            }
            return living > 0 && inside >= living;
        }

        public static bool AnyRemoteInZone(BoxCollider box) {
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (!WKTPlayerPositions.IsRemoteDead(i) && IsInZone(box, WKTPlayerPositions.GetRemotePosition(i))) return true;
            }
            return false;
        }

        public static void PullLocal(Vector3 center, int slot) {
            if (ENT_Player.playerObject is not { dead: false } local) return;
            if ((local.transform.position - center).sqrMagnitude > PULL_LIMIT * PULL_LIMIT) return;
            var spot = FindSpot(center, slot);
            local.Teleport(spot, local.transform.rotation, keepVelocity: false);
            WKT.Instance.Logger.LogInfo("Pulled to the player who started a shortcut.");
        }

        public static bool IsLoading(UnityEventBase unityEvent) {
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                var target = unityEvent.GetPersistentTarget(i);
                if (target != null && IsLoader(target.GetType(), unityEvent.GetPersistentMethodName(i))) return true;
            }
            return false;
        }

        public static bool IsLoader(Type targetType, string method) {
            foreach (var (type, name) in s_loaders) {
                if (type.IsAssignableFrom(targetType) && name == method) return true;
            }
            return false;
        }

        public static WKTLoadPull GetLoadPull(UnityEventBase unityEvent) {
            var pull = WKTLoadPull.None;
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                var target = unityEvent.GetPersistentTarget(i);
                if (target == null) continue;
                var listenerPull = GetLoadPull(target.GetType(), unityEvent.GetPersistentMethodName(i));
                if (listenerPull == WKTLoadPull.Everyone) return listenerPull;
                if (listenerPull != WKTLoadPull.None)
                    pull = listenerPull;
            }
            return pull;
        }

        public static WKTLoadPull GetLoadPull(Type targetType, string method) {
            if (!typeof(UT_WorldLoaderController).IsAssignableFrom(targetType)) return WKTLoadPull.None;
            return method switch {
                nameof(UT_WorldLoaderController.SendToWorldLoader) => WKTLoadPull.Everyone,
                nameof(UT_WorldLoaderController.DeleteOtherBranches) => WKTLoadPull.OtherBranches,
                _ => WKTLoadPull.None
            };
        }

        public static bool IsPulledByLoading(WKTLoadPull pull, string? localBranch, string keptBranch) =>
            pull switch {
                WKTLoadPull.Everyone => true,
                WKTLoadPull.OtherBranches => localBranch != null && keptBranch.Length > 0 && localBranch != keptBranch,
                _ => false
            };

        public static void PullLocalFar(Vector3 center, int slot) {
            if (ENT_Player.playerObject is not { dead: false } local) return;
            var distance = (local.transform.position - center).magnitude;
            if (distance <= RADIUS) return;
            WKTPlayerCrouch.Crouch(local);
            local.Teleport(FindSpot(center, slot), local.transform.rotation, keepVelocity: false);
            WKT.Instance.Logger.LogInfo($"Brought {distance:F0} m to the player who set off level loading.");
        }

        private static Vector3 FindSpot(Vector3 center, int slot) {
            var spot = PullSpot(center, slot);
            var mask = LayerMask.GetMask("Default", "World", "Platform");
            var bottom = spot + Vector3.up * (c_capsule_radius + 0.05f);
            var top = spot + Vector3.up * (c_capsule_height - c_capsule_radius);
            return Physics.CheckCapsule(bottom, top, c_capsule_radius, mask, QueryTriggerInteraction.Ignore) ||
                   Physics.Linecast(center + Vector3.up, spot + Vector3.up, mask, QueryTriggerInteraction.Ignore)
                ? center
                : spot;
        }

        public static Vector3 PullSpot(Vector3 center, int slot) => center + WKTPlayerSpots.Offset(slot) * (PULL_SPOT_RADIUS / WKTPlayerSpots.RADIUS);

        public static bool CallsGenerator(UnityEventBase unityEvent) {
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                if (unityEvent.GetPersistentTarget(i) is UT_BranchGenerator && unityEvent.GetPersistentMethodName(i) == c_generate) return true;
            }
            return false;
        }

        public static string PathBelow(Transform target, Transform root) {
            var path = target.name;
            for (var current = target.parent; current != null && current != root; current = current.parent)
                path = current.name + "/" + path;
            return path;
        }

    }
}
