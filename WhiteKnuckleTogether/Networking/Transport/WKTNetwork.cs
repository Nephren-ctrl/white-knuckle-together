using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public sealed class WKTNetwork : IDisposable {
        public event Action? OnHostStarted;
        public event Action? OnClientStarted;
        public event Action? OnNetworkStopping;
        public event Action<WKTPlayer>? OnPlayerConnected;
        public event Action<WKTPlayer>? OnPlayerDisconnected;
        public event Action<WKTRejectReason>? OnRejected;
        public event Action? OnLobbyModifiersChanged;
        public event Action? OnLobbyPlayModeChanged;
        public event Action? OnLobbyGooFollowChanged;
        public event Action? OnLobbyOrbRadiusChanged;
        public event Action? OnLobbyPlayerCollisionChanged;
        public event Action? OnLobbyShortcutsChanged;
        public event Action? OnLobbyTrinketsChanged;
        public event Action<WKTPlayer>? OnPlayerMemberDataChanged;
        public event Action? OnHostChanged;
        public event Action? OnReadyChanged;
        public event Action? OnLobbyPickingChanged;
        public event Action? OnLobbyJoinCodeChanged;
        private const string host_lobby_data = "host";
        private const string connect_rich_presence = "connect";
        private const float c_restart_menu_delay = 0.5f;
        private const float c_ping_location_retry_delay = 2f;
        private const float c_join_timeout = 10f;
        private const int c_join_code_attempts = 5;
        private static readonly System.Random s_joinCodeRandom = new();
        private static readonly Action<string> s_logInfo = message => WKT.Instance.Logger.LogInfo(message);
        private static readonly Action<string> s_logError = message => WKT.Instance.Logger.LogError(message);
        private readonly HashSet<ModifierId> m_modifiers = new();
        private readonly StringBuilder m_sb = new();
        private readonly NetDataWriter m_writer = new();
        private readonly WKTProgressionProfile m_localProfile = new();
        private readonly WKTRunStart m_runBuffer = new();
        private readonly WKTMigration m_migration = new();
        private SocketManager? m_socket;
        private WKTServer? m_server;
        private ConnectionManager? m_connection;
        private WKTClient? m_client;
        private bool m_lobbyExists;
        private Lobby m_lobby;
        private NetworkMode m_nextMode;
        private string m_gameVersion = string.Empty;
        private bool m_stopRequested;
        private ushort m_lobbyModifierMask;
        private PlayModeId m_playMode;
        private PlayModeId m_lobbyPlayMode;
        private GooFollowId m_gooFollow;
        private GooFollowId m_lobbyGooFollow;
        private OrbRadiusId m_orbRadius = OrbRadiusId.Medium;
        private OrbRadiusId m_lobbyOrbRadius = OrbRadiusId.Medium;
        private PlayerCollisionId m_playerCollision = PlayerCollisionId.Soft;
        private PlayerCollisionId m_lobbyPlayerCollision = PlayerCollisionId.Soft;
        private byte m_lobbyShortcutsAvailable;
        private readonly HashSet<string> m_lobbyTrinkets = new();
        private readonly HashSet<string> m_trinketScratch = new();
        private readonly HashSet<ulong> m_knownBans = new();
        private byte m_lobbyShortcutsTicked;
        private ulong m_pendingLobbyId;
        private float m_time;
        private bool m_isLobbyClaimed = true;
        private float m_nextLobbyOwnerCheckTime;
        private bool m_returnToMenuRequested;
        private WKTSessionEndReason m_pendingEndReason;
        private bool m_restartPending;
        private GamemodeId m_restartGamemodeId;
        private float m_restartTime = float.MaxValue;
        private M_Gamemode? m_bufferedRunGamemode;
        private bool m_localReady;
        private float m_countdownEnd = float.MaxValue;
        private string m_countdownToken = string.Empty;
        private int m_countdownCount;
        private bool m_picking;
        private bool m_lobbyPicking;
        private readonly List<string> m_memberNames = new(WKTLobbyConsts.MAX_PLAYERS);
        private bool m_isPingLocationPublished;
        private float m_nextPingLocationTime;
        private float m_joinStartTime = float.NegativeInfinity;
        private string m_joinCode = string.Empty;
        private string m_lobbyJoinCode = string.Empty;

        public NetworkMode Mode { get; private set; }
        public WKTPlayer? HostPlayer => Mode switch {
            NetworkMode.Host => m_server?.HostPlayer,
            NetworkMode.Client => m_client?.HostPlayer,
            _ => null
        };
        public WKTMessageDispatcher Messages { get; } = new(s_logError);
        public WKTPlayer? LocalPlayer => Mode switch {
            NetworkMode.Host => m_server?.HostPlayer,
            NetworkMode.Client => m_client?.LocalPlayer,
            _ => null
        };
        public WKTProgressionProfile? SharedProgression => Mode == NetworkMode.Host ? m_server?.SharedProgression : null;
        public WKTSession Session { get; } = new();
        internal WKTPings Pings { get; private set; } = null!;
        public bool IsMultiplayerRun => Session.IsMultiplayerRun(Mode);
        internal int AwaitingReconnectCount => Mode == NetworkMode.Host && m_server != null ? m_server.AwaitingReconnectCount : 0;
        public bool IsLocalReady => m_localReady;
        public float CountdownLeft => m_countdownEnd == float.MaxValue ? -1f : Mathf.Max(0f, m_countdownEnd - m_time);
        public bool LobbyPicking => Mode switch {
            NetworkMode.Host => m_picking,
            NetworkMode.Client => m_lobbyPicking,
            _ => false
        };
        public string LobbyJoinCode => Mode switch {
            NetworkMode.Host => m_joinCode,
            NetworkMode.Client => m_lobbyJoinCode,
            _ => string.Empty
        };
        public bool IsJoiningLobby => m_time - m_joinStartTime < c_join_timeout;
        public string GameVersion => m_gameVersion;

        public void Initialize() {
            m_gameVersion = Application.version;
            SteamNetworkingUtils.InitRelayNetworkAccess();
            WKT.Instance.Logger.LogInfo("Initialized Steam relay network access.");
            SteamFriends.OnGameLobbyJoinRequested += OnGameLobbyJoinRequested;
            SteamMatchmaking.OnLobbyCreated += OnLobbyCreated;
            SteamMatchmaking.OnLobbyEntered += OnLobbyEntered;
            SteamMatchmaking.OnLobbyDataChanged += OnLobbyDataChanged;
            SteamMatchmaking.OnLobbyMemberDataChanged += OnLobbyMemberDataChanged;
            SteamMatchmaking.OnLobbyMemberLeave += OnLobbyMemberLeft;
            SteamMatchmaking.OnLobbyMemberDisconnected += OnLobbyMemberLeft;
            Pings = new WKTPings(this);
            Messages.Register(WKTMessageId.PlayerPings, Pings.OnPings);
            Messages.Register(WKTMessageId.StartRun, OnStartRunMessage);
            Messages.Register(WKTMessageId.ReturnToLobby, OnReturnToLobbyMessage);
            Messages.Register(WKTMessageId.RestartRun, OnRestartRunMessage);
            Messages.Register(WKTMessageId.BanList, OnBanListMessage);
            if (WKTLobbyData.TryGetConnectLobbyId(Environment.GetCommandLineArgs(), out m_pendingLobbyId))
                WKT.Instance.Logger.LogInfo($"Launched from a Steam invite. Joining lobby with id {m_pendingLobbyId} once the main menu loads.");
        }

        public void Dispose() {
            SteamMatchmaking.OnLobbyCreated -= OnLobbyCreated;
            SteamFriends.OnGameLobbyJoinRequested -= OnGameLobbyJoinRequested;
            SteamMatchmaking.OnLobbyEntered -= OnLobbyEntered;
            SteamMatchmaking.OnLobbyDataChanged -= OnLobbyDataChanged;
            SteamMatchmaking.OnLobbyMemberDataChanged -= OnLobbyMemberDataChanged;
            SteamMatchmaking.OnLobbyMemberLeave -= OnLobbyMemberLeft;
            SteamMatchmaking.OnLobbyMemberDisconnected -= OnLobbyMemberLeft;
            Stop();
            OnPlayerConnected = default;
            OnPlayerDisconnected = default;
            OnRejected = default;
            OnPlayerMemberDataChanged = default;
            OnHostChanged = default;
            Messages.Clear();
        }

        public void Update(float realtime) {
            m_time = realtime;
            if (m_server != null) {
                m_server.Tick(realtime);
                m_socket?.Receive();
            }
            if (m_client != null)
                m_connection?.Receive();
            if (m_stopRequested) {
                Stop();
                if (m_returnToMenuRequested)
                    ReturnToMainMenu();
                return;
            }
            if (m_migration.IsActive)
                UpdateMigration();
            UpdateLobbyOwnership();
            UpdatePingLocation();
            UpdateReadyCountdown();
            Pings.Update(realtime);
            if (m_restartPending && m_time >= m_restartTime)
                ContinueRestart();
        }

        public WKTSessionEndReason ConsumeEndReason() {
            var reason = m_pendingEndReason;
            m_pendingEndReason = WKTSessionEndReason.None;
            return reason;
        }

        public void StartHost() {
            if (Mode != NetworkMode.None) {
                WKT.Instance.Logger.LogError("Cannot start host. The network is already active.");
                return;
            }
            if (!WKTPlugin.IsMultiplayerAvailable) {
                WKT.Instance.Logger.LogError("Cannot start host. Multiplayer is disabled because a critical patch failed.");
                return;
            }
            WKT.Instance.Logger.LogInfo("Starting host.");
            m_nextMode = NetworkMode.Host;
            m_socket = SteamNetworkingSockets.CreateRelaySocket<SocketManager>();
            WKTProgressionProfileBuilder.BuildLocal(m_localProfile, WKT.Instance.Logger);
            CreateServer();
            WKT.Instance.Logger.LogInfo("Started host via Steam relay.");
            SteamMatchmaking.CreateLobbyAsync(WKTLobbyConsts.MAX_PLAYERS);
            Mode = NetworkMode.Host;
        }

        public void StartClient(string ip) {
            if (Mode != NetworkMode.None) {
                WKT.Instance.Logger.LogError("Cannot start client. The network is already active.");
                return;
            }
            if (!WKTPlugin.IsMultiplayerAvailable) {
                WKT.Instance.Logger.LogError("Cannot start client. Multiplayer is disabled because a critical patch failed.");
                return;
            }
            WKT.Instance.Logger.LogInfo("Starting client.");
            m_nextMode = NetworkMode.Client;
            m_connection = SteamNetworkingSockets.ConnectRelay<ConnectionManager>(ulong.Parse(ip));
            WKTProgressionProfileBuilder.BuildLocal(m_localProfile, WKT.Instance.Logger);
            m_client = new WKTClient(Messages, m_gameVersion, WKTPlugin.VERSION, m_localProfile, s_logInfo);
            m_client.PlayerConnectedEvent += p => OnPlayerConnected?.Invoke(p);
            m_client.PlayerDisconnectedEvent += p => OnPlayerDisconnected?.Invoke(p);
            m_client.RejectedEvent += OnClientRejected;
            m_client.DisconnectedEvent += OnClientDisconnected;
            m_client.HostMigrateEvent += BeginMigration;
            m_client.HostChangedEvent += OnClientHostChanged;
            m_client.Attach(m_connection);
            m_connection.Interface = m_client;
            Mode = NetworkMode.Client;
            OnClientStarted?.Invoke();
        }

        public void Stop() {
            m_stopRequested = false;
            if (Mode == NetworkMode.None) return;
            OnNetworkStopping?.Invoke();
            TryHandOverHost();
            m_migration.Clear();
            ClearRestart();
            m_isLobbyClaimed = true;
            Session.End();
            m_modifiers.Clear();
            m_lobbyModifierMask = 0;
            m_playMode = default;
            m_lobbyPlayMode = default;
            m_gooFollow = default;
            m_lobbyGooFollow = default;
            m_orbRadius = OrbRadiusId.Medium;
            m_lobbyOrbRadius = OrbRadiusId.Medium;
            m_playerCollision = PlayerCollisionId.Soft;
            m_lobbyPlayerCollision = PlayerCollisionId.Soft;
            m_lobbyShortcutsAvailable = 0;
            m_lobbyShortcutsTicked = 0;
            m_lobbyTrinkets.Clear();
            m_localReady = false;
            m_countdownEnd = float.MaxValue;
            m_countdownToken = string.Empty;
            m_picking = false;
            m_lobbyPicking = false;
            m_isPingLocationPublished = false;
            m_nextPingLocationTime = 0f;
            m_joinCode = string.Empty;
            m_lobbyJoinCode = string.Empty;
            Pings.Clear();
            m_knownBans.Clear();
            m_nextMode = NetworkMode.None;
            if (m_lobbyExists) {
                m_lobby.Leave();
                m_lobbyExists = false;
                WKT.Instance.Logger.LogInfo($"Left Steam lobby with id {m_lobby.Id}.");
                m_lobby = default;
            }
            if (m_socket != null) {
                m_socket.Close();
                m_socket = null;
                m_server?.ClearEvents();
                m_server = null;
                WKT.Instance.Logger.LogInfo("Stopped host.");
            }
            if (m_connection != null || m_client != null) {
                CloseConnection();
                m_client?.ClearEvents();
                m_client = null;
                WKT.Instance.Logger.LogInfo("Stopped client.");
            }
            SteamFriends.SetRichPresence(connect_rich_presence, null);
            Mode = NetworkMode.None;
        }

        internal bool HandlePlayRequest(M_Gamemode? gamemode) {
            var isMultiplayerGamemode = WKTMultiplayerGamemodes.TryGetId(gamemode, out var gamemodeId);
            switch (WKTPlayRequest.Decide(Mode, isMultiplayerGamemode)) {
                case WKTPlayAction.RunOriginal:
                    return true;
                case WKTPlayAction.LeaveLobbyThenRunOriginal:
                    WKT.Instance.Logger.LogInfo("Playing a singleplayer gamemode. Leaving the multiplayer session first.");
                    Stop();
                    return true;
                case WKTPlayAction.Block:
                    WKT.Instance.Logger.LogInfo("Only the host can start a multiplayer run.");
                    return false;
                case WKTPlayAction.StartMultiplayerRun:
                    TryStartHostRun(gamemode!, gamemodeId);
                    return false;
                default:
                    return false;
            }
        }

        internal void JoinPendingLobby() {
            if (m_pendingLobbyId == 0) return;
            var lobbyId = m_pendingLobbyId;
            m_pendingLobbyId = 0;
            HandleJoinRequest(lobbyId);
        }

        internal void EndRun() {
            Session.End();
            if (m_server != null) {
                m_server.IsRunInProgress = false;
                PublishLobbyInRun();
            }
            SetLocalReady(false);
            StopCountdown();
            if (Mode == NetworkMode.Host && m_lobbyExists)
                SetLobbyPicking(false);
            if (m_restartPending)
                m_restartTime = m_time + c_restart_menu_delay;
        }

        internal void ReturnAllToLobby() {
            if (Mode != NetworkMode.Host || !IsMultiplayerRun) return;
            WKT.Instance.Logger.LogInfo("Taking every player back to the lobby.");
            Broadcast(BeginMessage(WKTMessageId.ReturnToLobby), SendType.Reliable);
            ReturnToMainMenu();
        }

        internal void RestartRunForAll() {
            if (Mode != NetworkMode.Host || !IsMultiplayerRun || m_restartPending) return;
            WKT.Instance.Logger.LogInfo("Restarting the run for every player.");
            m_restartPending = true;
            m_restartGamemodeId = Session.Run.Gamemode;
            Broadcast(BeginMessage(WKTMessageId.RestartRun), SendType.Reliable);
            ReturnToMainMenu();
        }

        internal void DisconnectAndReturnToMenu() {
            Stop();
            ReturnToMainMenu();
        }

        public void SetLobbyVisibility(LobbyVisibilityId visibilityId) {
            WKT.Instance.Logger.LogInfo("Attempting to set Steam lobby visibility. " +
                $"Mode is {m_nextMode}. Lobby is {(m_lobbyExists ? "valid" : "invalid")}.");
            if (m_nextMode != NetworkMode.Host) return;
            if (!m_lobbyExists) return;
            switch (visibilityId) {
                case LobbyVisibilityId.InviteOnly:
                    m_lobby.SetPrivate();
                    break;
                case LobbyVisibilityId.FriendsOnly:
                    m_lobby.SetFriendsOnly();
                    break;
                case LobbyVisibilityId.Public:
                case LobbyVisibilityId.JoinCode:
                    m_lobby.SetPublic();
                    break;
            }
            m_lobby.SetData(WKTLobbyConsts.KEY_LISTED, visibilityId == LobbyVisibilityId.Public ? "1" : string.Empty);
            WKT.Instance.Logger.LogInfo($"Set Steam lobby visibility to {visibilityId}.");
            if (visibilityId == LobbyVisibilityId.JoinCode && m_joinCode.Length == 0)
                AssignJoinCode();
        }

        private async void AssignJoinCode() {
            var lobbyId = m_lobby.Id;
            var code = string.Empty;
            for (var attempt = 0; attempt < c_join_code_attempts; attempt++) {
                code = WKTLobbyData.FormatJoinCode(s_joinCodeRandom.Next(WKTLobbyConsts.JOIN_CODE_COUNT));
                try {
                    if (await FindJoinCodeLobbyAsync(code) == null) break;
                }
                catch (Exception e) {
                    WKT.Instance.Logger.LogWarning($"Could not check whether join code {code} is taken: {e.Message}");
                    break;
                }
            }
            if (!m_lobbyExists || m_lobby.Id != lobbyId || m_nextMode != NetworkMode.Host) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_JOIN_CODE, code);
            m_joinCode = code;
            WKT.Instance.Logger.LogInfo($"Set the lobby's join code to {code}.");
            OnLobbyJoinCodeChanged?.Invoke();
        }

        public static async System.Threading.Tasks.Task<Lobby?> FindJoinCodeLobbyAsync(string code) {
            var lobbies = await SteamMatchmaking.LobbyList
                .FilterDistanceWorldwide()
                .WithKeyValue(WKTLobbyConsts.KEY_MOD, WKTLobbyConsts.MOD_ID)
                .WithKeyValue(WKTLobbyConsts.KEY_JOIN_CODE, code)
                .WithMaxResults(1)
                .RequestAsync();
            return lobbies != null && lobbies.Length > 0 ? lobbies[0] : null;
        }

        public void PublishLocalVoices() {
            if (m_lobbyExists)
                PublishLocalVoices(m_lobby);
        }

        public bool HasVoiceChatOff(WKTPlayer player) => GetMemberData(player, WKTLobbyConsts.KEY_VOICE_CHAT_OFF) == "1";

        public string? GetMemberData(WKTPlayer player, string key) => m_lobbyExists ? m_lobby.GetMemberData(player.friend, key) : null;

        public void OpenInviteOverlay() {
            if (!m_lobbyExists) {
                WKT.Instance.Logger.LogError("Cannot invite friends. Lobby does not exist.");
                return;
            }
            SteamFriends.OpenGameInviteOverlay(m_lobby.Id);
        }

        public bool HasLobbyModifier(ModifierId modifierId) => Mode switch {
            NetworkMode.Host => m_modifiers.Contains(modifierId),
            NetworkMode.Client => (m_lobbyModifierMask & WKTRunStart.GetModifierBit(modifierId)) != 0,
            _ => false
        };

        public PlayModeId LobbyPlayMode => Mode switch {
            NetworkMode.Host => m_playMode,
            NetworkMode.Client => m_lobbyPlayMode,
            _ => WKT.Instance.Settings.LocalPlayModeId
        };

        public GooFollowId LobbyGooFollow => Mode switch {
            NetworkMode.Host => m_gooFollow,
            NetworkMode.Client => m_lobbyGooFollow,
            _ => WKT.Instance.Settings.LocalGooFollowId
        };

        public OrbRadiusId LobbyOrbRadius => Mode switch {
            NetworkMode.Host => m_orbRadius,
            NetworkMode.Client => m_lobbyOrbRadius,
            _ => WKT.Instance.Settings.LocalOrbRadiusId
        };

        public PlayerCollisionId LobbyPlayerCollision => Mode switch {
            NetworkMode.Host => m_playerCollision,
            NetworkMode.Client => m_lobbyPlayerCollision,
            _ => WKT.Instance.Settings.LocalPlayerCollisionId
        };

        public byte LobbyShortcutsAvailable => Mode switch {
            NetworkMode.Host => m_server != null ? WKTShortcuts.GetAvailableMask(m_server.SharedProgression) : (byte)0,
            NetworkMode.Client => (byte)(m_lobbyShortcutsAvailable & WKTShortcuts.GetAvailableMask(m_localProfile)),
            _ => 0
        };

        public byte LobbyShortcutsTicked => Mode switch {
            NetworkMode.Host => WKTShortcuts.GetTicked(LobbyShortcutsAvailable, WKT.Instance.Settings.LocalUntickedShortcuts),
            NetworkMode.Client => (byte)(m_lobbyShortcutsTicked & LobbyShortcutsAvailable),
            _ => 0
        };

        public IEnumerable<WKTPlayer> GetPlayersEnumerable() => Mode switch {
            NetworkMode.Host => m_server?.GetPlayersEnumerable() ?? Enumerable.Empty<WKTPlayer>(),
            NetworkMode.Client => m_client?.GetPlayersEnumerable() ?? Enumerable.Empty<WKTPlayer>(),
            _ => Enumerable.Empty<WKTPlayer>()
        };

        public bool TryGetPlayer(byte id, out WKTPlayer? player) {
            player = null;
            return Mode switch {
                NetworkMode.Host => m_server != null && m_server.TryGetPlayer(id, out player!),
                NetworkMode.Client => m_client != null && m_client.TryGetPlayer(id, out player!),
                _ => false
            };
        }

        public NetDataWriter BeginMessage(WKTMessageId id) {
            WKTMessageDispatcher.BeginMessage(m_writer, id);
            return m_writer;
        }

        public void SendToHost(NetDataWriter writer, SendType sendType) => m_client?.Send(writer, sendType);

        public void SendToPlayer(WKTPlayer player, NetDataWriter writer, SendType sendType) => m_server?.Send(player, writer, sendType);

        public void Broadcast(NetDataWriter writer, SendType sendType, WKTPlayer? except = null) =>
            m_server?.Broadcast(writer, sendType, except);

        public void SetLobbyGamemode(GamemodeId gamemodeId) {
            if (!CanSetLobbyData()) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_GAMEMODE, gamemodeId.ToString());
            WKT.Instance.Logger.LogInfo($"Set gamemode to {gamemodeId} in lobby data.");
        }

        public void SetLobbyPlayMode(PlayModeId playModeId) {
            if (!CanSetLobbyData()) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_PLAY_MODE, playModeId.ToString());
            WKT.Instance.Logger.LogInfo($"Set play mode to {playModeId} in lobby data.");
            if (m_playMode == playModeId) return;
            m_playMode = playModeId;
            OnLobbyPlayModeChanged?.Invoke();
        }

        public void SetLobbyGooFollow(GooFollowId gooFollowId) {
            if (!CanSetLobbyData()) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_GOO_FOLLOW, gooFollowId.ToString());
            WKT.Instance.Logger.LogInfo($"Set goo follow to {gooFollowId} in lobby data.");
            if (m_gooFollow == gooFollowId) return;
            m_gooFollow = gooFollowId;
            OnLobbyGooFollowChanged?.Invoke();
        }

        public void SetLobbyOrbRadius(OrbRadiusId orbRadiusId) {
            if (!CanSetLobbyData()) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_ORB_RADIUS, orbRadiusId.ToString());
            WKT.Instance.Logger.LogInfo($"Set orb radius to {orbRadiusId} in lobby data.");
            if (m_orbRadius == orbRadiusId) return;
            m_orbRadius = orbRadiusId;
            OnLobbyOrbRadiusChanged?.Invoke();
        }

        public void SetLobbyPlayerCollision(PlayerCollisionId playerCollisionId) {
            if (!CanSetLobbyData()) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_PLAYER_COLLISION, playerCollisionId.ToString());
            WKT.Instance.Logger.LogInfo($"Set player collision to {playerCollisionId} in lobby data.");
            if (m_playerCollision == playerCollisionId) return;
            m_playerCollision = playerCollisionId;
            OnLobbyPlayerCollisionChanged?.Invoke();
        }

        public void KickPlayer(WKTPlayer player) => RemovePlayer(player, false);

        public void BanPlayer(WKTPlayer player) => RemovePlayer(player, true);

        private void RemovePlayer(WKTPlayer player, bool ban) {
            if (Mode != NetworkMode.Host || m_server == null || !m_server.KickPlayer(player, ban)) return;
            WKT.Instance.Logger.LogInfo($"{(ban ? "Banned" : "Kicked")} player {player.Id} ({player.friend.Id}).");
            WKTChat.PostEvent($"{WKTChatText.PlayerName(player.Id, player.friend.Name)} was {(ban ? "banned" : "kicked")}.");
            if (ban)
                Broadcast(WriteBans(m_server.Banned), SendType.Reliable);
        }

        private NetDataWriter WriteBans(IReadOnlyCollection<ulong> bans) {
            var writer = BeginMessage(WKTMessageId.BanList);
            var count = Math.Min(bans.Count, byte.MaxValue);
            writer.Put((byte)count);
            foreach (var steamId in bans) {
                if (count-- == 0) break;
                writer.Put(steamId);
            }
            return writer;
        }

        private void OnBanListMessage(WKTPlayer sender, NetDataReader reader) {
            if (Mode != NetworkMode.Client || !sender.IsHost || !reader.TryGetByte(out var count)) return;
            m_knownBans.Clear();
            for (var i = 0; i < count && reader.TryGetULong(out var steamId); i++)
                m_knownBans.Add(steamId);
        }

        public void SetLobbyPicking(bool picking) {
            if (!CanSetLobbyData()) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_PICKING, picking ? "1" : string.Empty);
            if (m_picking == picking) return;
            m_picking = picking;
            WKT.Instance.Logger.LogInfo(picking ? "Took the lobby to the trinket screen." : "Took the lobby back from the trinket screen.");
            OnLobbyPickingChanged?.Invoke();
        }

        public void SetLocalReady(bool ready) {
            if (!m_lobbyExists) return;
            m_lobby.SetMemberData(WKTLobbyConsts.KEY_READY, ready ? "1" : "0");
            if (m_localReady == ready) return;
            m_localReady = ready;
            OnReadyChanged?.Invoke();
        }

        public int CountReady(out int total) {
            total = 0;
            var ready = 0;
            var local = LocalPlayer;
            foreach (var player in GetPlayersEnumerable()) {
                total++;
                if (player == local ? m_localReady : GetMemberData(player, WKTLobbyConsts.KEY_READY) == "1")
                    ready++;
            }
            return ready;
        }

        private void UpdateReadyCountdown() {
            if (Mode != NetworkMode.Host || m_server == null || !m_lobbyExists) return;
            var counting = m_countdownEnd != float.MaxValue;
            if (m_server.IsRunInProgress || !m_picking || SceneManager.GetActiveScene().name != WKTSceneConsts.MAIN_MENU) {
                if (counting)
                    StopCountdown();
                return;
            }
            var ready = CountReady(out var total);
            switch (WKTReadyCheck.Step(ready, total, counting, m_time, m_countdownEnd)) {
                case WKTReadyStep.Start:
                    m_countdownEnd = m_time + WKTLobbyConsts.READY_COUNTDOWN;
                    m_countdownToken = (++m_countdownCount).ToString();
                    m_lobby.SetData(WKTLobbyConsts.KEY_COUNTDOWN, m_countdownToken);
                    WKT.Instance.Logger.LogInfo("Everyone is ready. Starting the run in a moment.");
                    OnReadyChanged?.Invoke();
                    break;
                case WKTReadyStep.Cancel:
                    StopCountdown();
                    break;
                case WKTReadyStep.Launch:
                    StopCountdown();
                    LaunchReadyRun();
                    break;
            }
        }

        private void LaunchReadyRun() {
            var gamemodeId = WKT.Instance.Settings.LocalSelectedGamemodeId;
            if (WKTMultiplayerGamemodes.TryGet(gamemodeId, out var gamemode) && TryStartHostRun(gamemode, gamemodeId)) return;
            WKTToast.Show("The run could not start.");
            SetLocalReady(false);
        }

        private void StopCountdown() {
            var wasCounting = m_countdownEnd != float.MaxValue;
            m_countdownEnd = float.MaxValue;
            if (Mode == NetworkMode.Host && m_lobbyExists && m_nextMode == NetworkMode.Host)
                m_lobby.SetData(WKTLobbyConsts.KEY_COUNTDOWN, string.Empty);
            if (wasCounting)
                OnReadyChanged?.Invoke();
        }

        public void SetLobbyShortcutTicked(ShortcutId id, bool ticked) {
            if (!CanSetLobbyData()) return;
            var settings = WKT.Instance.Settings;
            var unticked = WKTShortcuts.SetUnticked(settings.LocalUntickedShortcuts, id, ticked);
            if (unticked == settings.LocalUntickedShortcuts) return;
            settings.LocalUntickedShortcuts = unticked;
            WKT.Instance.Logger.LogInfo((ticked ? "Ticked" : "Unticked") + " shortcut " + id + ".");
            PublishLobbyShortcuts();
        }

        private void PublishLobbyShortcuts() {
            if (!m_lobbyExists || m_nextMode != NetworkMode.Host || m_server == null) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_SHORTCUTS_AVAILABLE, WKTLobbyData.FormatShortcutMask(LobbyShortcutsAvailable, m_sb));
            m_lobby.SetData(WKTLobbyConsts.KEY_SHORTCUTS, WKTLobbyData.FormatShortcutMask(LobbyShortcutsTicked, m_sb));
            OnLobbyShortcutsChanged?.Invoke();
            PublishLobbyTrinkets();
        }

        private void PublishLobbyTrinkets() {
            if (m_server == null || !WKTMultiplayerGamemodes.TryGet(GamemodeId.Campaign, out var gamemode)) return;
            WKTTrinkets.GetAvailable(gamemode.availableTrinkets, m_server.SharedProgression, m_trinketScratch);
            m_lobby.SetData(WKTLobbyConsts.KEY_TRINKETS_AVAILABLE, WKTTrinkets.FormatNames(m_trinketScratch, m_sb));
            m_trinketScratch.Clear();
            OnLobbyTrinketsChanged?.Invoke();
        }

        public bool IsLobbyTrinketAvailable(Trinket trinket) {
            switch (Mode) {
                case NetworkMode.Host:
                    var unlock = trinket.progressionUnlock;
                    return m_server != null && WKTTrinkets.IsAvailable(unlock != null ? unlock.id : null, unlock != null, m_server.SharedProgression.HasUnlock);
                case NetworkMode.Client:
                    return m_lobbyTrinkets.Contains(trinket.name);
                default:
                    return trinket.IsUnlocked();
            }
        }

        public void AddLobbyModifier(ModifierId modifierId) {
            if (!CanSetLobbyData()) return;
            if (!m_modifiers.Add(modifierId)) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_MODIFIER, GetModifierString());
            WKT.Instance.Logger.LogInfo($"Added modifier {modifierId} to lobby data.");
            OnLobbyModifiersChanged?.Invoke();
        }

        public void AddLobbyModifiers(IEnumerable<ModifierId> modifierIds) {
            if (!CanSetLobbyData()) return;
            var addedAny = false;
            foreach (var modifierId in modifierIds) {
                if (!m_modifiers.Add(modifierId)) continue;
                addedAny = true;
                WKT.Instance.Logger.LogInfo($"Added modifier {modifierId} to lobby data.");
            }
            if (!addedAny) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_MODIFIER, GetModifierString());
            OnLobbyModifiersChanged?.Invoke();
        }

        public void RemoveLobbyModifier(ModifierId modifierId) {
            if (!CanSetLobbyData()) return;
            if (!m_modifiers.Remove(modifierId)) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_MODIFIER, GetModifierString());
            WKT.Instance.Logger.LogInfo($"Removed modifier {modifierId} from lobby data.");
            OnLobbyModifiersChanged?.Invoke();
        }

        private string GetModifierString() {
            if (m_modifiers.Count == 0) return string.Empty;
            foreach (var modifier in m_modifiers)
                m_sb.Append($"{modifier},");
            var str = m_sb.ToString();
            m_sb.Clear();
            return str;
        }

        private bool CanSetLobbyData() {
            if (!m_lobbyExists) {
                WKT.Instance.Logger.LogError("Cannot set lobby data. Lobby does not exist.");
                return false;
            }
            if (m_nextMode != NetworkMode.Host) {
                WKT.Instance.Logger.LogError("Cannot set lobby data. Local player is not the host.");
                return false;
            }
            return true;
        }

        private void RequestStop() => m_stopRequested = true;

        private void ContinueRestart() {
            var gamemodeId = m_restartGamemodeId;
            var bufferedGamemode = m_bufferedRunGamemode;
            ClearRestart();
            if (SceneManager.GetActiveScene().name != WKTSceneConsts.MAIN_MENU) return;
            switch (Mode) {
                case NetworkMode.Host when WKTMultiplayerGamemodes.TryGet(gamemodeId, out var gamemode):
                    TryStartHostRun(gamemode, gamemodeId);
                    break;
                case NetworkMode.Host:
                    WKT.Instance.Logger.LogError($"Cannot restart the run. Gamemode {gamemodeId} is unavailable.");
                    break;
                case NetworkMode.Client when bufferedGamemode != null:
                    StartClientRun(bufferedGamemode);
                    break;
            }
        }

        private void ClearRestart() {
            m_restartPending = false;
            m_restartTime = float.MaxValue;
            m_bufferedRunGamemode = null;
        }

        private void EndSession(WKTSessionEndReason reason) {
            if (m_pendingEndReason == WKTSessionEndReason.None)
                m_pendingEndReason = reason;
            m_returnToMenuRequested = SceneManager.GetActiveScene().name != WKTSceneConsts.MAIN_MENU;
            WKT.Instance.Logger.LogInfo($"Session ended: {reason}.");
            RequestStop();
        }

        private void ReturnToMainMenu() {
            m_returnToMenuRequested = false;
            if (SceneManager.GetActiveScene().name == WKTSceneConsts.MAIN_MENU) return;
            WKT.Instance.Logger.LogInfo("Returning to the main menu.");
            CL_GameManager.gamemode = null;
            if (CL_GameManager.gMan != null)
                CL_GameManager.gMan.LoadScene(WKTSceneConsts.MAIN_MENU, false);
            else
                SceneManager.LoadScene(WKTSceneConsts.MAIN_MENU);
        }

        private void CreateServer() {
            m_server = new WKTServer(Messages, m_gameVersion, WKTPlugin.VERSION, m_localProfile, s_logInfo);
            m_server.PlayerConnectedEvent += p => {
                PublishLobbyMembers();
                if (m_server.Banned.Count != 0)
                    SendToPlayer(p, WriteBans(m_server.Banned), SendType.Reliable);
                OnPlayerConnected?.Invoke(p);
            };
            m_server.PlayerDisconnectedEvent += p => {
                PublishLobbyMembers();
                OnPlayerDisconnected?.Invoke(p);
            };
            m_server.SharedProgressionChangedEvent += PublishLobbyShortcuts;
            m_socket!.Interface = m_server;
        }

        private void CloseConnection() {
            if (m_connection == null) return;
            m_connection.Interface = null;
            m_connection.Close();
            m_connection = null;
            m_client?.Attach(null);
        }

        private void TryHandOverHost() {
            if (Mode != NetworkMode.Host || m_server == null || !m_server.TryHandOver(out var successor)) return;
            if (!m_lobbyExists) return;
            m_lobby.SetData(host_lobby_data, successor!.friend.Id.ToString());
            m_lobby.Owner = successor.friend;
        }

        private void OnClientDisconnected() {
            if (m_migration.IsActive) {
                m_migration.OnAttemptFailed(m_time);
                return;
            }
            if (m_client == null || !m_client.IsWelcomed || !m_client.TryPickSuccessor(out var successor)) {
                EndSession(WKTSessionEndReason.HostDisconnected);
                return;
            }
            BeginMigration(successor!);
        }

        private void BeginMigration(WKTPlayer successor) {
            if (m_client == null || !m_migration.TryBegin(successor, m_time)) return;
            WKT.Instance.Logger.LogInfo($"Host left. Player {successor.Id} ({successor.friend.Id}) takes over.");
        }

        private void UpdateMigration() {
            if (Mode != NetworkMode.Client || m_client == null) {
                m_migration.Clear();
                return;
            }
            switch (m_migration.Update(m_time, m_client.LocalPlayer)) {
                case WKTMigrationStep.Promote:
                    PromoteToHost();
                    break;
                case WKTMigrationStep.GiveUp:
                    WKT.Instance.Logger.LogError("Could not reach the new host.");
                    EndSession(WKTSessionEndReason.HostDisconnected);
                    break;
                case WKTMigrationStep.Connect:
                    ConnectToSuccessor(m_migration.Successor!);
                    break;
            }
        }

        private void ConnectToSuccessor(WKTPlayer successor) {
            CloseConnection();
            m_migration.OnAttemptStarted();
            m_client!.BeginReconnect();
            m_connection = SteamNetworkingSockets.ConnectRelay<ConnectionManager>(successor.friend.Id);
            m_client.Attach(m_connection);
            m_connection.Interface = m_client;
            WKT.Instance.Logger.LogInfo($"Connecting to the new host {successor.friend.Id}.");
        }

        private void OnClientHostChanged() {
            m_migration.Clear();
            OnHostChanged?.Invoke();
        }

        private void PromoteToHost() {
            var client = m_client!;
            var localPlayer = client.LocalPlayer!;
            var oldHost = client.HostPlayer!;
            m_migration.Clear();
            CloseConnection();
            client.ClearEvents();
            m_client = null;
            m_socket = SteamNetworkingSockets.CreateRelaySocket<SocketManager>();
            CreateServer();
            foreach (var steamId in m_knownBans)
                m_server!.Ban(steamId);
            m_knownBans.Clear();
            m_server!.AdoptSession(localPlayer, client.GetPlayersEnumerable(), oldHost.Id, m_time);
            m_server.IsRunInProgress = Session.IsRunActive;
            m_modifiers.Clear();
            WKTLobbyData.AddModifiers(m_lobbyModifierMask, m_modifiers);
            m_lobbyModifierMask = 0;
            m_playMode = m_lobbyPlayMode;
            m_lobbyPlayMode = default;
            m_gooFollow = m_lobbyGooFollow;
            m_lobbyGooFollow = default;
            m_orbRadius = m_lobbyOrbRadius;
            m_lobbyOrbRadius = OrbRadiusId.Medium;
            m_playerCollision = m_lobbyPlayerCollision;
            m_lobbyPlayerCollision = PlayerCollisionId.Soft;
            m_lobbyShortcutsAvailable = 0;
            m_lobbyShortcutsTicked = 0;
            m_lobbyTrinkets.Clear();
            m_picking = m_lobbyPicking;
            m_lobbyPicking = false;
            m_joinCode = m_lobbyJoinCode;
            m_lobbyJoinCode = string.Empty;
            m_countdownEnd = float.MaxValue;
            m_isLobbyClaimed = false;
            m_nextLobbyOwnerCheckTime = m_time;
            m_nextMode = NetworkMode.Host;
            Mode = NetworkMode.Host;
            WKT.Instance.Logger.LogInfo("Took over as host.");
            PublishLobbyShortcuts();
            OnPlayerDisconnected?.Invoke(oldHost);
            OnHostChanged?.Invoke();
        }

        private void UpdateLobbyOwnership() {
            if (!m_lobbyExists || m_time < m_nextLobbyOwnerCheckTime) return;
            m_nextLobbyOwnerCheckTime = m_time + WKTNetworkConsts.MIGRATION_RETRY_DELAY;
            var ownsLobby = m_lobby.IsOwnedBy(SteamClient.SteamId);
            switch (Mode) {
                case NetworkMode.Host when ownsLobby && !m_isLobbyClaimed:
                    m_isLobbyClaimed = true;
                    m_lobby.SetData(host_lobby_data, SteamClient.SteamId.ToString());
                    PublishLobbyMembers();
                    PublishLobbyInRun();
                    m_isPingLocationPublished = false;
                    m_nextPingLocationTime = m_time;
                    m_lobby.SetJoinable(true);
                    WKT.Instance.Logger.LogInfo($"Claimed Steam lobby with id {m_lobby.Id}.");
                    break;
                case NetworkMode.Client when ownsLobby:
                    var host = m_migration.Successor ?? m_client?.HostPlayer;
                    if (host == null || host.friend.Id == SteamClient.SteamId) break;
                    m_lobby.Owner = host.friend;
                    WKT.Instance.Logger.LogInfo($"Handed Steam lobby ownership to the host {host.friend.Id}.");
                    break;
            }
        }

        private void PublishLobbyMembers() {
            if (!m_lobbyExists || m_nextMode != NetworkMode.Host || m_server == null) return;
            var host = m_server.HostPlayer;
            if (host != null)
                m_memberNames.Add(host.friend.Name);
            foreach (var player in m_server.GetPlayersEnumerable()) {
                if (!player.IsHost)
                    m_memberNames.Add(player.friend.Name);
            }
            m_lobby.SetData(WKTLobbyConsts.KEY_MEMBERS, WKTLobbyData.FormatMemberNames(m_memberNames, m_sb));
            m_memberNames.Clear();
        }

        private void PublishLobbyInRun() {
            if (!m_lobbyExists || m_nextMode != NetworkMode.Host || m_server == null) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_IN_RUN, m_server.IsRunInProgress ? "1" : string.Empty);
        }

        private void UpdatePingLocation() {
            if (Mode != NetworkMode.Host || !m_lobbyExists || !m_isLobbyClaimed || m_isPingLocationPublished || m_time < m_nextPingLocationTime)
                return;
            m_nextPingLocationTime = m_time + c_ping_location_retry_delay;
            var location = SteamNetworkingUtils.LocalPingLocation;
            if (!location.HasValue) return;
            m_lobby.SetData(WKTLobbyConsts.KEY_PING_LOCATION, location.Value.ToString());
            m_isPingLocationPublished = true;
        }

        private void OnLobbyMemberLeft(Lobby lobby, Friend member) {
            if (!m_lobbyExists || lobby.Id != m_lobby.Id) return;
            if (Mode == NetworkMode.Host && m_server != null) {
                m_server.Kick(member.Id);
                return;
            }
            if (Mode != NetworkMode.Client || m_migration.IsActive || m_client?.HostPlayer is not { } host || host.friend.Id != member.Id) return;
            WKT.Instance.Logger.LogInfo($"Host {member.Name} left the lobby.");
            CloseConnection();
            OnClientDisconnected();
        }

        private bool TryStartHostRun(M_Gamemode gamemode, GamemodeId gamemodeId) {
            var logger = WKT.Instance.Logger;
            var hostPlayer = m_server?.HostPlayer;
            if (m_server == null || hostPlayer == null) {
                logger.LogError("Cannot start a multiplayer run. The host session is not ready yet.");
                return false;
            }
            if (m_server.AwaitingReconnectCount > 0) {
                logger.LogInfo("Cannot start a multiplayer run while players are still reconnecting.");
                return false;
            }
            var shared = m_server.SharedProgression;
            if (!shared.IsGamemodeUnlocked(gamemode.unlockAchievement)) {
                logger.LogInfo($"Cannot start {gamemode.gamemodeName}. Not every player has unlocked it.");
                return false;
            }
            m_runBuffer.Clear();
            m_runBuffer.Seed = UnityEngine.Random.Range(1, WKTRunStart.MAX_SEED);
            m_runBuffer.ClockTicks = DateTime.Now.Ticks;
            m_runBuffer.Gamemode = gamemodeId;
            m_runBuffer.PlayMode = m_playMode;
            m_runBuffer.GooFollow = m_gooFollow;
            m_runBuffer.OrbRadius = m_orbRadius;
            m_runBuffer.PlayerCollision = m_playerCollision;
            m_runBuffer.ShortcutMask = LobbyShortcutsTicked;
            foreach (var modifier in m_modifiers)
                m_runBuffer.SetModifier(modifier, WKTPlayModeDefaults.IsAvailable(m_playMode, modifier));
            for (var id = 0; id <= byte.MaxValue && m_runBuffer.SlotCount < m_server.PlayerCount; id++) {
                if (m_server.TryGetPlayer((byte)id, out _))
                    m_runBuffer.AddSlot((byte)id);
            }
            m_runBuffer.SharedProgression.CopyFrom(shared);
            if (!WKTRunStarter.TryStart(m_runBuffer, gamemode, hostPlayer.Id, Session)) return false;
            m_server.IsRunInProgress = true;
            PublishLobbyInRun();
            if (m_lobbyExists)
                SetLobbyPicking(false);
            var writer = BeginMessage(WKTMessageId.StartRun);
            Session.Run.Write(writer);
            m_server.Broadcast(writer, SendType.Reliable);
            logger.LogInfo($"Sent StartRun ({writer.Length} bytes) to {m_server.PlayerCount - 1} clients.");
            return true;
        }

        private void OnStartRunMessage(WKTPlayer sender, NetDataReader reader) {
            var logger = WKT.Instance.Logger;
            var localPlayer = m_client?.LocalPlayer;
            if (Mode != NetworkMode.Client || !sender.IsHost || localPlayer == null) return;
            if (!WKTRunStart.TryRead(reader, m_runBuffer)) {
                logger.LogError("Received a malformed StartRun. Leaving the session.");
                RequestStop();
                return;
            }
            if (!WKTMultiplayerGamemodes.TryGet(m_runBuffer.Gamemode, out var gamemode)) {
                logger.LogError($"Cannot start the host's run. Gamemode {m_runBuffer.Gamemode} is unavailable. Leaving the session.");
                RequestStop();
                return;
            }
            if (m_restartPending && SceneManager.GetActiveScene().name != WKTSceneConsts.MAIN_MENU) {
                m_bufferedRunGamemode = gamemode;
                logger.LogInfo("Received the restarted run before reaching the main menu. Starting it once there.");
                return;
            }
            StartClientRun(gamemode);
        }

        private void StartClientRun(M_Gamemode gamemode) {
            var localPlayer = m_client?.LocalPlayer;
            if (localPlayer != null && WKTRunStarter.TryStart(m_runBuffer, gamemode, localPlayer.Id, Session)) return;
            WKT.Instance.Logger.LogError("Cannot start the host's run. Leaving the session.");
            RequestStop();
        }

        private void OnReturnToLobbyMessage(WKTPlayer sender, NetDataReader reader) {
            if (Mode != NetworkMode.Client || !sender.IsHost) return;
            WKT.Instance.Logger.LogInfo("The host took every player back to the lobby.");
            WKTToast.Show("The host took everyone back to the lobby.");
            ReturnToMainMenu();
        }

        private void OnRestartRunMessage(WKTPlayer sender, NetDataReader reader) {
            if (Mode != NetworkMode.Client || !sender.IsHost) return;
            WKT.Instance.Logger.LogInfo("The host is restarting the run.");
            m_restartPending = true;
            if (SceneManager.GetActiveScene().name == WKTSceneConsts.MAIN_MENU)
                m_restartTime = m_time;
            else
                ReturnToMainMenu();
        }

        private void OnClientRejected(WKTRejectReason reason) {
            switch (reason) {
                case WKTRejectReason.Kicked:
                    WKTToast.Show("The host kicked you from the lobby.");
                    break;
                case WKTRejectReason.Banned:
                    WKTToast.Show("The host banned you from the lobby.");
                    break;
                case WKTRejectReason.RunInProgress:
                    WKTToast.Show("The game has already started.");
                    break;
            }
            OnRejected?.Invoke(reason);
            EndSession(WKTSessionEndReason.Rejected);
        }

        private void OnLobbyCreated(Result result, Lobby lobby) {
            if (result != Result.OK) {
                WKT.Instance.Logger.LogError($"Failed to create Steam lobby with result {result}.");
                return;
            }
            m_lobby = lobby;
            m_lobbyExists = true;
            m_lobby.SetData(host_lobby_data, SteamClient.SteamId.ToString());
            m_isLobbyClaimed = true;
            m_lobby.SetData(WKTLobbyConsts.KEY_MOD, WKTLobbyConsts.MOD_ID);
            m_lobby.SetData(WKTLobbyConsts.KEY_MOD_VERSION, WKTPlugin.VERSION);
            m_lobby.SetData(WKTLobbyConsts.KEY_GAME_VERSION, m_gameVersion);
            m_lobby.SetData(WKTLobbyConsts.KEY_NAME, WKTLobbyData.GetLobbyName(WKT.Instance.Settings.LocalLobbyName, SteamClient.Name));
            SetLobbyVisibility(WKT.Instance.Settings.LocalLobbyVisibilityId);
            SetLobbyGamemode(WKT.Instance.Settings.LocalSelectedGamemodeId);
            SetLobbyPlayMode(WKT.Instance.Settings.LocalPlayModeId);
            SetLobbyGooFollow(WKT.Instance.Settings.LocalGooFollowId);
            SetLobbyOrbRadius(WKT.Instance.Settings.LocalOrbRadiusId);
            SetLobbyPlayerCollision(WKT.Instance.Settings.LocalPlayerCollisionId);
            PublishLobbyShortcuts();
            m_lobby.SetJoinable(true);
            WKT.Instance.Logger.LogInfo($"Created Steam lobby with id {lobby.Id}.");
            OnHostStarted?.Invoke();
        }

        private void OnGameLobbyJoinRequested(Lobby lobby, SteamId steamId) {
            WKT.Instance.Logger.LogInfo("Handling Steam lobby join request.");
            HandleJoinRequest(lobby.Id);
        }

        private void HandleJoinRequest(SteamId lobbyId) {
            var isOnMainMenu = SceneManager.GetActiveScene().name == WKTSceneConsts.MAIN_MENU;
            var currentLobbyId = m_lobbyExists ? m_lobby.Id.Value : 0UL;
            switch (WKTLobbyJoinRequest.Decide(Mode, isOnMainMenu, lobbyId.Value, currentLobbyId)) {
                case WKTLobbyJoinAction.Ignore:
                    WKT.Instance.Logger.LogInfo($"Already in Steam lobby with id {lobbyId}.");
                    break;
                case WKTLobbyJoinAction.Defer:
                    m_pendingLobbyId = lobbyId;
                    WKT.Instance.Logger.LogInfo($"Joining Steam lobby with id {lobbyId} once back on the main menu.");
                    break;
                case WKTLobbyJoinAction.LeaveThenJoin:
                    WKT.Instance.Logger.LogInfo("Leaving the current session to join another lobby.");
                    Stop();
                    JoinLobby(lobbyId);
                    break;
                case WKTLobbyJoinAction.Join:
                    JoinLobby(lobbyId);
                    break;
            }
        }

        internal void JoinListedLobby(SteamId lobbyId) {
            if (IsJoiningLobby) return;
            HandleJoinRequest(lobbyId);
        }

        private void JoinLobby(SteamId lobbyId) {
            WKT.Instance.Logger.LogInfo($"Joining Steam lobby with id {lobbyId}.");
            m_joinStartTime = m_time;
            SteamMatchmaking.JoinLobbyAsync(lobbyId);
        }

        private static bool IsLocalMember(Lobby lobby) {
            var localId = SteamClient.SteamId;
            foreach (var member in lobby.Members)
                if (member.Id == localId) return true;
            return false;
        }

        private void OnLobbyEntered(Lobby lobby) {
            m_joinStartTime = float.NegativeInfinity;
            if (!IsLocalMember(lobby)) {
                WKT.Instance.Logger.LogError($"Could not enter Steam lobby with id {lobby.Id}.");
                if (Mode == NetworkMode.None)
                    WKTToast.Show("Could not join the lobby. It may be full or closed.");
                return;
            }
            WKT.Instance.Logger.LogInfo($"Entered Steam lobby with id {lobby.Id}.");
            PublishLocalVoices(lobby);
            if (m_nextMode == NetworkMode.Host)
                m_server?.CreateHostPlayer();
            if (Mode != NetworkMode.None)
                return;
            if (!WKTLobbyData.TryParseGamemode(lobby.GetData(WKTLobbyConsts.KEY_GAMEMODE), out var gamemodeId)) {
                WKT.Instance.Logger.LogError($"Leaving Steam lobby with id {lobby.Id}. It has no valid gamemode.");
                lobby.Leave();
                return;
            }
            if (!WKTLobbyData.TryParsePlayMode(lobby.GetData(WKTLobbyConsts.KEY_PLAY_MODE), out var playModeId)) {
                WKT.Instance.Logger.LogError($"Leaving Steam lobby with id {lobby.Id}. It has no valid play mode.");
                lobby.Leave();
                return;
            }
            WKT.Instance.Settings.LocalSelectedGamemodeId = gamemodeId;
            m_lobbyPlayMode = playModeId;
            m_lobbyGooFollow = WKTLobbyData.TryParseGooFollow(lobby.GetData(WKTLobbyConsts.KEY_GOO_FOLLOW), out var gooFollowId) ? gooFollowId : default;
            m_lobbyOrbRadius = WKTLobbyData.TryParseOrbRadius(lobby.GetData(WKTLobbyConsts.KEY_ORB_RADIUS), out var orbRadiusId) ? orbRadiusId : OrbRadiusId.Medium;
            m_lobbyPlayerCollision = WKTLobbyData.TryParsePlayerCollision(lobby.GetData(WKTLobbyConsts.KEY_PLAYER_COLLISION), out var playerCollisionId)
                ? playerCollisionId
                : PlayerCollisionId.Soft;
            m_lobbyModifierMask = WKTLobbyData.ParseModifierMask(lobby.GetData(WKTLobbyConsts.KEY_MODIFIER));
            m_lobbyShortcutsAvailable = WKTLobbyData.ParseShortcutMask(lobby.GetData(WKTLobbyConsts.KEY_SHORTCUTS_AVAILABLE));
            m_lobbyShortcutsTicked = WKTLobbyData.ParseShortcutMask(lobby.GetData(WKTLobbyConsts.KEY_SHORTCUTS));
            WKTTrinkets.ParseNames(lobby.GetData(WKTLobbyConsts.KEY_TRINKETS_AVAILABLE), m_lobbyTrinkets);
            m_lobbyPicking = lobby.GetData(WKTLobbyConsts.KEY_PICKING) == "1";
            m_countdownToken = lobby.GetData(WKTLobbyConsts.KEY_COUNTDOWN) ?? string.Empty;
            m_lobbyJoinCode = WKTLobbyData.TryParseJoinCode(lobby.GetData(WKTLobbyConsts.KEY_JOIN_CODE), out var joinCode) ? joinCode : string.Empty;
            m_lobby = lobby;
            m_lobbyExists = true;
            var hostId = m_lobby.GetData(host_lobby_data);
            StartClient(hostId);
        }

        private void PublishLocalVoices(Lobby lobby) {
            lobby.SetMemberData(WKTLobbyConsts.KEY_VOICES, WKTLobbyData.FormatVoiceIds(WKTVoiceCosmetics.GetLocalIds(), m_sb));
            var config = WKTPlugin.ModConfig;
            lobby.SetMemberData(WKTLobbyConsts.KEY_VOICE_CHAT_OFF, config != null && !config.VoiceEnabled.Value ? "1" : "0");
        }

        private void OnLobbyMemberDataChanged(Lobby lobby, Friend member) {
            if (!m_lobbyExists || lobby.Id != m_lobby.Id) return;
            OnReadyChanged?.Invoke();
            if (OnPlayerMemberDataChanged == null) return;
            foreach (var player in GetPlayersEnumerable()) {
                if (player.friend.Id != member.Id) continue;
                OnPlayerMemberDataChanged(player);
                return;
            }
        }

        private void ReadPicking(Lobby lobby) {
            var picking = lobby.GetData(WKTLobbyConsts.KEY_PICKING) == "1";
            if (picking == m_lobbyPicking) return;
            m_lobbyPicking = picking;
            OnLobbyPickingChanged?.Invoke();
        }

        private void ReadCountdown(Lobby lobby) {
            var token = lobby.GetData(WKTLobbyConsts.KEY_COUNTDOWN) ?? string.Empty;
            if (token == m_countdownToken) return;
            m_countdownToken = token;
            m_countdownEnd = token.Length > 0 ? m_time + WKTLobbyConsts.READY_COUNTDOWN : float.MaxValue;
            OnReadyChanged?.Invoke();
        }

        private void OnLobbyDataChanged(Lobby lobby) {
            if (Mode != NetworkMode.Client || !m_lobbyExists || lobby.Id != m_lobby.Id) return;
            if (WKTLobbyData.TryParsePlayMode(lobby.GetData(WKTLobbyConsts.KEY_PLAY_MODE), out var playModeId) &&
                playModeId != m_lobbyPlayMode) {
                m_lobbyPlayMode = playModeId;
                OnLobbyPlayModeChanged?.Invoke();
            }
            if (WKTLobbyData.TryParseGooFollow(lobby.GetData(WKTLobbyConsts.KEY_GOO_FOLLOW), out var gooFollowId) &&
                gooFollowId != m_lobbyGooFollow) {
                m_lobbyGooFollow = gooFollowId;
                OnLobbyGooFollowChanged?.Invoke();
            }
            if (WKTLobbyData.TryParseOrbRadius(lobby.GetData(WKTLobbyConsts.KEY_ORB_RADIUS), out var orbRadiusId) &&
                orbRadiusId != m_lobbyOrbRadius) {
                m_lobbyOrbRadius = orbRadiusId;
                OnLobbyOrbRadiusChanged?.Invoke();
            }
            if (WKTLobbyData.TryParsePlayerCollision(lobby.GetData(WKTLobbyConsts.KEY_PLAYER_COLLISION), out var playerCollisionId) &&
                playerCollisionId != m_lobbyPlayerCollision) {
                m_lobbyPlayerCollision = playerCollisionId;
                OnLobbyPlayerCollisionChanged?.Invoke();
            }
            var shortcutsAvailable = WKTLobbyData.ParseShortcutMask(lobby.GetData(WKTLobbyConsts.KEY_SHORTCUTS_AVAILABLE));
            var shortcutsTicked = WKTLobbyData.ParseShortcutMask(lobby.GetData(WKTLobbyConsts.KEY_SHORTCUTS));
            if (shortcutsAvailable != m_lobbyShortcutsAvailable || shortcutsTicked != m_lobbyShortcutsTicked) {
                m_lobbyShortcutsAvailable = shortcutsAvailable;
                m_lobbyShortcutsTicked = shortcutsTicked;
                OnLobbyShortcutsChanged?.Invoke();
            }
            WKTTrinkets.ParseNames(lobby.GetData(WKTLobbyConsts.KEY_TRINKETS_AVAILABLE), m_trinketScratch);
            if (!m_trinketScratch.SetEquals(m_lobbyTrinkets)) {
                m_lobbyTrinkets.Clear();
                m_lobbyTrinkets.UnionWith(m_trinketScratch);
                OnLobbyTrinketsChanged?.Invoke();
            }
            m_trinketScratch.Clear();
            ReadPicking(lobby);
            ReadCountdown(lobby);
            var joinCode = WKTLobbyData.TryParseJoinCode(lobby.GetData(WKTLobbyConsts.KEY_JOIN_CODE), out var parsedCode) ? parsedCode : string.Empty;
            if (joinCode != m_lobbyJoinCode) {
                m_lobbyJoinCode = joinCode;
                OnLobbyJoinCodeChanged?.Invoke();
            }
            var modifierMask = WKTLobbyData.ParseModifierMask(lobby.GetData(WKTLobbyConsts.KEY_MODIFIER));
            if (modifierMask == m_lobbyModifierMask) return;
            m_lobbyModifierMask = modifierMask;
            OnLobbyModifiersChanged?.Invoke();
        }
    }
}