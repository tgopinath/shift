using NUnit.Framework;
using Shift.Disguise;
using Shift.Movement;
using Shift.Players;
using Shift.SaveSystem;
using Shift.UI;
using UnityEditor;
using UnityEngine;

namespace Shift.Tests
{
    public class Phase2EditModeTests
    {
        [Test]
        public void Joystick_DeadZoneAndClamp()
        {
            Assert.AreEqual(Vector2.zero, JoystickMath.Compute(new Vector2(10, 0), 100, 0.12f));
            var full = JoystickMath.Compute(new Vector2(500, 0), 100, 0.12f);
            Assert.AreEqual(1f, full.magnitude, 1e-4);
            var half = JoystickMath.Compute(new Vector2(0, 56), 100, 0.12f);
            Assert.AreEqual(0.5f, half.y, 1e-3, "Output is rescaled past the dead zone");
        }

        [Test]
        public void LookDrag_IsResolutionIndependent()
        {
            var a = JoystickMath.DragToDegrees(new Vector2(108, 0), 1080);
            var b = JoystickMath.DragToDegrees(new Vector2(72, 0), 720);
            Assert.AreEqual(a.x, b.x, 1e-4);
            Assert.AreEqual(18f, a.x, 1e-4);
        }

        [Test]
        public void Movement_WorldDirectionFollowsCamera()
        {
            var d = MovementMath.WorldDirection(new Vector2(0, 1), 90f);
            Assert.AreEqual(1f, d.x, 1e-4);
            Assert.AreEqual(0f, d.z, 1e-4);
        }

        [Test]
        public void Movement_WalkRunAndMultiplier()
        {
            var s = ScriptableObject.CreateInstance<MovementSettings>();
            Assert.AreEqual(s.walkSpeed * 0.5f, MovementMath.TargetSpeed(0.5f, false, s, 1f, out bool run), 1e-4);
            Assert.IsFalse(run);
            Assert.AreEqual(s.runSpeed, MovementMath.TargetSpeed(1f, false, s, 1f, out run), 1e-4);
            Assert.IsTrue(run, "Full stick runs");
            Assert.AreEqual(s.runSpeed * 0.6f, MovementMath.TargetSpeed(0.3f, true, s, 0.6f, out run), 1e-4);
            Assert.AreEqual(0f, MovementMath.TargetSpeed(0f, true, s, 1f, out run));
            Assert.IsFalse(run, "Run button alone doesn't count as running");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Movement_JumpVelocityReachesHeight()
        {
            float v = MovementMath.JumpVelocity(1.25f, 22f);
            Assert.AreEqual(1.25f, v * v / (2f * 22f), 1e-4);
        }

        [Test]
        public void Movement_CapsuleFitsBox()
        {
            MovementMath.CapsuleForBox(new Vector3(1f, 0.9f, 1f), out float r, out float h);
            Assert.AreEqual(0.5f, r, 1e-4);
            Assert.GreaterOrEqual(h, 2f * r);
            MovementMath.CapsuleForBox(new Vector3(0.32f, 0.65f, 0.32f), out r, out h);
            Assert.AreEqual(0.16f, r, 1e-4);
            Assert.AreEqual(0.65f, h, 1e-4);
        }

        [Test]
        public void ButtonEdges_DetectPressOnce()
        {
            var e = new ButtonEdges();
            e.Update(PlayerButtons.Jump);
            Assert.IsTrue(e.WasPressed(PlayerButtons.Jump));
            e.Update(PlayerButtons.Jump);
            Assert.IsFalse(e.WasPressed(PlayerButtons.Jump), "Held is not a new press");
            e.Update(PlayerButtons.None);
            Assert.AreEqual(PlayerButtons.Jump, e.Released);
        }

        [Test]
        public void ControlSettings_ClampSensitivity()
        {
            Assert.AreEqual(ControlSettings.MinSensitivity, ControlSettings.Clamp(-5f));
            Assert.AreEqual(ControlSettings.MaxSensitivity, ControlSettings.Clamp(50f));
            Assert.AreEqual(ControlSettings.DefaultSensitivity, ControlSettings.Clamp(float.NaN));
        }

        [Test]
        public void DisguiseCatalog_HasTenValidDisguises()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<DisguiseCatalog>("Assets/_Shift/ScriptableObjects/Disguises/DisguiseCatalog.asset");
            Assert.IsNotNull(catalog, "Run SHIFT ▸ Setup Project first");
            CollectionAssert.IsEmpty(catalog.Validate());
            Assert.AreEqual(10, catalog.disguises.Count);
            string[] expected = { "Barrel", "Small box", "Large box", "Chair", "Small table", "Plant pot", "Fruit basket", "Lantern", "Crate", "Vase" };
            for (byte id = 1; id <= 10; id++)
            {
                var d = catalog.Get(id);
                Assert.IsNotNull(d, $"ID {id}");
                Assert.AreEqual(expected[id - 1], d.displayName);
                var box = d.prefab.GetComponent<BoxCollider>();
                Assert.IsNotNull(box, d.displayName + " needs a BoxCollider");
                Assert.AreEqual(d.size, box.size, d.displayName + " collider must match its size");
                Assert.AreEqual(id, d.prefab.GetComponent<DisguiseProp>().DisguiseId);
                Assert.LessOrEqual(d.size.y, 1.2f, "Disguises stay prop-sized");
            }
            Assert.IsNull(catalog.Get(0), "0 means no disguise");
        }

        [Test]
        public void DisguiseCatalog_ValidateCatchesDuplicates()
        {
            var c = ScriptableObject.CreateInstance<DisguiseCatalog>();
            var a = ScriptableObject.CreateInstance<DisguiseDefinition>();
            var b = ScriptableObject.CreateInstance<DisguiseDefinition>();
            a.id = b.id = 4;
            a.prefab = b.prefab = new GameObject("p");
            c.disguises.Add(a);
            c.disguises.Add(b);
            Assert.IsTrue(c.Validate().Exists(e => e.Contains("duplicate")));
            Object.DestroyImmediate(a.prefab);
        }
    }
}
