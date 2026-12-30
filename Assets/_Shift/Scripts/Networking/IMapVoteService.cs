using System.Collections.Generic;

namespace Shift.Networking
{
    /// <summary>
    /// Map voting in an online room, for the lobby UI. Every player can vote for the next map; the
    /// host's Start moves the room to the most-voted map, and after each match the votes (or, in public
    /// quick-match rooms, the rotation) pick the next one. Rules are in <see cref="Shift.Core.MapVote"/>.
    /// </summary>
    public interface IMapVoteService
    {
        bool VotingAvailable { get; }
        /// <summary>MapCatalog ID of the map the room is on (0 if unknown).</summary>
        byte CurrentMap { get; }
        /// <summary>The local player's vote (0 = none).</summary>
        byte LocalVote { get; }
        /// <summary>True for public rooms, which move to the next map after each match when nobody votes.</summary>
        bool Rotates { get; }
        /// <summary>Votes for a map (0 clears). Lobby only; the host validates it.</summary>
        void Vote(byte mapId);
        /// <summary>Every player's vote (0 = none).</summary>
        void GetVotes(List<byte> into);
        /// <summary>The map the room would play next, from the current votes.</summary>
        byte PreviewNext(bool afterMatch);
    }
}
