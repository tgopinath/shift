using NUnit.Framework;
using Shift.Networking;
using Shift.Players;
using Shift.SaveSystem;

namespace Shift.Tests
{
    public class Phase3EditModeTests
    {
        [Test]
        public void Lobby_NeedsMinimumPlayersAndEveryoneReady()
        {
            Assert.IsFalse(LobbyRules.CanStart(1, 1, 2, out var r1));
            StringAssert.Contains("Need 2", r1);
            Assert.IsFalse(LobbyRules.CanStart(4, 3, 2, out var r2));
            StringAssert.Contains("1 to be ready", r2);
            Assert.IsTrue(LobbyRules.CanStart(4, 4, 2, out var r3));
            Assert.IsNull(r3);
        }

        [Test]
        public void Profile_NameIsSanitized()
        {
            Assert.AreEqual("Player", LocalProfile.Sanitize("   "));
            Assert.AreEqual("Bob_The-Builder", LocalProfile.Sanitize("  Bob_The-Builder<script>  ").Substring(0, 15));
            Assert.LessOrEqual(LocalProfile.Sanitize(new string('a', 40)).Length, LocalProfile.MaxNameLength);
            Assert.AreEqual("abc", LocalProfile.Sanitize("a\"b\\c"));
        }

        [Test]
        public void ButtonEdges_FromNetworkedPreviousIsDeterministic()
        {
            var a = ButtonEdges.From(PlayerButtons.Run, PlayerButtons.Run | PlayerButtons.Jump);
            var b = ButtonEdges.From(PlayerButtons.Run, PlayerButtons.Run | PlayerButtons.Jump);
            Assert.AreEqual(PlayerButtons.Jump, a.Pressed, "Only the new button is a press");
            Assert.AreEqual(a.Pressed, b.Pressed, "Same inputs, same presses (resimulation safe)");
            Assert.IsFalse(ButtonEdges.From(PlayerButtons.Jump, PlayerButtons.Jump).WasPressed(PlayerButtons.Jump));
        }

        [Test]
        public void RoomCode_SessionNameIsPrefixed()
        {
            Assert.AreEqual("shift-AB3K9Q", RoomCode.ToSessionName("AB3K9Q"));
        }
    }
}
