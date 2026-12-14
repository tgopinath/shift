using System.Collections.Generic;
using Shift.Match;

namespace Shift.Networking
{
    public enum LobbyPhase : byte
    {
        Lobby = 0,
        TeamsAssigned = 1,
    }

    public struct LobbyPlayer
    {
        public int Id;
        public string Name;
        public bool Ready;
        public Team Team;
        public bool IsLocal;
        public bool IsHost;
    }

    /// <summary>
    /// Waiting-room view of the current session for the UI: who is here, who is ready, teams.
    /// Implemented by the Fusion layer; the UI never touches Photon types.
    /// </summary>
    public interface ILobbyService
    {
        bool InSession { get; }
        bool IsHost { get; }
        string RoomCode { get; }
        LobbyPhase Phase { get; }
        int MaxPlayers { get; }
        bool LocalReady { get; }

        void GetPlayers(List<LobbyPlayer> into);
        void SetLocalReady(bool ready);
        /// <summary>Host only: true when the match can start, otherwise why not.</summary>
        bool CanStart(out string reason);
        /// <summary>Host only: assigns teams (Phase 4 will start the match state machine here).</summary>
        void StartMatch();
        /// <summary>Host only: clears teams and ready flags.</summary>
        void ReturnToLobby();
        /// <summary>The local player's chosen ability for a team (display name).</summary>
        string LocalAbilityName(Team team);
        /// <summary>Picks the next ability for a team (lobby only).</summary>
        void CycleLocalAbility(Team team);
    }

    /// <summary>Pure rule for when the host may start: enough players, all ready.</summary>
    public static class LobbyRules
    {
        public static bool CanStart(int players, int readyPlayers, int minPlayers, out string reason)
        {
            if (players < minPlayers) { reason = $"Need {minPlayers} players ({players} here)"; return false; }
            if (readyPlayers < players) { reason = $"Waiting for {players - readyPlayers} to be ready"; return false; }
            reason = null;
            return true;
        }
    }
}
