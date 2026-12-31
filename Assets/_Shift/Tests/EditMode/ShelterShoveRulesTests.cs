using System.Collections.Generic;
using NUnit.Framework;
using Shift.Bots;
using Shift.Match;
using UnityEngine;

namespace Shift.Tests
{
    /// <summary>Shelter and shove rules: who, when, charges, prop picking, the cone, knock-back, fairness bounds, and the bots' learner.</summary>
    public class ShelterShoveRulesTests
    {
        [Test]
        public void Shelter_OnlyActiveHidersDuringTheHunt_WithLimitedCharges()
        {
            Assert.IsTrue(ShelterRules.CanBuild(Team.Hider, MatchPhase.Hunting, false, 0));
            Assert.IsTrue(ShelterRules.CanBuild(Team.Hider, MatchPhase.Escape, false, 1));
            Assert.IsFalse(ShelterRules.CanBuild(Team.Hider, MatchPhase.Hiding, false, 0), "Nobody is looking yet");
            Assert.IsFalse(ShelterRules.CanBuild(Team.Seeker, MatchPhase.Hunting, false, 0));
            Assert.IsFalse(ShelterRules.CanBuild(Team.Hider, MatchPhase.Hunting, true, 0), "Caught or escaped");
            Assert.IsFalse(ShelterRules.CanBuild(Team.Hider, MatchPhase.Hunting, false, ShelterRules.ChargesPerMatch), "Out of charges");
            Assert.AreEqual(0, ShelterRules.ChargesLeft(5));
        }

        [Test]
        public void Shelter_PicksTheNearestFreeProps_TwoToFour()
        {
            var props = new List<Vector3> { new Vector3(4.5f, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 2), new Vector3(9, 0, 0), new Vector3(0, 3, 1.5f), new Vector3(-2, 0, -2) };
            var free = new List<bool> { true, true, true, true, true, false };
            var picked = new int[ShelterRules.MaxProps];
            int n = ShelterRules.PickProps(Vector3.zero, props, free, picked);
            Assert.AreEqual(4, n);
            CollectionAssert.AreEqual(new[] { 1, 4, 2, 0 }, picked, "Nearest first (flat distance), the taken one (5) and the far one (3) skipped");
            Assert.AreEqual(0, ShelterRules.PickProps(new Vector3(20, 0, 20), props, free, picked), "Nothing within reach");
            var lonely = new List<Vector3> { new Vector3(1, 0, 0), new Vector3(30, 0, 0) };
            Assert.AreEqual(0, ShelterRules.PickProps(Vector3.zero, lonely, null, picked), "One prop isn't enough for a wall");
        }

        [Test]
        public void Shelter_SlotsAndNetworkPacking()
        {
            for (int count = ShelterRules.MinProps; count <= ShelterRules.MaxProps; count++)
            {
                var seen = new HashSet<Vector3>();
                for (int i = 0; i < count; i++)
                {
                    var p = ShelterRules.SlotLocal(i, count);
                    Assert.IsTrue(seen.Add(p), $"Slot {i} of {count} overlaps another");
                    Assert.LessOrEqual(Mathf.Abs(p.x), ShelterRules.WallWidth * 0.5f);
                    Assert.Less(p.y, ShelterRules.WallHeight);
                }
            }
            Vector3 c = ShelterRules.WallCenter(Vector3.zero, 90f);
            Assert.AreEqual(ShelterRules.WallDistance, c.x, 1e-4f, "The wall stands in front of the hider");
            var picked = new[] { 0, 7, 254, 31 };
            int packed = ShelterRules.PackProps(picked, 4);
            var back = new int[4];
            Assert.AreEqual(4, ShelterRules.UnpackProps(packed, back));
            CollectionAssert.AreEqual(picked, back);
            Assert.AreEqual(2, ShelterRules.UnpackProps(ShelterRules.PackProps(new[] { 3, 9 }, 2), back));
        }

        [Test]
        public void Shove_ReachConeKnockbackAndDecay()
        {
            Assert.IsTrue(ShoveRules.CanShove(Team.Seeker, MatchPhase.Hunting, false));
            Assert.IsFalse(ShoveRules.CanShove(Team.Seeker, MatchPhase.Hiding, false), "Blindfolded");
            Assert.IsFalse(ShoveRules.CanShove(Team.Hider, MatchPhase.Hunting, false));
            Assert.IsTrue(ShoveRules.InCone(Vector3.zero, 0f, new Vector3(0.5f, 0f, 2f)), "In front");
            Assert.IsFalse(ShoveRules.InCone(Vector3.zero, 0f, new Vector3(0f, 0f, -1f)), "Behind");
            Assert.IsFalse(ShoveRules.InCone(Vector3.zero, 0f, new Vector3(2f, 0f, 0.5f)), "Beside, outside the cone");
            Assert.IsFalse(ShoveRules.InCone(Vector3.zero, 0f, new Vector3(0f, 0f, ShoveRules.Range + 0.1f)), "Out of reach");
            Assert.IsTrue(ShoveRules.InCone(Vector3.zero, 90f, new Vector3(2f, 1.5f, 0f)), "Height doesn't matter, yaw does");

            var kb = ShoveRules.Knockback(new Vector3(1, 0, 1), 0f, new Vector3(1, 3, 3));
            Assert.AreEqual(0f, kb.y, 1e-5f, "Flat");
            Assert.AreEqual(ShoveRules.KnockbackSpeed, kb.magnitude, 1e-4f);
            Assert.Greater(kb.z, 0f, "Away from the seeker");
            Assert.AreEqual(ShoveRules.KnockbackSpeed, ShoveRules.Knockback(Vector3.zero, 0f, Vector3.zero).magnitude, 1e-4f, "On top of each other: along the seeker's facing");

            Vector3 v = kb;
            float t = 0f, dist = 0f;
            while (v.sqrMagnitude > 0f && t < 5f) { dist += v.magnitude / 60f; v = ShoveRules.Decay(v, 1f / 60f); t += 1f / 60f; }
            Assert.Less(t, 0.6f, "A push dies away in about half a second");
            Assert.AreEqual(ShoveRules.PushDistance, dist, 0.15f);
        }

        [Test]
        public void Balance_KeepsRoundsFair()
        {
            var rules = new MatchRules();
            // Shelters: at most two short walls per hider per round, with a gap between them.
            Assert.LessOrEqual(ShelterRules.ChargesPerMatch * ShelterRules.DurationSeconds, 0.1f * rules.HuntingSeconds, "Shelters cover at most a tenth of the hunt");
            Assert.Greater(ShelterRules.CooldownSeconds, ShelterRules.DurationSeconds, "No back-to-back walls");
            Assert.Less(ShelterRules.WallWidth, 3f, "A wall, not a room: seekers can walk round it");
            // Shoves: never a better test than the catch itself, never a way to fling someone away.
            Assert.Greater(ShoveRules.CooldownSeconds, 1.5f * 4, "Much slower than a missed catch (1.5 s)");
            Assert.Less(ShoveRules.Range, 3f, "Shorter than the catch reach (3 m)");
            Assert.Less(ShoveRules.PushDistance, 2.5f, "A push moves a hider a couple of metres at most");
            Assert.Greater(ShoveRules.ImmunitySeconds, 1f, "No juggling one hider");
        }

        [Test]
        public void Learner_UsesWhatWorks_AndNeverGivesUp()
        {
            var l = new UsageLearner();
            float start = l.Chance(0.5f);
            for (int i = 0; i < 10; i++) l.Record(true);
            Assert.Greater(l.Chance(0.5f), start, "Success makes a move more likely");
            Assert.LessOrEqual(l.Chance(1f), 1f);
            for (int i = 0; i < 40; i++) l.Record(false);
            Assert.AreEqual(UsageLearner.MinRate, l.Rate, 1e-5f);
            Assert.Greater(l.Chance(0.5f), 0f, "Still tries now and then");
            Assert.Less(l.Chance(0.5f), start);
            Assert.AreEqual(50, l.Tries);
            Assert.AreEqual(10, l.Successes);
            l.Reset();
            Assert.AreEqual(start, l.Chance(0.5f), 1e-5f);
        }
    }
}
