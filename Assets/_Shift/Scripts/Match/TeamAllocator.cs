using System;
using System.Collections.Generic;
using Shift.Core;

namespace Shift.Match
{
    /// <summary>
    /// Decides how many seekers a match has and who they are. Runs on the host only;
    /// the result is written to networked player state.
    /// </summary>
    public static class TeamAllocator
    {
        /// <summary>
        /// Seeker count for a player count: the band with the largest MinPlayers that does not
        /// exceed the count. Always leaves at least one hider. Returns 0 below 2 players.
        /// </summary>
        public static int SeekerCount(int players, IReadOnlyList<SeekerBand> bands)
        {
            if (bands == null || bands.Count == 0) throw new ArgumentException("No seeker bands configured.", nameof(bands));
            if (players < 2) return 0;

            int seekers = 1;
            for (int i = 0; i < bands.Count; i++)
            {
                if (bands[i].MinPlayers <= players) seekers = bands[i].Seekers;
            }
            return Math.Max(1, Math.Min(seekers, players - 1));
        }

        /// <summary>
        /// Assigns teams. Players who have been a seeker least often are picked first; ties are
        /// broken by the seeded random generator so every peer computing it gets the same answer.
        /// </summary>
        /// <param name="timesAsSeeker">One entry per player, in a stable order (e.g. by PlayerRef).</param>
        public static Team[] Assign(IReadOnlyList<int> timesAsSeeker, IReadOnlyList<SeekerBand> bands, uint seed)
        {
            if (timesAsSeeker == null) throw new ArgumentNullException(nameof(timesAsSeeker));
            int n = timesAsSeeker.Count;
            var teams = new Team[n];
            int seekers = SeekerCount(n, bands);

            var rng = new DeterministicRandom(seed);
            var order = new int[n];
            var tieBreak = new uint[n];
            for (int i = 0; i < n; i++) { order[i] = i; tieBreak[i] = rng.NextUInt(); }

            Array.Sort(order, (a, b) =>
            {
                int c = timesAsSeeker[a].CompareTo(timesAsSeeker[b]);
                if (c != 0) return c;
                c = tieBreak[a].CompareTo(tieBreak[b]);
                return c != 0 ? c : a.CompareTo(b);
            });

            for (int i = 0; i < n; i++) teams[order[i]] = i < seekers ? Team.Seeker : Team.Hider;
            return teams;
        }
    }
}
