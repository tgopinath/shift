using System.Collections.Generic;
using NUnit.Framework;
using Shift.Detection;
using Shift.Match;
using Shift.Movement;
using Shift.Networking;
using UnityEngine;

namespace Shift.Tests
{
    public class Phase4EditModeTests
    {
        [Test]
        public void Suspicion_RemembersForAWhileThenFades()
        {
            var t = new SuspicionTracker();
            t.Report(3, SuspicionCue.Running, 100);
            Assert.IsTrue(t.IsSuspicious(3, 150, 120));
            Assert.IsFalse(t.IsSuspicious(3, 300, 120), "Memory expires");
            Assert.IsFalse(t.IsSuspicious(4, 150, 120), "Other players unaffected");
            t.Report(5, SuspicionCue.None, 100);
            Assert.IsFalse(t.IsSuspicious(5, 100, 120), "No cue, no record");
        }

        [Test]
        public void Suspicion_Cues()
        {
            Assert.AreEqual(SuspicionCue.None, SuspicionTracker.Evaluate(false, false, true, false, false, false), "A walking human isn't suspicious");
            Assert.AreEqual(SuspicionCue.MovingDisguised, SuspicionTracker.Evaluate(false, false, true, true, false, false));
            var all = SuspicionTracker.Evaluate(true, true, true, true, true, true);
            Assert.AreEqual(SuspicionCue.Running | SuspicionCue.Jumping | SuspicionCue.MovingDisguised | SuspicionCue.Transformed | SuspicionCue.Interacted, all);
        }

        [Test]
        public void EchoScan_RevealsOnlySuspiciousActiveHidersInRange_WithFuzz()
        {
            var c = new List<ScanCandidate>
            {
                new ScanCandidate { PlayerId = 1, Position = new Vector3(3, 0, 0), Suspicious = true, Active = true },
                new ScanCandidate { PlayerId = 2, Position = new Vector3(4, 0, 0), Suspicious = false, Active = true },   // still
                new ScanCandidate { PlayerId = 3, Position = new Vector3(30, 0, 0), Suspicious = true, Active = true },  // far
                new ScanCandidate { PlayerId = 4, Position = new Vector3(2, 0, 2), Suspicious = true, Active = false },  // caught
            };
            var pings = new Vector3[EchoScan.MaxPings];
            int n = EchoScan.Select(Vector3.zero, 10f, c, 1.5f, 42, pings);
            Assert.AreEqual(1, n);
            float off = Vector3.Distance(pings[0], c[0].Position);
            Assert.LessOrEqual(off, 1.5f + 1e-4f, "Within the fuzz radius");
            var again = new Vector3[EchoScan.MaxPings];
            EchoScan.Select(Vector3.zero, 10f, c, 1.5f, 42, again);
            Assert.AreEqual(pings[0], again[0], "Deterministic for a seed");
        }

        [Test]
        public void Capture_SmokeBlocksTheLine_AndReachIsMeasuredFromTheSeeker()
        {
            Assert.IsTrue(CaptureRules.SegmentHitsSphere(Vector3.zero, new Vector3(10, 0, 0), new Vector3(5, 0.5f, 0), 1f));
            Assert.IsFalse(CaptureRules.SegmentHitsSphere(Vector3.zero, new Vector3(10, 0, 0), new Vector3(5, 3f, 0), 1f));
            Assert.IsFalse(CaptureRules.SegmentHitsSphere(Vector3.zero, new Vector3(2, 0, 0), new Vector3(5, 0, 0), 1f), "Cloud beyond the target");
            Assert.IsTrue(CaptureRules.InReach(Vector3.zero, new Vector3(2.5f, 1.5f, 0), 3f), "Height doesn't count");
            Assert.IsFalse(CaptureRules.InReach(Vector3.zero, new Vector3(4f, 0, 0), 3f));
        }

        [Test]
        public void Aim_CameraRayMatchesThirdPersonCamera()
        {
            var r = AimMath.CameraRay(Vector3.zero, 0f, 0f);
            Assert.AreEqual(new Vector3(AimMath.ShoulderOffset, AimMath.PivotHeight, -AimMath.Distance), r.origin);
            Assert.AreEqual(Vector3.forward, r.direction);
            var turned = AimMath.CameraRay(Vector3.zero, 90f, 0f);
            Assert.AreEqual(1f, turned.direction.x, 1e-4f);
        }

        [Test]
        public void MatchText_ClockAndLabels()
        {
            Assert.AreEqual("4:00", MatchText.Clock(240f));
            Assert.AreEqual("0:01", MatchText.Clock(0.2f), "Rounds up so 0:00 means done");
            Assert.AreEqual("0:00", MatchText.Clock(-3f));
            Assert.AreEqual("HIDERS WIN", MatchText.Outcome(MatchOutcome.HidersWin));
            StringAssert.Contains("escaped", MatchText.Reason(OutcomeReason.HiderEscaped));
        }
    }
}
