using System.Collections.Generic;
using Fusion;
using Shift.Match;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>Room-wide lobby state, owned by the host: phase and the seed used for team picks.</summary>
    public sealed class SessionState : NetworkBehaviour
    {
        public static SessionState Instance { get; private set; }

        [Networked] public LobbyPhase Phase { get; set; }
        [Networked] public int TeamSeed { get; set; }
        [Networked] public NetworkString<_16> RoomCode { get; set; }

        public override void Spawned() => Instance = this;

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Host: picks seekers with the shared TeamAllocator (fewest past seeker turns first,
        /// ties by seed) and writes each player's team.
        /// </summary>
        public void HostAssignTeams(IReadOnlyList<NetworkPlayer> players, MatchRules rules)
        {
            if (!Object.HasStateAuthority) return;
            TeamSeed = unchecked((int)(Runner.Tick * 2654435761u)) ^ players.Count;
            var history = new int[players.Count];
            for (int i = 0; i < players.Count; i++) history[i] = players[i].TimesSeeker;
            var teams = TeamAllocator.Assign(history, rules.SeekerBands, (uint)TeamSeed);
            for (int i = 0; i < players.Count; i++)
            {
                players[i].Team = teams[i];
                if (teams[i] == Team.Seeker && players[i].TimesSeeker < byte.MaxValue) players[i].TimesSeeker++;
            }
            Phase = LobbyPhase.TeamsAssigned;
        }

        public void HostReturnToLobby(IReadOnlyList<NetworkPlayer> players)
        {
            if (!Object.HasStateAuthority) return;
            foreach (var p in players)
            {
                p.Team = Team.None;
                p.Ready = false;
            }
            Phase = LobbyPhase.Lobby;
        }
    }
}
