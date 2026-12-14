using System.Collections;
using NUnit.Framework;
using Shift.Disguise;
using Shift.Maps;
using Shift.Movement;
using Shift.Players;
using Shift.SaveSystem;
using Shift.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>Single-player prototype behaviour in the real Night Bazaar scene, driven by scripted input.</summary>
    public class NightBazaarTests
    {
        private PlayerRoot _player;
        private PlayerMotor _motor;
        private DisguiseController _disguise;
        private ScriptedInputSource _input;
        private float _savedSensitivity;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _savedSensitivity = ControlSettings.LookSensitivity;
            ControlSettings.LookSensitivity = 1f;
            yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _player = Object.FindAnyObjectByType<PlayerRoot>();
            Assert.IsNotNull(_player);
            _motor = _player.GetComponent<PlayerMotor>();
            _disguise = _player.GetComponent<DisguiseController>();
            _input = new ScriptedInputSource();
            _player.SetInputSource(_input);
            yield return Settle();
        }

        [TearDown]
        public void TearDown() => ControlSettings.LookSensitivity = _savedSensitivity;

        private IEnumerator Settle(float seconds = 0.3f)
        {
            _input.Next = default;
            yield return Wait(seconds);
        }

        private static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        private IEnumerator TeleportAndSettle(Vector3 pos, float yaw = 0f)
        {
            _motor.Teleport(pos, Quaternion.Euler(0, yaw, 0));
            yield return Settle(0.25f);
        }

        private IEnumerator Press(PlayerButtons b, byte disguise = 0)
        {
            _input.Next = new RawInput { Buttons = b, RequestedDisguise = disguise };
            yield return null;
            yield return null;
            _input.Next = default;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Walk_MovesAlongTheStreetOnTheGround()
        {
            Vector3 start = _player.transform.position;
            _input.Next = new RawInput { Move = new Vector2(0f, 0.6f) };
            yield return Wait(1.0f);
            _input.Next = default;
            Vector3 d = _player.transform.position - start;
            Assert.Greater(d.z, 1.4f, "Should walk forward");
            Assert.Less(Mathf.Abs(_player.transform.position.y), 0.08f, "Should stay on the ground");
            Assert.IsTrue(_motor.IsGrounded);
        }

        [UnityTest]
        public IEnumerator FullStick_Runs_AndIsFasterThanWalking()
        {
            _input.Next = new RawInput { Move = new Vector2(0f, 1f) };
            yield return Wait(0.6f);
            Assert.IsTrue(_motor.IsRunning);
            float runSpeed = new Vector3(_motor.Velocity.x, 0, _motor.Velocity.z).magnitude;
            yield return TeleportAndSettle(new Vector3(0, 0, -16f));
            _input.Next = new RawInput { Move = new Vector2(0f, 0.5f) };
            yield return Wait(0.6f);
            Assert.IsFalse(_motor.IsRunning);
            float walkSpeed = new Vector3(_motor.Velocity.x, 0, _motor.Velocity.z).magnitude;
            Assert.Greater(runSpeed, walkSpeed * 2f);
        }

        [UnityTest]
        public IEnumerator Jump_RisesThenLands()
        {
            float startY = _player.transform.position.y;
            yield return Press(PlayerButtons.Jump);
            float maxY = startY;
            for (float t = 0; t < 1.5f; t += Time.deltaTime)
            {
                maxY = Mathf.Max(maxY, _player.transform.position.y);
                yield return null;
            }
            Assert.Greater(maxY - startY, 0.9f, "Jump height");
            Assert.IsTrue(_motor.IsGrounded, "Landed");
            Assert.Less(Mathf.Abs(_player.transform.position.y - startY), 0.08f);
        }

        [UnityTest]
        public IEnumerator Camera_LookTurnsMovementDirection()
        {
            _input.Next = new RawInput { LookDeltaDegrees = new Vector2(90f, 0f) };
            yield return null;
            _input.Next = default;
            yield return TeleportAndSettle(new Vector3(0, 0, -12f));
            Vector3 start = _player.transform.position;
            _input.Next = new RawInput { Move = new Vector2(0f, 0.6f) };
            yield return Wait(0.6f);
            Vector3 d = _player.transform.position - start;
            Assert.Greater(d.x, 0.8f, "Forward is now +X after turning right 90°");
            Assert.Less(Mathf.Abs(d.z), 0.3f);
        }

        [UnityTest]
        public IEnumerator Disguise_InTheOpen_ChangesBodyAndVisual_ThenCooldownBlocks()
        {
            yield return TeleportAndSettle(new Vector3(0, 0, -12f));
            yield return Press(PlayerButtons.Disguise, 1);
            Assert.AreEqual(1, _disguise.CurrentId, "Became a barrel");
            Assert.AreEqual(1f, _motor.Controller.height, 0.01f);
            Assert.IsFalse(_player.transform.Find("HumanVisual").gameObject.activeSelf);
            Assert.IsTrue(_disguise.IsCoolingDown);

            yield return Press(PlayerButtons.Disguise, 9);
            Assert.AreEqual(1, _disguise.CurrentId, "Cooldown blocks an immediate change");

            yield return Wait(3.1f);
            yield return Press(PlayerButtons.Disguise, 9);
            Assert.AreEqual(9, _disguise.CurrentId, "Crate after cooldown");
        }

        [UnityTest]
        public IEnumerator Disguise_AgainstAWall_IsRefused()
        {
            yield return TeleportAndSettle(new Vector3(0, 0, -21.3f));
            yield return Press(PlayerButtons.Disguise, 3); // 1 m large box
            Assert.AreEqual(0, _disguise.CurrentId, "Large box would clip the wall");
            Assert.AreEqual(PlacementResult.Blocked, _disguise.CanDisguise(_disguise.Catalog.Get(3)));
            Assert.AreEqual(PlacementResult.Ok, _disguise.CanDisguise(_disguise.Catalog.Get(2)), "A small box fits");
        }

        [UnityTest]
        public IEnumerator Disguise_OnTopOfAWall_IsRefusedAsUnreachable()
        {
            yield return TeleportAndSettle(new Vector3(-6f, 3.45f, -22f));
            Assert.IsTrue(_motor.IsGrounded, "Standing on the wall top");
            Assert.AreEqual(PlacementResult.OffNavMesh, _disguise.CanDisguise(_disguise.Catalog.Get(2)));
        }

        [UnityTest]
        public IEnumerator Disguised_MovesSlower_CannotJumpAsLargeBox_AndRevertRestores()
        {
            yield return TeleportAndSettle(new Vector3(0, 0, -12f));
            yield return Press(PlayerButtons.Disguise, 3);
            Assert.AreEqual(3, _disguise.CurrentId);
            _input.Next = new RawInput { Move = new Vector2(0, 1f) };
            yield return Wait(0.6f);
            float speed = new Vector3(_motor.Velocity.x, 0, _motor.Velocity.z).magnitude;
            Assert.Less(speed, _motor.Settings.runSpeed * 0.7f, "Large box is slow");
            Assert.Greater(speed, 1f, "…but can move");
            yield return Settle(0.3f);

            float y = _player.transform.position.y;
            yield return Press(PlayerButtons.Jump);
            yield return Wait(0.2f);
            Assert.Less(_player.transform.position.y - y, 0.05f, "Large box can't jump");

            yield return Wait(3f);
            yield return Press(PlayerButtons.Disguise, 0);
            Assert.AreEqual(0, _disguise.CurrentId);
            Assert.AreEqual(_motor.Settings.bodyHeight, _motor.Controller.height, 0.01f);
            Assert.IsTrue(_player.transform.Find("HumanVisual").gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator Disguised_RotateButtonsTurnInSteps()
        {
            yield return TeleportAndSettle(new Vector3(0, 0, -12f));
            yield return Press(PlayerButtons.Disguise, 5);
            float yaw = _player.transform.eulerAngles.y;
            yield return Press(PlayerButtons.RotateRight);
            Assert.AreEqual(Mathf.Repeat(yaw + 45f, 360f), _player.transform.eulerAngles.y, 0.5f);
            yield return Press(PlayerButtons.RotateLeft);
            yield return Press(PlayerButtons.RotateLeft);
            Assert.AreEqual(Mathf.Repeat(yaw - 45f, 360f), _player.transform.eulerAngles.y, 0.5f);
            // Moving while disguised keeps the chosen facing.
            float facing = _player.transform.eulerAngles.y;
            _input.Next = new RawInput { Move = new Vector2(1f, 0f) };
            yield return Wait(0.4f);
            Assert.AreEqual(facing, _player.transform.eulerAngles.y, 0.5f);
        }

        [UnityTest]
        public IEnumerator Door_TapOpensAndCloses_AndWontCloseOnAPlayer()
        {
            var door = Object.FindAnyObjectByType<Door>();
            Assert.IsNotNull(door);
            yield return TeleportAndSettle(new Vector3(9.8f, 0f, 16f), 90f);
            var interactor = _player.GetComponent<Interactor>();
            Assert.AreSame(door, interactor.Current as Door, "Door is in reach");
            Assert.IsFalse(door.IsOpen);

            yield return Press(PlayerButtons.Interact);
            Assert.IsTrue(door.IsOpen);
            yield return Wait(0.6f);

            yield return TeleportAndSettle(new Vector3(11.4f, 0f, 16f), 90f); // standing in the doorway
            Assert.IsTrue(door.SwingBlocked());
            Assert.IsFalse(door.SetOpen(false), "Refuses to close on the player");

            yield return TeleportAndSettle(new Vector3(9.8f, 0f, 16f), 90f);
            yield return Press(PlayerButtons.Interact);
            Assert.IsFalse(door.IsOpen);
        }

        [UnityTest]
        public IEnumerator Shrine_HoldInteractLightsIt()
        {
            HoldStation shrine = null;
            foreach (var s in Object.FindObjectsByType<HoldStation>(FindObjectsInactive.Exclude))
                if (s.name == "Shrine_Alley") shrine = s;
            Assert.IsNotNull(shrine);
            yield return TeleportAndSettle(new Vector3(8.6f, 0f, 0f), 90f);

            _input.Next = new RawInput { Buttons = PlayerButtons.Interact };
            yield return Wait(1.2f);
            Assert.IsFalse(shrine.IsActive, "Not yet");
            Assert.Greater(_player.GetComponent<Interactor>().HoldProgress01, 0.2f);
            yield return Wait(2.2f);
            _input.Next = default;
            Assert.IsTrue(shrine.IsActive, "Lit after 3 s");
        }

        [UnityTest]
        public IEnumerator Hud_BuildsControlsAndSelector()
        {
            var hud = Object.FindAnyObjectByType<GameHud>();
            Assert.IsNotNull(hud);
            var canvas = hud.transform.Find("HudCanvas/SafeArea");
            Assert.IsNotNull(canvas.Find("Jump"));
            Assert.IsNotNull(canvas.Find("Disguise"));
            var selector = canvas.Find("DisguiseSelector");
            Assert.IsNotNull(selector);
            int buttons = 0;
            foreach (Transform c in selector) if (c.name.StartsWith("Disguise_")) buttons++;
            Assert.AreEqual(10, buttons);
            hud.SetSelector(true);
            Assert.IsTrue(hud.SelectorOpen);
            hud.SetSelector(false);
            hud.SetMenu(true);
            Assert.AreEqual(0f, Time.timeScale, "Offline menu pauses");
            hud.SetMenu(false);
            Assert.AreEqual(1f, Time.timeScale);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Hud_RequestDisguiseGoesThroughInput()
        {
            yield return TeleportAndSettle(new Vector3(0, 0, -12f));
            var hud = Object.FindAnyObjectByType<GameHud>();
            _player.SetInputSource(hud.Input); // use the real HUD input path
            hud.Input.RequestDisguise(8);
            yield return null;
            yield return null;
            Assert.AreEqual(8, _disguise.CurrentId, "Selector request reached the disguise system");
        }
    }
}
