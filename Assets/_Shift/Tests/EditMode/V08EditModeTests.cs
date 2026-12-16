using System;
using System.Collections.Generic;
using NUnit.Framework;
using Shift.Bots;
using Shift.Core;
using Shift.Economy;
using Shift.Maps;
using Shift.Match;
using Shift.Networking;
using Shift.Players;
using UnityEngine;

namespace Shift.Tests
{
    /// <summary>v0.8: solo bots, taunts, quick chat, paint-to-blend, festivals.</summary>
    public class V08EditModeTests
    {
        [Test]
        public void Festival_PongalWindow()
        {
            Assert.AreEqual(Festival.None, SeasonalCalendar.Active(new DateTime(2027, 1, 12)));
            for (int d = 13; d <= 17; d++) Assert.AreEqual(Festival.Pongal, SeasonalCalendar.Active(new DateTime(2027, 1, d)), $"Jan {d}");
            Assert.AreEqual(Festival.None, SeasonalCalendar.Active(new DateTime(2027, 1, 18)));
        }

        [Test]
        public void Festival_DiwaliWindowFollowsTheTable()
        {
            Assert.IsTrue(SeasonalCalendar.TryGetDiwali(2026, out var day));
            Assert.AreEqual(new DateTime(2026, 11, 8), day);
            Assert.AreEqual(Festival.None, SeasonalCalendar.Active(new DateTime(2026, 11, 4)));
            Assert.AreEqual(Festival.Diwali, SeasonalCalendar.Active(new DateTime(2026, 11, 5)));
            Assert.AreEqual(Festival.Diwali, SeasonalCalendar.Active(new DateTime(2026, 11, 8, 23, 59, 0)));
            Assert.AreEqual(Festival.Diwali, SeasonalCalendar.Active(new DateTime(2026, 11, 10)));
            Assert.AreEqual(Festival.None, SeasonalCalendar.Active(new DateTime(2026, 11, 11)));
            Assert.AreEqual(Festival.Diwali, SeasonalCalendar.Active(new DateTime(2027, 10, 29)));
            Assert.AreEqual(Festival.None, SeasonalCalendar.Active(new DateTime(2026, 12, 15)));
            Assert.IsFalse(SeasonalCalendar.TryGetDiwali(2040, out _), "Unknown years have no Diwali rather than a wrong date");
            Assert.IsTrue(SeasonalCalendar.TryGetWindow(Festival.Diwali, 2028, out var first, out var last));
            Assert.AreEqual(5, (last - first).Days, "Six days: three before, the day, two after");
        }

        [Test]
        public void Festival_OverrideAndToggle()
        {
            bool was = SeasonalTheme.Enabled;
            try
            {
                SeasonalTheme.SetOverride(Festival.Diwali);
                SeasonalTheme.Enabled = true;
                Assert.AreEqual(Festival.Diwali, SeasonalTheme.Current);
                SeasonalTheme.Enabled = false;
                Assert.AreEqual(Festival.None, SeasonalTheme.Current, "Turning decorations off hides the theme");
                Assert.AreEqual(Festival.Diwali, SeasonalTheme.Today, "…but the festival (and its gift) is still on");
            }
            finally
            {
                SeasonalTheme.Enabled = was;
                SeasonalTheme.SetOverride(null);
            }
        }

        [Test]
        public void FestivalGifts_AreFreeOnceAndNeverSold()
        {
            Assert.IsTrue(CosmeticCatalog.TryGetFestivalGift(Festival.Pongal, out var pongal));
            Assert.IsTrue(CosmeticCatalog.TryGetFestivalGift(Festival.Diwali, out var diwali));
            Assert.AreEqual(CosmeticSlot.Color, pongal.Slot);
            Assert.AreEqual(CosmeticSlot.Hat, diwali.Slot);
            var ids = new HashSet<byte>();
            foreach (var c in CosmeticCatalog.All) Assert.IsTrue(ids.Add(c.Id), $"Duplicate cosmetic ID {c.Id}");

            var p = new PlayerProfile { Coins = 9999, Level = 50 };
            Assert.AreEqual(PlayerProfile.BuyResult.FestivalGift, p.Buy(diwali.Id));
            Assert.IsFalse(p.Owns(diwali.Id));
            Assert.IsTrue(p.ClaimFestivalGift(Festival.Diwali));
            Assert.IsTrue(p.Owns(diwali.Id));
            Assert.IsFalse(p.ClaimFestivalGift(Festival.Diwali), "Only once");
            Assert.IsFalse(p.ClaimFestivalGift(Festival.None));
            Assert.AreEqual(9999, p.Coins, "Gifts are free");
            Assert.IsTrue(p.Equip(diwali.Id));
            Assert.AreEqual(diwali.Id, CosmeticCatalog.Sanitize(diwali.Id, CosmeticSlot.Hat), "Other players see the gift hat");
        }

        [Test]
        public void Taunt_RulesAndRewards()
        {
            Assert.IsTrue(TauntRules.CanTaunt(Team.Hider, MatchPhase.Hunting, false));
            Assert.IsTrue(TauntRules.CanTaunt(Team.Hider, MatchPhase.Escape, false));
            Assert.IsFalse(TauntRules.CanTaunt(Team.Hider, MatchPhase.Hiding, false), "Not while seekers are blindfolded");
            Assert.IsFalse(TauntRules.CanTaunt(Team.Seeker, MatchPhase.Hunting, false));
            Assert.IsFalse(TauntRules.CanTaunt(Team.Hider, MatchPhase.Hunting, true), "Not once caught");
            for (byte i = 0; i < 8; i++) Assert.IsNotEmpty(TauntRules.Emote(i));

            var none = RewardRules.For(new MatchPerformance { Team = Team.Hider, Captured = true });
            var two = RewardRules.For(new MatchPerformance { Team = Team.Hider, Captured = true, Taunts = 2 });
            var many = RewardRules.For(new MatchPerformance { Team = Team.Hider, Captured = true, Taunts = 50 });
            Assert.AreEqual(none.Xp + 2 * RewardRules.TauntXp, two.Xp);
            Assert.AreEqual(none.Coins + 2 * RewardRules.TauntCoins, two.Coins);
            Assert.AreEqual(none.Xp + TauntRules.MaxRewardedPerMatch * RewardRules.TauntXp, many.Xp, "Capped per match");
            var seeker = RewardRules.For(new MatchPerformance { Team = Team.Seeker, Taunts = 3 });
            Assert.AreEqual(RewardRules.ParticipationXp, seeker.Xp, "Seekers can't taunt for points");

            var profile = new PlayerProfile();
            profile.Apply("m1", new MatchPerformance { Team = Team.Hider, Taunts = 3 }, two);
            Assert.AreEqual(3, profile.Taunts);
        }

        [Test]
        public void Paint_RulesAndPacking()
        {
            Assert.IsTrue(PaintRules.CanPaint(Team.Hider, MatchPhase.Hiding, false, true));
            Assert.IsFalse(PaintRules.CanPaint(Team.Hider, MatchPhase.Hunting, false, false), "Only a disguised hider");
            Assert.IsFalse(PaintRules.CanPaint(Team.Seeker, MatchPhase.Hunting, false, true));
            Assert.IsFalse(PaintRules.CanPaint(Team.Hider, MatchPhase.Results, false, true));
            Assert.IsFalse(PaintRules.TryUnpack(0, out _, out _, out _), "0 = no paint");
            int packed = PaintRules.Pack(0, 0, 0);
            Assert.AreNotEqual(0, packed, "Black paint is still paint");
            Assert.IsTrue(PaintRules.TryUnpack(PaintRules.Pack(12, 200, 255), out var r, out var g, out var b));
            Assert.AreEqual(12, r);
            Assert.AreEqual(200, g);
            Assert.AreEqual(255, b);
        }

        [Test]
        public void Paint_TintsAndClearsAWornProp()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var r = go.GetComponent<Renderer>();
                Shift.Disguise.DisguisePaint.ApplyTint(go, Color.green, 1f);
                Assert.IsTrue(r.HasPropertyBlock());
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                Assert.AreEqual(Color.green.g, mpb.GetColor("_BaseColor").g, 0.01f);
                Shift.Disguise.DisguisePaint.ApplyTint(go, null, 1f);
                Assert.IsFalse(r.HasPropertyBlock(), "Paint washes off");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void QuickChat_IsAFixedKidSafeList()
        {
            var ids = new HashSet<byte>();
            int stickers = 0;
            foreach (var e in QuickChat.All)
            {
                Assert.AreNotEqual(0, e.Id);
                Assert.IsTrue(ids.Add(e.Id), $"Duplicate chat ID {e.Id}");
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.Text));
                Assert.LessOrEqual(e.Text.Length, 20, "Fits a button");
                if (e.IsSticker) stickers++;
            }
            Assert.GreaterOrEqual(stickers, 4);
            Assert.IsFalse(QuickChat.IsValid(0));
            Assert.IsFalse(QuickChat.IsValid(255));
        }

        [Test]
        public void SoloRoles_MatchTheOnlineRules()
        {
            var raw = new RawInput { Move = Vector2.one, Buttons = PlayerButtons.Jump | PlayerButtons.Capture | PlayerButtons.Disguise | PlayerButtons.Ability, RequestedDisguise = 3 };
            var frozen = RoleInputFilter.Apply(raw, Team.Seeker, MatchPhase.Hiding);
            Assert.AreEqual(Vector2.zero, frozen.Move, "Seekers wait while hiders hide");
            Assert.AreEqual(PlayerButtons.None, frozen.Buttons);
            var seeker = RoleInputFilter.Apply(raw, Team.Seeker, MatchPhase.Hunting);
            Assert.AreEqual(0, (int)(seeker.Buttons & PlayerButtons.Disguise), "Seekers can't disguise");
            Assert.AreNotEqual(0, (int)(seeker.Buttons & PlayerButtons.Capture));
            var hider = RoleInputFilter.Apply(raw, Team.Hider, MatchPhase.Hunting);
            Assert.AreEqual(0, (int)(hider.Buttons & PlayerButtons.Capture), "Hiders can't catch");
            Assert.AreNotEqual(0, (int)(hider.Buttons & PlayerButtons.Disguise));
            var results = RoleInputFilter.Apply(raw, Team.Seeker, MatchPhase.Results);
            Assert.AreEqual(0, (int)(results.Buttons & (PlayerButtons.Capture | PlayerButtons.Ability)));
        }

        [Test]
        public void SoloSpawns_DoNotOverlap()
        {
            for (int i = 0; i < SoloMatch.MaxBots + 1; i++)
            for (int j = i + 1; j < SoloMatch.MaxBots + 1; j++)
            {
                SoloMatch.SpawnPose(i, out var a, out _);
                SoloMatch.SpawnPose(j, out var b, out _);
                Assert.Greater((a - b).magnitude, 1.2f, $"{i} vs {j}");
            }
        }

        [Test]
        public void FestivalDecor_MeshesAreLowPolyAndFaceOut()
        {
            var disc = SeasonalDecor.Meshes.Disc;
            Assert.LessOrEqual(disc.triangles.Length / 3, 24);
            foreach (var n in disc.normals) Assert.Greater(n.y, 0.9f, "Discs face up");
            var diya = SeasonalDecor.Meshes.Diya;
            Assert.LessOrEqual(diya.triangles.Length / 3 + SeasonalDecor.Meshes.Flame.triangles.Length / 3, 120, "One diya stays cheap");
            var pot = SeasonalDecor.Meshes.Pot;
            var b = pot.bounds;
            Assert.AreEqual(0.45f, b.max.y, 0.01f);
            // A side vertex's normal points away from the axis.
            var v = pot.vertices;
            var normals = pot.normals;
            int side = 10 * 2; // third ring of the outline
            Vector3 radial = new Vector3(v[side].x, 0f, v[side].z).normalized;
            Assert.Greater(Vector3.Dot(normals[side], radial), 0.2f);
        }
    }
}
