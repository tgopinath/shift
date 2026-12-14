using System.Linq;
using NUnit.Framework;
using Shift.Match;

namespace Shift.Tests
{
    public class MapEventScheduleTests
    {
        private const int Rate = 30;

        private static MapEventSchedule Default(int start = 1000) => MapEventSchedule.FromRules(new MatchRules(), start, Rate);

        [Test]
        public void FourMinuteHunt_HasThreeEventsAtEachMinute()
        {
            var s = Default(1000);
            Assert.AreEqual(3, s.Count);
            Assert.AreEqual(1000 + 60 * Rate, s.FireTick(0));
            Assert.AreEqual(1000 + 120 * Rate, s.FireTick(1));
            Assert.AreEqual(1000 + 180 * Rate, s.FireTick(2));
        }

        [Test]
        public void FourAndAHalfMinuteHunt_HasFourEvents()
        {
            var s = MapEventSchedule.FromRules(new MatchRules { HuntingSeconds = 270 }, 0, Rate);
            Assert.AreEqual(4, s.Count);
        }

        [Test]
        public void EachEventFiresExactlyOnce()
        {
            var s = Default(0);
            int last = -1, fired = 0;
            for (int tick = 0; tick <= 240 * Rate; tick++)
            {
                while (s.TryGetDue(tick, last, out int i)) { Assert.AreEqual(last + 1, i); last = i; fired++; }
            }
            Assert.AreEqual(s.Count, fired);
        }

        [Test]
        public void CatchesUpInOrderAfterAStall()
        {
            var s = Default(0);
            int last = -1;
            var seen = new System.Collections.Generic.List<int>();
            while (s.TryGetDue(200 * Rate, last, out int i)) { seen.Add(i); last = i; }
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, seen);
        }

        [Test]
        public void WarningWindow_CountsDown()
        {
            var s = Default(0);
            Assert.IsFalse(s.IsWarning(55 * Rate - 1, -1, out _, out _));
            Assert.IsTrue(s.IsWarning(55 * Rate, -1, out int idx, out int left));
            Assert.AreEqual(0, idx);
            Assert.AreEqual(5 * Rate, left);
            Assert.IsFalse(s.IsWarning(60 * Rate, -1, out _, out _));
        }

        [Test]
        public void Order_IsDeterministicAndCoversPool()
        {
            var a = MapEventSchedule.Order(7, 4, 8);
            CollectionAssert.AreEqual(a, MapEventSchedule.Order(7, 4, 8));
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, a.Take(4));
            for (int i = 1; i < a.Length; i++) Assert.AreNotEqual(a[i - 1], a[i], "No back-to-back repeats");
        }
    }
}
