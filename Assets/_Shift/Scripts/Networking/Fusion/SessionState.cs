using System.Collections.Generic;
using Fusion;
using Shift.Detection;
using Shift.Maps;
using Shift.Match;
using UnityEngine;
using UnityEngine.AI;
using Shift.Core;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Room-wide state owned by the host: lobby/match phase, the match clock and the outcome.
    /// The host runs the shared <see cref="MatchPhaseMachine"/> and <see cref="WinEvaluator"/>;
    /// clients only read the networked result. Clients never submit victory conditions.
    /// </summary>
    public sealed class SessionState : NetworkBehaviour, IMapAuthority
    {
        public static SessionState Instance { get; private set; }

        [Networked] public LobbyPhase Phase { get; set; }
        [Networked] public int TeamSeed { get; set; }
        [Networked] public NetworkString<_16> RoomCode { get; set; }

        [Networked] public MatchPhase Match { get; private set; }
        [Networked] public int PhaseStartTick { get; private set; }
        [Networked] public int PhaseEndTick { get; private set; }
        [Networked] public int HuntingStartTick { get; private set; }
        [Networked] public MatchOutcome Outcome { get; private set; }
        [Networked] public OutcomeReason Reason { get; private set; }
        [Networked] public byte HidersAtStart { get; private set; }

        // Map state: events fired this match, the next event's warning, doors and lit shrines.
        [Networked] public int MapEventsFired { get; private set; }
        [Networked] public int NextMapEventTick { get; private set; }
        [Networked] public int NextMapWarnTick { get; private set; }
        [Networked] public int DoorMask { get; private set; }
        [Networked] public int ShrineMask { get; private set; }

        /// <summary>Host-only, never replicated (it would reveal which props are players).</summary>
        public SuspicionTracker Suspicion { get; } = new SuspicionTracker();

        private MatchPhaseMachine _machine;
        private MatchRules _rules;
        private MapEventSchedule _schedule;
        private EscapeGate _gate;

        public bool InMatch => Match == MatchPhase.Hiding || Match == MatchPhase.Hunting || Match == MatchPhase.Escape;
        public EscapeGate Gate => _gate != null ? _gate : (_gate = FindAnyObjectByType<EscapeGate>());

        public float SecondsLeft => Runner == null ? 0f : Mathf.Max(0, PhaseEndTick - (int)Runner.Tick) / (float)Runner.TickRate;

        public override void Spawned()
        {
            Instance = this;
            MapNet.Authority = this;
            var director = MapEventDirector.Instance;
            if (director != null) director.GeometrySettled += HostFreeTrappedPlayers;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
            if (ReferenceEquals(MapNet.Authority, this)) MapNet.Authority = null;
            var director = MapEventDirector.Instance;
            if (director != null) director.GeometrySettled -= HostFreeTrappedPlayers;
        }

        // ---------------- host: start / end ----------------

        /// <summary>
        /// Host: picks teams with the shared TeamAllocator (fewest past seeker turns first, ties by
        /// seed), resets every player and starts the clock. forcedSeekerId ≥ 0 is for automated tests.
        /// </summary>
        public void HostStartMatch(IReadOnlyList<NetworkPlayer> players, MatchRules rules, int forcedSeekerId = -1)
        {
            if (!Object.HasStateAuthority) return;
            TeamSeed = unchecked((int)((uint)(int)Runner.Tick * 2654435761u)) ^ players.Count;
            var history = new int[players.Count];
            for (int i = 0; i < players.Count; i++) history[i] = players[i].TimesSeeker;
            var teams = TeamAllocator.Assign(history, rules.SeekerBands, (uint)TeamSeed);
            if (forcedSeekerId >= 0)
                for (int i = 0; i < players.Count; i++) teams[i] = players[i].PlayerId == forcedSeekerId ? Team.Seeker : Team.Hider;

            int hiders = 0;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                FusionNetworkService.GetSpawnPose(i, out var pos, out var rot);
                p.HostResetForMatch(teams[i], pos, rot);
                if (teams[i] == Team.Seeker && p.TimesSeeker < byte.MaxValue) p.TimesSeeker++;
                if (teams[i] == Team.Hider) hiders++;
            }

            Suspicion.Clear();
            HostResetMap();
            HidersAtStart = (byte)hiders;
            Outcome = MatchOutcome.Undecided;
            Reason = OutcomeReason.None;
            _rules = rules;
            _schedule = null;
            _machine = new MatchPhaseMachine(rules, Runner.TickRate);
            _machine.Start(Runner.Tick);
            CopyFromMachine();
            Phase = LobbyPhase.TeamsAssigned;
        }

        public void HostReturnToLobby(IReadOnlyList<NetworkPlayer> players)
        {
            if (!Object.HasStateAuthority) return;
            _machine = null;
            HostResetMap();
            for (int i = 0; i < players.Count; i++)
            {
                FusionNetworkService.GetSpawnPose(i, out var pos, out var rot);
                players[i].HostResetForLobby(pos, rot);
            }
            Match = MatchPhase.NotStarted;
            Outcome = MatchOutcome.Undecided;
            Reason = OutcomeReason.None;
            Phase = LobbyPhase.Lobby;
        }

        // ---------------- host: clock ----------------

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority || _machine == null) return;

            var status = Count(NetworkPlayer.All);
            var before = _machine.Phase;
            _machine.Tick(Runner.Tick, status);
            CopyFromMachine();
            HostRunMapEvents();
            if (before != MatchPhase.Results && _machine.Phase == MatchPhase.Results) HostGrantRewards();

            if (_machine.IsResultsOver(Runner.Tick))
            {
                _machine = null; // the clock stops: back to the lobby, or on to the next map
                // Votes (or, in public rooms, the rotation) pick the next map; moving reloads everyone into its lobby.
                var service = FusionNetworkService.Instance;
                byte next = service != null ? service.DecideNextMap(afterMatch: true) : (byte)0;
                if (next == 0 || service == null || !service.HostChangeMap(next)) HostReturnToLobby(NetworkPlayer.All);
            }
        }

        /// <summary>Counts that feed the win rules. Players who left are simply not in the list.</summary>
        public static MatchStatus Count(IReadOnlyList<NetworkPlayer> players)
        {
            var s = new MatchStatus();
            foreach (var p in players)
            {
                if (p == null || p.Object == null || !p.Object.IsValid) continue;
                if (p.Team == Team.Seeker) s.SeekersConnected++;
                else if (p.Team == Team.Hider)
                {
                    s.HidersAtStart++;
                    if (p.Escaped) s.HidersEscaped++;
                    else if (p.Captured) s.HidersCaptured++;
                    else s.HidersRemaining++;
                }
            }
            return s;
        }

        private void CopyFromMachine()
        {
            Match = _machine.Phase;
            PhaseStartTick = _machine.PhaseStartTick;
            PhaseEndTick = _machine.PhaseEndTick;
            HuntingStartTick = _machine.HuntingStartTick;
            Outcome = _machine.Outcome;
            Reason = _machine.Reason;
        }

        // ---------------- host: rewards ----------------

        [Networked] public int MatchNumber { get; private set; }

        /// <summary>
        /// The host works out every player's performance and reward with the shared rules and sends
        /// each player theirs. Players never compute or submit their own rewards.
        /// </summary>
        private void HostGrantRewards()
        {
            MatchNumber++;
            string matchId = $"{Runner.SessionInfo.Name}:{MatchNumber}:{HuntingStartTick}";
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || p.Team == Team.None) continue;
                bool won = Outcome == MatchOutcome.HidersWin ? p.Team == Team.Hider : Outcome == MatchOutcome.SeekersWin && p.Team == Team.Seeker;
                var perf = new Shift.Economy.MatchPerformance
                {
                    Team = p.Team, Won = won, Captured = p.Captured, Escaped = p.Escaped,
                    Captures = p.Captures, Objectives = p.ObjectivesThisMatch, Taunts = p.TauntsThisMatch,
                    Shelters = p.SheltersUsed, Shoves = p.ShovesThisMatch,
                };
                var reward = Shift.Economy.RewardRules.For(perf);
                p.HostSendReward(matchId, perf, reward);
            }
        }

        // ---------------- host: map ----------------

        private void HostResetMap()
        {
            MapEventsFired = 0;
            NextMapEventTick = 0;
            NextMapWarnTick = 0;
            DoorMask = 0;
            ShrineMask = 0;
            _schedule = null;
        }

        /// <summary>Fires each scheduled map event exactly once (the fired count only grows).</summary>
        private void HostRunMapEvents()
        {
            if (_rules == null || HuntingStartTick < 0 || (Match != MatchPhase.Hunting && Match != MatchPhase.Escape))
            {
                NextMapEventTick = 0;
                return;
            }
            _schedule ??= MapEventSchedule.FromRules(_rules, HuntingStartTick, Runner.TickRate);
            int tick = Runner.Tick;
            while (_schedule.TryGetDue(tick, MapEventsFired - 1, out int index))
            {
                MapEventsFired = index + 1;
                if (MapEventDirector.KindFor(index, (uint)TeamSeed) == MapEventKind.DoorShift) HostFlipDoors();
                Debug.Log($"[SHIFT] map event {index}: {MapEventDirector.KindFor(index, (uint)TeamSeed)}");
            }
            int next = MapEventsFired;
            if (next < _schedule.Count)
            {
                NextMapEventTick = _schedule.FireTick(next);
                NextMapWarnTick = _schedule.WarningTick(next);
            }
            else NextMapEventTick = 0;
        }

        private void HostFlipDoors()
        {
            var director = MapEventDirector.Instance;
            if (director == null) return;
            int mask = DoorMask;
            for (int i = 0; i < director.Doors.Count && i < 31; i++)
            {
                bool open = (mask & (1 << i)) != 0;
                if (open && director.Doors[i] != null && director.Doors[i].SwingBlocked()) continue; // never shut someone in
                mask ^= 1 << i;
            }
            DoorMask = mask;
        }

        /// <summary>After stalls move, anyone left inside geometry is moved to the nearest walkable spot.</summary>
        private void HostFreeTrappedPlayers()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || p.IsOut) continue;
                var cc = p.GetComponent<CharacterController>();
                if (cc == null) continue;
                Vector3 pos = p.transform.position;
                float r = cc.radius;
                Vector3 a = pos + Vector3.up * (r + 0.05f), b = pos + Vector3.up * Mathf.Max(r + 0.05f, cc.height - r);
                if (!Physics.CheckCapsule(a, b, r * 0.9f, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                if (NavMesh.SamplePosition(pos, out var hit, 4f, NavMesh.AllAreas))
                {
                    p.HostTeleport(hit.position + Vector3.up * 0.05f, p.transform.rotation);
                    Debug.Log($"[SHIFT] freed {p.DisplayName} from moving geometry");
                }
            }
        }

        public void RequestDoor(int doorIndex, bool open)
        {
            if (Object == null || !Object.HasStateAuthority || !Runner.IsForward || doorIndex < 0 || doorIndex > 30) return;
            var director = MapEventDirector.Instance;
            if (!open && director != null && doorIndex < director.Doors.Count && director.Doors[doorIndex].SwingBlocked()) return;
            DoorMask = open ? DoorMask | (1 << doorIndex) : DoorMask & ~(1 << doorIndex);
        }

        public void RequestShrine(int shrineIndex, Shift.Players.PlayerRoot by)
        {
            if (Object == null || !Object.HasStateAuthority || !Runner.IsForward || shrineIndex < 0 || shrineIndex > 30) return;
            if ((ShrineMask & (1 << shrineIndex)) != 0) return;
            ShrineMask |= 1 << shrineIndex;
            // Objective credit goes to the hider who lit it (counts toward their match reward).
            var np = by != null ? by.GetComponent<NetworkPlayer>() : null;
            if (np != null && InMatch && np.Team == Team.Hider) np.ObjectivesThisMatch++;
        }

        public int ShrinesLit
        {
            get { int n = 0, m = ShrineMask; while (m != 0) { n += m & 1; m >>= 1; } return n; }
        }

        // ---------------- everyone: presentation ----------------

        public override void Render()
        {
            var director = MapEventDirector.Instance;
            if (director != null)
            {
                director.ApplyUpTo(MapEventsFired, (uint)TeamSeed, instantIfBehind: true);
                for (int i = 0; i < director.Doors.Count && i < 31; i++)
                {
                    var d = director.Doors[i];
                    bool open = (DoorMask & (1 << i)) != 0;
                    if (d != null && d.IsOpen != open) d.SetOpen(open, false, force: true);
                }
                for (int i = 0; i < director.Shrines.Count && i < 31; i++)
                {
                    var sh = director.Shrines[i];
                    bool lit = (ShrineMask & (1 << i)) != 0;
                    if (sh != null && sh.IsActive != lit) sh.SetActive(lit);
                }
            }

            var gate = Gate;
            if (gate != null)
            {
                bool open = Match == MatchPhase.Escape;
                if (gate.IsOpen != open) gate.SetOpen(open);
            }
        }
    }
}
