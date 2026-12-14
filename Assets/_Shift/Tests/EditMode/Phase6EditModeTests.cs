using System.IO;
using NUnit.Framework;
using Shift.Economy;
using Shift.Match;
using Shift.SaveSystem;
using UnityEngine;

namespace Shift.Tests
{
    public class Phase6EditModeTests
    {
        [Test]
        public void Rewards_FollowTheRules()
        {
            var hiderEscaped = RewardRules.For(new MatchPerformance { Team = Team.Hider, Won = true, Escaped = true, Objectives = 2 });
            Assert.AreEqual(50 + 100 + 150 + 80 + 75, hiderEscaped.Xp);
            Assert.AreEqual(10 + 10 + 15, hiderEscaped.Coins);
            var hiderCaught = RewardRules.For(new MatchPerformance { Team = Team.Hider, Captured = true });
            Assert.AreEqual(50, hiderCaught.Xp, "Taking part still earns XP");
            Assert.AreEqual(10, hiderCaught.Coins, "Finishing earns coins");
            var seeker = RewardRules.For(new MatchPerformance { Team = Team.Seeker, Won = true, Captures = 3 });
            Assert.AreEqual(50 + 180 + 75, seeker.Xp);
            Assert.AreEqual(10 + 15 + 15, seeker.Coins);
            Assert.AreEqual(50, RewardRules.For(new MatchPerformance { Team = Team.Seeker, Captures = -5 }).Xp, "Negative counts can't subtract");
        }

        [Test]
        public void Levels_CarryOverAndCap()
        {
            int level = 1, xp = 0;
            Assert.AreEqual(0, Levels.AddXp(ref level, ref xp, 199));
            Assert.AreEqual(1, Levels.AddXp(ref level, ref xp, 1));
            Assert.AreEqual(2, level);
            Assert.AreEqual(0, xp);
            Assert.AreEqual(2, Levels.AddXp(ref level, ref xp, 300 + 400 + 10), "Several levels at once");
            Assert.AreEqual(4, level);
            Assert.AreEqual(10, xp);
            int max = Levels.MaxLevel, x2 = 0;
            Levels.AddXp(ref max, ref x2, 1_000_000);
            Assert.AreEqual(Levels.MaxLevel, max);
        }

        [Test]
        public void Profile_AppliesEachMatchOnce()
        {
            var p = new PlayerProfile();
            var perf = new MatchPerformance { Team = Team.Seeker, Won = true, Captures = 2 };
            var r = RewardRules.For(perf);
            Assert.GreaterOrEqual(p.Apply("m1", perf, r), 0);
            Assert.AreEqual(-1, p.Apply("m1", perf, r), "Same match ID can't pay twice");
            Assert.AreEqual(1, p.MatchesPlayed);
            Assert.AreEqual(1, p.MatchesWon);
            Assert.AreEqual(2, p.HidersCaptured);
            Assert.AreEqual(r.Coins, p.Coins);
        }

        [Test]
        public void Shop_RespectsCoinsLevelsAndOwnership()
        {
            var p = new PlayerProfile();
            Assert.AreEqual(PlayerProfile.BuyResult.AlreadyOwned, p.Buy(CosmeticCatalog.DefaultColor));
            Assert.AreEqual(PlayerProfile.BuyResult.NotEnoughCoins, p.Buy(3));
            p.Coins = 1000;
            Assert.AreEqual(PlayerProfile.BuyResult.LevelTooLow, p.Buy(8), "Gold needs level 10");
            Assert.AreEqual(PlayerProfile.BuyResult.Ok, p.Buy(3));
            Assert.AreEqual(940, p.Coins);
            Assert.IsTrue(p.Equip(3));
            Assert.AreEqual(3, p.EquippedColor);
            Assert.IsFalse(p.Equip(5), "Can't equip what you don't own");
            Assert.IsTrue(p.Equip(CosmeticCatalog.DefaultHat));
        }

        [Test]
        public void Cosmetics_SanitizeBadIds()
        {
            Assert.AreEqual(CosmeticCatalog.DefaultColor, CosmeticCatalog.Sanitize(200, CosmeticSlot.Color));
            Assert.AreEqual(CosmeticCatalog.DefaultHat, CosmeticCatalog.Sanitize(3, CosmeticSlot.Hat), "A colour ID in the hat slot");
            Assert.AreEqual(22, CosmeticCatalog.Sanitize(22, CosmeticSlot.Hat));
            var ids = new System.Collections.Generic.HashSet<byte>();
            foreach (var c in CosmeticCatalog.All) Assert.IsTrue(ids.Add(c.Id), "Unique IDs");
        }

        [Test]
        public void ProfileStore_RoundTripsAndRejectsTampering()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "shift-profile-test");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var store = new ProfileStore(dir, "device-123");
            var p = store.LoadOrCreate("Tester");
            p.Coins = 77;
            p.Level = 4;
            store.Save(p);
            var again = new ProfileStore(dir, "device-123").LoadOrCreate("x");
            Assert.AreEqual(77, again.Coins);
            Assert.AreEqual(4, again.Level);

            // Edit the coins by hand: the MAC no longer matches, so the edit is ignored (backup is used instead).
            string text = File.ReadAllText(store.FilePath).Replace("\\\"Coins\\\":77", "\\\"Coins\\\":99999");
            File.WriteAllText(store.FilePath, text);
            var tampered = new ProfileStore(dir, "device-123").LoadOrCreate("x");
            Assert.AreNotEqual(99999, tampered.Coins);

            var otherDevice = new ProfileStore(dir, "device-456").LoadOrCreate("Fresh");
            Assert.AreEqual("Fresh", otherDevice.DisplayName, "A profile copied from another device isn't accepted");
            Directory.Delete(dir, true);
        }

        [Test]
        public void Leaderboard_RanksByWins()
        {
            var b = new LocalLeaderboard();
            b.Record("Ana", true, 2, false);
            b.Record("Bo", false, 0, true);
            b.Record("Bo", true, 0, true);
            b.Record("Cy", true, 0, false);
            b.Record("Bo", true, 1, false);
            Assert.AreEqual("Bo", b.Entries[0].Name);
            Assert.AreEqual(3, b.Entries[0].Matches);
            Assert.AreEqual(2, b.Entries[0].Wins);
        }

        [Test]
        public void Graphics_TiersAndRecommendation()
        {
            Assert.AreEqual(GraphicsTier.Low, GraphicsPrefs.Recommended(3000));
            Assert.AreEqual(GraphicsTier.Medium, GraphicsPrefs.Recommended(4096));
            Assert.AreEqual(GraphicsTier.High, GraphicsPrefs.Recommended(8192));
            Assert.AreEqual(30, GraphicsPrefs.Settings(GraphicsTier.Low).TargetFps, "30 fps fallback tier");
            Assert.AreEqual(0f, GraphicsPrefs.Settings(GraphicsTier.Low).ShadowDistance);
            Assert.AreEqual(60, GraphicsPrefs.Settings(GraphicsTier.High).TargetFps);
        }

        [Test]
        public void ControlLayout_SavesAndResets()
        {
            ControlLayout.Reset();
            ControlLayout.Set("Jump", new Vector2(-250, 300));
            Assert.IsTrue(ControlLayout.TryGet("Jump", out var p));
            Assert.AreEqual(new Vector2(-250, 300), p);
            ControlLayout.Reset();
            Assert.IsFalse(ControlLayout.TryGet("Jump", out _));
        }
    }
}

namespace Shift.Tests
{
    public class Phase7EditModeTests
    {
        [NUnit.Framework.Test]
        public void Diagnostics_WritesAndPrunesReports()
        {
            for (int i = 0; i < Shift.Core.Diagnostics.KeptReports + 2; i++)
            {
                Shift.Core.Diagnostics.ResetRateLimit();
                var path = Shift.Core.Diagnostics.Capture("Test exception " + i, "at Test()");
                NUnit.Framework.Assert.IsNotNull(path);
                System.Threading.Thread.Sleep(1100); // file names are per second
            }
            var files = System.IO.Directory.GetFiles(Shift.Core.Diagnostics.ReportDirectory, "report-*.txt");
            NUnit.Framework.Assert.LessOrEqual(files.Length, Shift.Core.Diagnostics.KeptReports);
            StringAssertContains(System.IO.File.ReadAllText(files[files.Length - 1]), "Device:");
        }

        [NUnit.Framework.Test]
        public void Diagnostics_RateLimited()
        {
            Shift.Core.Diagnostics.ResetRateLimit();
            NUnit.Framework.Assert.IsNotNull(Shift.Core.Diagnostics.Capture("a", ""));
            NUnit.Framework.Assert.IsNull(Shift.Core.Diagnostics.Capture("b", ""), "Second report within 10 s is dropped");
        }

        [NUnit.Framework.Test]
        public void Governor_LowersOnlyAfterTwoBadWindows()
        {
            NUnit.Framework.Assert.IsFalse(Shift.SaveSystem.FrameRateGovernor.ShouldLower(new[] { 40f, 60f, 40f }, 60), "Isolated dips don't count");
            NUnit.Framework.Assert.IsTrue(Shift.SaveSystem.FrameRateGovernor.ShouldLower(new[] { 60f, 45f, 44f }, 60));
            NUnit.Framework.Assert.IsFalse(Shift.SaveSystem.FrameRateGovernor.ShouldLower(new[] { 50f, 49f }, 60), "Above 80% of target is fine");
        }

        private static void StringAssertContains(string s, string sub) => NUnit.Framework.StringAssert.Contains(sub, s);
    }
}
