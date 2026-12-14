using NUnit.Framework;
using Shift.Match;

namespace Shift.Tests
{
    public class WinEvaluatorTests
    {
        private static MatchStatus S(int remaining, int escaped = 0, int captured = 0, int seekers = 2) =>
            new MatchStatus { HidersAtStart = 8, HidersRemaining = remaining, HidersEscaped = escaped, HidersCaptured = captured, SeekersConnected = seekers };

        [Test]
        public void Escape_BeatsEverythingElse()
        {
            Assert.AreEqual(MatchOutcome.HidersWin, WinEvaluator.Evaluate(MatchPhase.Escape, true, S(0, escaped: 1, captured: 7), out var r));
            Assert.AreEqual(OutcomeReason.HiderEscaped, r);
        }

        [Test]
        public void AllCaptured_SeekersWin()
        {
            Assert.AreEqual(MatchOutcome.SeekersWin, WinEvaluator.Evaluate(MatchPhase.Hunting, false, S(0, captured: 8), out var r));
            Assert.AreEqual(OutcomeReason.AllHidersCaptured, r);
        }

        [Test]
        public void AllHidersDisconnected_SeekersWinByForfeit()
        {
            WinEvaluator.Evaluate(MatchPhase.Hunting, false, S(0), out var r);
            Assert.AreEqual(OutcomeReason.AllHidersLeft, r);
        }

        [Test]
        public void AllSeekersDisconnected_HidersWin()
        {
            Assert.AreEqual(MatchOutcome.HidersWin, WinEvaluator.Evaluate(MatchPhase.Hiding, false, S(8, seekers: 0), out var r));
            Assert.AreEqual(OutcomeReason.AllSeekersLeft, r);
        }

        [Test]
        public void HuntingExpiry_IsNotAnOutcome()
        {
            Assert.AreEqual(MatchOutcome.Undecided, WinEvaluator.Evaluate(MatchPhase.Hunting, true, S(5, captured: 3), out _));
        }

        [Test]
        public void EscapeExpiry_WithoutEscape_SeekersWin()
        {
            Assert.AreEqual(MatchOutcome.SeekersWin, WinEvaluator.Evaluate(MatchPhase.Escape, true, S(5, captured: 3), out var r));
            Assert.AreEqual(OutcomeReason.EscapeTimeExpired, r);
        }

        [Test]
        public void NotStartedOrFinished_IsUndecided()
        {
            Assert.AreEqual(MatchOutcome.Undecided, WinEvaluator.Evaluate(MatchPhase.NotStarted, true, S(0), out _));
            Assert.AreEqual(MatchOutcome.Undecided, WinEvaluator.Evaluate(MatchPhase.Results, true, S(0), out _));
        }
    }
}
