using NUnit.Framework;
using Shift.Match;

namespace Shift.Tests
{
    public class MatchPhaseMachineTests
    {
        private const int Rate = 30;
        private static MatchStatus Playing => new MatchStatus { HidersAtStart = 13, HidersRemaining = 13, SeekersConnected = 3 };

        private static MatchPhaseMachine Started(int startTick = 100)
        {
            var m = new MatchPhaseMachine(new MatchRules(), Rate);
            m.Start(startTick);
            return m;
        }

        [Test]
        public void DefaultRules_TotalIsFiveAndAHalfMinutes()
        {
            Assert.AreEqual(330f, new MatchRules().TotalSeconds);
        }

        [Test]
        public void RunsThroughPhasesOnSchedule()
        {
            var m = Started(100);
            Assert.AreEqual(MatchPhase.Hiding, m.Phase);
            Assert.AreEqual(100 + 45 * Rate, m.PhaseEndTick);

            Assert.IsFalse(m.Tick(100 + 45 * Rate - 1, Playing));
            Assert.IsTrue(m.Tick(100 + 45 * Rate, Playing));
            Assert.AreEqual(MatchPhase.Hunting, m.Phase);
            Assert.AreEqual(100 + 45 * Rate, m.HuntingStartTick);

            Assert.IsTrue(m.Tick(100 + 285 * Rate, Playing));
            Assert.AreEqual(MatchPhase.Escape, m.Phase);

            Assert.IsTrue(m.Tick(100 + 330 * Rate, Playing));
            Assert.AreEqual(MatchPhase.Results, m.Phase);
            Assert.AreEqual(MatchOutcome.SeekersWin, m.Outcome);
            Assert.AreEqual(OutcomeReason.EscapeTimeExpired, m.Reason);
        }

        [Test]
        public void LateTick_AnchorsNextPhaseToPlannedEnd()
        {
            var m = Started(0);
            m.Tick(45 * Rate + 17, Playing); // noticed 17 ticks late
            Assert.AreEqual(45 * Rate, m.PhaseStartTick);
            Assert.AreEqual(285 * Rate, m.PhaseEndTick);
        }

        [Test]
        public void AllHidersCaptured_EndsMatchEarly()
        {
            var m = Started(0);
            m.Tick(45 * Rate, Playing);
            var s = Playing; s.HidersRemaining = 0; s.HidersCaptured = 13;
            Assert.IsTrue(m.Tick(60 * Rate, s));
            Assert.AreEqual(MatchPhase.Results, m.Phase);
            Assert.AreEqual(MatchOutcome.SeekersWin, m.Outcome);
            Assert.AreEqual(OutcomeReason.AllHidersCaptured, m.Reason);
        }

        [Test]
        public void HiderEscape_WinsForHiders()
        {
            var m = Started(0);
            m.Tick(45 * Rate, Playing);
            m.Tick(285 * Rate, Playing);
            var s = Playing; s.HidersEscaped = 1; s.HidersRemaining = 12;
            m.Tick(290 * Rate, s);
            Assert.AreEqual(MatchOutcome.HidersWin, m.Outcome);
            Assert.AreEqual(OutcomeReason.HiderEscaped, m.Reason);
        }

        [Test]
        public void ResultsPhase_IgnoresFurtherTicks()
        {
            var m = Started(0);
            var s = Playing; s.SeekersConnected = 0;
            m.Tick(10, s);
            Assert.AreEqual(MatchPhase.Results, m.Phase);
            Assert.IsFalse(m.Tick(20, Playing));
            Assert.IsFalse(m.IsResultsOver(10 + 10 * Rate - 1));
            Assert.IsTrue(m.IsResultsOver(10 + 10 * Rate));
        }

        [Test]
        public void CannotStartTwice()
        {
            var m = Started(0);
            Assert.Throws<System.InvalidOperationException>(() => m.Start(5));
        }

        [Test]
        public void Restore_ReproducesHostState()
        {
            var host = Started(0);
            host.Tick(45 * Rate, Playing);
            var client = new MatchPhaseMachine(new MatchRules(), Rate);
            client.Restore(host.Phase, host.PhaseStartTick, host.PhaseEndTick, host.HuntingStartTick, host.Outcome, host.Reason);
            Assert.AreEqual(host.RemainingTicks(2000), client.RemainingTicks(2000));
            Assert.AreEqual(MatchPhase.Hunting, client.Phase);
        }

        [Test]
        public void InvalidRules_AreRejected()
        {
            Assert.Throws<System.InvalidOperationException>(() => new MatchPhaseMachine(new MatchRules { HidingSeconds = 0 }, Rate));
            Assert.Throws<System.InvalidOperationException>(() => new MatchPhaseMachine(new MatchRules { MaxPlayers = 1 }, Rate));
        }
    }
}
