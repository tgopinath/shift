using NUnit.Framework;
using Shift.Abilities;
using Shift.Audio;
using Shift.Match;
using Shift.SaveSystem;
using UnityEditor;
using UnityEngine;

namespace Shift.Tests
{
    public class Phase5EditModeTests
    {
        private static AbilityDefinition Def(AbilityKind k, Team t)
        {
            var d = ScriptableObject.CreateInstance<AbilityDefinition>();
            d.kind = k; d.team = t; d.displayName = k.ToString();
            return d;
        }

        [Test]
        public void AbilitySet_ForFallsBackToDefault_AndNextCycles()
        {
            var set = ScriptableObject.CreateInstance<AbilitySet>();
            set.hiderAbilities.Add(Def(AbilityKind.SmokeBomb, Team.Hider));
            set.hiderAbilities.Add(Def(AbilityKind.Decoy, Team.Hider));
            set.hiderAbilities.Add(Def(AbilityKind.SpeedBoost, Team.Hider));
            set.seekerAbilities.Add(Def(AbilityKind.EchoScanner, Team.Seeker));
            Assert.AreEqual(AbilityKind.SmokeBomb, set.For(Team.Hider).kind, "Default is the first");
            Assert.AreEqual(AbilityKind.Decoy, set.For(Team.Hider, AbilityKind.Decoy).kind);
            Assert.AreEqual(AbilityKind.SmokeBomb, set.For(Team.Hider, AbilityKind.FreezeTrap).kind, "A seeker kind can't be chosen as hider");
            Assert.IsNull(set.For(Team.None));
            Assert.AreEqual(AbilityKind.Decoy, set.Next(Team.Hider, AbilityKind.SmokeBomb));
            Assert.AreEqual(AbilityKind.SmokeBomb, set.Next(Team.Hider, AbilityKind.SpeedBoost), "Wraps around");
        }

        [Test]
        public void GeneratedAbilitySet_HasThreeChoicesPerTeam()
        {
            var set = AssetDatabase.LoadAssetAtPath<AbilitySet>("Assets/_Shift/ScriptableObjects/Abilities/AbilitySet.asset");
            Assert.IsNotNull(set);
            CollectionAssert.AreEqual(new[] { AbilityKind.EchoScanner, AbilityKind.FreezeTrap, AbilityKind.MotionDetector },
                set.seekerAbilities.ConvertAll(a => a.kind));
            CollectionAssert.AreEqual(new[] { AbilityKind.SmokeBomb, AbilityKind.Decoy, AbilityKind.SpeedBoost },
                set.hiderAbilities.ConvertAll(a => a.kind));
            foreach (var a in set.seekerAbilities) Assert.Greater(a.cooldownSeconds, 0f, a.displayName);
            foreach (var a in set.hiderAbilities) Assert.Greater(a.cooldownSeconds, 0f, a.displayName);
        }

        [Test]
        public void Audio_ClipsAreGenerated()
        {
            Assert.Greater(ProceduralSfx.Ambience.length, 10f, "Ambience loop");
            foreach (var c in new[] { ProceduralSfx.Step, ProceduralSfx.Scrape, ProceduralSfx.Land, ProceduralSfx.Warning, ProceduralSfx.Horn, ProceduralSfx.Victory, ProceduralSfx.Defeat })
                Assert.Greater(c.length, 0.05f, c.name);
        }

        [Test]
        public void AudioPrefs_Clamps()
        {
            float before = AudioPrefs.MasterVolume;
            AudioPrefs.MasterVolume = 3f;
            Assert.AreEqual(1f, AudioPrefs.MasterVolume);
            AudioPrefs.MasterVolume = before;
        }

        [Test]
        public void CharacterAssets_Exist()
        {
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Shift/Art/Characters/ShiftCharacter.fbx"));
            var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>("Assets/_Shift/Art/Animations/ShiftCharacter.controller");
            Assert.IsNotNull(controller);
            var names = new System.Collections.Generic.List<string>();
            foreach (var s in controller.layers[0].stateMachine.states) names.Add(s.state.name);
            CollectionAssert.IsSubsetOf(new[] { "Locomotion", "Jump", "Fall", "Capture", "Victory", "Defeat", "Transform" }, names);
            foreach (var clip in new[] { "Idle", "Walk", "Run", "Jump", "Fall", "Capture", "Victory", "Defeat", "Transform" })
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/_Shift/Art/Animations/{clip}.anim"), clip);
        }
    }
}

namespace Shift.Tests
{
    public class PropArtTests
    {
        [NUnit.Framework.Test]
        public void DisguiseModels_AreBlenderMeshes_AndFitTheirGameplayBox()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<Shift.Disguise.DisguiseCatalog>("Assets/_Shift/ScriptableObjects/Disguises/DisguiseCatalog.asset");
            NUnit.Framework.Assert.IsNotNull(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Shift/Art/Objects/ShiftProps.fbx"), "Blender props model");
            foreach (var d in catalog.disguises)
            {
                var root = d.prefab.transform;
                bool any = false;
                var b = new UnityEngine.Bounds();
                foreach (var mf in d.prefab.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
                {
                    var m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    foreach (var v in mf.sharedMesh.vertices)
                    {
                        var p = m.MultiplyPoint3x4(v);
                        if (!any) { b = new UnityEngine.Bounds(p, UnityEngine.Vector3.zero); any = true; } else b.Encapsulate(p);
                    }
                }
                NUnit.Framework.Assert.IsTrue(any, d.displayName + " has meshes");
                const float tolerance = 0.02f;
                NUnit.Framework.Assert.LessOrEqual(b.size.x, d.size.x + tolerance, d.displayName + " width");
                NUnit.Framework.Assert.LessOrEqual(b.size.y, d.size.y + tolerance, d.displayName + " height");
                NUnit.Framework.Assert.LessOrEqual(b.size.z, d.size.z + tolerance, d.displayName + " depth");
                NUnit.Framework.Assert.AreEqual(0f, b.min.y, 0.02f, d.displayName + " sits on the ground");
                NUnit.Framework.Assert.Greater(b.size.y, d.size.y * 0.8f, d.displayName + " fills its box");
            }
        }
    }
}

namespace Shift.Tests
{
    public class MarketArtTests
    {
        [NUnit.Framework.Test]
        public void MarketModel_HasStallAndLampParts()
        {
            var model = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Shift/Art/Environment/ShiftMarket.fbx");
            NUnit.Framework.Assert.IsNotNull(model, "Blender market model");
            var names = new System.Collections.Generic.HashSet<string>();
            foreach (var mf in model.GetComponentsInChildren<UnityEngine.MeshFilter>(true)) names.Add(mf.name);
            foreach (var n in new[] { "Stall__Wood", "Stall__WoodDark", "Stall__Canopy", "Stall__CanopyStripe", "LampPost__Iron", "LampPost__LanternGlow" })
                NUnit.Framework.Assert.IsTrue(names.Contains(n), n);
            var town = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Shift/Art/Environment/ShiftTown.fbx");
            NUnit.Framework.Assert.IsNotNull(town, "Blender town model");
            names.Clear();
            foreach (var mf in town.GetComponentsInChildren<UnityEngine.MeshFilter>(true)) names.Add(mf.name);
            foreach (var n in new[] { "Shop__Plaster", "Shop__RoofTile", "Wall__Plaster", "Wall__Stone", "Gate__Stone", "GateBars__Iron" })
                NUnit.Framework.Assert.IsTrue(names.Contains(n), n);
            var terrace = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Shift/Art/Environment/ShiftTerrace.fbx");
            NUnit.Framework.Assert.IsNotNull(terrace, "Blender terrace model");
            names.Clear();
            foreach (var mf in terrace.GetComponentsInChildren<UnityEngine.MeshFilter>(true)) names.Add(mf.name);
            foreach (var n in new[] { "Terrace__Stone", "Terrace__Wood", "Ramp__Wood", "FlatRoof__RoofTile" })
                NUnit.Framework.Assert.IsTrue(names.Contains(n), n);
        }
    }
}
