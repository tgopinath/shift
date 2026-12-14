using System.Linq;
using NUnit.Framework;
using Shift.Match;

namespace Shift.Tests
{
    public class TeamAllocatorTests
    {
        private static readonly SeekerBand[] Bands = new MatchRules().SeekerBands;

        [TestCase(0, 0)]
        [TestCase(1, 0)]
        [TestCase(2, 1)]
        [TestCase(4, 1)]
        [TestCase(5, 2)]
        [TestCase(8, 2)]
        [TestCase(10, 2)] // brief: 10 → 8 hiders, 2 seekers
        [TestCase(16, 3)] // brief: 16 → 13 hiders, 3 seekers
        [TestCase(20, 3)] // brief: 20 → 17 hiders, 3 seekers
        [TestCase(30, 4)] // brief: 30 → 26 hiders, 4 seekers
        public void SeekerCount_MatchesBands(int players, int expectedSeekers)
        {
            Assert.AreEqual(expectedSeekers, TeamAllocator.SeekerCount(players, Bands));
        }

        [Test]
        public void SeekerCount_AlwaysLeavesAHider()
        {
            var greedy = new[] { new SeekerBand(2, 5) };
            Assert.AreEqual(1, TeamAllocator.SeekerCount(2, greedy));
            Assert.AreEqual(3, TeamAllocator.SeekerCount(4, greedy));
        }

        [Test]
        public void Assign_ProducesExactSeekerCount([Values(2, 7, 16, 30)] int players)
        {
            var teams = TeamAllocator.Assign(new int[players], Bands, 1234);
            Assert.AreEqual(TeamAllocator.SeekerCount(players, Bands), teams.Count(t => t == Team.Seeker));
            Assert.AreEqual(players, teams.Count(t => t == Team.Seeker || t == Team.Hider));
        }

        [Test]
        public void Assign_PrefersPlayersWhoSoughtLeast()
        {
            // 10 players → 2 seekers. Only players 3 and 7 have never been a seeker.
            var history = new[] { 2, 2, 2, 0, 2, 2, 2, 0, 2, 2 };
            var teams = TeamAllocator.Assign(history, Bands, 99);
            Assert.AreEqual(Team.Seeker, teams[3]);
            Assert.AreEqual(Team.Seeker, teams[7]);
        }

        [Test]
        public void Assign_IsDeterministicForSameSeed()
        {
            var a = TeamAllocator.Assign(new int[16], Bands, 42);
            var b = TeamAllocator.Assign(new int[16], Bands, 42);
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void Assign_RotatesAcrossSeeds()
        {
            var seekerSlots = Enumerable.Range(1, 50)
                .SelectMany(seed => TeamAllocator.Assign(new int[16], Bands, (uint)seed)
                    .Select((t, i) => (t, i)).Where(x => x.t == Team.Seeker).Select(x => x.i))
                .Distinct().Count();
            Assert.Greater(seekerSlots, 10, "Different seeds should pick different seekers.");
        }
    }
}
