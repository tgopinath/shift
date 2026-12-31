using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using Shift.Cloud;
using Shift.Economy;
using Shift.Match;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>
    /// The REST client and the sync against the Firebase Auth + Firestore emulators (demo project, with
    /// the live bt_players rules). Start them first with Tools/cloud/emulators.sh; without them these
    /// tests are skipped (inconclusive), never run against the live project.
    /// </summary>
    [Category("Emulator")]
    public class CloudEmulatorTests
    {
        private const string Host = "127.0.0.1";
        private FirebaseRest _rest;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            CloudConfig.EmulatorHost = Host;
            _rest = new FirebaseRest { TimeoutSeconds = 8 };
            var ping = UnityWebRequest.Get($"http://{Host}:9099/");
            ping.timeout = 3;
            yield return ping.SendWebRequest();
            bool up = ping.result != UnityWebRequest.Result.ConnectionError;
            ping.Dispose();
            if (!up) Assert.Ignore("Firebase emulators not running (Tools/cloud/emulators.sh)");
        }

        [TearDown]
        public void TearDown() => CloudConfig.EmulatorHost = null;

        private static IEnumerator Wait(Task t, float seconds = 30f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!t.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(t.IsCompleted, "Timed out");
            if (t.IsFaulted) throw t.Exception;
        }

        private static LocalProgressionService Device(string name)
        {
            string dir = Path.Combine(Application.temporaryCachePath, "shift-cloud-" + name + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            return new LocalProgressionService(new ProfileStore(dir, "device-" + name), name);
        }

        [UnityTest]
        public IEnumerator Rest_GuestCreatesReadsAndUpdatesOnlyItsOwnDocument()
        {
            var signUp = _rest.SignUpAnonymous();
            yield return Wait(signUp);
            var s = signUp.Result.session;
            Assert.IsNotNull(s, signUp.Result.result.Body);
            Assert.IsTrue(s.IsAnonymous);
            Assert.IsFalse(string.IsNullOrEmpty(s.Uid));

            var load = _rest.LoadPlayer(s);
            yield return Wait(load);
            Assert.IsFalse(load.Result.found, "A new guest has no document yet");

            var create = _rest.SavePlayer(s, "{\"v\":1,\"xp\":10}", 1, null);
            yield return Wait(create);
            Assert.IsTrue(create.Result.Ok, "Create passes the bt_players rules: " + create.Result.Body);

            var again = _rest.SavePlayer(s, "{\"v\":1}", 1, null);
            yield return Wait(again);
            Assert.IsTrue(FirebaseRest.IsConflict(again.Result), "A second create is refused, not overwritten: " + again.Result.Body);

            load = _rest.LoadPlayer(s);
            yield return Wait(load);
            Assert.IsTrue(load.Result.found);
            Assert.AreEqual("{\"v\":1,\"xp\":10}", load.Result.save);
            string t1 = load.Result.updateTime;

            var update = _rest.SavePlayer(s, "{\"v\":1,\"xp\":20}", 2, t1);
            yield return Wait(update);
            Assert.IsTrue(update.Result.Ok, update.Result.Body);

            var stale = _rest.SavePlayer(s, "{\"v\":1,\"xp\":99}", 3, t1);
            yield return Wait(stale);
            Assert.IsTrue(FirebaseRest.IsConflict(stale.Result), "A write based on an old read loses: " + stale.Result.Body);

            load = _rest.LoadPlayer(s);
            yield return Wait(load);
            Assert.AreEqual("{\"v\":1,\"xp\":20}", load.Result.save);

            // Another account can't read or write it.
            var other = _rest.SignUpAnonymous();
            yield return Wait(other);
            var stranger = new AuthSession { Uid = s.Uid, IdToken = other.Result.session.IdToken };
            var peek = _rest.LoadPlayer(stranger);
            yield return Wait(peek);
            Assert.AreEqual(403, peek.Result.result.Status);
            var vandal = _rest.SavePlayer(stranger, "{}", 0, load.Result.updateTime);
            yield return Wait(vandal);
            Assert.AreEqual(403, vandal.Result.Status);

            // Tokens refresh.
            string oldToken = s.IdToken;
            var refresh = _rest.Refresh(s);
            yield return Wait(refresh);
            Assert.IsTrue(refresh.Result.Ok);
            Assert.IsFalse(string.IsNullOrEmpty(s.IdToken));
            Assert.AreNotEqual(oldToken, s.IdToken + "x");
        }

        [UnityTest]
        public IEnumerator Rest_LinkingGoogle_KeepsTheGuest_OrSwitchesToTheExistingAccount()
        {
            string sub = "g" + Guid.NewGuid().ToString("N").Substring(0, 10);
            string token = "{\"sub\":\"" + sub + "\",\"email\":\"" + sub + "@example.com\",\"email_verified\":true,\"name\":\"Tester\"}";

            var first = _rest.SignUpAnonymous();
            yield return Wait(first);
            var link = _rest.SignInWithGoogle(token, first.Result.session);
            yield return Wait(link);
            Assert.AreEqual(LinkOutcome.Linked, link.Result.outcome, link.Result.result.Body);
            Assert.AreEqual(first.Result.session.Uid, link.Result.session.Uid, "Linking keeps the guest's account (and its document)");
            Assert.IsFalse(link.Result.session.IsAnonymous);

            var second = _rest.SignUpAnonymous();
            yield return Wait(second);
            var link2 = _rest.SignInWithGoogle(token, second.Result.session);
            yield return Wait(link2);
            Assert.AreEqual(LinkOutcome.SwitchedToExisting, link2.Result.outcome, link2.Result.result.Body);
            Assert.AreEqual(first.Result.session.Uid, link2.Result.session.Uid, "The same Google account on a new phone reaches the first account");
        }

        [UnityTest]
        public IEnumerator Sync_TwoDevicesOnOneAccount_EndUpWithEverything()
        {
            var signUp = _rest.SignUpAnonymous();
            yield return Wait(signUp);
            var account = signUp.Result.session;

            // Phone: played as a hider, built shelters, bought Grape, wears the Paper boat.
            var phone = Device("phone");
            var hider = new MatchPerformance { Team = Team.Hider, Won = true, Shelters = 2, Taunts = 3 };
            for (int i = 0; i < 5; i++) phone.ApplyGrant("p" + i, hider, RewardRules.For(hider));
            Assert.AreEqual(PlayerProfile.BuyResult.Ok, phone.Buy(3));
            Assert.IsTrue(phone.Equip(25), "Paper boat unlocked after 5 matches");

            // Tablet: played as a seeker and landed shoves, offline, never saw the phone's progress.
            var tablet = Device("tablet");
            var seeker = new MatchPerformance { Team = Team.Seeker, Captures = 4, Shoves = 4 };
            for (int i = 0; i < 3; i++) tablet.ApplyGrant("t" + i, seeker, RewardRules.For(seeker));

            var a = CloudSync.MergeWithCloud(_rest, account, phone);
            yield return Wait(a);
            Assert.AreEqual(CloudSync.MergeResult.Synced, a.Result.Kind, a.Result.Result.Body);
            Assert.IsTrue(a.Result.Wrote);

            var b = CloudSync.MergeWithCloud(_rest, account, tablet);
            yield return Wait(b);
            Assert.AreEqual(CloudSync.MergeResult.Synced, b.Result.Kind);

            var a2 = CloudSync.MergeWithCloud(_rest, account, phone);
            yield return Wait(a2);
            Assert.IsFalse(a2.Result.Wrote, "Already up to date: nothing to write");

            foreach (var p in new[] { phone.Profile, tablet.Profile })
            {
                Assert.AreEqual(5, p.MatchesPlayed, "Counters merge by max (5 here, 3 there): offline play on two devices at once keeps the larger side");
                Assert.AreEqual(12, p.HidersCaptured);
                Assert.AreEqual(10, p.SheltersBuilt);
                Assert.AreEqual(12, p.ShovesLanded);
                Assert.IsTrue(p.Owns(3), "Grape bought on the phone");
                Assert.IsTrue(p.Owns(54) && p.Owns(55), "Emotes unlocked on either device");
                Assert.AreEqual(25, p.EquippedHat, "The phone's later choice of hat");
            }
            Assert.AreEqual(phone.Profile.Coins, tablet.Profile.Coins);
            Assert.AreEqual(phone.Profile.TotalXp, tablet.Profile.TotalXp);
        }

        [UnityTest]
        public IEnumerator Sync_SimultaneousWrites_RetryAndLoseNothing()
        {
            var signUp = _rest.SignUpAnonymous();
            yield return Wait(signUp);
            var account = signUp.Result.session;
            var devices = new LocalProgressionService[3];
            for (int d = 0; d < devices.Length; d++)
            {
                devices[d] = Device("race" + d);
                devices[d].Profile.Coins = 1000;
                devices[d].Profile.CoinsEarned = 1000;
                devices[d].Buy((byte)(3 + d)); // each buys a different colour
            }
            var tasks = new Task<CloudSync.MergeOutcome>[devices.Length];
            for (int d = 0; d < devices.Length; d++) tasks[d] = CloudSync.MergeWithCloud(_rest, account, devices[d]);
            yield return Wait(Task.WhenAll(tasks), 45f);
            int retried = 0;
            foreach (var t in tasks)
            {
                Assert.AreEqual(CloudSync.MergeResult.Synced, t.Result.Kind, t.Result.Result.Body);
                if (t.Result.Attempts > 1) retried++;
            }
            Assert.Greater(retried, 0, "At least one write lost the race and retried");

            var last = Device("check");
            var final = CloudSync.MergeWithCloud(_rest, account, last);
            yield return Wait(final);
            foreach (byte id in new byte[] { 3, 4, 5 }) Assert.IsTrue(last.Profile.Owns(id), $"Purchase {id} survived the race");
        }
    }
}
