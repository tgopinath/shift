using NUnit.Framework;
using Shift.Core;
using Shift.Networking;

namespace Shift.Tests
{
    public class CoreTests
    {
        [Test]
        public void TickCooldown_BlocksUntilReady()
        {
            var c = new TickCooldown();
            Assert.IsTrue(c.TryStart(100, 30));
            Assert.IsFalse(c.TryStart(110, 30), "Still cooling down");
            Assert.AreEqual(20, c.RemainingTicks(110));
            Assert.AreEqual(0.5f, c.Progress01(115, 30), 1e-4);
            Assert.IsTrue(c.IsReady(130));
            Assert.IsTrue(c.TryStart(130, 30));
        }

        [Test]
        public void Ticks_RoundUpNeverShorten()
        {
            Assert.AreEqual(1350, Ticks.FromSeconds(45f, 30));
            Assert.AreEqual(2, Ticks.FromSeconds(0.05f, 30));
            Assert.AreEqual(0, Ticks.FromSeconds(0f, 30));
        }

        [Test]
        public void DeterministicRandom_SameSeedSameSequence()
        {
            var a = new DeterministicRandom(5);
            var b = new DeterministicRandom(5);
            for (int i = 0; i < 100; i++) Assert.AreEqual(a.NextUInt(), b.NextUInt());
            var z = new DeterministicRandom(0);
            Assert.AreNotEqual(0u, z.NextUInt(), "Seed 0 must not lock at zero");
        }

        [Test]
        public void RoomCode_GenerateNormalizeValidate()
        {
            var rng = new DeterministicRandom(3);
            for (int i = 0; i < 200; i++) Assert.IsTrue(RoomCode.IsValid(RoomCode.Generate(ref rng)));
            Assert.AreEqual("AB3K9Q", RoomCode.Normalize(" ab3-k9q "));
            Assert.IsFalse(RoomCode.IsValid("AB0K9Q"), "0 is excluded");
            Assert.IsFalse(RoomCode.IsValid("ABC"));
        }

        [Test]
        public void Services_RegisterAndResolve()
        {
            Services.Clear();
            var net = new OfflineNetworkService();
            Services.Register<INetworkService>(net);
            Assert.AreSame(net, Services.Get<INetworkService>());
            Services.Clear();
            Assert.IsFalse(Services.TryGet<INetworkService>(out _));
        }

        [Test]
        public void OfflineService_HostsLocallyAndRefusesJoin()
        {
            var net = new OfflineNetworkService();
            var r = net.HostPrivateAsync(8).Result;
            Assert.IsTrue(r.Ok);
            Assert.IsTrue(RoomCode.IsValid(r.RoomCode));
            Assert.IsTrue(net.IsAuthority);
            Assert.IsFalse(net.HostPublicAsync(8).Result.Ok, "Already in a session");
            net.LeaveAsync().Wait();
            Assert.AreEqual(NetworkStatus.Offline, net.Status);
            Assert.IsFalse(net.JoinByCodeAsync("AB3K9Q").Result.Ok);
        }
    }
}
