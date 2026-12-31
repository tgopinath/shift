using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shift.Core;
using Shift.Economy;
using Shift.Match;
using UnityEngine;

namespace Shift.Tests
{
    /// <summary>Cloud save: JSON, the conflict-free merge, profile ↔ save, and the new play-unlocked cosmetics.</summary>
    public class CloudSaveTests
    {
        // ---------------- MiniJson ----------------

        [Test]
        public void MiniJson_ParsesAndWritesFirestoreShapes()
        {
            const string json = "{\"name\":\"projects/p/databases/(default)/documents/bt_players/u1\",\"fields\":{\"xp\":{\"integerValue\":\"12\"},"
                                + "\"got\":{\"arrayValue\":{}},\"name\":{\"nullValue\":null},\"games\":{\"mapValue\":{\"fields\":{\"shift\":{\"mapValue\":{\"fields\":"
                                + "{\"save\":{\"stringValue\":\"{\\\"v\\\":1,\\\"xp\\\":5}\"}}}}}}}},\"ok\":true,\"pi\":3.5,\"neg\":-7,\"s\":\"a\\u00e9\\n\"}";
            var root = MiniJson.Parse(json);
            var fields = MiniJson.Obj(root, "fields");
            Assert.AreEqual(12, MiniJson.Long(MiniJson.Obj(fields, "xp"), "integerValue"));
            var games = MiniJson.Obj(MiniJson.Obj(MiniJson.Obj(fields, "games"), "mapValue"), "fields");
            var shiftFields = MiniJson.Obj(MiniJson.Obj(games, "shift"), "mapValue");
            string save = MiniJson.Str(MiniJson.Obj(MiniJson.Obj(shiftFields, "fields"), "save"), "stringValue");
            Assert.AreEqual("{\"v\":1,\"xp\":5}", save);
            Assert.IsNull(MiniJson.Obj(fields, "missing"));
            Assert.IsTrue(MiniJson.Bool(root, "ok"));
            Assert.AreEqual(3.5, (double)((Dictionary<string, object>)root)["pi"], 1e-9);
            Assert.AreEqual(-7L, ((Dictionary<string, object>)root)["neg"]);
            Assert.AreEqual("a\u00e9\n", MiniJson.Str(root, "s"));

            string back = MiniJson.Serialize(root);
            Assert.AreEqual(MiniJson.Serialize(MiniJson.Parse(back)), back, "Write → read → write is stable");
            Assert.IsFalse(MiniJson.TryParse("{\"a\":", out _), "Truncated JSON is rejected, not half-read");
            Assert.IsFalse(MiniJson.TryParse("[1,2]x", out _));
            Assert.AreEqual("[1,\"q\\\"\",null,true]", MiniJson.Serialize(new List<object> { 1, "q\"", null, true }));
        }

        // ---------------- merge ----------------

        private static CloudSaveData Save(int xp = 0, int earned = 0, int matches = 0, int wins = 0, int[] owned = null, int hat = 20, long equipAt = 0, string name = "A", long nameAt = 0)
        {
            var d = new CloudSaveData { xp = xp, earned = earned, matches = matches, wins = wins, hat = hat, color = 1, trail = 30, emote = 50, equipAt = equipAt, name = name, nameAt = nameAt };
            d.owned = new List<int>(owned ?? new[] { 1, 2, 20, 30, 50 });
            return d;
        }

        [Test]
        public void Merge_KeepsTheMostOfEveryCounter_AndTheUnionOfOwnedItems()
        {
            var phone = Save(xp: 900, earned: 120, matches: 9, wins: 2, owned: new[] { 1, 2, 20, 30, 50, 21 });
            var tablet = Save(xp: 400, earned: 300, matches: 4, wins: 3, owned: new[] { 1, 2, 20, 30, 50, 3, 25 });
            var m = CloudSave.Merge(phone, tablet);
            Assert.AreEqual(900, m.xp);
            Assert.AreEqual(300, m.earned);
            Assert.AreEqual(9, m.matches);
            Assert.AreEqual(3, m.wins);
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3, 20, 21, 25, 30, 50 }, m.owned);
            CollectionAssert.IsOrdered(m.owned);
        }

        [Test]
        public void Merge_LoadoutAndName_NewestChoiceWins()
        {
            var a = Save(hat: 21, equipAt: 1000, name: "Old", nameAt: 5000, owned: new[] { 1, 20, 21, 22, 30, 50 });
            var b = Save(hat: 22, equipAt: 2000, name: "New", nameAt: 4000, owned: new[] { 1, 20, 21, 22, 30, 50 });
            var m = CloudSave.Merge(a, b);
            Assert.AreEqual(22, m.hat, "The later equip wins");
            Assert.AreEqual("Old", m.name, "The later rename wins");
            Assert.AreEqual(2000, m.equipAt);
            Assert.AreEqual(CloudSave.Merge(Save(hat: 21, equipAt: 7), Save(hat: 22, equipAt: 7)).hat,
                CloudSave.Merge(Save(hat: 22, equipAt: 7), Save(hat: 21, equipAt: 7)).hat, "A tie is settled the same way on both devices");
            Assert.AreEqual("Ann", CloudSave.Merge(Save(name: "Ann"), Save(name: "Bob")).name);
            Assert.AreEqual("Ann", CloudSave.Merge(Save(name: "Bob"), Save(name: "Ann")).name);
        }

        [Test]
        public void Merge_IsIdempotentCommutativeAndAssociative()
        {
            var a = Save(xp: 10, earned: 5, matches: 1, owned: new[] { 1, 20, 30, 50, 3 }, hat: 20, equipAt: 3);
            var b = Save(xp: 30, earned: 2, matches: 4, owned: new[] { 1, 20, 30, 50, 4 }, hat: 20, equipAt: 9);
            var c = Save(xp: 20, earned: 9, matches: 2, wins: 2, owned: new[] { 2, 20, 30, 50 }, hat: 20, equipAt: 1);
            Assert.IsTrue(CloudSave.SameProgress(a, CloudSave.Merge(a, a)), "Merging with itself changes nothing");
            Assert.IsTrue(CloudSave.SameProgress(CloudSave.Merge(a, b), CloudSave.Merge(b, a)), "Order doesn't matter");
            Assert.IsTrue(CloudSave.SameProgress(CloudSave.Merge(CloudSave.Merge(a, b), c), CloudSave.Merge(a, CloudSave.Merge(b, c))), "Grouping doesn't matter");
            Assert.IsTrue(CloudSave.SameProgress(a, CloudSave.Merge(a, null)));
            Assert.IsTrue(CloudSave.SameProgress(b, CloudSave.Merge(null, b)));
        }

        [Test]
        public void Coins_AreEarnedMinusSpent_SoPurchasesOnTwoDevicesBothCount()
        {
            var phone = new PlayerProfile { Coins = 100, CoinsEarned = 100 };
            var tablet = new PlayerProfile { Coins = 100, CoinsEarned = 100 };
            Assert.AreEqual(PlayerProfile.BuyResult.Ok, phone.Buy(3));   // Grape 60
            Assert.AreEqual(PlayerProfile.BuyResult.Ok, tablet.Buy(21)); // Party cone 50
            var merged = CloudSave.Merge(CloudSave.FromProfile(phone), CloudSave.FromProfile(tablet));
            CloudSave.ApplyTo(phone, merged);
            Assert.IsTrue(phone.Owns(3) && phone.Owns(21), "Both purchases kept");
            Assert.AreEqual(0, phone.Coins, "100 earned − 110 spent can't go below zero (the offline overspend is the player's gain)");

            var rich = new PlayerProfile { Coins = 500, CoinsEarned = 500 };
            rich.Buy(3);
            var p2 = new PlayerProfile();
            CloudSave.ApplyTo(p2, CloudSave.FromProfile(rich));
            Assert.AreEqual(440, p2.Coins, "A fresh device gets the same balance");
        }

        [Test]
        public void ApplyTo_RebuildsLevelFromTotalXp_AndUnlocksByMergedStats()
        {
            var p = new PlayerProfile();
            var d = CloudSave.FromProfile(p);
            d.xp = 200 + 300 + 50; // level 3 and 50 into it
            d.matches = 5;         // Paper boat (play 5 matches)
            d.survivals = 5;       // Marigold ring
            d.hat = 25;
            d.equipAt = 10;
            Assert.IsTrue(CloudSave.ApplyTo(p, d));
            Assert.AreEqual(3, p.Level);
            Assert.AreEqual(50, p.XpIntoLevel);
            Assert.IsTrue(p.Owns(25) && p.Owns(26), "Play unlocks follow the merged stats");
            Assert.AreEqual(25, p.EquippedHat, "The loadout from the cloud is worn once owned");
            Assert.IsFalse(CloudSave.ApplyTo(p, CloudSave.FromProfile(p)), "Applying the same save again changes nothing");

            var q = new PlayerProfile();
            var bad = CloudSave.FromProfile(q);
            bad.hat = 23;  // Lantern crown, not owned anywhere
            bad.color = 200; // junk
            bad.owned.Add(250); // unknown ID
            CloudSave.ApplyTo(q, bad);
            Assert.AreEqual(CosmeticCatalog.DefaultHat, q.EquippedHat, "An unowned item can't be worn");
            Assert.AreEqual(CosmeticCatalog.DefaultColor, q.EquippedColor);
            Assert.IsFalse(q.Owns(250));
        }

        [Test]
        public void SaveJson_RoundTrips_AndStaysUnderTheSitesLimit()
        {
            var p = new PlayerProfile { TotalXp = 123456, MatchesPlayed = 999, DisplayName = "Tester" };
            foreach (var c in CosmeticCatalog.All) if (!p.Owns(c.Id)) p.Owned.Add(c.Id);
            var d = CloudSave.FromProfile(p);
            string json = d.ToJson();
            Assert.Less(json.Length, CloudSaveData.MaxBytes / 4, json);
            Assert.IsTrue(CloudSave.SameProgress(d, CloudSaveData.FromJson(json)));
            Assert.IsNull(CloudSaveData.FromJson("not json"));
            Assert.IsNull(CloudSaveData.FromJson(""));
        }

        [Test]
        public void OldProfiles_GetCoinsEarnedAndNewStarterItems()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "shift-cloud-migrate");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var store = new ProfileStore(dir, "dev");
            var p = store.LoadOrCreate("Old");
            p.Owned = new List<byte> { 1, 2, 20, 3 }; // a v0.9 profile: no trail/emote defaults, bought Grape
            p.Coins = 40;
            p.CoinsEarned = 0;
            p.EquippedTrail = 0;
            p.EquippedEmote = 0;
            store.Save(p);
            var loaded = new ProfileStore(dir, "dev").LoadOrCreate("x");
            Assert.AreEqual(100, loaded.CoinsEarned, "40 left + 60 spent");
            Assert.IsTrue(loaded.Owns(CosmeticCatalog.DefaultTrail) && loaded.Owns(CosmeticCatalog.DefaultEmote));
            Assert.AreEqual(CosmeticCatalog.DefaultTrail, loaded.EquippedTrail);
            Assert.IsFalse(loaded.Owns(9), "Festival gifts are not handed out on load");
            Assert.IsFalse(loaded.Owns(25), "Play unlocks are not handed out on load");
        }

        // ---------------- cosmetics ----------------

        [Test]
        public void NewCosmetics_TwelvePlusUnlockedByPlay_InEverySlot()
        {
            var ids = new HashSet<byte>();
            int play = 0;
            var slots = new HashSet<CosmeticSlot>();
            foreach (var c in CosmeticCatalog.All)
            {
                Assert.IsTrue(ids.Add(c.Id), $"Duplicate ID {c.Id}");
                Assert.IsFalse(string.IsNullOrWhiteSpace(c.Name));
                if (!c.IsPlayUnlock) continue;
                play++;
                slots.Add(c.Slot);
                Assert.AreEqual(0, c.Price, $"{c.Name} is earned, not sold");
                Assert.Greater(c.Target, 0);
                Assert.IsFalse(string.IsNullOrEmpty(CosmeticCatalog.StatLabel(c.Stat, c.Target)));
                if (c.Slot == CosmeticSlot.Emote) Assert.IsFalse(string.IsNullOrEmpty(c.Line), $"{c.Name} needs a line");
            }
            Assert.GreaterOrEqual(play, 12);
            CollectionAssert.IsSupersetOf(slots, new[] { CosmeticSlot.Color, CosmeticSlot.Hat, CosmeticSlot.Trail, CosmeticSlot.Emote });
            Assert.AreEqual(CosmeticCatalog.DefaultTrail, CosmeticCatalog.Sanitize(3, CosmeticSlot.Trail), "A colour ID in the trail slot");
            Assert.AreEqual(CosmeticCatalog.DefaultEmote, CosmeticCatalog.Sanitize(200, CosmeticSlot.Emote));
            Assert.AreEqual(33, CosmeticCatalog.Sanitize(33, CosmeticSlot.Trail));
        }

        [Test]
        public void PlayUnlocks_ComeFromMatches_NotFromTheShop()
        {
            var p = new PlayerProfile { Coins = 99999, Level = 50 };
            Assert.AreEqual(PlayerProfile.BuyResult.EarnedByPlay, p.Buy(54));
            Assert.IsFalse(p.Equip(54));
            var perf = new MatchPerformance { Team = Team.Hider, Shelters = 2 };
            for (int i = 0; i < 4; i++) p.Apply("m" + i, perf, RewardRules.For(perf));
            Assert.AreEqual(8, p.SheltersBuilt);
            Assert.IsFalse(p.Owns(54));
            p.Apply("m4", perf, RewardRules.For(perf));
            Assert.IsTrue(p.Owns(54), "Fort emote at 10 shelters");
            CollectionAssert.Contains(p.LastUnlocked, (byte)54);
            Assert.IsTrue(p.Equip(54));
            Assert.AreEqual(54, p.EquippedEmote);

            var seeker = new PlayerProfile();
            var shoves = new MatchPerformance { Team = Team.Seeker, Shoves = 10 };
            seeker.Apply("s", shoves, RewardRules.For(shoves));
            Assert.IsTrue(seeker.Owns(55), "Coming-through emote at 10 shoves");
            Assert.IsFalse(seeker.Owns(31));
            Assert.AreEqual(RewardRules.For(new MatchPerformance { Team = Team.Seeker }).Xp, RewardRules.For(shoves).Xp, "Shoves earn unlock progress, not XP");
        }
    }
}
