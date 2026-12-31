using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shift.Bots;
using Shift.Core;
using Shift.Disguise;
using Shift.Match;
using Shift.Movement;
using Shift.Networking;
using Shift.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>
    /// Shelters and shoves in a real solo match on the Night Bazaar: a shelter blocks sight and the catch,
    /// expires and puts the props back, charges run out; a shove knocks a hider back, can't be spammed and
    /// knocks a shelter down; bots use both on their own. Also renders review screenshots.
    /// </summary>
    public class ShelterShoveTests
    {
        private static string ShotDir
        {
            get
            {
                string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        private static IEnumerator WaitFor(System.Func<bool> condition, float timeout)
        {
            float end = Time.time + timeout;
            while (!condition() && Time.time < end) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            SessionMode.SoloBots = 0;
            SessionMode.SoloRole = 0;
            SoloMatch.RulesOverride = null;
            Time.timeScale = 1f;
        }

        private static IEnumerator StartSolo(int bots, int role, float hidingSeconds = 2f)
        {
            SessionMode.SoloBots = bots;
            SessionMode.SoloRole = role;
            SoloMatch.RulesOverride = new MatchRules { HidingSeconds = hidingSeconds, HuntingSeconds = 120f, EscapeSeconds = 20f, ResultsSeconds = 3f, MapEventIntervalSeconds = 200f, MapEventWarningSeconds = 3f };
            yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
            yield return WaitFor(() => SoloMatch.Instance != null && SoloMatch.Instance.InMatch, 5f);
            Assert.IsNotNull(SoloMatch.Instance);
            yield return WaitFor(() => SoloMatch.Instance.Phase == MatchPhase.Hunting, hidingSeconds + 3f);
            Assert.AreEqual(MatchPhase.Hunting, SoloMatch.Instance.Phase);
        }

        private static void Freeze(SoloMatch m)
        {
            m.BotsPaused = true;
            foreach (var a in m.Actors) if (!a.IsLocal) a.Root.InputEnabled = false;
        }

        private static Vector3 Forward(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        /// <summary>
        /// A spot on open, walkable ground with at least two props within reach and room for a wall
        /// in front, and a clear line to where a seeker would stand on the other side.
        /// </summary>
        private static bool FindShelterSpot(GameObject builder, out Vector3 stand, out float yaw, out Vector3 seekerSpot)
        {
            var picked = new int[ShelterRules.MaxProps];
            var chosen = new List<DisguiseProp>();
            PropRegistry.Snapshot(out var positions, out var free);
            var props = PropRegistry.All;
            for (int i = 0; i < props.Count; i++)
            {
                if (props[i] == null || !free[i]) continue;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 guess = positions[i] + Forward(k * 45f) * 1.3f;
                    if (!NavMesh.SamplePosition(guess, out var hit, 0.4f, NavMesh.AllAreas)) continue;
                    Vector3 s = hit.position;
                    if (Physics.CheckCapsule(s + Vector3.up * 0.4f, s + Vector3.up * 1.5f, 0.35f, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                    int n = ShelterRules.PickProps(s, positions, free, picked);
                    if (n == 0) continue;
                    chosen.Clear();
                    for (int j = 0; j < n; j++) chosen.Add(PropRegistry.Get(picked[j]));
                    for (int y = 0; y < 8; y++)
                    {
                        float yw = y * 45f;
                        if (!Shelter.TryPlace(s, yw, chosen, builder, out _)) continue;
                        Vector3 seek = s + Forward(yw) * 2.6f;
                        if (!NavMesh.SamplePosition(seek, out var sh, 0.3f, NavMesh.AllAreas)) continue;
                        seek = sh.position;
                        if (Physics.CheckCapsule(seek + Vector3.up * 0.4f, seek + Vector3.up * 1.5f, 0.35f, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                        if (!SoloMatch.HasLineOfSight(seek + Vector3.up * 1.5f, s + Vector3.up * 0.6f)) continue;
                        stand = s;
                        yaw = yw;
                        seekerSpot = seek;
                        return true;
                    }
                }
            }
            stand = seekerSpot = default;
            yaw = 0f;
            return false;
        }

        /// <summary>Walkable ground with 4.5 m clear in a straight line: room to shove someone without walls in the way.</summary>
        private static bool FindOpenLane(out Vector3 start, out float yaw)
        {
            for (int i = 0; i < 400; i++)
            {
                var guess = new Vector3(Random.Range(-18f, 18f), 0.5f, Random.Range(-18f, 18f));
                if (!NavMesh.SamplePosition(guess, out var hit, 1f, NavMesh.AllAreas)) continue;
                for (int y = 0; y < 8; y++)
                {
                    float yw = y * 45f;
                    Vector3 p0 = hit.position + Vector3.up * 0.45f, p1 = hit.position + Vector3.up * 1.4f;
                    if (Physics.CheckCapsule(p0, p1, 0.4f, ShiftLayers.SolidMask | (1 << ShiftLayers.Player), QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.CapsuleCast(p0, p1, 0.4f, Forward(yw), 4.5f, ShiftLayers.SolidMask | (1 << ShiftLayers.Player), QueryTriggerInteraction.Ignore)) continue;
                    Vector3 end = hit.position + Forward(yw) * 4.5f;
                    if (!NavMesh.SamplePosition(end, out var eh, 0.3f, NavMesh.AllAreas) || Mathf.Abs(eh.position.y - hit.position.y) > 0.2f) continue;
                    start = hit.position;
                    yaw = yw;
                    return true;
                }
            }
            start = default;
            yaw = 0f;
            return false;
        }

        private static IEnumerator Shot(string name, Vector3 eye, Vector3 lookAt)
        {
            var cam = Camera.main;
            var follow = cam.GetComponent<ThirdPersonCamera>();
            if (follow != null) follow.enabled = false;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
            var hud = Object.FindAnyObjectByType<GameHud>();
            var canvas = hud != null ? hud.GetComponentInChildren<Canvas>() : null;
            if (canvas != null) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f; }
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            yield return null;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(ShotDir, name), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.Destroy(tex);
            rt.Release();
            if (follow != null) follow.enabled = true;
        }

        [UnityTest]
        public IEnumerator Shelter_BlocksSightAndTheCatch_ThenFalls_AndChargesRunOut()
        {
            yield return StartSolo(bots: 1, role: 1); // the player hides, one seeker bot
            var m = SoloMatch.Instance;
            Freeze(m);
            var me = m.Local;
            SoloActor seeker = null;
            foreach (var a in m.Actors) if (a.Team == Team.Seeker) seeker = a;
            Assert.IsNotNull(seeker);

            Assert.IsTrue(FindShelterSpot(me.Root.gameObject, out var stand, out float yaw, out var seekSpot), "The Night Bazaar has a spot to build a shelter");
            me.Motor.Teleport(stand + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
            seeker.Motor.Teleport(seekSpot + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw + 180f, 0f));
            yield return Wait(0.4f);
            Vector3 seekerEye = seeker.Position + Vector3.up * 1.5f, hiderChest = me.Position + Vector3.up * 0.6f;
            Assert.IsTrue(SoloMatch.HasLineOfSight(seekerEye, hiderChest), "In the open before building");

            Assert.IsTrue(m.CanBuildShelter, $"team {me.Team} phase {m.Phase} out {me.IsOut} used {me.SheltersUsed}");
            Assert.AreEqual(ShelterRules.ChargesPerMatch, m.ShelterCharges);
            Assert.IsTrue(m.TryBuildShelter(me, yaw), "Built");
            Assert.AreEqual(1, Shelter.Active.Count);
            var shelter = Shelter.Active[0];
            Assert.GreaterOrEqual(shelter.Props.Count, ShelterRules.MinProps);
            var borrowed = new List<DisguiseProp>(shelter.Props);
            foreach (var p in borrowed)
                foreach (var r in p.GetComponentsInChildren<Renderer>()) Assert.IsFalse(r.enabled, "The stacked prop left its place");
            Assert.AreEqual(ShelterRules.ChargesPerMatch - 1, m.ShelterCharges);
            Assert.Less(m.ShelterReady01, 1f, "Cooldown started");
            Assert.IsTrue(me.SuspiciousWithin(m.Tick, 5), "Building is loud");
            yield return Wait(0.5f); // props fly into the stack

            Assert.IsFalse(SoloMatch.HasLineOfSight(seekerEye, hiderChest), "The wall blocks the seeker's view");
            Vector3 dir = (hiderChest - seekerEye).normalized;
            Assert.IsTrue(Physics.SphereCast(seekerEye, 0.35f, dir, out var hit, 4f, (1 << ShiftLayers.Player) | ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore));
            Assert.IsNotNull(hit.collider.GetComponentInParent<Shelter>(), "The online catch ray hits the wall first");
            Assert.LessOrEqual((seeker.Position - me.Position).magnitude, SoloMatch.CaptureRange, "Within reach");
            Assert.IsFalse(m.BotGrab(seeker, me, me.Position), "…but the grab is blocked");
            Assert.IsFalse(me.IsOut);
            Assert.IsFalse(m.TryBuildShelter(me, yaw), "One shelter at a time");

            yield return Shot("shelter_seeker_view.png", seekerEye + Vector3.up * 0.9f + Forward(yaw) * 2.2f, me.Position + Vector3.up * 0.6f);
            yield return Shot("shelter_side_view.png", me.Position + Forward(yaw + 70f) * 5.5f - Forward(yaw) * 1.5f + Vector3.up * 3.4f, me.Position + Forward(yaw) * 0.8f + Vector3.up * 0.5f);

            yield return WaitFor(() => Shelter.Active.Count == 0, ShelterRules.DurationSeconds + 1f);
            Assert.AreEqual(0, Shelter.Active.Count, "It falls after its time");
            foreach (var p in borrowed)
                foreach (var r in p.GetComponentsInChildren<Renderer>()) Assert.IsTrue(r.enabled, "Props are back where they were");
            Assert.IsTrue(SoloMatch.HasLineOfSight(seekerEye, hiderChest), "Seen again");

            // Charges: the second goes up after the cooldown, then there are none left.
            me.ShelterReadyTick = 0;
            Assert.IsTrue(m.TryBuildShelter(me, yaw), "Second charge");
            Assert.AreEqual(0, m.ShelterCharges);
            Assert.IsFalse(m.CanBuildShelter, "No charges left this match");
            me.ShelterReadyTick = 0;
            Shelter.CollapseAll();
            Assert.IsFalse(m.TryBuildShelter(me, yaw), "Refused: out of charges");
            Assert.AreEqual(2, me.SheltersUsed);
        }

        [UnityTest]
        public IEnumerator Shove_KnocksAHiderBack_CoolsDown_AndKnocksShelterDown()
        {
            yield return StartSolo(bots: 2, role: 2); // the player seeks, two hider bots
            var m = SoloMatch.Instance;
            Freeze(m);
            var me = m.Local;
            Assert.AreEqual(Team.Seeker, me.Team);
            var hiders = new List<SoloActor>();
            foreach (var a in m.Actors) if (a.Team == Team.Hider) hiders.Add(a);
            Assert.AreEqual(2, hiders.Count);

            Assert.IsTrue(FindOpenLane(out var lane, out float myYaw), "Open ground for a shove");
            me.Motor.Teleport(lane + Vector3.up * 0.05f, Quaternion.Euler(0f, myYaw, 0f));
            hiders[0].Motor.Teleport(lane + Forward(myYaw) * 1.4f + Vector3.up * 0.05f, Quaternion.identity);
            hiders[1].Motor.Teleport(lane - Forward(myYaw) * 6f + Vector3.up * 0.05f, Quaternion.identity); // behind the seeker: not in the cone
            yield return Wait(0.4f);
            Vector3 before = hiders[0].Position;
            float distBefore = Vector3.Distance(me.Position, before);

            Assert.IsTrue(m.CanShove);
            int seen = ShoveFx.ShovesSeen;
            Assert.IsTrue(m.TryShove(me, myYaw), "Landed on the hider in front");
            Assert.AreEqual(seen + 1, ShoveFx.ShovesSeen, "Everyone sees and hears it");
            Assert.Greater(hiders[0].Motor.Push.magnitude, ShoveRules.KnockbackSpeed * 0.9f);
            yield return Wait(0.15f);
            yield return Shot("shove.png", me.Position - Forward(myYaw) * 3.2f + Forward(myYaw + 90f) * 1.6f + Vector3.up * 2.2f, me.Position + Forward(myYaw) * 1.8f + Vector3.up * 0.6f);
            yield return Wait(0.8f);
            float moved = Vector3.Distance(before, hiders[0].Position);
            Assert.Greater(moved, 0.8f, $"Knocked back ({moved:0.00} m)");
            Assert.Less(moved, ShoveRules.PushDistance + 0.5f, "…but not across the map");
            Assert.Greater(Vector3.Distance(me.Position, hiders[0].Position), distBefore, "Away from the seeker");
            Assert.AreEqual(1, me.Shoves);
            Assert.IsTrue(hiders[0].SuspiciousWithin(m.Tick, 120), "A shoved hider counts as suspicious");

            Assert.IsFalse(m.TryShove(me, myYaw), "Cooldown: no second shove straight away");
            Assert.Less(m.ShoveReady01, 1f);
            Assert.AreEqual(1, me.Shoves);

            // A shelter right in front comes down at once.
            Assert.IsTrue(FindShelterSpot(hiders[1].Root.gameObject, out var stand, out float yaw, out var seekSpot));
            me.Motor.Teleport(seekSpot + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw + 180f, 0f));
            hiders[0].Motor.Teleport(seekSpot + Forward(yaw + 90f) * 30f, Quaternion.identity);
            hiders[1].Motor.Teleport(stand + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
            yield return Wait(0.4f);
            Assert.IsTrue(m.TryBuildShelter(hiders[1], yaw), "The hider builds between itself and the seeker");
            var shelter = Shelter.Active[0];
            var props = new List<DisguiseProp>(shelter.Props);
            me.ShoveReadyTick = 0;
            Assert.IsTrue(m.TryShove(me, yaw + 180f), "Shove lands on the wall");
            yield return null;
            Assert.AreEqual(0, Shelter.Active.Count, "Knocked down");
            foreach (var p in props) foreach (var r in p.GetComponentsInChildren<Renderer>()) Assert.IsTrue(r.enabled);
            Assert.AreEqual(2, me.Shoves);
        }

        [UnityTest]
        public IEnumerator Bots_BuildSheltersAndShove_OnTheirOwn()
        {
            yield return StartSolo(bots: 5, role: 2, hidingSeconds: 6f);
            var m = SoloMatch.Instance;
            UsageLearner.Shelters.Reset();
            UsageLearner.Shoves.Reset();
            // Take the player out of play (they'd otherwise stand in the bots' way), then stage a chase:
            // an undisguised hider bot at a good spot, a seeker bot closing in from the far side.
            m.Local.Root.InputEnabled = false;
            SoloActor hider = null, seeker = null;
            foreach (var a in m.Actors) if (!a.IsLocal && a.Team == Team.Seeker) { seeker = a; break; }
            Assert.IsNotNull(seeker, "A seeker bot (6 players: two seekers, the player and a bot)");
            // Stage a chase up to three times (a staged hider can get caught before it reacts).
            var log = new System.Text.StringBuilder();
            for (int attempt = 0; attempt < 5 && m.SheltersBuiltTotal == 0; attempt++)
            {
                hider = null;
                foreach (var a in m.Actors) if (!a.IsLocal && a.Team == Team.Hider && !a.IsOut && (!a.IsDisguised || !a.Disguise.IsCoolingDown)) { hider = a; break; }
                if (hider == null) { log.Append("no free hider; "); yield return Wait(1f); continue; }
                Assert.IsTrue(FindShelterSpot(hider.Root.gameObject, out var stand, out float yaw, out _));
                if (hider.Disguise.IsDisguised) hider.Disguise.TryRevert();
                hider.Motor.Teleport(stand + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
                seeker.Motor.Teleport(stand + Forward(yaw) * 8.5f + Vector3.up * 0.1f, Quaternion.Euler(0f, yaw + 180f, 0f));
                yield return WaitFor(() => m.SheltersBuiltTotal > 0 || hider.IsOut, 8f);
                log.Append($"try {attempt}: disguised {hider.IsDisguised} out {hider.IsOut} d {Vector3.Distance(hider.Position, seeker.Position):0.0}; ");
            }
            Assert.Greater(m.SheltersBuiltTotal, 0, $"A hider bot under pressure built a shelter (attempts {m.ShelterAttempts}, last refusal '{m.LastShelterRefusal}', {log})");
            yield return WaitFor(() => m.ShovesTriedTotal > 0, 20f);
            Assert.Greater(m.ShovesTriedTotal, 0, "A seeker bot shoved (the shelter it heard, or a suspect prop)");
            yield return WaitFor(() => UsageLearner.Shelters.Tries > 0, ShelterRules.DurationSeconds + 2f);
            Assert.Greater(UsageLearner.Shelters.Tries + UsageLearner.Shoves.Tries, 1, "Bots record how their moves went");

            // The round still plays out normally with both moves in it.
            Time.timeScale = 3f;
            yield return WaitFor(() => m.Phase == MatchPhase.Results || m.Phase == MatchPhase.Hiding, 200f);
            Time.timeScale = 1f;
            Assert.IsTrue(m.Phase == MatchPhase.Results || m.Phase == MatchPhase.Hiding, "Round finished");
            Debug.Log($"[SHIFT] Bot round: {m.SheltersBuiltTotal} shelters, {m.ShovesLandedTotal}/{m.ShovesTriedTotal} shoves landed; learners shelter {UsageLearner.Shelters.Rate:0.00} ({UsageLearner.Shelters.Tries}), shove {UsageLearner.Shoves.Rate:0.00} ({UsageLearner.Shoves.Tries})");
        }

        [UnityTest]
        public IEnumerator Hud_ShowsBuildForHidersAndShoveForSeekers()
        {
            yield return StartSolo(bots: 1, role: 1);
            var hud = Object.FindAnyObjectByType<GameHud>();
            yield return null;
            Assert.IsTrue(GameObject.Find("Shelter") != null && GameObject.Find("Shelter").activeInHierarchy, "BUILD button for a hider");
            Assert.IsNull(GameObject.Find("Shove"), "No SHOVE for a hider");
            yield return Shot("hud_hider_build.png", Camera.main.transform.position, Camera.main.transform.position + Camera.main.transform.forward);
            Assert.IsNotNull(hud);
        }
    }
}
