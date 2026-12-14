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
