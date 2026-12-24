using System;
using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    internal sealed class WKTWorldSync : MonoBehaviour, IWKTPuppetActions<WKTNetIdentity> {
        public const double SPAWN_GRACE = 0.75;
        public const double DEAD_DESPAWN_GRACE = 5.0;
        private const SendType c_state_send_type = SendType.Unreliable | SendType.NoNagle;
        private const string c_runtime_salt = "WKT.RuntimeObject";
        private const string c_drop_salt = "WKT.Drop";
        private const string c_leave_salt = "WKT.Leave";
        private const float c_pickup_range = 12f;
        private const string c_hammer_tag = "hammer";
        private const float c_state_blend = 0.1f;
        private const ulong c_runtime_bit = WKTNestedKeys.RUNTIME_BIT;
        private static readonly HashSet<int> s_puppetEntities = new();
        private static readonly WKTSpawnScope<Object> s_localSpawns = new();
        private static readonly List<Object> s_localSpawnScratch = new();
        private static readonly HashSet<string> s_unclaimableSpawns = new();
        private static readonly HashSet<string> s_missingPrefabs = new();
        private static readonly Dictionary<string, GameObject> s_loadedPrefabs = new();
        private static readonly Dictionary<string, GameObject> s_spawnerAssets = new();
        private static readonly AccessTools.FieldRef<List<CL_AssetManager.WKDatabaseHolder>?> s_assetDatabases =
            AccessTools.StaticFieldRefAccess<List<CL_AssetManager.WKDatabaseHolder>?>(AccessTools.Field(typeof(CL_AssetManager), "databases"));
        private static readonly List<CL_Handhold> s_handholdScratch = new();
        private static readonly List<UT_SeamlessTeleporter> s_teleporterScratch = new();
        private readonly Dictionary<ushort, WKTNetIdentity> m_byHandle = new(256);
        private readonly UShortIdPool m_handles = new();
        private readonly WKTEntityStateSender m_sender = new();
        private readonly WKTSendClock m_sendClock = new();
        private readonly Dictionary<ushort, WKTEntitySnapshotBuffer> m_buffers = new(256);
        private readonly List<WKTNetIdentity> m_hideQueue = new();
        private readonly WKTEntityBind m_bind = new();
        private readonly float[] m_animatorValues = new float[WKTEntityState.MAX_ANIMATOR_VALUES];
        private readonly int[] m_animatorStates = new int[WKTEntityState.MAX_ANIMATOR_LAYERS];
        private readonly List<ushort> m_handleScratch = new();
        private readonly List<(Transform Puppet, Transform Platform, Vector3 Local)> m_riders = new();
        private readonly WKTPlatforms m_platforms = new();
        private WKTPlatformZones m_platformZones = null!;
        private readonly WKTItemClaims<Item> m_claims = new();
        private readonly List<PendingDrop> m_pendingDrops = new();
        private readonly WKTDropRequest m_dropRequest = new();
        private readonly WKTDropSettler m_dropSettler = new();
        private uint m_dropCount;
        private uint m_leaveDropCount;
        private WKTNetwork m_network = null!;
        private WKTPuppetBinder<WKTNetIdentity> m_binder = null!;
        private Action<M_Level, ulong> m_onLevelKeyed = null!;
        private Action<M_Level> m_onLevelForgetting = null!;
        private Func<NetDataWriter> m_beginStatePacket = null!;
        private Action<NetDataWriter> m_sendStatePacket = null!;
        private Action<WKTPlayer> m_onPlayerConnected = null!;
        private Action<WKTPlayer> m_onPlayerDisconnected = null!;
        private Action m_onHostChanged = null!;
        private WKTPlayer? m_stateTarget;
        private byte m_forwardDealer = WKTEntityAuthority.NOBODY;
        private bool m_forwardByPlayer;
        private byte m_claimedKiller = WKTDamageCause.NOBODY;
        private ulong m_runtimeCount;
        private int m_inventoryLayer;
        private ulong m_spawningKey;
        private bool m_registering;
        private bool m_suppressRegistration;

        public static WKTWorldSync? Instance { get; private set; }
        public static bool AllowHostKill { get; private set; }
        public static bool IsStowing { get; set; }
        public static int LocalSpawnDepth { get; set; }
        public bool IsHost => m_network.Mode == NetworkMode.Host;
        public WKTAuthoritySync Authority { get; private set; } = null!;
        public WKTSharedHolds SharedHolds { get; private set; } = null!;
        public Dictionary<ushort, WKTNetIdentity>.ValueCollection HostIdentities => m_byHandle.Values;
        public WKTTongueSync Tongues { get; private set; } = null!;
        public WKTEnemyHits EnemyHits { get; private set; } = null!;
        public WKTPlayerShots PlayerShots { get; private set; } = null!;
        public WKTPitonSync Pitons { get; private set; } = null!;
        public WKTReturnRebarSync ReturnRebars { get; private set; } = null!;
        public WKTRopeSync Ropes { get; private set; } = null!;
        public WKTPlacedRopeSync PlacedRopes { get; private set; } = null!;
        public WKTHandholdSync Handholds { get; private set; } = null!;
        public WKTEntitySounds Sounds { get; private set; } = null!;
        public WKTEntityEvents Events { get; private set; } = null!;
        public WKTPuppetPresentation Presentation { get; private set; } = null!;
        public WKTSharedClock Clock { get; private set; } = null!;
        public WKTEntityForces Forces { get; private set; } = null!;
        public WKTTouchKills TouchKills { get; private set; } = null!;
        public WKTViewerCreatures Viewers { get; private set; } = null!;
        public WKTMotherWrath MotherWrath { get; private set; } = null!;
        public WKTGantryFights GantryFights { get; private set; } = null!;
        public WKTPlayerPerks Perks { get; private set; } = null!;
        public WKTPlayerInventories Inventories { get; private set; } = null!;
        public WKTEnemyShots EnemyShots { get; private set; } = null!;
        public WKTRecyclers Recyclers { get; private set; } = null!;
        public WKTRhoAltars RhoAltars { get; private set; } = null!;
        public WKTHazardSync Hazards { get; private set; } = null!;
        public WKTDeathwalls Deathwalls { get; private set; } = null!;
        public WKTLadderSecret Ladder { get; private set; } = null!;
        public WKTEventSpawns EventSpawns { get; private set; } = null!;

        public static bool IsPuppet(GameEntity entity) => s_puppetEntities.Count != 0 && s_puppetEntities.Contains(entity.GetInstanceID());

        [UsedImplicitly]
        private void Awake() {
            m_network = WKT.Instance.Network;
            if (!m_network.Session.IsSyncedWorld) {
                enabled = false;
                return;
            }
            Instance = this;
            m_inventoryLayer = LayerMask.NameToLayer("Inventory");
            m_binder = new WKTPuppetBinder<WKTNetIdentity>(this, SPAWN_GRACE) { DeadDespawnGrace = DEAD_DESPAWN_GRACE };
            Tongues = new WKTTongueSync(this, m_network);
            EnemyHits = new WKTEnemyHits(this, m_network);
            PlayerShots = new WKTPlayerShots(this, m_network);
            Pitons = new WKTPitonSync(this, m_network);
            ReturnRebars = new WKTReturnRebarSync(this, m_network);
            Authority = new WKTAuthoritySync(this, m_network);
            SharedHolds = new WKTSharedHolds(this, m_network);
            Ropes = new WKTRopeSync(this, m_network);
            PlacedRopes = new WKTPlacedRopeSync(this, m_network);
            Handholds = new WKTHandholdSync(this, m_network);
            Sounds = new WKTEntitySounds(this, m_network);
            Events = new WKTEntityEvents(this, m_network);
            Presentation = new WKTPuppetPresentation(this, m_network);
            Clock = new WKTSharedClock(this, m_network);
            Forces = new WKTEntityForces(this, m_network);
            TouchKills = new WKTTouchKills(this, m_network);
            Viewers = new WKTViewerCreatures(this, m_network);
            MotherWrath = new WKTMotherWrath(this, m_network);
            GantryFights = new WKTGantryFights(this, m_network);
            Perks = new WKTPlayerPerks(this, m_network);
            Inventories = new WKTPlayerInventories(this, m_network);
            EnemyShots = new WKTEnemyShots(this, m_network);
            Recyclers = new WKTRecyclers(this, m_network);
            RhoAltars = new WKTRhoAltars(this);
            Hazards = new WKTHazardSync(this, m_network);
            Deathwalls = new WKTDeathwalls(this, m_network);
            Ladder = new WKTLadderSecret(this, m_network);
            EventSpawns = new WKTEventSpawns(this, m_network);
            m_platformZones = new WKTPlatformZones(m_platforms);
            m_onLevelKeyed = (level, levelKey) => {
                m_platformZones.IndexLevel(level);
                Pitons.OnLevelKeyed(levelKey);
                ReturnRebars.OnLevelKeyed(levelKey);
                PlacedRopes.OnLevelKeyed(levelKey);
                Handholds.IndexLevel(level, levelKey);
                Hazards.OnLevelKeyed(level);
                Ladder.OnLevelKeyed(level, levelKey);
            };
            m_onLevelForgetting = level => {
                if (!WKTContentSeeding.TryGetLevelKey(level, out var levelKey)) return;
                Pitons.OnLevelForgetting(levelKey);
                ReturnRebars.OnLevelForgetting(levelKey);
                PlacedRopes.OnLevelForgetting(levelKey);
                Handholds.OnLevelForgetting(levelKey);
            };
            WKTContentSeeding.LevelKeyed += m_onLevelKeyed;
            WKTContentSeeding.LevelForgetting += m_onLevelForgetting;
            m_beginStatePacket = () => m_network.BeginMessage(WKTMessageId.EntityStates);
            m_sendStatePacket = writer => m_network.SendToPlayer(m_stateTarget!, writer, c_state_send_type);
            var messages = m_network.Messages;
            messages.Register(WKTMessageId.EntityBind, OnEntityBind);
            messages.Register(WKTMessageId.EntityDespawn, OnEntityDespawn);
            messages.Register(WKTMessageId.EntityActivation, OnEntityActivation);
            messages.Register(WKTMessageId.EntityKill, OnEntityKill);
            messages.Register(WKTMessageId.EntityGib, OnEntityGib);
            messages.Register(WKTMessageId.DamageRequest, OnDamageRequest);
            messages.Register(WKTMessageId.EntityStates, OnEntityStates);
            messages.Register(WKTMessageId.SeamlessTeleport, OnSeamlessTeleport);
            messages.Register(WKTMessageId.EventSpawn, EventSpawns.OnMessage);
            messages.Register(WKTMessageId.PickupRequest, OnPickupRequest);
            messages.Register(WKTMessageId.PickupResult, OnPickupResult);
            messages.Register(WKTMessageId.DropRequest, OnDropRequest);
            messages.Register(WKTMessageId.EntityGrab, Authority.OnEntityGrab);
            messages.Register(WKTMessageId.EntityAuthority, Authority.OnEntityAuthority);
            messages.Register(WKTMessageId.OwnerStates, Authority.OnOwnerStates);
            messages.Register(WKTMessageId.EntityRelease, Authority.OnEntityRelease);
            messages.Register(WKTMessageId.PropUnstuck, Authority.OnPropUnstuck);
            messages.Register(WKTMessageId.RiderInput, SharedHolds.OnRiderInput);
            messages.Register(WKTMessageId.RiderBuck, SharedHolds.OnRiderBuck);
            messages.Register(WKTMessageId.FlierBucked, SharedHolds.OnFlierBucked);
            messages.Register(WKTMessageId.PlayerEffect, OnPlayerEffect);
            messages.Register(WKTMessageId.ProjectileFired, EnemyShots.OnFired);
            messages.Register(WKTMessageId.ProjectileReleased, EnemyShots.OnReleased);
            messages.Register(WKTMessageId.ProjectileStuck, EnemyShots.OnStuck);
            messages.Register(WKTMessageId.ProjectileGone, EnemyShots.OnGone);
            messages.Register(WKTMessageId.HazardCall, Hazards.OnHazardCall);
            messages.Register(WKTMessageId.DeathwallStates, Deathwalls.OnStates);
            messages.Register(WKTMessageId.VentOpened, Ladder.OnVentOpened);
            messages.Register(WKTMessageId.LadderNightmare, Ladder.OnNightmareAttack);
            messages.Register(WKTMessageId.ItemConsume, OnItemConsume);
            messages.Register(WKTMessageId.ItemPaid, OnItemPaid);
            messages.Register(WKTMessageId.TongueState, Tongues.OnTongueEvent);
            messages.Register(WKTMessageId.PlayerHit, OnPlayerHit);
            messages.Register(WKTMessageId.AttackPerformed, EnemyHits.OnAttackEvent);
            messages.Register(WKTMessageId.PlayerShot, PlayerShots.OnShot);
            messages.Register(WKTMessageId.PitonPlaced, Pitons.OnPlaced);
            messages.Register(WKTMessageId.PitonChange, Pitons.OnChange);
            messages.Register(WKTMessageId.ReturnRebarThrown, ReturnRebars.OnThrown);
            messages.Register(WKTMessageId.ReturnRebarEvent, ReturnRebars.OnEvent);
            messages.Register(WKTMessageId.RopeStates, Ropes.OnRopeStates);
            messages.Register(WKTMessageId.RopeHold, Ropes.OnRopeHold);
            messages.Register(WKTMessageId.RopeAuthority, Ropes.OnRopeAuthority);
            messages.Register(WKTMessageId.RopeForce, Ropes.OnRopeForce);
            messages.Register(WKTMessageId.RopePlaced, PlacedRopes.OnPlaced);
            messages.Register(WKTMessageId.HandholdSound, Handholds.OnSound);
            messages.Register(WKTMessageId.HandholdEvent, Handholds.OnEvent);
            messages.Register(WKTMessageId.HandholdHoldTime, Handholds.OnHoldTime);
            messages.Register(WKTMessageId.EntitySound, Sounds.OnSound);
            messages.Register(WKTMessageId.BuddyLine, Sounds.OnBuddyLine);
            messages.Register(WKTMessageId.EntityUnityEvent, Events.OnEvent);
            messages.Register(WKTMessageId.EntityPresentation, Presentation.OnPresentation);
            messages.Register(WKTMessageId.ClockSync, Clock.OnClockSync);
            messages.Register(WKTMessageId.EntityForce, Forces.OnForce);
            messages.Register(WKTMessageId.RemainsSeen, Viewers.OnRemainsSeen);
            messages.Register(WKTMessageId.TeethLightFear, Viewers.OnTeethLightFear);
            messages.Register(WKTMessageId.MotherEnrage, MotherWrath.OnEnrage);
            messages.Register(WKTMessageId.MotherLine, MotherWrath.OnLine);
            messages.Register(WKTMessageId.MotherGlare, MotherWrath.OnGlare);
            messages.Register(WKTMessageId.GantryReach, GantryFights.OnReach);
            messages.Register(WKTMessageId.GantryDrones, GantryFights.OnDrones);
            messages.Register(WKTMessageId.GantryShock, GantryFights.OnShock);
            messages.Register(WKTMessageId.VentThingShakenOff, OnVentThingShakenOff);
            messages.Register(WKTMessageId.EntityInteraction, Events.OnInteraction);
            messages.Register(WKTMessageId.PlayerPerks, Perks.OnPerks);
            messages.Register(WKTMessageId.PlayerMassBuffs, Perks.OnMassBuffs);
            messages.Register(WKTMessageId.PlayerInventory, Inventories.OnInventory);
            m_onPlayerDisconnected = HandlePlayerDisconnected;
            m_network.OnPlayerDisconnected += m_onPlayerDisconnected;
            m_onPlayerConnected = HandlePlayerConnected;
            m_network.OnPlayerConnected += m_onPlayerConnected;
            m_onHostChanged = OnHostChanged;
            m_network.OnHostChanged += m_onHostChanged;
            Ropes.RegisterExisting();
            Handholds.IndexExisting();
            WKT.Instance.Logger.LogInfo($"World sync started as {(IsHost ? "host" : "client")}.");
        }

        [UsedImplicitly]
        private void OnDestroy() {
            if (Instance != this) return;
            Instance = null;
            s_puppetEntities.Clear();
            s_localSpawns.Clear();
            WKTBearTraps.Clear();
            WKTPlayerShots.ClearCosmetic();
            WKTPuppetHitScope.Reset();
            WKTLocalReplayScope.Reset();
            WKTDamageCause.Reset();
            WKTSharedEffectScope.Reset();
            WKTMeleeReplay.Exit();
            Sounds.Clear();
            Events.Clear();
            Presentation.Clear();
            Forces.Clear();
            TouchKills.Clear();
            Viewers.Clear();
            MotherWrath.Clear();
            Perks.Clear();
            Inventories.Clear();
            EnemyShots.Clear();
            Recyclers.Clear();
            RhoAltars.Clear();
            Hazards.Clear();
            Deathwalls.Clear();
            Ladder.Clear();
            EventSpawns.Clear();
            WKTSharedMotion.Reset();
            AllowHostKill = false;
            WKTContentSeeding.LevelKeyed -= m_onLevelKeyed;
            WKTContentSeeding.LevelForgetting -= m_onLevelForgetting;
            Authority.Dispose();
            if (WKT.InstanceOrNull == null) return;
            var messages = m_network.Messages;
            messages.Unregister(WKTMessageId.EntityBind);
            messages.Unregister(WKTMessageId.EntityDespawn);
            messages.Unregister(WKTMessageId.EntityActivation);
            messages.Unregister(WKTMessageId.EntityKill);
            messages.Unregister(WKTMessageId.EntityGib);
            messages.Unregister(WKTMessageId.DamageRequest);
            messages.Unregister(WKTMessageId.SeamlessTeleport);
            messages.Unregister(WKTMessageId.EventSpawn);
            messages.Unregister(WKTMessageId.EntityStates);
            messages.Unregister(WKTMessageId.PickupRequest);
            messages.Unregister(WKTMessageId.PickupResult);
            messages.Unregister(WKTMessageId.DropRequest);
            messages.Unregister(WKTMessageId.EntityGrab);
            messages.Unregister(WKTMessageId.EntityAuthority);
            messages.Unregister(WKTMessageId.OwnerStates);
            messages.Unregister(WKTMessageId.EntityRelease);
            messages.Unregister(WKTMessageId.PropUnstuck);
            messages.Unregister(WKTMessageId.RiderInput);
            messages.Unregister(WKTMessageId.RiderBuck);
            messages.Unregister(WKTMessageId.FlierBucked);
            messages.Unregister(WKTMessageId.PlayerEffect);
            messages.Unregister(WKTMessageId.ProjectileFired);
            messages.Unregister(WKTMessageId.ProjectileReleased);
            messages.Unregister(WKTMessageId.ProjectileStuck);
            messages.Unregister(WKTMessageId.ProjectileGone);
            messages.Unregister(WKTMessageId.HazardCall);
            messages.Unregister(WKTMessageId.DeathwallStates);
            messages.Unregister(WKTMessageId.VentOpened);
            messages.Unregister(WKTMessageId.LadderNightmare);
            messages.Unregister(WKTMessageId.ItemConsume);
            messages.Unregister(WKTMessageId.ItemPaid);
            messages.Unregister(WKTMessageId.TongueState);
            messages.Unregister(WKTMessageId.PlayerHit);
            messages.Unregister(WKTMessageId.AttackPerformed);
            messages.Unregister(WKTMessageId.PlayerShot);
            messages.Unregister(WKTMessageId.PitonPlaced);
            messages.Unregister(WKTMessageId.PitonChange);
            messages.Unregister(WKTMessageId.ReturnRebarThrown);
            messages.Unregister(WKTMessageId.ReturnRebarEvent);
            messages.Unregister(WKTMessageId.RopeStates);
            messages.Unregister(WKTMessageId.RopeHold);
            messages.Unregister(WKTMessageId.RopeAuthority);
            messages.Unregister(WKTMessageId.RopeForce);
            messages.Unregister(WKTMessageId.RopePlaced);
            messages.Unregister(WKTMessageId.HandholdSound);
            messages.Unregister(WKTMessageId.HandholdEvent);
            messages.Unregister(WKTMessageId.HandholdHoldTime);
            messages.Unregister(WKTMessageId.EntitySound);
            messages.Unregister(WKTMessageId.BuddyLine);
            messages.Unregister(WKTMessageId.EntityUnityEvent);
            messages.Unregister(WKTMessageId.EntityPresentation);
            messages.Unregister(WKTMessageId.ClockSync);
            messages.Unregister(WKTMessageId.EntityForce);
            messages.Unregister(WKTMessageId.RemainsSeen);
            messages.Unregister(WKTMessageId.TeethLightFear);
            messages.Unregister(WKTMessageId.MotherEnrage);
            messages.Unregister(WKTMessageId.MotherLine);
            messages.Unregister(WKTMessageId.MotherGlare);
            messages.Unregister(WKTMessageId.GantryReach);
            messages.Unregister(WKTMessageId.GantryDrones);
            messages.Unregister(WKTMessageId.GantryShock);
            messages.Unregister(WKTMessageId.VentThingShakenOff);
            messages.Unregister(WKTMessageId.EntityInteraction);
            messages.Unregister(WKTMessageId.PlayerPerks);
            messages.Unregister(WKTMessageId.PlayerMassBuffs);
            messages.Unregister(WKTMessageId.PlayerInventory);
            m_network.OnPlayerDisconnected -= m_onPlayerDisconnected;
            m_network.OnPlayerConnected -= m_onPlayerConnected;
            m_network.OnHostChanged -= m_onHostChanged;
        }

        [UsedImplicitly]
        private void Update() {
            if (!m_network.IsMultiplayerRun) return;
            var now = Time.realtimeSinceStartupAsDouble;
            ReturnRebars.Update();
            Clock.Update(now);
            if (IsHost) {
                WKTTargets.FlushForces();
                m_dropSettler.Update(now);
                if (m_sendClock.TryAdvance(now, out var sequence)) {
                    Authority.HostTick(now);
                    SendStates(sequence, now);
                }
            }
            else {
                m_binder.Update(now);
                m_claims.ExpireBeforeBind(now);
                SendPendingDrops();
                Authority.ClientTick(now);
            }
            SharedHolds.Update(now);
            Ropes.Update(now);
            Handholds.Update(now);
            EnemyHits.Update(now);
            TouchKills.Update(now);
            Viewers.Update(now);
            Perks.Update(now);
            Inventories.Update(now);
            EnemyShots.Update();
            Hazards.Update();
            Deathwalls.Update();
            WKTSharedMotion.Update();
            ApplyPuppetPoses(now);
            Presentation.Update(now);
        }

        [UsedImplicitly]
        private void FixedUpdate() {
            if (m_network.IsMultiplayerRun)
                Presentation.FixedUpdate();
        }

        [UsedImplicitly]
        private void LateUpdate() {
            if (m_network.IsMultiplayerRun)
                Forces.Flush();
            PlaceRiders();
            foreach (var identity in m_hideQueue) {
                if (identity == null) continue;
                var identityObject = identity.gameObject;
                var action = WKTClientRegistration.Decide(identity.Handle != 0 || identity.IsLocalDrop, identity.Key != 0, identityObject.activeSelf,
                    !IsInInventory(identityObject), IsReplicated(identity));
                switch (action) {
                    case WKTUnclaimedAction.Hide:
                        identityObject.SetActive(false);
                        if (identity.Entity is DEN_Teeth teeth && teeth.geoRoot != null)
                            teeth.geoRoot.gameObject.SetActive(false);
                        break;
                    case WKTUnclaimedAction.Forget:
                        if (identity.Key != 0)
                            m_binder.OnLocalDestroyed(identity.Key, identity, Time.realtimeSinceStartupAsDouble);
                        identity.Key = 0;
                        Object.Destroy(identity);
                        break;
                }
            }
            m_hideQueue.Clear();
        }

        #region Registration

        public void Register(Component owner) {
            if (m_suppressRegistration) return;
            var ownerObject = owner.gameObject;
            if (ownerObject.TryGetComponent<WKTNetIdentity>(out _) || !IsReplicated(owner) || ownerObject.TryGetComponent<WKTLocalObject>(out _)) return;
            if (LocalSpawnDepth > 0) {
                ownerObject.AddComponent<WKTLocalObject>();
                return;
            }
            if (ownerObject.TryGetComponent<Item_Object>(out var placed) && WKTInstancedItems.IsInstanced(placed)) {
                ownerObject.AddComponent<WKTLocalObject>();
                return;
            }
            if (!IsHost && (IsStowing || IsInInventory(ownerObject))) return;
            var level = ownerObject.GetComponentInParent<M_Level>(true);
            ulong levelKey = 0;
            if (level != null && !WKTContentSeeding.TryGetLevelKey(level, out levelKey) && m_spawningKey == 0) return;
            if (level == null && IsInChamber(ownerObject))
                levelKey = WKTPlayerRooms.CHAMBER;
            m_registering = true;
            WKTNetIdentity identity;
            try {
                identity = ownerObject.AddComponent<WKTNetIdentity>();
            }
            finally {
                m_registering = false;
            }
            identity.Entity = ownerObject.GetComponent<GameEntity>();
            identity.Prop = ownerObject.GetComponent<CL_Prop>();
            identity.Item = ownerObject.GetComponent<Item_Object>();
            identity.Kind = identity.Item != null ? WKTNetKind.Item : identity.Entity is CL_Prop ? WKTNetKind.Prop : WKTNetKind.Enemy;
            identity.Body = ownerObject.GetComponent<Rigidbody>();
            identity.Animator = identity.Entity != null ? WKTEntityAnimators.Find(identity.Entity) : ownerObject.GetComponentInChildren<Animator>();
            identity.ReportedActive = IsInWorld(identity);
            identity.LevelKey = levelKey;
            identity.SelfDriven = WKTAmbientMotion.IsSelfDriven(ownerObject);
            Events.Index(identity);
            Presentation.Register(identity);
            Sounds.Register(identity);
            Viewers.Register(identity);
            identity.NestedIn = identity.Item == null ? FindNestingIdentity(ownerObject) : null;
            var hasKey = TryGetKey(identity, out var key);
            if (IsHost) {
                identity.Key = hasKey ? key : c_runtime_bit | WKTStableHash.Mix(WKTStableHash.Of(c_runtime_salt), ++m_runtimeCount);
                NameHandholds(identity);
                identity.Handle = m_handles.GetNext();
                m_byHandle[identity.Handle] = identity;
                WriteBind(identity);
                var writer = m_network.BeginMessage(WKTMessageId.EntityBind);
                m_bind.Write(writer);
                m_network.Broadcast(writer, SendType.Reliable);
                if (identity.Entity is DEN_Teeth spawned)
                    Sounds.SendExcept(spawned.clipHandler, TeethSpawnCue_Patch.SPAWN_SOUND, null);
                return;
            }
            if (!hasKey) {
                EventSpawns.OnUnmatched(identity);
                Hide(identity);
                return;
            }
            identity.Key = key;
            NameHandholds(identity);
            m_binder.OnLocalRegister(key, identity);
            if (identity.Handle != 0 && identity.Entity is DEN_Teeth teeth) {
                WKTEntitySounds.PlayLocal(teeth.clipHandler, TeethSpawnCue_Patch.SPAWN_SOUND);
                CL_CameraControl.CalculateShake(identity.transform.position, TeethSpawnCue_Patch.SHAKE, TeethSpawnCue_Patch.SHAKE_DISTANCE);
            }
        }

        private void NameHandholds(WKTNetIdentity identity) =>
            Handholds.RegisterRoot(identity.gameObject, WKTHandholdKeys.GetRootKey(WKTHandholdKeys.IdentitySalt, identity.Key), true);

        private WKTNetIdentity? FindNestingIdentity(GameObject ownerObject) {
            var parent = ownerObject.transform.parent;
            var parentEntity = parent != null ? parent.GetComponentInParent<GameEntity>(true) : null;
            if (parentEntity == null || !IsReplicated(parentEntity)) return null;
            if (parentEntity.TryGetComponent<WKTNetIdentity>(out var existing)) return existing;
            Register(parentEntity);
            return parentEntity.TryGetComponent<WKTNetIdentity>(out var registered) ? registered : null;
        }

        private static bool TryGetNestedKey(WKTNetIdentity identity, WKTNetIdentity parent, out ulong key) {
            key = 0;
            if (parent.Key == 0) return false;
            var path = WKTNestedKeys.EmptyPath;
            var parentTransform = parent.transform;
            for (var current = identity.transform; current != null && current != parentTransform; current = current.parent)
                path = WKTNestedKeys.Step(path, current.name, current.GetSiblingIndex());
            key = WKTNestedKeys.Derive(parent.Key, path);
            return true;
        }

        private bool TryGetKey(WKTNetIdentity identity, out ulong key) {
            if (identity.NestedIn != null) return TryGetNestedKey(identity, identity.NestedIn, out key);
            if (m_spawningKey != 0) {
                key = m_spawningKey;
                m_spawningKey = 0;
                return true;
            }
            Component? keyed = identity.Entity != null ? identity.Entity : identity.Item;
            key = 0;
            return keyed != null && WKTContentSeeding.TryGetKey(keyed, out key);
        }

        private static bool IsReplicated(Component owner) =>
            owner is not ENT_Player && owner is not DEN_DeathFloor && owner is not DEN_Mask && owner.GetComponentInParent<ENT_Player>(true) == null &&
            owner.GetComponentInParent<WKTRemotePlayer>(true) == null;

        private bool IsInWorld(WKTNetIdentity identity) => identity.gameObject.activeSelf && identity.gameObject.layer != m_inventoryLayer;

        private bool IsInInventory(GameObject target) {
            if (target.layer == m_inventoryLayer) return true;
            var inventory = Inventory.instance;
            return inventory != null && inventory.itemRoot != null && target.transform.IsChildOf(inventory.itemRoot);
        }

        private void WriteBind(WKTNetIdentity identity) {
            var offset = WKTWorldOffset.Get();
            var objectTransform = identity.transform;
            m_bind.Handle = identity.Handle;
            m_bind.Key = identity.Key;
            m_bind.Kind = identity.Kind;
            m_bind.Flags = IsInWorld(identity) ? WKTEntityBind.FLAG_ACTIVE : (byte)0;
            m_bind.PrefabId = GetPrefabId(identity);
            m_bind.LevelKey = identity.LevelKey;
            m_bind.Position = WKTWorldOffset.ToWire(objectTransform.position, offset);
            m_bind.Rotation = objectTransform.rotation;
            m_bind.ItemData.Clear();
            if (identity.Item != null)
                WKTItemModules.Pack(identity.Item.itemData);
            var data = identity.Item != null ? identity.Item.itemData?.data : null;
            if (data != null) {
                for (var i = 0; i < data.Count && i < WKTWire.MAX_ITEM_DATA; i++)
                    m_bind.ItemData.Add(data[i] ?? string.Empty);
            }
        }

        public static string GetPrefabId(WKTNetIdentity identity) {
            if (identity.Item != null && identity.Item.itemData != null && !string.IsNullOrEmpty(identity.Item.itemData.prefabName))
                return identity.Item.itemData.prefabName;
            if (identity.Entity == null) return string.Empty;
            var id = identity.Entity.entityPrefabID;
            return IsListedAsset(id) ? id : PrefabNameOf(identity.Entity.gameObject.name);
        }

        private static bool IsListedAsset(string? id) {
            if (string.IsNullOrEmpty(id)) return false;
            if (s_assetDatabases() is not { } databases) return true;
            foreach (var database in databases) {
                if (database.HasAssetInDictionary(id)) return true;
            }
            return false;
        }

        public static string PrefabNameOf(string name) {
            const string clone = "(Clone)";
            var end = name.Length;
            while (end >= clone.Length && string.CompareOrdinal(name, end - clone.Length, clone, 0, clone.Length) == 0)
                end -= clone.Length;
            return end == name.Length ? name : name.Substring(0, end).TrimEnd();
        }

        public void OnIdentityActivationChanged(WKTNetIdentity identity) {
            if (m_registering || !IsHost || identity.Handle == 0) return;
            ReportActivation(identity);
        }

        public void Rebind(WKTNetIdentity identity) {
            if (!IsHost || identity.Handle == 0) return;
            UpdateLevelKey(identity);
            WriteBind(identity);
            var writer = m_network.BeginMessage(WKTMessageId.EntityBind);
            m_bind.Write(writer);
            m_network.Broadcast(writer, SendType.Reliable);
        }

        private void ReportActivation(WKTNetIdentity identity) {
            var active = IsInWorld(identity);
            if (active == identity.ReportedActive) return;
            identity.ReportedActive = active;
            if (active && UpdateLevelKey(identity)) {
                WriteBind(identity);
                var bind = m_network.BeginMessage(WKTMessageId.EntityBind);
                m_bind.Write(bind);
                m_network.Broadcast(bind, SendType.Reliable);
                return;
            }
            var writer = m_network.BeginMessage(WKTMessageId.EntityActivation);
            WKTEntityEvent.Activation(identity.Handle, active).WriteActivation(writer);
            m_network.Broadcast(writer, SendType.Reliable);
        }

        private static bool UpdateLevelKey(WKTNetIdentity identity) {
            var level = identity.GetComponentInParent<M_Level>(true);
            var levelKey = level != null && WKTContentSeeding.TryGetLevelKey(level, out var key) ? key : IsInChamber(identity.gameObject) ? WKTPlayerRooms.CHAMBER : 0UL;
            if (levelKey == identity.LevelKey) return false;
            identity.LevelKey = levelKey;
            return true;
        }

        public void OnIdentityDestroyed(WKTNetIdentity identity) {
            Sounds.Forget(identity);
            Events.Forget(identity);
            Presentation.Forget(identity);
            Viewers.Forget(identity);
            if (identity.Entity != null)
                s_puppetEntities.Remove(identity.Entity.GetInstanceID());
            if (identity.Handle != 0) {
                Authority.Forget(identity.Handle);
                SharedHolds.Forget(identity.Handle);
                m_buffers.Remove(identity.Handle);
            }
            if (IsHost) {
                if (identity.Handle == 0 || !m_byHandle.Remove(identity.Handle)) return;
                Recyclers.Forget(identity.Handle);
                m_sender.Forget(identity.Handle);
                Tongues.Forget(identity.Handle);
                EnemyHits.Forget(identity.Handle);
                var writer = m_network.BeginMessage(WKTMessageId.EntityDespawn);
                WKTEntityEvent.Despawn(identity.Handle).WriteHandle(writer);
                m_network.Broadcast(writer, SendType.Reliable);
                return;
            }
            if (identity.Key != 0)
                m_binder.OnLocalDestroyed(identity.Key, identity, Time.realtimeSinceStartupAsDouble);
        }

        private void HandlePlayerConnected(WKTPlayer player) {
            if (!IsHost || player.IsHost) return;
            Perks.SendAllTo(player);
            Inventories.SendAllTo(player);
            foreach (var identity in m_byHandle.Values) {
                if (identity == null) continue;
                WriteBind(identity);
                var writer = m_network.BeginMessage(WKTMessageId.EntityBind);
                m_bind.Write(writer);
                m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
            Authority.SendAll(player);
            Tongues.SendAll(player);
            Pitons.SendAll(player);
            ReturnRebars.SendAll(player);
            PlacedRopes.SendAll(player);
            Handholds.SendAll(player);
            Hazards.SendAll(player);
            Ladder.SendAll(player);
            Ropes.SendAll(player);
            EnemyShots.SendAll(player);
        }

        public bool TryGetIdentity(ushort handle, out WKTNetIdentity? identity) {
            if (IsHost)
                return m_byHandle.TryGetValue(handle, out identity) && identity != null;
            return m_binder.TryGetObject(handle, out identity) && identity != null;
        }

        #endregion

        #region Seamless teleporters

        public bool SimulatesHere(GameEntity entity) =>
            !entity.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0 || Authority.SimulatesHere(identity);

        public void OnLocalSeamlessTeleport(UT_SeamlessTeleporter teleporter) {
            if (IsHost || !WKTContentSeeding.TryGetKey(teleporter, out var key) || teleporter.GetComponentInParent<M_Level>() is not { } level ||
                !WKTContentSeeding.TryGetLevelKey(level, out var levelKey)) return;
            var writer = m_network.BeginMessage(WKTMessageId.SeamlessTeleport);
            writer.Put(levelKey);
            writer.Put(key);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        private void OnSeamlessTeleport(WKTPlayer sender, NetDataReader reader) {
            if (IsHost && !sender.IsHost && reader.TryGetULong(out var levelKey) && reader.TryGetULong(out var key) &&
                WKTContentSeeding.TryFind(levelKey, key, s_teleporterScratch, out var teleporter) && teleporter!.destinationTransform != null)
                SeamlessTeleporter_Patch.Move(teleporter, this, true);
        }

        #endregion

        #region Damage and kills

        public static bool TryForwardDamage(GameEntity entity, Damageable.DamageInfo? info) {
            var sync = Instance;
            if (sync == null || !entity.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return false;
            var byPlayer = sync.m_forwardDealer != WKTEntityAuthority.NOBODY ? sync.m_forwardByPlayer : IsLocalPlayer(info?.sourceEntity);
            if (sync.Authority.SimulatesHere(identity)) {
                if (sync.IsHost && byPlayer && sync.m_forwardDealer == WKTEntityAuthority.NOBODY && sync.m_network.LocalPlayer is { } host && !entity.dead)
                    sync.Authority.Engage(identity.Handle, host.Id, WKTEngageReason.Damage, Time.realtimeSinceStartupAsDouble);
                return false;
            }
            var hostCorpse = !sync.IsHost && entity.dead && sync.m_forwardDealer == WKTEntityAuthority.NOBODY;
            if (!identity.IsPuppet && !hostCorpse) return false;
            if (info == null) return true;
            var dealer = sync.m_forwardDealer != WKTEntityAuthority.NOBODY ? sync.m_forwardDealer : sync.m_network.LocalPlayer?.Id ?? WKTEntityAuthority.NOBODY;
            var hit = ToWire(identity.Handle, info);
            if (!sync.IsHost) {
                sync.SendDamage(null, hit, dealer, byPlayer);
                return true;
            }
            var now = Time.realtimeSinceStartupAsDouble;
            if (byPlayer)
                sync.Authority.Engage(identity.Handle, dealer, WKTEngageReason.Damage, now);
            sync.RouteDamage(identity, hit, dealer, byPlayer);
            return true;
        }

        private static bool IsLocalPlayer(GameEntity? source) => source is ENT_Player player && player == ENT_Player.playerObject;

        public static void OnDamagedHere(GameEntity entity, Damageable.DamageInfo? info) {
            var sync = Instance;
            if (sync == null || !sync.IsHost || !WKTProgressTargets.Covers(entity)) return;
            var cause = CauseOf(info);
            if (cause == WKTDamageCause.NOBODY) return;
            WKTProgressTargets.OnDamaged(entity, cause == sync.m_network.LocalPlayer?.Id ? WKTTargets.LOCAL : cause);
        }

        public static byte CauseOf(Damageable.DamageInfo? info) {
            var sync = Instance;
            if (sync == null) return WKTDamageCause.NOBODY;
            if (sync.m_forwardDealer != WKTEntityAuthority.NOBODY)
                return sync.m_forwardByPlayer ? sync.m_forwardDealer : WKTDamageCause.NOBODY;
            return info?.sourceEntity switch {
                ENT_Player player when player == ENT_Player.playerObject => sync.m_network.LocalPlayer?.Id ?? WKTDamageCause.NOBODY,
                WKTPlayerProxy proxy => proxy.PlayerId,
                _ => WKTDamageCause.NOBODY
            };
        }

        private static WKTEntityEvent ToWire(ushort handle, Damageable.DamageInfo info) =>
            WKTEntityEvent.Damage(handle, Mathf.Clamp(info.amount, 0f, WKTWire.MAX_AMOUNT), info.type, WKTWorldOffset.ToWire(info.position, WKTWorldOffset.Get()),
                info.force, info.direction, WKTEntityEvent.TagsToSend(info.tags, info.type),
                info.hitEffects is { } effects ? WKTEntityEvent.EffectsOf(effects.fire, effects.wet, effects.shock) : default);

        private void SendDamage(WKTPlayer? player, in WKTEntityEvent hit, byte dealer, bool byPlayer) {
            var writer = m_network.BeginMessage(WKTMessageId.DamageRequest);
            hit.WriteDamage(writer);
            writer.Put(dealer);
            writer.Put(byPlayer);
            if (player == null)
                m_network.SendToHost(writer, SendType.Reliable);
            else
                m_network.SendToPlayer(player, writer, SendType.Reliable);
        }

        private void RouteDamage(WKTNetIdentity identity, in WKTEntityEvent hit, byte dealer, bool byPlayer) {
            var owner = identity.Owner;
            if (owner != WKTEntityAuthority.HOST) {
                if (m_network.TryGetPlayer(owner, out var player) && player != null)
                    SendDamage(player, hit, dealer, byPlayer);
                return;
            }
            var source = byPlayer && WKTPlayerProxy.TryGet(dealer, out var proxy) ? proxy : null;
            ApplyForwardedDamage(identity, hit, dealer, byPlayer, source);
        }

        private void ApplyForwardedDamage(WKTNetIdentity identity, in WKTEntityEvent hit, byte dealer, bool byPlayer, GameEntity? source) {
            var entity = identity.Entity;
            if (entity == null || !entity.isActiveAndEnabled) return;
            var info = Damageable.DamageInfo.CreateDamageInfo(hit.Amount, hit.DamageType);
            hit.AddTagsTo(info.tags);
            if (entity.dead)
                while (info.tags.Remove(c_hammer_tag)) { }
            info.position = WKTWorldOffset.FromWire(hit.Position, WKTWorldOffset.Get());
            info.force = hit.Force;
            info.direction = hit.Direction;
            info.sourceEntity = source;
            if (hit.Effects != Vector3.zero)
                info.hitEffects = new GameEntity.EntityEffects { fire = hit.Effects.x, wet = hit.Effects.y, shock = hit.Effects.z };
            m_forwardDealer = dealer;
            m_forwardByPlayer = byPlayer;
            try {
                entity.Damage(info);
            }
            finally {
                m_forwardDealer = WKTEntityAuthority.NOBODY;
                m_forwardByPlayer = false;
            }
        }

        public void OnLocalKill(GameEntity entity, string? type, Damageable.DamageInfo? info) {
            if (entity is DEN_Turret) return;
            if (!entity.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0 || identity.KillSent) return;
            if (!IsHost && !Authority.IsOwnedHere(identity.Handle)) return;
            identity.KillSent = true;
            Authority.Forget(identity.Handle);
            SharedHolds.Forget(identity.Handle);
            var offset = WKTWorldOffset.Get();
            var position = info != null ? info.position : entity.transform.position;
            var writer = m_network.BeginMessage(WKTMessageId.EntityKill);
            WKTEntityEvent.Damage(identity.Handle, info?.amount ?? 0f, type, WKTWorldOffset.ToWire(position, offset),
                info?.force ?? Vector3.zero, info?.direction ?? Vector3.zero, WKTEntityEvent.TagsToSend(info?.tags, type)).WriteDamage(writer);
            writer.Put(m_claimedKiller != WKTDamageCause.NOBODY ? m_claimedKiller : CauseOf(info));
            if (IsHost)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        private void OnDamageRequest(WKTPlayer sender, NetDataReader reader) {
            if (!WKTEntityEvent.TryReadDamage(reader, out var hit) || !reader.TryGetByte(out var dealer) || !reader.TryGetBool(out var byPlayer)) return;
            if (!TryGetIdentity(hit.Handle, out var identity)) return;
            if (!IsHost) {
                if (sender.IsHost)
                    ApplyForwardedDamage(identity!, hit, dealer, byPlayer, null);
                return;
            }
            if (sender.IsHost) return;
            if (identity!.Entity == null) return;
            if (!m_network.TryGetPlayer(dealer, out _))
                dealer = sender.Id;
            if (byPlayer && !identity.Entity.dead)
                Authority.Engage(hit.Handle, dealer, WKTEngageReason.Damage, Time.realtimeSinceStartupAsDouble);
            RouteDamage(identity, hit, dealer, byPlayer);
        }

        private void OnEntityKill(WKTPlayer sender, NetDataReader reader) {
            if (!WKTEntityEvent.TryReadDamage(reader, out var kill) || !reader.TryGetByte(out var killer) || !TryGetIdentity(kill.Handle, out var identity) ||
                identity!.Entity == null) return;
            if (IsHost ? sender.IsHost || identity.Owner != sender.Id : !sender.IsHost) return;
            var entity = identity.Entity;
            if (entity.dead) return;
            var info = Damageable.DamageInfo.CreateDamageInfo(kill.Amount, kill.DamageType);
            kill.AddTagsTo(info.tags);
            info.position = WKTWorldOffset.FromWire(kill.Position, WKTWorldOffset.Get());
            info.force = kill.Force;
            info.direction = kill.Direction;
            Authority.Forget(kill.Handle);
            SharedHolds.Forget(kill.Handle);
            if (!IsHost)
                m_binder.MarkDead(kill.Handle);
            AllowHostKill = true;
            if (IsHost)
                m_claimedKiller = killer;
            try {
                entity.Kill(kill.DamageType, info);
            }
            finally {
                AllowHostKill = false;
                m_claimedKiller = WKTDamageCause.NOBODY;
            }
            if (killer == m_network.LocalPlayer?.Id)
                entity.OnKilledByPlayer(info);
            ReleasePuppet(identity);
        }

        public bool RunPredictedKill(WKTNetIdentity identity, Action<GameEntity> run) {
            var entity = identity.Entity;
            if (entity == null || entity.dead) return false;
            AllowHostKill = true;
            WKTLocalReplayScope.Enter();
            try {
                run(entity);
            }
            finally {
                AllowHostKill = false;
                WKTLocalReplayScope.Exit();
            }
            if (!entity.dead) return false;
            Authority.Forget(identity.Handle);
            SharedHolds.Forget(identity.Handle);
            if (!IsHost)
                m_binder.MarkDead(identity.Handle);
            ReleasePuppet(identity);
            return true;
        }

        public void OnLocalGib(GameEntity entity) {
            if (!entity.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return;
            if (!IsHost) {
                m_binder.MarkDead(identity.Handle);
                return;
            }
            var writer = m_network.BeginMessage(WKTMessageId.EntityGib);
            writer.Put(identity.Handle);
            m_network.Broadcast(writer, SendType.Reliable);
        }

        private void OnEntityGib(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost || !WKTEntityEvent.TryReadHandle(reader, out var gib)) return;
            m_binder.MarkDead(gib.Handle);
            if (!TryGetIdentity(gib.Handle, out var identity) || identity!.Entity == null) return;
            AllowHostKill = true;
            try {
                identity.Entity.Gib();
            }
            finally {
                AllowHostKill = false;
            }
        }

        private void OnPlayerHit(WKTPlayer sender, NetDataReader reader) {
            if (!WKTPlayerHit.TryRead(reader, out var hit) || !TryGetIdentity(hit.Handle, out var identity) || identity!.Entity == null) return;
            if (IsHost && !sender.IsHost && hit.Kind == WKTPlayerHitKind.Grabbed) {
                switch (identity.Entity) {
                    case DEN_Remains_Active:
                        Viewers.OnRemainsClaim(sender, identity);
                        return;
                    case DEN_Teeth:
                        Viewers.TeethKills.OnClaim(sender, identity);
                        return;
                }
            }
            if (hit.Kind == WKTPlayerHitKind.Triggered) {
                if (IsHost && !sender.IsHost)
                    TouchKills.OnClaim(sender, identity);
                else if (!IsHost && sender.IsHost)
                    TouchKills.OnRemoteSquish(identity);
                return;
            }
            if (!IsHost) {
                if (sender.IsHost && Authority.IsOwnedHere(hit.Handle))
                    WKTEnemyHits.OnPlayerHit(identity.Entity, hit);
                return;
            }
            if (sender.IsHost) return;
            if (identity.Entity is DEN_Barnacle barnacle) {
                Tongues.OnPlayerHit(sender, barnacle, hit);
                return;
            }
            ApplyPlayerHit(identity, hit);
        }

        public void ApplyPlayerHit(WKTNetIdentity identity, in WKTPlayerHit hit) {
            if (identity.Entity == null) return;
            if (identity.Owner == WKTEntityAuthority.HOST) {
                WKTEnemyHits.OnPlayerHit(identity.Entity, hit);
                return;
            }
            if (!m_network.TryGetPlayer(identity.Owner, out var owner) || owner == null) return;
            var writer = m_network.BeginMessage(WKTMessageId.PlayerHit);
            hit.Write(writer);
            m_network.SendToPlayer(owner, writer, SendType.Reliable);
        }

        #endregion

        #region Client binding

        private void OnEntityBind(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost) return;
            if (!WKTEntityBind.TryRead(reader, m_bind)) {
                WKT.Instance.Logger.LogError("Received a malformed EntityBind.");
                return;
            }
            m_binder.OnHostBind(m_bind, Time.realtimeSinceStartupAsDouble);
            if (!m_claims.TryTakeBeforeBind(m_bind.Key, out var item)) return;
            m_binder.Release(m_bind.Handle);
            RequestPickup(m_bind.Handle, item);
        }

        private void OnEntityDespawn(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost || !WKTEntityEvent.TryReadHandle(reader, out var despawn)) return;
            m_buffers.Remove(despawn.Handle);
            Authority.Forget(despawn.Handle);
            Tongues.Forget(despawn.Handle);
            EnemyHits.Forget(despawn.Handle);
            m_binder.OnHostDespawn(despawn.Handle, Time.realtimeSinceStartupAsDouble);
        }

        private void OnEntityActivation(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost || !WKTEntityEvent.TryReadActivation(reader, out var activation)) return;
            if (m_binder.TryGetBind(activation.Handle, out var bind))
                bind!.Flags = activation.Active ? (byte)(bind.Flags | WKTEntityBind.FLAG_ACTIVE) : (byte)(bind.Flags & ~WKTEntityBind.FLAG_ACTIVE);
            if (m_binder.TryGetObject(activation.Handle, out var identity) && identity != null)
                identity.gameObject.SetActive(activation.Active);
        }

        public void Bind(WKTNetIdentity identity, WKTEntityBind bind) {
            identity.Handle = bind.Handle;
            identity.Key = bind.Key;
            NameHandholds(identity);
            identity.IsLocalDrop = false;
            MakePuppet(identity);
            EnemyHits.OnPuppetBound(identity);
            TouchKills.OnPuppetBound(identity);
            identity.transform.SetPositionAndRotation(WKTWorldOffset.FromWire(bind.Position, WKTWorldOffset.Get()), bind.Rotation);
            if (identity.gameObject.activeSelf != bind.IsActive)
                identity.gameObject.SetActive(bind.IsActive);
            ApplyItemData(identity, bind);
            ClearBuffer(bind.Handle);
            Authority.OnBound(identity);
            if (IsRuntimeOnly(bind) && identity.Kind != WKTNetKind.Item && identity.TryGetComponent<UT_DestroyAfterTime>(out var timer) && !timer.disableAfterTime)
                m_binder.MarkDead(bind.Handle);
        }

        public WKTNetIdentity? Spawn(WKTEntityBind bind) {
            var prefab = GetPrefab(bind.Kind, bind.PrefabId);
            if (prefab == null) return null;
            Transform? parent = null;
            if (bind.LevelKey == WKTPlayerRooms.CHAMBER)
                parent = WorldLoader.GetCurrentLevelParentRoot();
            else if (bind.LevelKey != 0 && WKTContentSeeding.TryGetLevel(bind.LevelKey, out var level))
                parent = level!.transform;
            var position = WKTWorldOffset.FromWire(bind.Position, WKTWorldOffset.Get());
            m_spawningKey = bind.Key;
            GameObject instance;
            try {
                instance = Instantiate(prefab, position, bind.Rotation, parent);
            }
            finally {
                m_spawningKey = 0;
            }
            if (!instance.TryGetComponent<WKTNetIdentity>(out var identity)) {
                m_spawningKey = bind.Key;
                var owner = (Component?)instance.GetComponent<Item_Object>() ?? instance.GetComponent<GameEntity>();
                if (owner != null)
                    Register(owner);
                m_spawningKey = 0;
                if (!instance.TryGetComponent(out identity)) {
                    Destroy(instance);
                    return null;
                }
            }
            if (identity!.Kind == WKTNetKind.Item && (bind.Key & c_runtime_bit) != 0)
                identity.transform.localScale = Vector3.one;
            ApplyItemData(identity, bind);
            return identity;
        }

        private static void ApplyItemData(WKTNetIdentity identity, WKTEntityBind bind) {
            if (identity.Item == null || identity.Item.itemData == null || bind.ItemData.Count == 0) return;
            identity.Item.itemData.data ??= new List<string>();
            identity.Item.itemData.data.Clear();
            identity.Item.itemData.data.AddRange(bind.ItemData);
            WKTItemModules.Unpack(identity.Item.itemData, identity.Item);
        }

        public static GameObject? GetPrefab(WKTNetKind kind, string prefabId) {
            if (string.IsNullOrEmpty(prefabId)) {
                LogMissingPrefab($"(none, {kind})");
                return null;
            }
            GameObject? prefab = null;
            try {
                prefab = kind == WKTNetKind.Item ? CL_AssetManager.GetItemObjectPrefab(prefabId)?.gameObject : null;
                if (prefab == null)
                    prefab = CL_AssetManager.GetAssetGameObject(prefabId);
            }
            catch (Exception) {
            }
            if (prefab == null && kind != WKTNetKind.Item)
                prefab = FindLoadedPrefab(prefabId);
            if (prefab == null)
                LogMissingPrefab(prefabId);
            return prefab;
        }

        private static GameObject? FindLoadedPrefab(string name) {
            if (s_loadedPrefabs.TryGetValue(name, out var known) && known != null) return known;
            if (s_missingPrefabs.Contains(name)) return null;
            foreach (var entity in Resources.FindObjectsOfTypeAll<GameEntity>()) {
                var candidate = entity.gameObject;
                if (candidate.scene.IsValid() || candidate.transform.parent != null || candidate.name != name) continue;
                s_loadedPrefabs[name] = candidate;
                return candidate;
            }
            return null;
        }

        private static void LogMissingPrefab(string prefabId) {
            if (s_missingPrefabs.Add(prefabId))
                WKT.Instance.Logger.LogError($"Cannot spawn {prefabId}: no such asset. It stays missing on this machine.");
        }

        public void Hide(WKTNetIdentity identity) => m_hideQueue.Add(identity);

        public void Destroy(WKTNetIdentity identity) {
            if (identity != null)
                Object.Destroy(identity.gameObject);
        }

        public bool IsRuntimeOnly(WKTEntityBind bind) => (bind.Key & c_runtime_bit) != 0;

        public bool IsLevelActive(ulong levelKey) => WKTPlayerRooms.IsLoadedHere(levelKey);

        private static bool IsInChamber(GameObject gameObject) => gameObject.GetComponentInParent<M_Chamber>(true) != null;

        public static void MakePuppet(WKTNetIdentity identity) {
            if (identity.IsPuppet) return;
            WKTBearTraps.OnStopSimulating(identity);
            identity.IsPuppet = true;
            if (identity.Entity != null) {
                s_puppetEntities.Add(identity.Entity.GetInstanceID());
                StopAttacks(identity.Entity);
                WKTGantryFights.OnStopSimulating(identity.Entity);
            }
            if (identity.Prop != null && identity.Prop != identity.Entity)
                s_puppetEntities.Add(identity.Prop.GetInstanceID());
            if (identity.Body == null) return;
            identity.BodyWasKinematic = identity.Body.isKinematic;
            identity.Body.isKinematic = true;
        }

        private static void StopAttacks(GameEntity entity) {
            if (WKTAttackModules.GetField(entity.GetType())?.GetValue(entity) is not DenizenAttackModule module) return;
            try {
                WKTEnemyHits.StopAll(module);
            }
            catch (Exception exception) {
                WKT.Instance.Logger.LogWarning($"Could not stop {entity.name}'s attacks on handover: {exception.Message}");
            }
        }

        public static void ReleasePuppet(WKTNetIdentity identity) {
            if (!identity.IsPuppet) return;
            identity.IsPuppet = false;
            if (identity.Entity != null)
                s_puppetEntities.Remove(identity.Entity.GetInstanceID());
            if (identity.Prop != null)
                s_puppetEntities.Remove(identity.Prop.GetInstanceID());
            if (identity.Body != null)
                identity.Body.isKinematic = identity.BodyWasKinematic || (identity.Prop != null && identity.Prop.stuck);
        }

        public void ClearBuffer(ushort handle) {
            if (m_buffers.TryGetValue(handle, out var buffer))
                buffer.Clear();
        }

        public void RestartBuffer(WKTNetIdentity identity) {
            if (!m_buffers.TryGetValue(identity.Handle, out var buffer)) {
                buffer = new WKTEntitySnapshotBuffer();
                m_buffers.Add(identity.Handle, buffer);
            }
            var objectTransform = identity.transform;
            buffer.Restart(new WKTEntityPose(WKTWorldOffset.ToWire(objectTransform.position, WKTWorldOffset.Get()), objectTransform.rotation));
        }

        #endregion

        #region State

        private void SendStates(ushort sequence, double now) {
            var offset = WKTWorldOffset.Get();
            m_sender.BeginTick();
            m_platformZones.BeginTick(Time.unscaledTime);
            foreach (var identity in m_byHandle.Values) {
                if (identity == null) continue;
                ReportActivation(identity);
                if (!identity.ReportedActive || !identity.gameObject.activeInHierarchy) continue;
                var objectTransform = identity.transform;
                var owner = identity.Owner;
                var pose = new WKTEntityPose(WKTWorldOffset.ToWire(objectTransform.position, offset), objectTransform.rotation,
                    owner == WKTEntityAuthority.HOST ? m_platformZones.Find(identity) : default);
                var entity = identity.Entity;
                var aiBits = WKTEnemyHits.GetAiBits(entity);
                if (owner != WKTEntityAuthority.HOST && Authority.TryGetLatest(identity.Handle, out var latest)) {
                    if (latest.HasPose)
                        pose = latest.Pose;
                    aiBits = latest.AiBits;
                }
                var animatorCount = ReadAnimator(identity.Animator, m_animatorValues);
                var stateCount = ReadAnimatorStates(identity.Animator, m_animatorStates);
                m_sender.Submit(identity.Handle, pose, entity != null ? entity.health : 0f, entity != null && entity.dead,
                    m_animatorValues.AsSpan(0, animatorCount), now, m_animatorStates.AsSpan(0, stateCount), aiBits, skipFor: owner,
                    farVisible: entity != null && WKTAmbientMotion.IsFarVisible(entity.GetType()));
                if (entity is DEN_Barnacle barnacle)
                    Tongues.HostPoll(identity.Handle, barnacle);
            }
            if (m_sender.PendingCount == 0) return;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (!m_network.TryGetPlayer(WKTPlayerPositions.GetRemoteId(i), out var player) || player == null) continue;
                m_stateTarget = player;
                m_sender.Flush(WKTWorldOffset.ToWire(WKTPlayerPositions.GetRemotePosition(i), offset), sequence, m_beginStatePacket, m_sendStatePacket, player.Id);
            }
            m_stateTarget = null;
        }

        public static int ReadAnimator(Animator? animator, float[] values) {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return 0;
            var count = Math.Min(animator.parameterCount, WKTEntityState.MAX_ANIMATOR_VALUES);
            var written = 0;
            for (var i = 0; i < count; i++) {
                var parameter = animator.GetParameter(i);
                values[written++] = parameter.type switch {
                    AnimatorControllerParameterType.Float => animator.GetFloat(parameter.nameHash),
                    AnimatorControllerParameterType.Int => animator.GetInteger(parameter.nameHash),
                    AnimatorControllerParameterType.Bool => animator.GetBool(parameter.nameHash) ? 1f : 0f,
                    _ => 0f
                };
            }
            return written;
        }

        public static int ReadAnimatorStates(Animator? animator, int[] states) {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return 0;
            var count = Math.Min(animator.layerCount, WKTEntityState.MAX_ANIMATOR_LAYERS);
            for (var layer = 0; layer < count; layer++) {
                states[layer] = animator.IsInTransition(layer)
                    ? animator.GetNextAnimatorStateInfo(layer).fullPathHash
                    : animator.GetCurrentAnimatorStateInfo(layer).fullPathHash;
            }
            return count;
        }

        private static void WriteAnimatorStates(Animator? animator, ReadOnlySpan<int> states) {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            var count = Math.Min(animator.layerCount, states.Length);
            for (var layer = 0; layer < count; layer++) {
                var hash = states[layer];
                if (hash == 0 || animator.GetCurrentAnimatorStateInfo(layer).fullPathHash == hash) continue;
                if (animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).fullPathHash == hash) continue;
                if (animator.HasState(layer, hash))
                    animator.CrossFadeInFixedTime(hash, c_state_blend, layer);
            }
        }

        private static void WriteAnimator(Animator? animator, ReadOnlySpan<float> values) {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            var count = Math.Min(animator.parameterCount, values.Length);
            for (var i = 0; i < count; i++) {
                var parameter = animator.GetParameter(i);
                switch (parameter.type) {
                    case AnimatorControllerParameterType.Float:
                        animator.SetFloat(parameter.nameHash, values[i]);
                        break;
                    case AnimatorControllerParameterType.Int:
                        animator.SetInteger(parameter.nameHash, Mathf.RoundToInt(values[i]));
                        break;
                    case AnimatorControllerParameterType.Bool:
                        animator.SetBool(parameter.nameHash, values[i] > 0.5f);
                        break;
                }
            }
        }

        private void OnEntityStates(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost || !WKTEntityState.TryReadHeader(reader, out var sequence, out var count)) return;
            var now = Time.realtimeSinceStartupAsDouble;
            for (var i = 0; i < count; i++) {
                if (!WKTEntityState.TryRead(reader, out var state, m_animatorValues, m_animatorStates)) return;
                if (!m_binder.TryGetObject(state.Handle, out var identity) || identity == null || Authority.IsOwnedHere(state.Handle)) continue;
                if (state.Has(WKTEntityState.FLAG_DEAD))
                    m_binder.MarkDead(state.Handle);
                ApplyRemoteState(identity, sequence, state, m_animatorValues.AsSpan(0, state.Has(WKTEntityState.FLAG_ANIMATOR) ? state.AnimatorCount : 0),
                    m_animatorStates.AsSpan(0, state.Has(WKTEntityState.FLAG_ANIMATOR_STATES) ? state.StateCount : 0), now);
            }
        }

        public void ApplyRemoteState(WKTNetIdentity identity, ushort sequence, in WKTEntityState state, ReadOnlySpan<float> animatorValues,
                                     ReadOnlySpan<int> animatorStates, double now) {
            if (state.Has(WKTEntityState.FLAG_POSE)) {
                if (!m_buffers.TryGetValue(state.Handle, out var buffer)) {
                    buffer = new WKTEntitySnapshotBuffer();
                    m_buffers.Add(state.Handle, buffer);
                }
                buffer.Add(sequence, state.Pose, now);
            }
            if (state.Has(WKTEntityState.FLAG_HEALTH) && identity.Entity != null)
                identity.Entity.health = state.Health;
            if (state.Has(WKTEntityState.FLAG_ANIMATOR))
                WriteAnimator(identity.Animator, animatorValues);
            if (state.Has(WKTEntityState.FLAG_ANIMATOR_STATES))
                WriteAnimatorStates(identity.Animator, animatorStates);
            if (state.Has(WKTEntityState.FLAG_AI))
                EnemyHits.OnAiBits(state.Handle, state.AiBits);
        }

        private void ApplyPuppetPoses(double now) {
            if (m_buffers.Count == 0) return;
            var offset = WKTWorldOffset.Get();
            m_handleScratch.Clear();
            foreach (var pair in m_buffers) {
                if (!TryGetIdentity(pair.Key, out var identity)) {
                    m_handleScratch.Add(pair.Key);
                    continue;
                }
                if (!identity!.IsPuppet || identity.SelfDriven || identity.NestedIn != null || !identity.gameObject.activeInHierarchy ||
                    WKTDiverExit.IsPartOfDiver(identity) || !pair.Value.TrySample(now, out var pose)) continue;
                var world = WKTWorldOffset.FromWire(pose.Position, offset);
                identity.transform.SetPositionAndRotation(world, pose.Rotation);
                if (pose.Platform.IsSet && m_platforms.TryResolve(pose.Platform, out var platform) &&
                    WKTPlatforms.IsTrusted(platform.TransformPoint(pose.Platform.Local) - world))
                    m_riders.Add((identity.transform, platform, pose.Platform.Local));
            }
            foreach (var handle in m_handleScratch)
                m_buffers.Remove(handle);
        }

        private void PlaceRiders() {
            foreach (var (puppet, platform, local) in m_riders) {
                if (puppet != null && platform != null)
                    puppet.position = platform.TransformPoint(local);
            }
            m_riders.Clear();
        }

        #endregion

        #region Items

        public void OnLocalPickup(Item item) {
            var dropObject = item.GetDropObject(false);
            if (dropObject == null || !dropObject.TryGetComponent<WKTNetIdentity>(out var identity)) return;
            var handle = identity.Handle;
            if (IsHost) {
                if (handle != 0 && identity.Owner != WKTEntityAuthority.HOST)
                    Authority.Reclaim(handle);
                Recyclers.Forget(handle);
                return;
            }
            if (handle == 0) {
                OnPickupBeforeBind(item, identity);
                return;
            }
            m_binder.Release(handle);
            m_buffers.Remove(handle);
            Detach(identity);
            RequestPickup(handle, item);
        }

        private void OnPickupBeforeBind(Item item, WKTNetIdentity identity) {
            var key = identity.Key;
            if (key == 0) return;
            if (!CancelPendingDrop(identity))
                m_claims.AddBeforeBind(key, item, Time.realtimeSinceStartupAsDouble);
            m_binder.OnLocalDestroyed(key, identity, Time.realtimeSinceStartupAsDouble);
            Detach(identity);
        }

        public void OnLocalConsume(Item item) {
            if (IsHost || item.hasBeenDestroyed) return;
            var dropObject = item.GetDropObject(false);
            if (dropObject == null || !dropObject.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return;
            var handle = identity.Handle;
            m_binder.Release(handle);
            m_buffers.Remove(handle);
            var writer = m_network.BeginMessage(WKTMessageId.ItemConsume);
            WKTEntityEvent.Despawn(handle).WriteHandle(writer);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        private void OnItemConsume(WKTPlayer sender, NetDataReader reader) {
            if (!IsHost || sender.IsHost || !WKTEntityEvent.TryReadHandle(reader, out var request)) return;
            if (!m_byHandle.TryGetValue(request.Handle, out var identity) || identity == null || identity.Kind != WKTNetKind.Item || !IsInWorld(identity)) return;
            var item = identity.Item;
            if (item != null && item.itemData != null)
                item.itemData.Destroy();
            else
                Object.Destroy(identity.gameObject);
        }

        public void OnLocalPaid(Item_Object item) {
            if (!item.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return;
            if (IsHost) {
                Rebind(identity);
                return;
            }
            var writer = m_network.BeginMessage(WKTMessageId.ItemPaid);
            WKTEntityEvent.Despawn(identity.Handle).WriteHandle(writer);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        private void OnItemPaid(WKTPlayer sender, NetDataReader reader) {
            if (!IsHost || sender.IsHost || !WKTEntityEvent.TryReadHandle(reader, out var request)) return;
            if (!m_byHandle.TryGetValue(request.Handle, out var identity) || identity == null || identity.Item is not { itemData: { } item } ||
                !IsInWorld(identity) || !item.HasTag(WKTItemModules.UNPURCHASED) || WKTPlayerRooms.Get(sender.Id) != WKTPlayerRooms.CHAMBER) return;
            WKTItemModules.MarkPaid(item, identity.Item);
            Rebind(identity);
        }

        public void CancelLocalDrop(Item item) {
            var dropObject = item.GetDropObject(false);
            if (!IsHost && dropObject != null && dropObject.TryGetComponent<WKTNetIdentity>(out var identity))
                CancelPendingDrop(identity);
        }

        private bool CancelPendingDrop(WKTNetIdentity identity) {
            for (var i = 0; i < m_pendingDrops.Count; i++) {
                if (m_pendingDrops[i].Identity != identity) continue;
                m_pendingDrops.RemoveAt(i);
                return true;
            }
            return false;
        }

        private void RequestPickup(ushort handle, Item item) {
            m_claims.AddPending(handle, item);
            var writer = m_network.BeginMessage(WKTMessageId.PickupRequest);
            WKTEntityEvent.Despawn(handle).WriteHandle(writer);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnLocalDrop(Item item) {
            if (IsHost) return;
            var dropObject = item.GetDropObject(false);
            if (dropObject == null || string.IsNullOrEmpty(item.prefabName)) return;
            var localPlayer = m_network.LocalPlayer;
            if (localPlayer == null) return;
            var token = ++m_dropCount;
            var key = GetDropKey(localPlayer.Id, token);
            var identity = AddIdentity(dropObject, key);
            identity.IsLocalDrop = true;
            m_binder.Expect(key, identity);
            m_pendingDrops.Add(new PendingDrop(item, identity, token));
        }

        public void OnLocalSpawnedItem(Item_Object itemObject) {
            if (IsHost || itemObject.itemData == null) return;
            itemObject.itemData.prefabName ??= string.Empty;
            var localPlayer = m_network.LocalPlayer;
            if (localPlayer == null || itemObject.itemData.prefabName.Length == 0) return;
            var token = ++m_dropCount;
            var key = GetDropKey(localPlayer.Id, token);
            var identity = AddIdentity(itemObject, key);
            identity.IsLocalDrop = true;
            m_binder.Expect(key, identity);
            m_pendingDrops.Add(new PendingDrop(itemObject.itemData, identity, token));
        }

        public static bool BeginLocalSpawn() {
            var sync = Instance;
            if (sync == null || sync.IsHost) return false;
            s_localSpawns.Enter();
            return true;
        }

        public static void RecordLocalSpawn(Object? spawned) => s_localSpawns.Record(spawned);

        public static void EndLocalSpawn(bool began) {
            if (!began || !s_localSpawns.Exit()) return;
            s_localSpawnScratch.Clear();
            s_localSpawns.Drain(s_localSpawnScratch);
            var sync = Instance;
            if (sync != null) {
                foreach (var spawned in s_localSpawnScratch)
                    sync.ClaimLocalSpawn(spawned);
            }
            s_localSpawnScratch.Clear();
        }

        private void ClaimLocalSpawn(Object spawned) {
            if (spawned == null) return;
            var spawnedObject = spawned switch {
                GameObject spawnedGameObject => spawnedGameObject,
                Component component => component.gameObject,
                _ => null
            };
            if (spawnedObject == null || !spawnedObject.activeSelf || IsInInventory(spawnedObject)) return;
            if (!spawnedObject.TryGetComponent<Item_Object>(out var itemObject)) {
                if (spawnedObject.TryGetComponent<GameEntity>(out var entity) && TryGetSpawnerAsset(PrefabNameOf(spawnedObject.name), out _)) {
                    OnLocalSpawnedEntity(entity);
                    return;
                }
                if (s_unclaimableSpawns.Add(spawnedObject.name))
                    WKT.Instance.Logger.LogWarning($"The local player spawned {spawnedObject.name}, which is neither an item nor a spawner hand item's object, so it is not shared.");
                return;
            }
            if (!IsReplicated(itemObject)) return;
            if (itemObject.TryGetComponent<WKTNetIdentity>(out var identity) && (identity.Handle != 0 || identity.IsLocalDrop)) return;
            if (itemObject.itemData != null && string.IsNullOrEmpty(itemObject.itemData.prefabName))
                itemObject.itemData.prefabName = WKTPrefabSearch.GetPrefabName(itemObject.name);
            OnLocalSpawnedItem(itemObject);
        }

        private void OnLocalSpawnedEntity(GameEntity entity) {
            if (!IsReplicated(entity)) return;
            if (entity.TryGetComponent<WKTNetIdentity>(out var existing) && (existing.Handle != 0 || existing.IsLocalDrop)) return;
            var localPlayer = m_network.LocalPlayer;
            if (localPlayer == null) return;
            var token = ++m_dropCount;
            var key = GetDropKey(localPlayer.Id, token);
            var identity = AddIdentity(entity, key);
            identity.IsLocalDrop = true;
            m_binder.Expect(key, identity);
            var entityTransform = entity.transform;
            m_dropRequest.Token = token;
            m_dropRequest.PrefabId = PrefabNameOf(entity.gameObject.name);
            m_dropRequest.Position = WKTWorldOffset.ToWire(entityTransform.position, WKTWorldOffset.Get());
            m_dropRequest.Rotation = entityTransform.rotation;
            m_dropRequest.Velocity = Vector3.zero;
            m_dropRequest.Flags = WKTDropRequest.FLAG_ENTITY;
            m_dropRequest.ItemData.Clear();
            var writer = m_network.BeginMessage(WKTMessageId.DropRequest);
            m_dropRequest.Write(writer);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        public static ulong GetDropKey(byte playerId, uint token) =>
            c_runtime_bit | WKTStableHash.Mix(WKTStableHash.Mix(WKTStableHash.Of(c_drop_salt), playerId), token);

        private void SendPendingDrops() {
            if (m_pendingDrops.Count == 0) return;
            var offset = WKTWorldOffset.Get();
            var kept = 0;
            for (var i = 0; i < m_pendingDrops.Count; i++) {
                var drop = m_pendingDrops[i];
                if (drop.Identity == null) continue;
                if (m_claims.IsUnresolved(drop.Item)) {
                    m_pendingDrops[kept++] = drop;
                    continue;
                }
                var dropTransform = drop.Identity.transform;
                m_dropRequest.Token = drop.Token;
                m_dropRequest.PrefabId = drop.Item.prefabName;
                m_dropRequest.Position = WKTWorldOffset.ToWire(dropTransform.position, offset);
                m_dropRequest.Rotation = dropTransform.rotation;
                var body = drop.Identity.Body;
                var kinematic = body != null && body.isKinematic;
                m_dropRequest.Velocity = body != null && !kinematic ? Vector3.ClampMagnitude(body.linearVelocity, WKTWire.MAX_SPEED) : Vector3.zero;
                m_dropRequest.Flags = (byte)((kinematic ? WKTDropRequest.FLAG_KINEMATIC : 0) | (drop.Item.used ? WKTDropRequest.FLAG_USED : 0));
                m_dropRequest.ItemData.Clear();
                WKTItemModules.Pack(drop.Item);
                if (drop.Item.data != null)
                    m_dropRequest.ItemData.AddRange(drop.Item.data);
                var writer = m_network.BeginMessage(WKTMessageId.DropRequest);
                m_dropRequest.Write(writer);
                m_network.SendToHost(writer, SendType.Reliable);
            }
            m_pendingDrops.RemoveRange(kept, m_pendingDrops.Count - kept);
        }

        private void OnPickupRequest(WKTPlayer sender, NetDataReader reader) {
            if (!IsHost || sender.IsHost || !WKTEntityEvent.TryReadHandle(reader, out var request)) return;
            var accepted = m_byHandle.TryGetValue(request.Handle, out var identity) && identity != null && identity.Kind == WKTNetKind.Item &&
                IsInWorld(identity) && IsNear(sender.Id, identity.transform.position, c_pickup_range) &&
                (identity.LevelKey != WKTPlayerRooms.CHAMBER || WKTPlayerRooms.Get(sender.Id) == WKTPlayerRooms.CHAMBER);
            if (accepted) {
                var item = identity!.Item;
                if (item != null && item.GetComponentInParent<ENV_ArtifactDevice>() != null)
                    item.onFirstPickup?.Invoke(item);
                if (item != null && item.itemData != null)
                    item.itemData.Destroy();
                else
                    Object.Destroy(identity.gameObject);
            }
            var writer = m_network.BeginMessage(WKTMessageId.PickupResult);
            WKTEntityEvent.Activation(request.Handle, accepted).WriteActivation(writer);
            m_network.SendToPlayer(sender, writer, SendType.Reliable);
            if (accepted || identity == null) return;
            WriteBind(identity);
            writer = m_network.BeginMessage(WKTMessageId.EntityBind);
            m_bind.Write(writer);
            m_network.SendToPlayer(sender, writer, SendType.Reliable);
        }

        private void OnPickupResult(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost || !WKTEntityEvent.TryReadActivation(reader, out var result)) return;
            if (!m_claims.TryResolve(result.Handle, out var item) || result.Active) return;
            WKT.Instance.Logger.LogInfo($"Another player picked up {item.itemName} first.");
            var dropObject = item.GetDropObject(false);
            if (dropObject != null && dropObject.TryGetComponent<WKTNetIdentity>(out var dropped))
                CancelPendingDrop(dropped);
            if (!item.hasBeenDestroyed)
                item.Destroy();
        }

        private void OnDropRequest(WKTPlayer sender, NetDataReader reader) {
            if (!IsHost || sender.IsHost || !WKTDropRequest.TryRead(reader, m_dropRequest)) return;
            var position = WKTWorldOffset.FromWire(m_dropRequest.Position, WKTWorldOffset.Get());
            if ((m_dropRequest.Flags & WKTDropRequest.FLAG_ENTITY) != 0) {
                SpawnSpawnerAsset(m_dropRequest.PrefabId, position, m_dropRequest.Rotation, GetDropKey(sender.Id, m_dropRequest.Token));
                return;
            }
            var dropped = SpawnItem(m_dropRequest.PrefabId, position, m_dropRequest.Rotation, m_dropRequest.Velocity,
                (m_dropRequest.Flags & WKTDropRequest.FLAG_KINEMATIC) != 0, (m_dropRequest.Flags & WKTDropRequest.FLAG_USED) != 0,
                m_dropRequest.ItemData, GetDropKey(sender.Id, m_dropRequest.Token));
            if (dropped != null)
                Recyclers.OnDropped(dropped.Handle, sender.Id);
        }

        public void SpawnLeftItem(WKTInventorySnapshot.Entry item, Vector3 position) {
            var hostId = m_network.LocalPlayer?.Id ?? 0;
            var key = c_runtime_bit | WKTStableHash.Mix(WKTStableHash.Mix(WKTStableHash.Of(c_leave_salt), hostId), ++m_leaveDropCount);
            SpawnItem(item.PrefabId, position, Quaternion.identity, Vector3.zero, false, item.Used, item.Data, key);
        }

        public bool IsClaimPending(Item item) => m_claims.IsUnresolved(item);

        private WKTNetIdentity? SpawnItem(string prefabId, Vector3 position, Quaternion rotation, Vector3 velocity, bool kinematic, bool used,
            List<string> itemData, ulong key) {
            Item_Object? prefab = null;
            try {
                prefab = CL_AssetManager.GetItemObjectPrefab(prefabId);
            }
            catch (Exception) {
            }
            if (prefab == null) {
                LogMissingPrefab(prefabId);
                return null;
            }
            Item_Object instance;
            m_suppressRegistration = true;
            try {
                instance = Instantiate(prefab, position, rotation, GetLevelParent(position));
            }
            finally {
                m_suppressRegistration = false;
            }
            instance.transform.localScale = Vector3.one;
            instance.itemData.data ??= new List<string>();
            instance.itemData.data.Clear();
            instance.itemData.data.AddRange(itemData);
            WKTItemModules.Unpack(instance.itemData, instance);
            instance.itemData.used = used;
            if (instance.TryGetComponent<Rigidbody>(out var body)) {
                body.isKinematic = kinematic;
                m_dropSettler.Place(body, kinematic, velocity, Time.realtimeSinceStartupAsDouble);
            }
            m_spawningKey = key;
            try {
                Register(instance);
            }
            finally {
                m_spawningKey = 0;
            }
            return instance.TryGetComponent<WKTNetIdentity>(out var identity) ? identity : null;
        }

        private void SpawnSpawnerAsset(string prefabName, Vector3 position, Quaternion rotation, ulong key) {
            if (!TryGetSpawnerAsset(prefabName, out var prefab)) {
                if (s_unclaimableSpawns.Add(prefabName))
                    WKT.Instance.Logger.LogWarning($"A client asked for {prefabName}, which no spawner hand item makes. Ignored.");
                return;
            }
            GameObject instance;
            m_spawningKey = key;
            try {
                instance = Instantiate(prefab!, position, rotation);
            }
            finally {
                m_spawningKey = 0;
            }
            instance.transform.parent = WorldLoader.GetCurrentLevelParentRoot();
        }

        private static bool TryGetSpawnerAsset(string prefabName, out GameObject? prefab) {
            if (s_spawnerAssets.Count == 0 && s_assetDatabases() is { } databases) {
                foreach (var holder in databases) {
                    if (holder?.database == null) continue;
                    foreach (var itemPrefab in holder.database.itemPrefabs) {
                        if (itemPrefab == null || !itemPrefab.TryGetComponent<Item_Object>(out var itemObject) ||
                            itemObject.itemData?.handItemAsset is not HandItem_Spawner spawner || spawner.spawnAssets == null) continue;
                        foreach (var asset in spawner.spawnAssets) {
                            if (asset != null && !asset.TryGetComponent<Item_Object>(out _))
                                s_spawnerAssets[asset.name] = asset;
                        }
                    }
                }
            }
            return s_spawnerAssets.TryGetValue(prefabName, out prefab);
        }

        private static Transform? GetLevelParent(Vector3 position) {
            if (WKTPlayerRooms.IsInChamber()) return WorldLoader.GetCurrentLevelParentRoot();
            var levels = WorldLoader.instance != null ? WorldLoader.instance.GetCurrentBranch()?.levelTracker : null;
            var level = levels != null ? WKTHostStreaming.FindClosestLevel(levels, position)?.GetLevel() : null;
            return level != null ? level.transform : WorldLoader.GetCurrentLevelParentRoot();
        }

        private static bool IsNear(byte playerId, Vector3 position, float range) {
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (WKTPlayerPositions.GetRemoteId(i) == playerId)
                    return (WKTPlayerPositions.GetRemotePosition(i) - position).sqrMagnitude <= range * range;
            }
            return true;
        }

        private WKTNetIdentity AddIdentity(Component owner, ulong key) {
            var ownerObject = owner.gameObject;
            if (!ownerObject.TryGetComponent<WKTNetIdentity>(out var identity)) {
                m_registering = true;
                try {
                    identity = ownerObject.AddComponent<WKTNetIdentity>();
                }
                finally {
                    m_registering = false;
                }
            }
            identity.Key = key;
            NameHandholds(identity);
            identity.Handle = 0;
            identity.Entity = ownerObject.GetComponent<GameEntity>();
            identity.Prop = ownerObject.GetComponent<CL_Prop>();
            identity.Item = ownerObject.GetComponent<Item_Object>();
            identity.Kind = identity.Item != null ? WKTNetKind.Item : identity.Entity is CL_Prop ? WKTNetKind.Prop : WKTNetKind.Enemy;
            identity.Body = ownerObject.GetComponent<Rigidbody>();
            identity.Animator = identity.Entity != null ? WKTEntityAnimators.Find(identity.Entity) : ownerObject.GetComponentInChildren<Animator>();
            return identity;
        }

        private void Detach(WKTNetIdentity identity) {
            ReleasePuppet(identity);
            if (identity.Handle != 0)
                Authority.Forget(identity.Handle);
            identity.Key = 0;
            identity.Handle = 0;
            Object.Destroy(identity);
        }

        #endregion

        #region Props

        public void OnLocalGrab(CL_Prop prop, Vector3 anchor) {
            if (!prop.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return;
            Authority.OnLocalGrab(identity, 0, anchor);
        }

        public void OnLocalHandholdGrab(CL_Handhold handhold) {
            Handholds.OnLocalGrab(handhold);
            if (!TryGetRideable(handhold, out var module, out var identity, out var part)) return;
            Authority.OnLocalGrab(identity!, part, identity!.transform.InverseTransformPoint(handhold.transform.position));
            SharedHolds.OnLocalRideGrab(module!, identity.Handle);
        }

        public void OnLocalHandholdRelease(CL_Handhold handhold) {
            if (handhold is CL_Handhold_Rope ropeLink) {
                Ropes.OnLocalRelease(ropeLink);
                return;
            }
            if (!TryGetRideable(handhold, out _, out var identity, out _)) return;
            foreach (var other in s_handholdScratch) {
                if (other != null && other.GetHolding()) return;
            }
            Authority.OnLocalRelease(identity!);
            SharedHolds.OnLocalRideRelease(identity!.Handle);
        }

        private static bool TryGetRideable(CL_Handhold handhold, out HandholdModule_FlierSteering? module, out WKTNetIdentity? identity, out byte part) {
            module = null;
            identity = null;
            part = 0;
            if (handhold.modules == null) return false;
            foreach (var candidate in handhold.modules) {
                if (candidate is not HandholdModule_FlierSteering steering || steering.basicFlier == null) continue;
                module = steering;
                break;
            }
            if (module == null || !module.basicFlier.TryGetComponent(out identity) || identity!.Handle == 0) return false;
            module.basicFlier.GetComponentsInChildren(true, s_handholdScratch);
            var index = s_handholdScratch.IndexOf(handhold);
            part = (byte)Mathf.Clamp(index, 0, byte.MaxValue);
            return true;
        }

        public void OnLocalRelease(CL_Prop prop) {
            if (prop.TryGetComponent<WKTNetIdentity>(out var identity))
                Authority.OnLocalRelease(identity);
        }

        private void HandlePlayerDisconnected(WKTPlayer player) {
            Authority.OnPlayerLeft(player.Id);
            WKTPlayerPerks.Remove(player.Id);
            Inventories.OnPlayerLeft(player.Id);
            Viewers.OnPlayerLeft(player.Id);
        }

        #endregion

        #region Player effects

        private static void OnPlayerEffect(WKTPlayer sender, NetDataReader reader) {
            if (!sender.IsHost || !WKTPlayerEffect.TryRead(reader, out var effect)) return;
            var player = ENT_Player.playerObject;
            if (player != null && !player.dead)
                WKTTargets.Apply(player, effect);
        }

        public void SendVentThingShakenOff(DEN_VentThing thing) {
            if (IsHost || !thing.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return;
            var writer = m_network.BeginMessage(WKTMessageId.VentThingShakenOff);
            writer.Put(identity.Handle);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        private void OnVentThingShakenOff(WKTPlayer sender, NetDataReader reader) {
            if (!IsHost || !reader.TryGetUShort(out var handle) || !TryGetIdentity(handle, out var identity) || identity!.Entity is not DEN_VentThing thing) return;
            if (WKTVentThingGrabs.IsHolding(thing, sender.Id))
                thing.ReleaseGrapple();
        }

        #endregion

        #region Migration

        private void OnHostChanged() {
            m_buffers.Clear();
            Clock.Reset();
            ReturnRebars.OnHostChanged();
            Authority.OnHostChanged();
            Ropes.OnHostChanged();
            Inventories.OnHostChanged();
            SharedHolds.Clear();
            if (!IsHost) return;
            m_claims.ClearBeforeBind();
            m_byHandle.Clear();
            ushort highest = 0;
            foreach (var identity in FindObjectsByType<WKTNetIdentity>(FindObjectsInactive.Include, FindObjectsSortMode.None)) {
                if (identity.Handle == 0) continue;
                if (identity.IsPuppet) {
                    ReleasePuppet(identity);
                    Presentation.OnTakenOver(identity);
                }
                identity.KillSent = identity.Entity != null && identity.Entity.dead;
                identity.ReportedActive = IsInWorld(identity);
                m_byHandle[identity.Handle] = identity;
                if (identity.Handle > highest)
                    highest = identity.Handle;
            }
            m_binder.Clear();
            Tongues.Clear();
            EnemyHits.Clear();
            m_claims.Clear();
            m_pendingDrops.Clear();
            m_handles.ResetAfter(highest);
            m_sender.Clear();
            WKT.Instance.Logger.LogInfo($"Took over {m_byHandle.Count} world objects.");
        }

        #endregion

        private readonly struct PendingDrop {
            public readonly Item Item;
            public readonly WKTNetIdentity Identity;
            public readonly uint Token;

            public PendingDrop(Item item, WKTNetIdentity identity, uint token) {
                Item = item;
                Identity = identity;
                Token = token;
            }
        }
    }
}
