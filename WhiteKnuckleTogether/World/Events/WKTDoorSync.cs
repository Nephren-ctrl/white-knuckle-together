using System;
using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.Events;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTDoorSync : MonoBehaviour {
        public const float GROUPING_RATE = 10f;
        public const float OPEN_SOUND_RANGE = 40f;
        public static readonly Vector3 DOORWAY_EXTENTS = new(2.5f, 3f, 2.5f);
        private const float c_animated_doorway_half_height = 3f;
        private const float c_group_start_cooldown = 10f;
        private const float c_room_probe_height = 0.1f;
        private const string c_diver_root = "HadalDiver_Root";
        private static readonly Type[] s_inputTypes = {
            typeof(UT_TriggerZone), typeof(UT_HandTrigger), typeof(CL_Button), typeof(CL_HoldButton), typeof(UT_Timer), typeof(UT_RandomTimer),
            typeof(CL_HoldLever), typeof(CL_ToggleButton), typeof(UT_InsertableItem)
        };
        private static readonly List<(UnityEventBase Event, string Name)> s_inputEvents = new();
        private static readonly Dictionary<Type, OnceFields> s_onceFields = new();
        private static readonly HashSet<string> s_warnedLevels = new();
        private readonly Dictionary<UnityEventBase, EventRef> m_events = new();
        private readonly Dictionary<(ulong, byte), EventRef> m_eventsByKey = new();
        private readonly Dictionary<ulong, UT_Door> m_doors = new();
        private readonly Dictionary<int, ulong> m_doorKeys = new();
        private readonly Dictionary<ulong, AnimatedDoor> m_animatedDoors = new();
        private readonly Dictionary<ulong, WKTGateState> m_doorStates = new();
        private readonly HashSet<int> m_startedDoors = new();
        private readonly List<Gate> m_gates = new();
        private readonly HashSet<int> m_gateDoors = new();
        private readonly WKTDoorGrouping m_grouping = new();
        private readonly List<KeyValuePair<ulong, M_Level>> m_levelScratch = new();
        private readonly List<UT_Door> m_doorScratch = new();
        private readonly List<MonoBehaviour> m_behaviourScratch = new();
        private readonly List<UT_Timer> m_timerScratch = new();
        private readonly HashSet<int> m_computerLevers = new();
        private readonly List<EventRef> m_eventScratch = new();
        private readonly List<ulong> m_keyScratch = new();
        private readonly List<WKTGroupGate> m_groupGates = new();
        private readonly List<WKTGroupPlayer> m_groupPlayers = new();
        private readonly List<bool> m_passed = new();
        private readonly List<bool> m_open = new();
        private readonly int[] m_lastRooms = new int[byte.MaxValue + 1];
        private readonly WKTAppliedEvents m_applied = new();
        private WKTOneWayDoors m_oneWayDoors = null!;
        private WKTMovingParts m_movingParts = null!;
        private readonly List<(ulong Key, byte Index)> m_pendingApplied = new();
        private readonly Dictionary<(ulong, byte), float> m_groupStarts = new();
        private readonly HashSet<(ulong, byte)> m_loadPulls = new();
        private readonly List<(EventRef Reference, Transform? Argument)> m_waiting = new();
        private readonly List<(EventRef Reference, Transform? Argument)> m_waitingPasses = new();
        private readonly List<(EventRef Reference, Transform? Argument)> m_waitingExits = new();
        private WKTNetwork m_network = null!;
        private Action<M_Level, ulong> m_onLevelKeyed = null!;
        private Action<M_Level> m_onLevelForgetting = null!;
        private Action<WKTPlayer> m_onPlayerConnected = null!;
        private Action m_onHostChanged = null!;
        private float m_nextGrouping;
        private float m_lastPulled = float.NegativeInfinity;
        private float m_lastGrouping = -1f;

        public static WKTDoorSync? Instance { get; private set; }
        public static int DoorStartDepth { get; set; }
        public static bool IsDriving { get; private set; }
        public static bool IsApplying { get; private set; }
        public bool IsHost => m_network.Mode == NetworkMode.Host;
        public WKTButtonSync Buttons { get; private set; } = null!;

        [UsedImplicitly]
        private void Awake() {
            m_network = WKT.Instance.Network;
            if (!m_network.Session.IsSyncedWorld) {
                enabled = false;
                return;
            }
            Instance = this;
            Array.Fill(m_lastRooms, -1);
            m_network.Messages.Register(WKTMessageId.EventRelay, OnEventRelay);
            m_network.Messages.Register(WKTMessageId.DoorState, OnDoorState);
            m_network.Messages.Register(WKTMessageId.EventApplied, OnEventApplied);
            m_movingParts = new WKTMovingParts(m_network);
            m_oneWayDoors = new WKTOneWayDoors();
            Buttons = new WKTButtonSync(m_network, m_oneWayDoors);
            m_network.Messages.Register(WKTMessageId.ButtonState, Buttons.OnMessage);
            m_network.Messages.Register(WKTMessageId.PerkPicked, Buttons.OnPerkPickedMessage);
            m_network.Messages.Register(WKTMessageId.ChamberLeave, OnChamberLeave);
            m_network.Messages.Register(WKTMessageId.MovingPart, OnMovingPart);
            m_network.Messages.Register(WKTMessageId.GatherPull, OnGatherPull);
            m_network.Messages.Register(WKTMessageId.TimerPlay, OnTimerPlayMessage);
            m_onLevelKeyed = IndexLevel;
            m_onLevelForgetting = ForgetLevel;
            m_onPlayerConnected = HandlePlayerConnected;
            WKTContentSeeding.LevelKeyed += m_onLevelKeyed;
            WKTContentSeeding.LevelForgetting += m_onLevelForgetting;
            m_network.OnPlayerConnected += m_onPlayerConnected;
            m_onHostChanged = OnHostChanged;
            m_network.OnHostChanged += m_onHostChanged;
            WKTContentSeeding.GetLevels(m_levelScratch);
            foreach (var pair in m_levelScratch)
                IndexLevel(pair.Value, pair.Key);
            m_levelScratch.Clear();
        }

        [UsedImplicitly]
        private void OnDestroy() {
            if (Instance != this) return;
            Instance = null;
            DoorStartDepth = 0;
            IsDriving = false;
            IsApplying = false;
            WKTContentSeeding.LevelKeyed -= m_onLevelKeyed;
            WKTContentSeeding.LevelForgetting -= m_onLevelForgetting;
            if (WKT.InstanceOrNull == null) return;
            m_network.Messages.Unregister(WKTMessageId.EventRelay);
            m_network.Messages.Unregister(WKTMessageId.DoorState);
            m_network.Messages.Unregister(WKTMessageId.EventApplied);
            m_network.Messages.Unregister(WKTMessageId.MovingPart);
            m_network.Messages.Unregister(WKTMessageId.GatherPull);
            m_network.Messages.Unregister(WKTMessageId.TimerPlay);
            m_network.Messages.Unregister(WKTMessageId.ButtonState);
            m_network.Messages.Unregister(WKTMessageId.PerkPicked);
            m_network.Messages.Unregister(WKTMessageId.ChamberLeave);
            m_network.OnPlayerConnected -= m_onPlayerConnected;
            m_network.OnHostChanged -= m_onHostChanged;
        }

        private void OnHostChanged() {
            m_pendingApplied.Clear();
            Buttons.OnHostChanged();
            if (!IsHost) return;
            m_doorStates.Clear();
            foreach (var pair in m_doors) {
                if (pair.Value != null && m_startedDoors.Contains(pair.Value.GetInstanceID()))
                    m_doorStates[pair.Key] = pair.Value.IsOpen() ? WKTGateState.Open : WKTGateState.Closed;
            }
            foreach (var pair in m_animatedDoors)
                m_doorStates[pair.Key] = pair.Value.State;
            m_grouping.Clear();
        }

        [UsedImplicitly]
        private void Update() {
            if (m_network.IsMultiplayerRun) {
                m_movingParts.Update(this);
                Buttons.Update();
                m_oneWayDoors.Update();
                UpdateWaitingStarts();
                UpdateWaitingPasses();
                UpdateWaitingExits();
                if (m_pendingApplied.Count > 0)
                    ApplyPendingEvents();
            }
            if (!m_network.IsMultiplayerRun || Time.unscaledTime < m_nextGrouping) return;
            m_nextGrouping = Time.unscaledTime + 1f / GROUPING_RATE;
            if (IsHost)
                UpdateGrouping();
            ReconcileAnimatedDoors();
        }

        #region Indexing

        private void IndexLevel(M_Level level, ulong levelKey) {
            WKTLevelTweaks.Apply(level);
            var levelId = level.gameObject.GetInstanceID();
            level.GetComponentsInChildren(true, m_doorScratch);
            foreach (var door in m_doorScratch) {
                if (door == null || !WKTContentSeeding.TryGetKey(door, out var key)) continue;
                m_doors[key] = door;
                m_doorKeys[door.GetInstanceID()] = key;
            }
            m_doorScratch.Clear();
            level.GetComponentsInChildren(true, m_behaviourScratch);
            WKTComputerLevers.Collect(level, m_computerLevers);
            foreach (var behaviour in m_behaviourScratch) {
                if (behaviour is UT_ItemInteractor interactor)
                    IndexDoorReaders(interactor, levelId, level);
                if (behaviour == null || (Array.IndexOf(s_inputTypes, behaviour.GetType()) < 0 && !IsDoorDamage(behaviour) && !IsDoorGrab(behaviour) && !IsLevelPickup(behaviour) &&
                                           !IsLoadingController(behaviour) && behaviour is not DEN_Mother)) continue;
                if (behaviour is CL_Button and not CL_ToggleButton && behaviour.GetComponentInParent<Denizen>(true) != null ||
                    m_computerLevers.Contains(behaviour.GetInstanceID())) continue;
                IndexInput(behaviour, levelId, level);
            }
            m_behaviourScratch.Clear();
            m_computerLevers.Clear();
            m_movingParts.IndexLevel(level);
            Buttons.IndexLevel(level);
            m_oneWayDoors.IndexLevel(level);
            ApplyPendingEvents();
        }

        public void OnLocalDoorMoved(UT_Door door) => m_movingParts.OnLocalDoorMoved(door);

        public bool TryGetDoorKey(UT_Door door, out ulong key) => m_doorKeys.TryGetValue(door.GetInstanceID(), out key);

        public bool TryGetDoor(ulong key, out UT_Door? door) => m_doors.TryGetValue(key, out door) && door != null;

        private void OnMovingPart(WKTPlayer sender, NetDataReader reader) => m_movingParts.OnMessage(sender, reader, this);

        private void IndexInput(MonoBehaviour input, int levelId, M_Level level, bool wholeController = false) {
            if (!WKTContentSeeding.TryGetKey(input, out var key)) return;
            CollectInputEvents(input, s_inputEvents);
            var zone = input as UT_TriggerZone;
            var playerZone = zone != null && WKTWorldWiring.IsTriggeredByPlayers(zone.entityTags);
            var triggeredByPlayers = playerZone || input is UT_HandTrigger;
            var diverRide = playerZone && IsDiverRide(input);
            for (var index = 0; index < s_inputEvents.Count && index <= byte.MaxValue; index++) {
                var (unityEvent, name) = s_inputEvents[index];
                if (unityEvent == null || (input is Item_Object && name != nameof(Item_Object.pickupEvent)) || (input is CL_Handhold && !IsHandholdInputEvent(unityEvent, name)) ||
                    (input is UT_EventController && !wholeController && !WKTGatherCheck.IsLoading(unityEvent)) || (input is DEN_Mother && name != nameof(DEN_Mother.angerEvent))) continue;
                var count = unityEvent.GetPersistentEventCount();
                var masks = default(WKTListenerMasks);
                var drivesGoo = false;
                for (var i = 0; i < count; i++) {
                    var target = unityEvent.GetPersistentTarget(i);
                    if (target == null || (input is DEN_Mother && target is UT_ForceCameraLookAt)) {
                        masks = masks.WithSkipped(i);
                        continue;
                    }
                    drivesGoo |= WKTWorldWiring.IsGooTarget(target.GetType());
                    var method = unityEvent.GetPersistentMethodName(i);
                    if (target is UT_Door door && WKTWorldWiring.IsGateWiring(door.startOpen, method, triggeredByPlayers, OpensDoor(door)))
                        AddGate(door, input, level);
                    else if (playerZone && TryAddAnimatedGate(zone!, unityEvent, i, target, level)) {
                        masks = masks.WithSkipped(i);
                        continue;
                    }
                    else if (triggeredByPlayers && target is UT_Toggle toggle && AddToggledGates(toggle, method, input, level)) { }
                    else if (input is UT_TriggerZone && LooksLikeDoor(target))
                        WarnUnknownDoor(level, target, method);
                    masks = masks.With(i, diverRide || WKTWorldWiring.IsLocalTarget(target.GetType()) || IsOnPlayer(target) ||
                        (playerZone && (IsComputerKeyboard(target) || IsScreenSound(target))) ||
                        (input is Item_Object && IsUnder(target, input.transform)));
                }
                var buildsBranch = WKTGatherCheck.CallsGenerator(unityEvent);
                var listed = WKTGatherCheck.IsGroupStart(level.name, WKTGatherCheck.PathBelow(input.transform, level.transform), name, out var inZone, out var below,
                    out var zonePath, out var above);
                var zoneOwner = zonePath != null ? level.transform.Find(zonePath) : input.transform;
                var gatherZone = inZone && zoneOwner != null && zoneOwner.TryGetComponent<BoxCollider>(out var box) ? box : null;
                var reference = new EventRef(key, (byte)index, unityEvent, input, masks, name, levelId, WKTGatherCheck.WaitsForGroup(listed, buildsBranch, masks),
                    buildsBranch, drivesGoo, gatherZone, below, WKTGatherCheck.IsLoading(unityEvent), WKTGatherCheck.GetLoadPull(unityEvent),
                    input is UT_TriggerZone && WKTGatherCheck.IsPassStart(level.name, WKTGatherCheck.PathBelow(input.transform, level.transform)), above);
                m_events[unityEvent] = reference;
                m_eventsByKey[(key, (byte)index)] = reference;
            }
            s_inputEvents.Clear();
        }

        private static void CollectInputEvents(MonoBehaviour input, List<(UnityEventBase Event, string Name)> events) {
            events.Clear();
            foreach (var field in WKTUnityEventFields.Get(input.GetType()))
                events.Add((field.GetValue(input) as UnityEventBase, field.Name)!);
            if (input is CL_HoldLever { snapPoints: { } snaps }) {
                for (var i = 0; i < snaps.Length; i++) {
                    events.Add((snaps[i]?.onEntered!, $"{nameof(CL_HoldLever.snapPoints)}[{i}].onEntered"));
                    events.Add((snaps[i]?.onExited!, $"{nameof(CL_HoldLever.snapPoints)}[{i}].onExited"));
                }
            }
            if (input is UT_EventController { events: { } containers }) {
                for (var i = 0; i < containers.Count; i++)
                    events.Add((containers[i]?.playEvents!, $"{nameof(UT_EventController.events)}[{i}].{nameof(UT_EventController.EventContainer.playEvents)}"));
            }
            if (input is not UT_Timer { otherEvents: { } intermediates }) return;
            for (var i = 0; i < intermediates.Count; i++)
                events.Add((intermediates[i]?.timeEvent!, $"{nameof(UT_Timer.otherEvents)}[{i}]"));
        }

        private void AddGate(UT_Door door, MonoBehaviour input, M_Level level) {
            if (!m_doorKeys.TryGetValue(door.GetInstanceID(), out var key) || !m_gateDoors.Add(door.GetInstanceID())) return;
            var levelTransform = level.transform;
            var pivot = door.transform.position;
            if (!TryGetZoneBox(input, out var zoneCenter, out var zoneExtents)) {
                zoneCenter = pivot;
                zoneExtents = DOORWAY_EXTENTS;
            }
            m_gates.Add(new Gate(key, level, levelTransform.InverseTransformPoint(zoneCenter), zoneExtents, levelTransform.InverseTransformPoint(pivot),
                DOORWAY_EXTENTS, level.gameObject.GetInstanceID(), door, null));
            WKT.Instance.Logger.LogInfo($"Gate door {door.name} in {level.name}, passed at {input.name}.");
        }

        private bool AddToggledGates(UT_Toggle toggle, string method, MonoBehaviour input, M_Level level) {
            var added = false;
            if (WKTWorldWiring.ToggleRuns(method, true))
                added |= AddEventGates(toggle.deactivateEvent, input, level);
            if (WKTWorldWiring.ToggleRuns(method, false))
                added |= AddEventGates(toggle.activateEvent, input, level);
            return added;
        }

        private bool AddEventGates(UnityEventBase? unityEvent, MonoBehaviour input, M_Level level) {
            if (unityEvent == null) return false;
            var added = false;
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                if (unityEvent.GetPersistentTarget(i) is not UT_Door door ||
                    !WKTWorldWiring.IsGateWiring(door.startOpen, unityEvent.GetPersistentMethodName(i), true, OpensDoor(door))) continue;
                AddGate(door, input, level);
                added = true;
            }
            return added;
        }

        private static bool TryGetZoneBox(Component input, out Vector3 center, out Vector3 extents) {
            if (input.TryGetComponent<BoxCollider>(out var box)) {
                var transform = box.transform;
                var half = box.size * 0.5f;
                center = transform.TransformPoint(box.center);
                extents = Abs(transform.TransformVector(half.x, 0f, 0f)) + Abs(transform.TransformVector(0f, half.y, 0f)) + Abs(transform.TransformVector(0f, 0f, half.z));
                return true;
            }
            if (input.TryGetComponent<Collider>(out var collider) && collider.enabled && collider.gameObject.activeInHierarchy) {
                var bounds = collider.bounds;
                center = bounds.center;
                extents = bounds.extents;
                return extents != Vector3.zero;
            }
            center = default;
            extents = default;
            return false;
        }

        private static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        private bool TryAddAnimatedGate(UT_TriggerZone zone, UnityEventBase unityEvent, int listener, UnityEngine.Object target, M_Level level) {
            if (target is not UT_SimpleAnimatorController controller || !WKTWorldWiring.IsAnimatorBoolWiring(target.GetType(), unityEvent.GetPersistentMethodName(listener)))
                return false;
            if (!controller.TryGetComponent<Animator>(out var animator) || animator.runtimeAnimatorController == null ||
                !WKTWorldWiring.IsReversibleDoorAnimator(animator.runtimeAnimatorController.name)) return false;
            if (!WKTUnityEventFields.TryGetStringArgument(unityEvent, listener, out var argument) ||
                !WKTWorldWiring.TryParseAnimatorBool(argument, out var parameter, out var closedValue)) return false;
            if (!WKTContentSeeding.TryGetKey(controller, out var key)) return false;
            if (m_animatedDoors.ContainsKey(key)) return true;
            var animated = new AnimatedDoor(controller, animator, Animator.StringToHash(parameter), closedValue);
            m_animatedDoors.Add(key, animated);
            m_gateDoors.Add(controller.GetInstanceID());
            var levelTransform = level.transform;
            var doorway = DOORWAY_EXTENTS;
            if (!TryGetZoneBox(zone, out var zoneCenter, out var zoneExtents)) {
                zoneCenter = zone.transform.position;
                zoneExtents = DOORWAY_EXTENTS;
            }
            else
                doorway = new Vector3(Mathf.Max(zoneExtents.x, doorway.x), c_animated_doorway_half_height, Mathf.Max(zoneExtents.z, doorway.z));
            m_gates.Add(new Gate(key, level, levelTransform.InverseTransformPoint(zoneCenter), zoneExtents,
                levelTransform.InverseTransformPoint(controller.transform.position), doorway, level.gameObject.GetInstanceID(), null, animated));
            WKT.Instance.Logger.LogInfo($"Gate door {controller.name} (animator) in {level.name}.");
            if (!IsHost && m_doorStates.TryGetValue(key, out var state))
                SetAnimatedDoor(animated, state);
            return true;
        }

        private static bool IsDoorDamage(MonoBehaviour behaviour) =>
            behaviour is UT_Damage damage && (TargetsDoor(damage.DamageEvent, true) || TargetsDoor(damage.KillEvent, true));

        private static bool IsDoorGrab(MonoBehaviour behaviour) =>
            behaviour is CL_Handhold handhold && (TargetsDoor(handhold.activeEvent, false, true) || TargetsDoor(handhold.stopEvent, false, true));

        private static bool IsHandholdInputEvent(UnityEventBase unityEvent, string name) =>
            name == nameof(CL_Handhold.activeEvent) || (name == nameof(CL_Handhold.stopEvent) && TargetsCounter(unityEvent));

        private static bool TargetsCounter(UnityEventBase unityEvent) {
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                if (unityEvent.GetPersistentTarget(i) is UT_Counter) return true;
            }
            return false;
        }

        private static bool TargetsDoor(UnityEventBase? unityEvent, bool toggles, bool counters = false) {
            if (unityEvent == null) return false;
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                var target = unityEvent.GetPersistentTarget(i);
                if (target is UT_Door || (toggles && target is UT_Toggle) || (counters && target is UT_Counter)) return true;
            }
            return false;
        }

        private static bool IsLevelPickup(MonoBehaviour behaviour) =>
            behaviour is Item_Object { pickupEvent: { } pickup } item && pickup.GetPersistentEventCount() > 0 && item.GetComponentInParent<Denizen>(true) == null &&
            !WKTInstancedItems.IsInstanced(item);

        private static bool IsLoadingController(MonoBehaviour behaviour) {
            if (behaviour is not UT_EventController { events: { } containers }) return false;
            foreach (var container in containers) {
                if (container?.playEvents != null && WKTGatherCheck.IsLoading(container.playEvents)) return true;
            }
            return false;
        }

        private void IndexDoorReaders(UT_ItemInteractor interactor, int levelId, M_Level level) {
            if (interactor.interactEvent == null || interactor.GetComponentInParent<Denizen>(true) != null) return;
            var count = interactor.interactEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                if (interactor.interactEvent.GetPersistentTarget(i) is UT_EventController controller && PlaysDoorEvents(controller))
                    IndexInput(controller, levelId, level, true);
            }
        }

        private static bool PlaysDoorEvents(UT_EventController controller) {
            if (controller.events == null) return false;
            foreach (var container in controller.events) {
                var count = container?.playEvents?.GetPersistentEventCount() ?? 0;
                for (var i = 0; i < count; i++) {
                    if (container!.playEvents.GetPersistentTarget(i) is UT_PlayEvents played && TargetsDoor(played.playEvent, true)) return true;
                }
            }
            return false;
        }

        private static bool IsUnder(UnityEngine.Object target, Transform root) => target switch {
            GameObject gameObject => gameObject.transform.IsChildOf(root),
            Component component => component.transform.IsChildOf(root),
            _ => false
        };

        private static bool OpensDoor(UT_Door door) {
            foreach (var (unityEvent, _) in s_inputEvents) {
                if (unityEvent == null) continue;
                var count = unityEvent.GetPersistentEventCount();
                for (var i = 0; i < count; i++) {
                    if (unityEvent.GetPersistentTarget(i) == door && WKTWorldWiring.IsDoorOpenWiring(unityEvent.GetPersistentMethodName(i))) return true;
                }
            }
            return false;
        }

        private static bool LooksLikeDoor(UnityEngine.Object target) =>
            target is not UT_Door && target.name.IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0;

        private static void WarnUnknownDoor(M_Level level, UnityEngine.Object target, string method) {
            if (!s_warnedLevels.Add(level.name)) return;
            WKT.Instance.Logger.LogInfo($"Level {level.name} drives door-like object {target.name} through {target.GetType().Name}.{method}. " +
                "It is not grouped like gate doors.");
        }

        private static bool IsOnPlayer(UnityEngine.Object target) =>
            target is Component component && component != null && component.GetComponentInParent<ENT_Player>(true) != null;

        private static bool IsScreenSound(UnityEngine.Object target) =>
            target is Component component && component != null && component.TryGetComponent<AudioSource>(out var source) && source.spatialBlend <= 0f;

        private static bool IsComputerKeyboard(UnityEngine.Object target) {
            if (target is not GameObject gameObject || !gameObject.TryGetComponent<CL_Button>(out var button) || button.activeEvent == null) return false;
            var count = button.activeEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                if (button.activeEvent.GetPersistentTarget(i) is OS_Computer_Interface) return true;
            }
            return false;
        }

        private static bool IsDiverRide(Component input) {
            if (input.GetComponentInParent<DEN_HadalDiver>(true) != null) return true;
            var parent = input.transform.parent;
            return parent != null && parent.name == c_diver_root;
        }

        private void ForgetLevel(M_Level level) {
            var levelId = level.gameObject.GetInstanceID();
            m_applied.ForgetLevel(levelId);
            Buttons.ForgetLevel(level);
            m_oneWayDoors.ForgetLevel(level);
            for (var i = m_gates.Count - 1; i >= 0; i--) {
                var gate = m_gates[i];
                if (gate.LevelId != levelId) continue;
                if (gate.Door != null)
                    m_gateDoors.Remove(gate.Door.GetInstanceID());
                if (gate.Animated != null) {
                    if (gate.Animated.Controller != null)
                        m_gateDoors.Remove(gate.Animated.Controller.GetInstanceID());
                    m_animatedDoors.Remove(gate.Key);
                }
                m_grouping.Forget(gate.Key);
                m_gates.RemoveAt(i);
            }
            m_eventScratch.Clear();
            foreach (var reference in m_events.Values) {
                if (reference.LevelId == levelId)
                    m_eventScratch.Add(reference);
            }
            foreach (var reference in m_eventScratch) {
                m_events.Remove(reference.Event);
                m_eventsByKey.Remove((reference.Key, reference.Index));
            }
            m_eventScratch.Clear();
            level.GetComponentsInChildren(true, m_doorScratch);
            foreach (var door in m_doorScratch) {
                if (door == null || !m_doorKeys.Remove(door.GetInstanceID(), out var key)) continue;
                m_doors.Remove(key);
                m_startedDoors.Remove(door.GetInstanceID());
            }
            m_doorScratch.Clear();
        }

        #endregion

        #region Events

        public bool OnInvoke(UnityEventBase unityEvent, Transform? argument) {
            if (IsApplying || !m_events.TryGetValue(unityEvent, out var reference)) return true;
            if (reference.PassStart && !m_network.Session.IsRace && !WKTGatherCheck.AllAbove(WKTGatherCheck.GetPassHeight(reference.Owner))) {
                if (!IsWaitingPass(reference))
                    m_waitingPasses.Add((reference, argument));
                return false;
            }
            if (IsRoomExit(reference, out var room) && !m_network.Session.IsRace && WKTGatherCheck.AnyRemoteInZone(room)) {
                if (!IsWaitingExit(reference))
                    m_waitingExits.Add((reference, argument));
                return false;
            }
            if (reference.LoadPull != WKTLoadPull.None)
                PullForLoading(reference, argument);
            if (!reference.GroupStart || m_network.Session.IsRace) return Dispatch(reference, argument);
            if (IsRecentGroupStart(reference) || Time.unscaledTime - m_lastPulled < c_group_start_cooldown) return false;
            if (reference.Zone != null && m_groupStarts.ContainsKey((reference.Key, reference.Index))) return Dispatch(reference, argument);
            if (!IsGathered(reference, out _, out _)) {
                if (!IsWaiting(reference)) {
                    m_waiting.Add((reference, argument));
                    WKT.Instance.Logger.LogInfo($"{reference.Owner.name} ({reference.FieldName}) waits for everyone {(reference.Zone != null ? "in its room" : "nearby")}.");
                }
                return false;
            }
            return StartGroup(reference, argument);
        }

        private static bool IsGathered(EventRef reference, out int near, out int living) {
            if (reference.Zone == null) return WKTGatherCheck.AllNearLocal(out near, out living);
            return reference.ZoneAbove
                ? WKTGatherCheck.AllAbove(WKTGatherCheck.GetFloor(reference.Zone), out near, out living)
                : WKTGatherCheck.AllInZone(reference.Zone, reference.ZoneBelow, out near, out living);
        }

        private bool StartGroup(EventRef reference, Transform? argument) {
            m_groupStarts[(reference.Key, reference.Index)] = Time.unscaledTime;
            if (reference.PullsGroup && ENT_Player.playerObject is { } local)
                SendGatherPull(local.transform.position, WKTLoadPull.None, string.Empty, reference);
            return Dispatch(reference, argument);
        }

        private void PullForLoading(EventRef reference, Transform? argument) {
            if (m_network.Session.IsRace || ENT_Player.playerObject is not { dead: false } local || !IsFromLocalPlayer(argument) ||
                !m_loadPulls.Add((reference.Key, reference.Index))) return;
            var keptBranch = reference.LoadPull == WKTLoadPull.OtherBranches ? WKTLevelScripting.GetBranchId(reference.Owner) ?? string.Empty : string.Empty;
            WKT.Instance.Logger.LogInfo($"Set off level scripting ({reference.LoadPull}) at {reference.Owner.name}. Bringing over whoever it takes levels from.");
            SendGatherPull(local.transform.position, reference.LoadPull, keptBranch, reference);
        }

        private bool IsRecentGroupStart(EventRef reference) =>
            m_groupStarts.TryGetValue((reference.Key, reference.Index), out var time) && Time.unscaledTime - time < c_group_start_cooldown;

        private void SendGatherPull(Vector3 position, WKTLoadPull pull, string keptBranch, EventRef reference) {
            var writer = m_network.BeginMessage(WKTMessageId.GatherPull);
            WriteGatherPull(writer, WKTWorldOffset.ToWire(position, WKTWorldOffset.Get()), pull, keptBranch, reference.Key, reference.Index);
            if (IsHost)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        private static void WriteGatherPull(NetDataWriter writer, Vector3 wirePosition, WKTLoadPull pull, string keptBranch, ulong key, byte index) {
            WKTWire.Put(writer, wirePosition);
            writer.Put((byte)pull);
            writer.Put(keptBranch);
            writer.Put(key);
            writer.Put(index);
        }

        private void OnGatherPull(WKTPlayer sender, NetDataReader reader) {
            if (!WKTWire.TryGetPosition(reader, out var wirePosition) || !reader.TryGetByte(out var pullValue) || pullValue > (byte)WKTLoadPull.Diver ||
                !reader.TryGetString(out var keptBranch) || !reader.TryGetULong(out var key) || !reader.TryGetByte(out var index)) return;
            var pull = (WKTLoadPull)pullValue;
            if (IsHost) {
                if (sender.IsHost) return;
                var relay = m_network.BeginMessage(WKTMessageId.GatherPull);
                WriteGatherPull(relay, wirePosition, pull, keptBranch, key, index);
                m_network.Broadcast(relay, SendType.Reliable, sender);
            }
            else if (!sender.IsHost) return;
            var center = WKTWorldOffset.FromWire(wirePosition, WKTWorldOffset.Get());
            if (pull != WKTLoadPull.None) {
                m_loadPulls.Add((key, index));
                if (pull == WKTLoadPull.Diver) {
                    WKTDiverExit.EndLocalRide(center);
                    return;
                }
                var loader = WorldLoader.instance;
                var localBranch = loader != null ? loader.GetCurrentBranch()?.id : null;
                if (WKTGatherCheck.IsPulledByLoading(pull, localBranch, keptBranch))
                    WKTGatherCheck.PullLocalFar(center, m_network.Session.LocalSlot);
                return;
            }
            m_lastPulled = Time.unscaledTime;
            WKTGatherCheck.PullLocal(center, m_network.Session.LocalSlot);
        }

        public void OnLocalDiverExit(Vector3 exit) {
            if (m_network.Session.IsRace) return;
            var writer = m_network.BeginMessage(WKTMessageId.GatherPull);
            WriteGatherPull(writer, WKTWorldOffset.ToWire(exit, WKTWorldOffset.Get()), WKTLoadPull.Diver, string.Empty, 0UL, 0);
            if (IsHost)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnLocalBazaarLeft() {
            if (m_network.Session.IsRace) return;
            var writer = m_network.BeginMessage(WKTMessageId.ChamberLeave);
            if (IsHost)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        private void OnChamberLeave(WKTPlayer sender, NetDataReader reader) {
            if (IsHost) {
                if (sender.IsHost) return;
                m_network.Broadcast(m_network.BeginMessage(WKTMessageId.ChamberLeave), SendType.Reliable, sender);
            }
            else if (!sender.IsHost) return;
            WKTBazaar.LeaveHere();
        }

        private void UpdateWaitingStarts() {
            for (var i = m_waiting.Count - 1; i >= 0; i--) {
                var (reference, argument) = m_waiting[i];
                if (reference.Owner == null || ENT_Player.playerObject is not { dead: false } local || IsRecentGroupStart(reference) ||
                    (reference.Zone == null &&
                     (local.transform.position - reference.Owner.transform.position).sqrMagnitude > WKTGatherCheck.LEAVE_RADIUS * WKTGatherCheck.LEAVE_RADIUS)) {
                    m_waiting.RemoveAt(i);
                    continue;
                }
                if (!IsGathered(reference, out var near, out var living)) {
                    if (reference.Zone == null)
                        WKTWaitHud.Report(WKTGatherCheck.WAIT_NEAR, near, living);
                    else if (reference.ZoneAbove ? local.transform.position.y >= WKTGatherCheck.GetFloor(reference.Zone)
                                 : WKTGatherCheck.IsInZone(reference.Zone, local.transform.position, reference.ZoneBelow, WKTGatherCheck.PANEL_MARGIN))
                        WKTWaitHud.Report(WKTGatherCheck.WAIT_IN_ROOM, near, living);
                    continue;
                }
                m_waiting.RemoveAt(i);
                if (!StartGroup(reference, argument)) continue;
                Apply(reference, argument, true);
                Apply(reference, argument, false);
            }
        }

        private void UpdateWaitingPasses() {
            for (var i = m_waitingPasses.Count - 1; i >= 0; i--) {
                var (reference, argument) = m_waitingPasses[i];
                if (reference.Owner == null || ENT_Player.playerObject is not { dead: false } || m_applied.WasApplied(reference.Key, reference.Index)) {
                    m_waitingPasses.RemoveAt(i);
                    continue;
                }
                if (!WKTGatherCheck.AllAbove(WKTGatherCheck.GetPassHeight(reference.Owner))) continue;
                m_waitingPasses.RemoveAt(i);
                if (!Dispatch(reference, argument)) continue;
                Apply(reference, argument, true);
                Apply(reference, argument, false);
            }
        }

        private static bool IsRoomExit(EventRef reference, out BoxCollider room) {
            room = null!;
            return !reference.GroupStart && reference.FieldName == nameof(UT_TriggerZone.onExit) && reference.Masks.HasWorld &&
                   reference.Owner is UT_TriggerZone { runOnce: false } zone && zone.TryGetComponent(out room);
        }

        private void UpdateWaitingExits() {
            for (var i = m_waitingExits.Count - 1; i >= 0; i--) {
                var (reference, argument) = m_waitingExits[i];
                if (!IsRoomExit(reference, out var room) || room == null ||
                    (ENT_Player.playerObject is { dead: false } local && WKTGatherCheck.IsInZone(room, local.transform.position, 0f, 0f))) {
                    m_waitingExits.RemoveAt(i);
                    continue;
                }
                if (WKTGatherCheck.AnyRemoteInZone(room)) continue;
                m_waitingExits.RemoveAt(i);
                if (!Dispatch(reference, argument)) continue;
                Apply(reference, argument, true);
                Apply(reference, argument, false);
            }
        }

        private void DropWaitingExit(EventRef reference) {
            for (var i = m_waitingExits.Count - 1; i >= 0; i--) {
                if (m_waitingExits[i].Reference == reference)
                    m_waitingExits.RemoveAt(i);
            }
        }

        private bool IsWaitingExit(EventRef reference) {
            foreach (var (waiting, _) in m_waitingExits) {
                if (waiting == reference) return true;
            }
            return false;
        }

        private bool IsWaitingPass(EventRef reference) {
            foreach (var (waiting, _) in m_waitingPasses) {
                if (waiting == reference) return true;
            }
            return false;
        }

        private bool IsWaiting(EventRef reference) {
            foreach (var (waiting, _) in m_waiting) {
                if (waiting == reference) return true;
            }
            return false;
        }

        private bool Dispatch(EventRef reference, Transform? argument) {
            var masks = reference.Masks;
            if (!masks.HasWorld && !masks.HasSkipped) return true;
            if (IsHost) return OnHostInvoke(reference, argument);
            if (reference.Autonomous) return false;
            if (masks.HasLocal)
                Apply(reference, argument, false);
            if (masks.HasWorld && IsFromLocalPlayer(argument)) {
                var writer = m_network.BeginMessage(WKTMessageId.EventRelay);
                writer.Put(reference.Key);
                writer.Put(reference.Index);
                m_network.SendToHost(writer, SendType.Reliable);
            }
            return false;
        }

        private bool OnHostInvoke(EventRef reference, Transform? argument) {
            var masks = reference.Masks;
            var runWorld = masks.HasWorld;
            if (runWorld && m_network.LocalPlayer is { } local && WKTWorldSync.Instance?.Hazards.AllowsHandholdEvent(reference.Owner, local.Id) == false)
                runWorld = false;
            if (runWorld) {
                var once = IsOnce(reference);
                if (once && m_applied.WasApplied(reference.Key, reference.Index))
                    runWorld = false;
                else {
                    m_applied.Record(reference.Key, reference.Index, reference.LevelId, once);
                    BroadcastApplied(reference);
                }
            }
            if (runWorld && !masks.HasSkipped) return true;
            if (runWorld)
                Apply(reference, argument, true);
            if (masks.HasLocal)
                Apply(reference, argument, false);
            return false;
        }

        public void OnTimerPlay(UT_Timer timer, bool reset) {
            if (IsHost || IsApplying || !FiresForWorld(timer) || !WKTContentSeeding.TryGetKey(timer, out var key) ||
                timer.GetComponentInParent<M_Level>(true) is not { } level || !WKTContentSeeding.TryGetLevelKey(level, out var levelKey)) return;
            var writer = m_network.BeginMessage(WKTMessageId.TimerPlay);
            writer.Put(levelKey);
            writer.Put(key);
            writer.Put(reset);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        private bool FiresForWorld(UT_Timer timer) {
            if (timer.endEvent != null && m_events.TryGetValue(timer.endEvent, out var reference) && reference.Masks.HasWorld) return true;
            foreach (var intermediate in timer.otherEvents) {
                if (intermediate?.timeEvent != null && m_events.TryGetValue(intermediate.timeEvent, out reference) && reference.Masks.HasWorld) return true;
            }
            return false;
        }

        private void OnTimerPlayMessage(WKTPlayer sender, NetDataReader reader) {
            if (IsHost && !sender.IsHost && reader.TryGetULong(out var levelKey) && reader.TryGetULong(out var key) && reader.TryGetBool(out var reset) &&
                WKTContentSeeding.TryFind(levelKey, key, m_timerScratch, out var timer))
                timer!.Play(reset);
        }

        private static bool IsFromLocalPlayer(Transform? argument) {
            if (argument is not { } transform) return true;
            if (transform.GetComponentInParent<ENT_Player>(true) != null) return true;
            return transform.TryGetComponent<ObjectTagger>(out var tagger) && tagger.HasTag("PlayerHand");
        }

        private void OnEventRelay(WKTPlayer sender, NetDataReader reader) {
            if (!IsHost || sender.IsHost || !reader.TryGetULong(out var key) || !reader.TryGetByte(out var index)) return;
            if (!m_eventsByKey.TryGetValue((key, index), out var reference) || !reference.Masks.HasWorld || (reference.Owner == null && !reference.Pickup)) return;
            if (IsStaleStagePress(reference)) return;
            if (WKTWorldSync.Instance?.Hazards.AllowsHandholdEvent(reference.Owner, sender.Id) == false) return;
            if (LockingLever(reference) is { locked: true }) return;
            if (reference.Owner is UT_InsertableItem { active: false }) return;
            if (reference.GroupStart) {
                if (IsRecentGroupStart(reference)) return;
                m_groupStarts[(reference.Key, reference.Index)] = Time.unscaledTime;
            }
            if (!m_applied.Record(reference.Key, reference.Index, reference.LevelId, IsOnce(reference))) return;
            DropWaitingExit(reference);
            Apply(reference, reference.Owner != null ? reference.Owner.transform : null, true);
            LockingLever(reference)?.SetLocked(true);
            BroadcastApplied(reference);
        }

        private static bool IsStaleStagePress(EventRef reference) {
            if (reference.Owner is not (CL_Button { active: false } or CL_HoldButton { active: false })) return false;
            var unityEvent = reference.Event;
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                if (unityEvent.GetPersistentTarget(i) is Sequence_Core_Eraser &&
                    unityEvent.GetPersistentMethodName(i) == nameof(Sequence_Core_Eraser.Progress)) return true;
            }
            return false;
        }

        private static CL_HoldLever? LockingLever(EventRef reference) {
            if (reference.Owner is not CL_HoldLever { snapPoints: { } snaps } lever) return null;
            foreach (var snap in snaps) {
                if (snap is { lockOnEnter: true } && ReferenceEquals(snap.onEntered, reference.Event)) return lever;
            }
            return null;
        }

        private void BroadcastApplied(EventRef reference) {
            var writer = m_network.BeginMessage(WKTMessageId.EventApplied);
            writer.Put(reference.Key);
            writer.Put(reference.Index);
            m_network.Broadcast(writer, SendType.Reliable);
        }

        private void OnEventApplied(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost || !reader.TryGetULong(out var key) || !reader.TryGetByte(out var index)) return;
            if (!m_eventsByKey.TryGetValue((key, index), out var reference)) {
                m_pendingApplied.Add((key, index));
                return;
            }
            ApplyFromHost(reference);
        }

        private void ApplyFromHost(EventRef reference) {
            if ((reference.Owner == null && !reference.Pickup) || !m_applied.Record(reference.Key, reference.Index, reference.LevelId, IsOnce(reference))) return;
            if (reference.GroupStart)
                m_groupStarts[(reference.Key, reference.Index)] = Time.unscaledTime;
            DropWaitingExit(reference);
            Apply(reference, reference.Owner != null ? reference.Owner.transform : null, true);
            LockingLever(reference)?.SetLocked(true);
            if (reference.Autonomous && reference.Masks.HasLocal)
                Apply(reference, reference.Owner.transform, false);
        }

        private void ApplyPendingEvents() {
            var loader = WorldLoader.instance;
            var loading = loader != null && WKTHostStreaming.IsLoading(loader);
            for (var i = m_pendingApplied.Count - 1; i >= 0; i--) {
                if (!m_eventsByKey.TryGetValue(m_pendingApplied[i], out var reference) || (loading && reference.Loads)) continue;
                m_pendingApplied.RemoveAt(i);
                ApplyFromHost(reference);
            }
        }

        private static void Apply(EventRef reference, Transform? argument, bool world) {
            IsApplying = true;
            try {
                WKTUnityEventFields.InvokeFiltered(reference.Event, argument, reference.Masks, world);
            }
            catch (Exception e) {
                WKT.Instance.Logger.LogError($"Event {reference.FieldName} of {(reference.Owner != null ? reference.Owner.name : reference.Key.ToString())} threw: {e}");
            }
            finally {
                IsApplying = false;
            }
        }

        private static bool IsOnce(EventRef reference) {
            if (reference.DrivesGoo || reference.Pickup || reference.PassStart) return true;
            var owner = reference.Owner;
            if (owner == null) return false;
            var runOnce = GetOnceFields(owner.GetType()).RunOnce;
            return runOnce != null && runOnce(owner);
        }

        private static OnceFields GetOnceFields(Type type) {
            if (s_onceFields.TryGetValue(type, out var fields)) return fields;
            fields = new OnceFields(FieldRef(type, "runOnce"));
            s_onceFields[type] = fields;
            return fields;
        }

        private static AccessTools.FieldRef<object, bool>? FieldRef(Type type, string name) {
            var field = AccessTools.Field(type, name);
            return field != null && field.FieldType == typeof(bool) ? AccessTools.FieldRefAccess<object, bool>(field) : null;
        }

        #endregion

        #region Doors

        public bool AllowDoorChange(UT_Door door) {
            if (DoorStartDepth > 0 || IsDriving || door.GetComponentInParent<M_Chamber>(true) != null) return true;
            return IsHost && !m_gateDoors.Contains(door.GetInstanceID());
        }

        public void OnDoorStarted(UT_Door door) {
            m_startedDoors.Add(door.GetInstanceID());
            if (!m_doorKeys.TryGetValue(door.GetInstanceID(), out var key)) return;
            if (IsHost) {
                m_doorStates[key] = door.IsOpen() ? WKTGateState.Open : WKTGateState.Closed;
                return;
            }
            if (m_doorStates.TryGetValue(key, out var state))
                SetDoor(door, state == WKTGateState.Open);
        }

        public void OnHostDoorChanged(UT_Door door) {
            if (!IsHost || m_gateDoors.Contains(door.GetInstanceID()) || !m_doorKeys.TryGetValue(door.GetInstanceID(), out var key)) return;
            SendDoorState(key, door.IsOpen() ? WKTGateState.Open : WKTGateState.Closed);
        }

        private void SendDoorState(ulong key, WKTGateState state) {
            if (m_doorStates.TryGetValue(key, out var known) && known == state) return;
            m_doorStates[key] = state;
            var writer = m_network.BeginMessage(WKTMessageId.DoorState);
            writer.Put(key);
            writer.Put((byte)state);
            m_network.Broadcast(writer, SendType.Reliable);
        }

        private void OnDoorState(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost || !reader.TryGetULong(out var key) || !reader.TryGetByte(out var value) || value > (byte)WKTGateState.Closed) return;
            var state = (WKTGateState)value;
            m_doorStates[key] = state;
            if (m_doors.TryGetValue(key, out var door) && door != null && m_startedDoors.Contains(door.GetInstanceID()))
                SetDoor(door, state == WKTGateState.Open);
            else if (m_animatedDoors.TryGetValue(key, out var animated))
                SetAnimatedDoor(animated, state);
        }

        private void HandlePlayerConnected(WKTPlayer player) {
            if (!IsHost || player.IsHost) return;
            foreach (var pair in m_doorStates) {
                var writer = m_network.BeginMessage(WKTMessageId.DoorState);
                writer.Put(pair.Key);
                writer.Put((byte)pair.Value);
                m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
            foreach (var entry in m_applied.Entries) {
                var writer = m_network.BeginMessage(WKTMessageId.EventApplied);
                writer.Put(entry.Key);
                writer.Put(entry.Index);
                m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
            Buttons.SendAll(player);
        }

        private static void SetDoor(UT_Door door, bool open) {
            if (door.IsOpen() == open) return;
            IsDriving = true;
            try {
                if (open)
                    door.Open();
                else
                    door.Close();
            }
            finally {
                IsDriving = false;
            }
        }

        private static void SetAnimatedDoor(AnimatedDoor door, WKTGateState state) {
            if (state == WKTGateState.Open && door.State != WKTGateState.Open)
                door.PlayMoveSound();
            door.State = state;
            door.Apply();
        }

        private void ReconcileAnimatedDoors() {
            if (m_animatedDoors.Count == 0) return;
            m_keyScratch.Clear();
            foreach (var pair in m_animatedDoors) {
                if (pair.Value.Controller == null)
                    m_keyScratch.Add(pair.Key);
                else
                    pair.Value.Apply();
            }
            foreach (var key in m_keyScratch)
                m_animatedDoors.Remove(key);
            m_keyScratch.Clear();
        }

        #endregion

        #region Grouping

        private void UpdateGrouping() {
            var now = Time.unscaledTime;
            var deltaTime = m_lastGrouping < 0f ? 0f : Mathf.Min(now - m_lastGrouping, 1f);
            m_lastGrouping = now;
            for (var i = m_gates.Count - 1; i >= 0; i--) {
                if (m_gates[i].IsAlive) continue;
                m_grouping.Forget(m_gates[i].Key);
                m_gates.RemoveAt(i);
            }
            if (m_gates.Count == 0 || !CollectPlayers(out var capsule)) return;
            m_groupGates.Clear();
            foreach (var gate in m_gates) {
                var zone = gate.Zone;
                var zoneMin = zone - gate.ZoneExtents;
                var zoneMax = zone + gate.ZoneExtents;
                var levelRoom = WKTLevelAccess.GetLevelRoom(gate.Level);
                var room = GetGateRoom(gate, levelRoom);
                var doorway = gate.Doorway;
                m_groupGates.Add(new WKTGroupGate(gate.Key, zoneMin - capsule.Below, zoneMax + capsule.Above, doorway - gate.DoorwayExtents,
                    doorway + gate.DoorwayExtents, room, gate.IsOpen, levelRoom));
            }
            m_grouping.Evaluate(m_groupGates, m_groupPlayers, deltaTime, m_open, m_passed);
            for (var i = 0; i < m_gates.Count; i++) {
                var gate = m_gates[i];
                var room = m_groupGates[i].Room;
                var state = m_open[i] ? WKTGateState.Open : WKTGateState.Closed;
                if (gate.Animated != null) {
                    if (state == gate.Animated.State) continue;
                    LogGateChange(gate.Key, gate.Animated.Controller, state, room);
                    SetAnimatedDoor(gate.Animated, state);
                    SendDoorState(gate.Key, state);
                    continue;
                }
                if (!m_startedDoors.Contains(gate.Door!.GetInstanceID())) continue;
                if (m_open[i] != m_groupGates[i].Current) {
                    LogGateChange(gate.Key, gate.Door, state, room);
                    SetDoor(gate.Door, m_open[i]);
                }
                SendDoorState(gate.Key, state);
            }
        }

        private static int GetGateRoom(in Gate gate, int levelRoom) {
            var zone = gate.Zone;
            var probe = new Vector3(zone.x, zone.y - gate.ZoneExtents.y + c_room_probe_height, zone.z);
            return WKTDoorGrouping.GetGateRoom(WKTLevelAccess.GetRouteRoom(probe), levelRoom);
        }

        private void LogGateChange(ulong key, Component door, WKTGateState state, int room) {
            var players = string.Empty;
            foreach (var player in m_groupPlayers) {
                if (player.Alive)
                    players += $" {player.Id} ({(m_grouping.IsThrough(key, player.Id) ? "through" : "not through")}, room {player.Room}, at {player.Position:F1})";
            }
            WKT.Instance.Logger.LogInfo($"Gate {door.name} (room {room}): {state}. Living:{(players.Length > 0 ? players : " none")}.");
        }

        private bool CollectPlayers(out CapsuleReach capsule) {
            capsule = default;
            m_groupPlayers.Clear();
            var local = ENT_Player.playerObject;
            var localPlayer = m_network.LocalPlayer;
            if (local == null || localPlayer == null) return false;
            capsule = CapsuleReach.Of(local.cCon);
            AddPlayer(localPlayer.Id, local.transform.position, local.dead, WKTPlayerRooms.GetLocalRoom());
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                var id = WKTPlayerPositions.GetRemoteId(i);
                AddPlayer(id, WKTPlayerPositions.GetRemotePosition(i), WKTPlayerPositions.IsRemoteDead(i), WKTPlayerRooms.Get(id));
            }
            return true;
        }

        private void AddPlayer(byte id, Vector3 position, bool dead, ulong reportedLevel) {
            var alive = !dead && !WKTPlayerDeaths.IsDead(id);
            var reported = reportedLevel != WKTPlayerRooms.UNKNOWN && reportedLevel != WKTPlayerRooms.CHAMBER &&
                WKTContentSeeding.TryGetLevel(reportedLevel, out var level) ? WKTLevelAccess.GetLevelRoom(level) : -1;
            var room = WKTDoorGrouping.RememberRoom(reported >= 0 ? reported : WKTLevelAccess.GetRouteRoom(position), ref m_lastRooms[id]);
            m_groupPlayers.Add(new WKTGroupPlayer(id, position, room, alive));
        }

        #endregion

        private sealed class EventRef {
            public readonly ulong Key;
            public readonly byte Index;
            public readonly UnityEventBase Event;
            public readonly MonoBehaviour Owner;
            public readonly WKTListenerMasks Masks;
            public readonly string FieldName;
            public readonly int LevelId;
            public readonly bool Autonomous;
            public readonly bool GroupStart;
            public readonly bool PullsGroup;
            public readonly BoxCollider? Zone;
            public readonly float ZoneBelow;
            public readonly bool ZoneAbove;
            public readonly bool DrivesGoo;
            public readonly bool Loads;
            public readonly WKTLoadPull LoadPull;
            public readonly bool PassStart;
            public readonly bool Pickup;

            public EventRef(ulong key, byte index, UnityEventBase unityEvent, MonoBehaviour owner, WKTListenerMasks masks, string fieldName, int levelId,
                            bool groupStart = false, bool pullsGroup = false, bool drivesGoo = false, BoxCollider? zone = null, float zoneBelow = 0f,
                            bool loads = false, WKTLoadPull loadPull = WKTLoadPull.None, bool passStart = false, bool zoneAbove = false) {
                GroupStart = groupStart;
                PassStart = passStart;
                Loads = loads;
                LoadPull = loadPull;
                Zone = zone;
                ZoneBelow = zoneBelow;
                ZoneAbove = zoneAbove;
                PullsGroup = pullsGroup;
                DrivesGoo = drivesGoo;
                Key = key;
                Index = index;
                Event = unityEvent;
                Owner = owner;
                Masks = masks;
                FieldName = fieldName;
                LevelId = levelId;
                Autonomous = owner is UT_Timer or UT_RandomTimer;
                Pickup = owner is Item_Object;
            }
        }

        private sealed class OnceFields {
            public readonly AccessTools.FieldRef<object, bool>? RunOnce;

            public OnceFields(AccessTools.FieldRef<object, bool>? runOnce) => RunOnce = runOnce;
        }

        private sealed class AnimatedDoor {
            public readonly UT_SimpleAnimatorController Controller;
            private readonly Animator m_animator;
            private readonly int m_parameter;
            private readonly bool m_closedValue;
            private readonly AudioSource? m_sound;
            public WKTGateState State;

            public bool IsOpen => State == WKTGateState.Open;

            public AnimatedDoor(UT_SimpleAnimatorController controller, Animator animator, int parameter, bool closedValue) {
                Controller = controller;
                m_animator = animator;
                m_parameter = parameter;
                m_closedValue = closedValue;
                m_sound = controller.GetComponent<AudioSource>();
            }

            public void PlayMoveSound() {
                if (m_sound == null || m_sound.clip == null || !m_sound.isActiveAndEnabled) return;
                var listener = Camera.main;
                if (listener == null || (listener.transform.position - m_sound.transform.position).sqrMagnitude > OPEN_SOUND_RANGE * OPEN_SOUND_RANGE) return;
                m_sound.Play();
            }

            public void Apply() {
                if (m_animator == null || !m_animator.isActiveAndEnabled || m_animator.runtimeAnimatorController == null) return;
                var value = IsOpen ? !m_closedValue : m_closedValue;
                if (m_animator.GetBool(m_parameter) != value)
                    m_animator.SetBool(m_parameter, value);
            }
        }

        private readonly struct Gate {
            public readonly ulong Key;
            public readonly M_Level Level;
            private readonly Transform m_level;
            private readonly Vector3 m_localZone;
            private readonly Vector3 m_localDoorway;
            public readonly Vector3 ZoneExtents;
            public readonly Vector3 DoorwayExtents;
            public readonly int LevelId;
            public readonly UT_Door? Door;
            public readonly AnimatedDoor? Animated;

            public Vector3 Zone => m_level.TransformPoint(m_localZone);
            public Vector3 Doorway => m_level.TransformPoint(m_localDoorway);
            public bool IsAlive => m_level != null && (Door != null || (Animated != null && Animated.Controller != null));
            public bool IsOpen => Door != null ? Door.IsOpen() : Animated!.IsOpen;

            public Gate(ulong key, M_Level level, Vector3 localZone, Vector3 zoneExtents, Vector3 localDoorway, Vector3 doorwayExtents, int levelId,
                        UT_Door? door, AnimatedDoor? animated) {
                Key = key;
                Level = level;
                m_level = level.transform;
                m_localZone = localZone;
                ZoneExtents = zoneExtents;
                m_localDoorway = localDoorway;
                DoorwayExtents = doorwayExtents;
                LevelId = levelId;
                Door = door;
                Animated = animated;
            }
        }

        private readonly struct CapsuleReach {
            public readonly Vector3 Below;
            public readonly Vector3 Above;

            private CapsuleReach(Vector3 below, Vector3 above) {
                Below = below;
                Above = above;
            }

            public static CapsuleReach Of(CharacterController? controller) {
                if (controller == null) return default;
                var half = controller.height * 0.5f;
                var center = controller.center.y;
                var radius = controller.radius;
                return new CapsuleReach(new Vector3(radius, center + half, radius), new Vector3(radius, half - center, radius));
            }
        }
    }
}
