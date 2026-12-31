using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Photon.Realtime;
using Fusion.Sockets;
using Shift.Core;
using Shift.Match;
using Shift.Movement;
using Shift.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Photon Fusion implementation of <see cref="INetworkService"/> and <see cref="ILobbyService"/>,
    /// in Host mode: the host's device is the state authority; the same code runs as a dedicated
    /// server later (GameMode.Server). Created once at startup and kept across scenes.
    /// </summary>
    public sealed class FusionNetworkService : MonoBehaviour, INetworkService, ILobbyService, IMapVoteService, IMatchView, IMatchActions, INetworkRunnerCallbacks
    {
        public static FusionNetworkService Instance { get; private set; }

        /// <summary>
        /// Online protocol version, appended to Photon's AppVersion so builds that can't play together
        /// never meet in matchmaking or by room code. "maps1": several map scenes, map votes
        /// (NetworkPlayer.MapVote) and the host moving the room between maps. Bump it whenever
        /// networked state or the scene list changes in a way older builds can't follow.
        /// </summary>
        public const string ProtocolVersion = "shelter1";

        private NetworkContent _content;
        private NetworkRunner _runner;
        private LocalInputCollector _collector;
        private readonly Dictionary<PlayerRef, NetworkObject> _spawned = new Dictionary<PlayerRef, NetworkObject>();
        private bool _sceneReady;
        private bool _leaving;
        private MatchRules _rules;

        public NetworkStatus Status { get; private set; } = NetworkStatus.Offline;
        public PeerRole Role { get; private set; } = PeerRole.None;
        public string RoomCode { get; private set; }
        public bool IsAuthority => _runner != null && _runner.IsServer;
        public NetworkRunner Runner => _runner;
        public LocalInputCollector Collector => _collector;

        public event Action<NetworkStatus> StatusChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("FusionNetworkService");
            DontDestroyOnLoad(go);
            go.AddComponent<FusionNetworkService>();
        }

        private void Awake()
        {
            Instance = this;
            _content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            _rules = _content != null && _content.matchSettings != null ? _content.matchSettings.ToRules() : new MatchRules();
            Services.Register<INetworkService>(this);
            Services.Register<ILobbyService>(this);
            Services.Register<IMapVoteService>(this);
            Services.Register<IMatchView>(this);
            Services.Register<IMatchActions>(this);
            NetworkPlayer.ChatShown += OnChatShown;
            if (HasArg("-shiftFastMatch"))
            {
                // Short phases for automated tests: 4 s hide, 25 s hunt, 12 s escape, 4 s results.
                _rules = new MatchRules { HidingSeconds = 4f, HuntingSeconds = 25f, EscapeSeconds = 12f, ResultsSeconds = 4f, MapEventIntervalSeconds = 10f, MapEventWarningSeconds = 2f };
            }
            NetworkPlayer.LocalSpawned += OnLocalPlayerSpawned;
        }

        private static bool HasArg(string name) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), name) >= 0;

        /// <summary>Host: replaces the match rules (tests).</summary>
        public void SetRules(MatchRules rules) => _rules = rules ?? new MatchRules();
        public MatchRules Rules => _rules;

        private void OnDestroy()
        {
            NetworkPlayer.LocalSpawned -= OnLocalPlayerSpawned;
            NetworkPlayer.ChatShown -= OnChatShown;
            if (Instance == this) Instance = null;
        }

        // ---------------- INetworkService ----------------

        public Task<SessionResult> HostPrivateAsync(int maxPlayers)
        {
            string code = Networking.RoomCode.Generate();
            return StartSession(GameMode.Host, Networking.RoomCode.ToSessionName(code), false, maxPlayers, code);
        }

        public Task<SessionResult> HostPublicAsync(int maxPlayers) =>
            StartSession(GameMode.Host, "shift-pub-" + Guid.NewGuid().ToString("N").Substring(0, 10), true, maxPlayers, null);

        public Task<SessionResult> JoinByCodeAsync(string code)
        {
            code = Networking.RoomCode.Normalize(code);
            if (!Networking.RoomCode.IsValid(code))
                return Task.FromResult(SessionResult.Failure("Room codes are 6 letters or numbers"));
            return StartSession(GameMode.Client, Networking.RoomCode.ToSessionName(code), false, 0, code);
        }

        public Task<SessionResult> QuickMatchAsync(int maxPlayers) =>
            StartSession(GameMode.AutoHostOrClient, null, true, maxPlayers, null);

        /// <summary>Private room with a chosen code (automated tests).</summary>
        public Task<SessionResult> HostPrivateWithCodeAsync(string code, int maxPlayers) =>
            StartSession(GameMode.Host, Networking.RoomCode.ToSessionName(code), false, maxPlayers, code);

        public async Task LeaveAsync()
        {
            if (_runner == null) { ReturnToTitle(); return; }
            _leaving = true;
            SetStatus(NetworkStatus.Disconnecting);
            await _runner.Shutdown();
            // OnShutdown cleans up and returns to the title screen.
        }

        private async Task<SessionResult> StartSession(GameMode mode, string sessionName, bool visible, int maxPlayers, string code)
        {
            if (_runner != null) return SessionResult.Failure("Already in a session");
            if (_content == null || _content.playerPrefab == null)
                return SessionResult.Failure("Network content missing. Run SHIFT ▸ Setup Project.");

            _leaving = false;
            _sceneReady = false;
            _spawned.Clear();
            SetStatus(NetworkStatus.Connecting);

            var go = new GameObject("NetworkRunner");
            DontDestroyOnLoad(go);
            _runner = go.AddComponent<NetworkRunner>();
            _runner.ProvideInput = true;
            _collector = go.AddComponent<LocalInputCollector>();
            var sceneManager = go.AddComponent<NetworkSceneManagerDefault>();
            _runner.AddCallbacks(this);

            // The host starts on the player's picked map; joining clients follow whatever the host loaded.
            var scene = new NetworkSceneInfo();
            scene.AddSceneRef(SceneRef.FromIndex(SceneIndexFor(MapCatalog.Selected.Id)), LoadSceneMode.Single, LocalPhysicsMode.None, true);

            int max = Mathf.Clamp(maxPlayers <= 0 ? _content.maxPlayers : maxPlayers, 2, 30);
            SessionMode.IsOnline = true;
            var result = await _runner.StartGame(new StartGameArgs
            {
                GameMode = mode,
                SessionName = sessionName,
                PlayerCount = max,
                IsVisible = visible,
                IsOpen = true,
                Scene = scene,
                SceneManager = sceneManager,
                CustomPhotonAppSettings = VersionedAppSettings(),
            });

            if (!result.Ok)
            {
                string message = Describe(result.ShutdownReason, result.ErrorMessage);
                CleanupRunner();
                SetStatus(NetworkStatus.Failed);
                SetStatus(NetworkStatus.Offline);
                return SessionResult.Failure(message);
            }

            Role = _runner.IsServer ? PeerRole.Host : PeerRole.Client;
            RoomCode = code;
            SetStatus(NetworkStatus.InLobbySession);
            return SessionResult.Success(code);
        }

        private static string Describe(ShutdownReason reason, string error)
        {
            switch (reason)
            {
                case ShutdownReason.GameNotFound: return "Room not found. Check the code.";
                case ShutdownReason.GameIsFull: return "That room is full.";
                case ShutdownReason.GameClosed: return "That room has already started.";
                case ShutdownReason.InvalidAuthentication: return "Photon App ID is invalid.";
                case ShutdownReason.MaxCcuReached: return "Server is busy. Try again soon.";
                case ShutdownReason.PhotonCloudTimeout:
                case ShutdownReason.ConnectionTimeout:
                case ShutdownReason.OperationTimeout: return "Connection timed out. Check your internet.";
                default: return string.IsNullOrEmpty(error) ? $"Couldn't connect ({reason})." : $"Couldn't connect ({reason}).";
            }
        }

        private void SetStatus(NetworkStatus s)
        {
            if (Status == s) return;
            Status = s;
            StatusChanged?.Invoke(s);
        }

        private void CleanupRunner()
        {
            if (_runner != null) Destroy(_runner.gameObject);
            _runner = null;
            _collector = null;
            _spawned.Clear();
            Role = PeerRole.None;
            RoomCode = null;
            SessionMode.IsOnline = false;
        }

        private void ReturnToTitle()
        {
            int title = _content != null ? _content.titleSceneBuildIndex : 0;
            if (SceneManager.GetActiveScene().buildIndex != title) SceneManager.LoadScene(title);
        }

        // ---------------- spawning ----------------

        private void SpawnPlayer(NetworkRunner runner, PlayerRef player)
        {
            if (_spawned.ContainsKey(player)) return;
            GetSpawnPose(_spawned.Count, out var pos, out var rot);
            var obj = runner.Spawn(_content.playerPrefab, pos, rot, player);
            runner.SetPlayerObject(player, obj);
            _spawned[player] = obj;
        }

        /// <summary>Players line up in rows of four at the spawn point.</summary>
        public static void GetSpawnPose(int index, out Vector3 position, out Quaternion rotation)
        {
            var spawn = GameObject.Find("SpawnPoint");
            Vector3 origin = spawn != null ? spawn.transform.position : Vector3.zero;
            rotation = spawn != null ? spawn.transform.rotation : Quaternion.identity;
            int col = index % 4, row = index / 4;
            position = origin + rotation * new Vector3((col - 1.5f) * 1.4f, 0.05f, -row * 1.6f);
        }

        private void OnLocalPlayerSpawned(NetworkPlayer player)
        {
            var hud = FindAnyObjectByType<GameHud>();
            var cam = FindAnyObjectByType<ThirdPersonCamera>();
            if (cam != null) cam.SetTarget(player.transform);
            if (hud != null) hud.AttachPlayer(player.Root);
            if (_collector != null) _collector.Bind(hud != null ? hud.Input : null, cam);
        }

        // ---------------- ILobbyService ----------------

        public bool InSession => _runner != null && _runner.IsRunning;
        public bool IsHost => _runner != null && _runner.IsServer;
        public LobbyPhase Phase => SessionState.Instance != null ? SessionState.Instance.Phase : LobbyPhase.Lobby;
        public int MaxPlayers => _runner != null && _runner.SessionInfo != null && _runner.SessionInfo.IsValid ? _runner.SessionInfo.MaxPlayers : (_content != null ? _content.maxPlayers : 16);

        public bool LocalReady
        {
            get
            {
                foreach (var p in NetworkPlayer.All) if (p.IsLocal) return p.Ready;
                return false;
            }
        }

        public void GetPlayers(List<LobbyPlayer> into)
        {
            into.Clear();
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || p.Object == null || !p.Object.IsValid) continue;
                into.Add(new LobbyPlayer
                {
                    Id = p.PlayerId,
                    Name = p.DisplayName.ToString(),
                    Ready = p.Ready,
                    Team = p.Team,
                    IsLocal = p.IsLocal,
                    IsHost = IsHostPlayer(p),
                });
            }
        }

        // The host is the first player in the room, so it has the lowest player ID.
        private static bool IsHostPlayer(NetworkPlayer p)
        {
            int min = int.MaxValue;
            foreach (var o in NetworkPlayer.All) if (o != null && o.Object != null && o.Object.IsValid) min = Mathf.Min(min, o.PlayerId);
            return p.PlayerId == min;
        }

        public void SetLocalReady(bool ready)
        {
            foreach (var p in NetworkPlayer.All)
                if (p.IsLocal) p.RPC_SetReady(ready);
        }

        public string LocalAbilityName(Team team)
        {
            var p = LocalPlayer();
            var set = _content != null ? _content.abilities : null;
            var a = set != null ? set.For(team, p != null ? p.Loadout(team) : Shift.Abilities.AbilityKind.None) : null;
            return a != null ? a.displayName : "-";
        }

        public void CycleLocalAbility(Team team)
        {
            var p = LocalPlayer();
            var set = _content != null ? _content.abilities : null;
            if (p == null || set == null) return;
            var current = set.For(team, p.Loadout(team));
            p.RPC_SetLoadout(team, set.Next(team, current != null ? current.kind : Shift.Abilities.AbilityKind.None));
        }

        public bool CanStart(out string reason)
        {
            if (!IsHost) { reason = "Only the host can start"; return false; }
            int ready = 0, total = 0;
            foreach (var p in NetworkPlayer.All) { total++; if (p.Ready) ready++; }
            int min = _content != null ? _content.minPlayersToStart : 2;
            return LobbyRules.CanStart(total, ready, min, out reason);
        }

        /// <summary>
        /// Host's Start button. If the lobby voted for another map, the room moves there first (everyone
        /// reloads into that map's lobby, ready flags reset) and the host starts from there.
        /// </summary>
        public void StartMatch()
        {
            if (IsHost && HostChangeMap(DecideNextMap(afterMatch: false))) return;
            StartMatch(-1);
        }

        /// <summary>Host: starts a match. forcedSeekerId ≥ 0 makes that player the only seeker (tests).</summary>
        public void StartMatch(int forcedSeekerId)
        {
            if (!CanStart(out _) || SessionState.Instance == null) return;
            SessionState.Instance.HostStartMatch(NetworkPlayer.All, _rules, forcedSeekerId);
        }

        public void ReturnToLobby()
        {
            if (!IsHost || SessionState.Instance == null) return;
            SessionState.Instance.HostReturnToLobby(NetworkPlayer.All);
        }

        // ---------------- maps: votes, rotation, moving the room ----------------

        private static FusionAppSettings VersionedAppSettings()
        {
            var settings = PhotonAppSettings.Global.AppSettings.GetCopy();
            settings.AppVersion = string.IsNullOrEmpty(settings.AppVersion) ? ProtocolVersion : settings.AppVersion + "-" + ProtocolVersion;
            return settings;
        }

        private int SceneIndexFor(byte mapId)
        {
            var map = MapCatalog.Get(mapId) ?? MapCatalog.Default;
            int index = SceneUtility.GetBuildIndexByScenePath(map.ScenePath);
            return index >= 0 ? index : (_content != null ? _content.gameSceneBuildIndex : 1);
        }

        public bool VotingAvailable => InSession;
        public byte CurrentMap => MapCatalog.ByScene(SceneManager.GetActiveScene().name)?.Id ?? 0;
        /// <summary>Public (quick-match) rooms rotate maps after each match; private rooms stay unless voted.</summary>
        public bool Rotates => _runner != null && _runner.SessionInfo != null && _runner.SessionInfo.IsValid && _runner.SessionInfo.IsVisible;

        public byte LocalVote
        {
            get
            {
                var p = LocalPlayer();
                return p != null ? p.MapVote : (byte)0;
            }
        }

        public void Vote(byte mapId)
        {
            var p = LocalPlayer();
            if (p != null) p.RPC_VoteMap(mapId);
        }

        private readonly List<byte> _votes = new List<byte>();

        public void GetVotes(List<byte> into)
        {
            into.Clear();
            foreach (var p in NetworkPlayer.All)
                if (p != null && p.Object != null && p.Object.IsValid) into.Add(p.MapVote);
        }

        /// <summary>The map the room plays next: most votes, else (after a match in a public room) the next in rotation.</summary>
        public byte DecideNextMap(bool afterMatch)
        {
            GetVotes(_votes);
            return MapVote.Decide(_votes, CurrentMap, afterMatch && Rotates);
        }

        public byte PreviewNext(bool afterMatch) => DecideNextMap(afterMatch);

        /// <summary>
        /// Host: moves the whole room to another map. Players and the session object are despawned and
        /// the scene is loaded for everyone; OnSceneLoadDone then respawns them in the new map's lobby,
        /// exactly as when the room was first opened. Returns false if it's already this map.
        /// </summary>
        public bool HostChangeMap(byte mapId)
        {
            if (_runner == null || !_runner.IsServer || mapId == 0 || mapId == CurrentMap) return false;
            var map = MapCatalog.Get(mapId);
            if (map == null) return false;
            int index = SceneUtility.GetBuildIndexByScenePath(map.ScenePath);
            if (index < 0) return false;
            foreach (var kv in _spawned) if (kv.Value != null && kv.Value.IsValid) _runner.Despawn(kv.Value);
            _spawned.Clear();
            var session = SessionState.Instance;
            if (session != null && session.Object != null && session.Object.IsValid) _runner.Despawn(session.Object);
            _sceneReady = false;
            Debug.Log($"[SHIFT] host moves the room to {map.DisplayName}");
            _runner.LoadScene(SceneRef.FromIndex(index), LoadSceneMode.Single);
            return true;
        }

        // ---------------- IMatchActions ----------------

        public event Action<ChatLine> ChatReceived;

        public bool CanTaunt
        {
            get
            {
                var p = LocalPlayer();
                return p != null && SessionState.Instance != null && TauntRules.CanTaunt(p.Team, SessionState.Instance.Match, p.IsOut);
            }
        }

        public float TauntReady01 => Readiness(p => p.TauntReadyTick, () => TauntRules.CooldownSeconds);

        public void Taunt()
        {
            var p = LocalPlayer();
            if (p != null && CanTaunt) p.RPC_RequestTaunt((byte)UnityEngine.Random.Range(0, TauntRules.EmoteCount));
        }

        public bool CanPaint
        {
            get
            {
                var p = LocalPlayer();
                return p != null && SessionState.Instance != null && PaintRules.CanPaint(p.Team, SessionState.Instance.Match, p.IsOut, p.DisguiseId != 0);
            }
        }

        public float PaintReady01 => Readiness(p => p.PaintReadyTick, () => PaintRules.CooldownSeconds);

        public void Paint()
        {
            var p = LocalPlayer();
            if (p != null && CanPaint) p.RPC_RequestPaint();
        }

        public bool CanBuildShelter
        {
            get
            {
                var p = LocalPlayer();
                return p != null && SessionState.Instance != null && ShelterRules.CanBuild(p.Team, SessionState.Instance.Match, p.IsOut, p.SheltersUsed);
            }
        }

        public int ShelterCharges => LocalPlayer() is NetworkPlayer p ? ShelterRules.ChargesLeft(p.SheltersUsed) : 0;
        public float ShelterReady01 => Readiness(p => p.ShelterReadyTick, () => ShelterRules.CooldownSeconds);

        public void BuildShelter()
        {
            var p = LocalPlayer();
            if (p != null && CanBuildShelter) p.RPC_RequestShelter();
        }

        public bool CanShove
        {
            get
            {
                var p = LocalPlayer();
                return p != null && SessionState.Instance != null && ShoveRules.CanShove(p.Team, SessionState.Instance.Match, p.IsOut);
            }
        }

        public float ShoveReady01 => Readiness(p => p.ShoveReadyTick, () => ShoveRules.CooldownSeconds);

        public void Shove()
        {
            var p = LocalPlayer();
            if (p != null && CanShove) p.RPC_RequestShove();
        }

        public void SendChat(byte messageId)
        {
            var p = LocalPlayer();
            if (p != null && QuickChat.IsValid(messageId)) p.RPC_Chat(messageId);
        }

        private void OnChatShown(NetworkPlayer p, byte messageId)
        {
            if (p == null) return;
            ChatReceived?.Invoke(new ChatLine { Sender = p.DisplayName.ToString(), MessageId = messageId, SenderTeam = p.Team, IsLocal = p.IsLocal });
        }

        // ---------------- IMatchView ----------------

        private NetworkPlayer _spectating;

        private static NetworkPlayer LocalPlayer()
        {
            foreach (var p in NetworkPlayer.All) if (p != null && p.IsLocal) return p;
            return null;
        }

        public bool InMatch => SessionState.Instance != null && SessionState.Instance.Match != MatchPhase.NotStarted;
        public MatchPhase MatchPhaseNow => SessionState.Instance != null ? SessionState.Instance.Match : MatchPhase.NotStarted;
        MatchPhase IMatchView.Phase => MatchPhaseNow;
        public float SecondsLeft => SessionState.Instance != null ? SessionState.Instance.SecondsLeft : 0f;
        public MatchOutcome Outcome => SessionState.Instance != null ? SessionState.Instance.Outcome : MatchOutcome.Undecided;
        public OutcomeReason Reason => SessionState.Instance != null ? SessionState.Instance.Reason : OutcomeReason.None;
        public Team LocalTeam => LocalPlayer()?.Team ?? Team.None;
        public bool LocalCaptured => LocalPlayer()?.Captured ?? false;
        public bool LocalEscaped => LocalPlayer()?.Escaped ?? false;

        public int HidersLeft
        {
            get { var s = SessionState.Count(NetworkPlayer.All); return s.HidersRemaining; }
        }

        public int HidersTotal
        {
            get { var s = SessionState.Count(NetworkPlayer.All); return s.HidersAtStart; }
        }

        public string AbilityName
        {
            get
            {
                var p = LocalPlayer();
                var a = _content != null && _content.abilities != null && p != null ? _content.abilities.For(LocalTeam, p.Loadout(LocalTeam)) : null;
                return a != null ? a.displayName : string.Empty;
            }
        }

        public float AbilityReady01 => Readiness(p => p.AbilityReadyTick, () =>
        {
            var p = LocalPlayer();
            var a = _content != null && _content.abilities != null && p != null ? _content.abilities.For(LocalTeam, p.Loadout(LocalTeam)) : null;
            return a != null ? a.cooldownSeconds : 1f;
        });

        public float CaptureReady01 => Readiness(p => p.CaptureReadyTick, () => _content != null && _content.abilities != null ? _content.abilities.captureMissCooldownSeconds : 1.5f);

        private float Readiness(System.Func<NetworkPlayer, int> readyTick, System.Func<float> fullSeconds)
        {
            var p = LocalPlayer();
            if (p == null || _runner == null) return 1f;
            int left = readyTick(p) - (int)_runner.Tick;
            if (left <= 0) return 1f;
            float full = Mathf.Max(0.01f, fullSeconds()) * _runner.TickRate;
            return Mathf.Clamp01(1f - left / full);
        }

        public string SpectatingName => _spectating != null && _spectating.Object != null && _spectating.Object.IsValid ? _spectating.DisplayName.ToString() : string.Empty;

        /// <summary>Spectators follow seekers only, so watching can't be used to locate hidden players.</summary>
        public void SpectateNext()
        {
            NetworkPlayer first = null, next = null;
            bool passed = _spectating == null;
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || p.Team != Team.Seeker || p.IsOut) continue;
                if (first == null) first = p;
                if (passed && next == null && p != _spectating) next = p;
                if (p == _spectating) passed = true;
            }
            _spectating = next ?? first;
        }

        public float MapWarningSeconds
        {
            get
            {
                var s = SessionState.Instance;
                if (s == null || _runner == null || s.NextMapEventTick <= 0) return -1f;
                int t = _runner.Tick;
                if (t < s.NextMapWarnTick || t >= s.NextMapEventTick) return -1f;
                return (s.NextMapEventTick - t) / (float)_runner.TickRate;
            }
        }

        public bool LocalInRestrictedZone
        {
            get
            {
                var p = LocalPlayer();
                var d = Shift.Maps.MapEventDirector.Instance;
                return p != null && d != null && !p.IsOut && d.InRestrictedZone(p.transform.position);
            }
        }

        public int ShrinesLit => SessionState.Instance != null ? SessionState.Instance.ShrinesLit : 0;
        public int ShrinesTotal => Shift.Maps.MapEventDirector.Instance != null ? Shift.Maps.MapEventDirector.Instance.Shrines.Count : 0;

        public string LastRewardText
        {
            get
            {
                var p = LocalPlayer();
                if (p == null || p.RewardsReceived == 0 || MatchPhaseNow != MatchPhase.Results) return string.Empty;
                return p.LastReward + (p.LastRewardLevelUps > 0 ? $"   LEVEL UP!" : "");
            }
        }

        public void GetResults(List<ResultRow> into)
        {
            into.Clear();
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || p.Object == null || !p.Object.IsValid || p.Team == Team.None) continue;
                into.Add(new ResultRow { Name = p.DisplayName.ToString(), Team = p.Team, Captured = p.Captured, Escaped = p.Escaped, Captures = p.Captures, IsLocal = p.IsLocal });
            }
        }

        private ThirdPersonCamera _camera;

        private void LateUpdate()
        {
            if (_runner == null || !_runner.IsRunning) return;
            var local = LocalPlayer();
            if (local == null) return;
            if (_camera == null) _camera = FindAnyObjectByType<ThirdPersonCamera>();
            if (_camera == null) return;

            bool spectate = local.IsOut && InMatch;
            if (spectate)
            {
                if (_spectating == null || _spectating.Object == null || !_spectating.Object.IsValid || _spectating.IsOut) SpectateNext();
                var target = _spectating != null ? _spectating.transform : local.transform;
                if (_camera.Target != target) _camera.SetTarget(target);
            }
            else
            {
                _spectating = null;
                if (_camera.Target != local.transform) _camera.SetTarget(local.transform);
            }
        }

        // ---------------- INetworkRunnerCallbacks ----------------

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (runner.IsServer && _sceneReady) SpawnPlayer(runner, player);
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer) return;
            if (_spawned.TryGetValue(player, out var obj))
            {
                if (obj != null) runner.Despawn(obj);
                _spawned.Remove(player);
            }
        }

        public void OnSceneLoadDone(NetworkRunner runner)
        {
            if (!runner.IsServer) return;
            _sceneReady = true;
            if (SessionState.Instance == null && _content.sessionPrefab != null)
            {
                var obj = runner.Spawn(_content.sessionPrefab);
                var state = obj.GetComponent<SessionState>();
                state.RoomCode = RoomCode ?? string.Empty;
            }
            foreach (var p in runner.ActivePlayers) SpawnPlayer(runner, p);
        }

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            if (_collector != null) _collector.Provide(input);
        }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            bool planned = _leaving;
            CleanupRunner();
            SetStatus(NetworkStatus.Offline);
            if (!planned)
            {
                SessionMode.LastDisconnectMessage = shutdownReason == ShutdownReason.Ok
                    ? "The session ended."
                    : shutdownReason == ShutdownReason.DisconnectedByPluginLogic || shutdownReason == ShutdownReason.HostMigration
                        ? "The host left the room."
                        : $"Disconnected ({shutdownReason}).";
            }
            _leaving = false;
            ReturnToTitle();
        }

        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
        {
            SessionMode.LastDisconnectMessage = "Lost connection to the host.";
        }

        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            SessionMode.LastDisconnectMessage = $"Couldn't reach the host ({reason}).";
        }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
#pragma warning disable CS0618 // still part of INetworkRunnerCallbacks in 2.1
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
#pragma warning restore CS0618
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadStart(NetworkRunner runner) { _sceneReady = false; }
    }
}
