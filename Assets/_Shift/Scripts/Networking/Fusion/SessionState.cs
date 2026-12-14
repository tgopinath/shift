using System.Collections.Generic;
using Fusion;
using Shift.Detection;
using Shift.Maps;
using Shift.Match;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Room-wide state owned by the host: lobby/match phase, the match clock and the outcome.
    /// The host runs the shared <see cref="MatchPhaseMachine"/> and <see cref="WinEvaluator"/>;
    /// clients only read the networked result. Clients never submit victory conditions.
    /// </summary>
    public sealed class SessionState : NetworkBehaviour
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

        /// <summary>Host-only, never replicated (it would reveal which props are players).</summary>
        public SuspicionTracker Suspicion { get; } = new SuspicionTracker();

        private MatchPhaseMachine _machine;
        private EscapeGate _gate;

        public bool InMatch => Match == MatchPhase.Hiding || Match == MatchPhase.Hunting || Match == MatchPhase.Escape;
        public EscapeGate Gate => _gate != null ? _gate : (_gate = FindAnyObjectByType<EscapeGate>());

        public float SecondsLeft => Runner == null ? 0f : Mathf.Max(0, PhaseEndTick - (int)Runner.Tick) / (float)Runner.TickRate;

        public override void Spawned() => Instance = this;

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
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
            HidersAtStart = (byte)hiders;
            Outcome = MatchOutcome.Undecided;
            Reason = OutcomeReason.None;
            _machine = new MatchPhaseMachine(rules, Runner.TickRate);
            _machine.Start(Runner.Tick);
            CopyFromMachine();
            Phase = LobbyPhase.TeamsAssigned;
        }

        public void HostReturnToLobby(IReadOnlyList<NetworkPlayer> players)
        {
            if (!Object.HasStateAuthority) return;
            _machine = null;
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
            _machine.Tick(Runner.Tick, status);
            CopyFromMachine();

            if (_machine.IsResultsOver(Runner.Tick)) HostReturnToLobby(NetworkPlayer.All);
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

        // ---------------- everyone: presentation ----------------

        public override void Render()
        {
            var gate = Gate;
            if (gate != null)
            {
                bool open = Match == MatchPhase.Escape;
                if (gate.IsOpen != open) gate.SetOpen(open);
            }
        }
    }
}
