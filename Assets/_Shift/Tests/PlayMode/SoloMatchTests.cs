using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shift.Bots;
using Shift.Core;
using Shift.Maps;
using Shift.Match;
using Shift.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>v0.8 solo play: a real Night Bazaar match against bots, plus taunt, paint, quick chat and festival decorations.</summary>
    public class SoloMatchTests
    {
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
            SeasonalTheme.SetOverride(null);
        }

        [UnityTest]
        public IEnumerator SoloMatch_BotsHideSeekAndTheRulesHold()
        {
            SeasonalTheme.SetOverride(Festival.None);
            SessionMode.SoloBots = 5;
            SessionMode.SoloRole = 1; // hider
            SoloMatch.RulesOverride = new MatchRules { HidingSeconds = 10f, HuntingSeconds = 40f, EscapeSeconds = 15f, ResultsSeconds = 3f, MapEventIntervalSeconds = 12f, MapEventWarningSeconds = 3f };
            yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
            yield return WaitFor(() => SoloMatch.Instance != null && SoloMatch.Instance.InMatch, 5f);

            var m = SoloMatch.Instance;
            Assert.IsNotNull(m, "Solo match started");
            Assert.AreSame(m, LocalMatch.View, "The HUD reads the solo match");
            Assert.AreEqual(6, m.Actors.Count);
            Assert.AreEqual(Team.Hider, m.LocalTeam, "Role preference honoured");
            int seekers = 0;
            foreach (var a in m.Actors) if (a.Team == Team.Seeker) seekers++;
            Assert.AreEqual(2, seekers, "Same seeker bands as online (6 players → 2 seekers)");
            Assert.AreEqual(MatchPhase.Hiding, m.Phase);

            var seekerBot = m.Actors[0];
            foreach (var a in m.Actors) if (a.Team == Team.Seeker) { seekerBot = a; break; }
            Vector3 seekerStart = seekerBot.Position;

            // Taunting is refused while seekers are blindfolded.
            Assert.IsFalse(m.CanTaunt);

            // The player hides as a barrel in the open and paints it.
            var me = m.Local;
            yield return Wait(0.6f); // land after the spawn teleport
            Assert.AreEqual(Shift.Disguise.PlacementResult.Ok, me.Disguise.TryDisguise(1));
            Assert.IsTrue(m.CanPaint);
            m.Paint();
            Assert.IsTrue(me.Disguise.IsPainted, "Paint sampled the ground");
            Assert.Less(m.PaintReady01, 1f, "Paint has a cooldown");

            yield return WaitFor(() => m.Phase == MatchPhase.Hunting, 12f);
            Assert.AreEqual(MatchPhase.Hunting, m.Phase);
            Assert.Less((seekerBot.Position - seekerStart).magnitude, 0.5f, "Seekers stayed put while hiders hid");
            int hiddenBots = 0;
            foreach (var a in m.Actors) if (!a.IsLocal && a.Team == Team.Hider && a.IsDisguised) hiddenBots++;
            Assert.Greater(hiddenBots, 0, "Bot hiders found a prop and disguised");

            // Taunt: allowed now, gives points, then cools down.
            Assert.IsTrue(m.CanTaunt);
            m.Taunt();
            Assert.AreEqual(1, me.Taunts);
            m.Taunt();
            Assert.AreEqual(1, me.Taunts, "Cooldown blocks a second taunt");
            Assert.IsNotNull(GameObject.Find("TauntEmote"), "Everyone sees the emote");

            // Quick chat goes through the same interface the HUD uses.
            var lines = new List<ChatLine>();
            m.ChatReceived += lines.Add;
            m.SendChat(1);
            m.SendChat(200); // not in the list: ignored
            Assert.AreEqual(1, lines.Count);
            Assert.IsTrue(lines[0].IsLocal);

            yield return Wait(6f);
            Assert.Greater((seekerBot.Position - seekerStart).magnitude, 2f, "Seeker bots go hunting");

            // Changing disguise washes the paint off.
            yield return WaitFor(() => !me.Disguise.IsCoolingDown, 4f);
            if (!me.IsOut && me.Disguise.TryDisguise(2) == Shift.Disguise.PlacementResult.Ok)
                Assert.IsFalse(me.Disguise.IsPainted);

            // The round finishes and a new one starts by itself.
            yield return WaitFor(() => m.Phase == MatchPhase.Results, 60f);
            Assert.AreEqual(MatchPhase.Results, m.Phase);
            Assert.AreNotEqual(MatchOutcome.Undecided, m.Outcome);
            Assert.IsNotEmpty(m.LastRewardText, "The player was rewarded");
            yield return WaitFor(() => m.Phase == MatchPhase.Hiding, 8f);
            Assert.AreEqual(MatchPhase.Hiding, m.Phase, "Next round");
            foreach (var a in m.Actors) Assert.IsFalse(a.IsOut);
        }

        [UnityTest]
        public IEnumerator FreeRoam_HasNoMatch()
        {
            SessionMode.SoloBots = 0;
            yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
            yield return Wait(0.3f);
            Assert.IsNull(SoloMatch.Instance);
            Assert.AreEqual(1, Object.FindObjectsByType<Shift.Players.PlayerRoot>(FindObjectsInactive.Exclude).Length);
        }

        [UnityTest]
        public IEnumerator Festivals_DecorateTheMarketCheaply([Values(Festival.Diwali, Festival.Pongal)] Festival festival)
        {
            SessionMode.SoloBots = 0;
            SeasonalTheme.SetOverride(festival);
            bool was = SeasonalTheme.Enabled;
            SeasonalTheme.Enabled = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
                yield return null;
                var decor = Object.FindAnyObjectByType<SeasonalDecor>();
                Assert.IsNotNull(decor);
                Assert.AreEqual(festival, decor.Festival);
                Assert.Greater(decor.Parts, 20);
                Assert.Less(decor.Triangles, 6000, "Stays inside the phone budget");
                var renderers = decor.GetComponentsInChildren<MeshRenderer>();
                Assert.LessOrEqual(renderers.Length, 8, "One draw per colour");
                foreach (var r in renderers)
                {
                    Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                    Assert.IsNull(r.GetComponent<Collider>(), "Decorations never block anyone");
                }
                var shots = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Logs", "shots");
                System.IO.Directory.CreateDirectory(shots);
                var cam = Camera.main;
                var spawn = GameObject.Find("SpawnPoint");
                if (cam != null && spawn != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var tpc = cam.GetComponent<Shift.Movement.ThirdPersonCamera>();
                    if (tpc != null) tpc.enabled = false;
                    cam.transform.SetPositionAndRotation(spawn.transform.position + new Vector3(0f, 3.2f, -1.5f), Quaternion.Euler(35f, 0f, 0f));
                    var rt = new RenderTexture(1280, 720, 24);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(shots, $"festival_{festival.ToString().ToLowerInvariant()}.png"), tex.EncodeToPNG());
                    RenderTexture.active = null;
                    cam.targetTexture = null;
                    Object.Destroy(rt);
                    Object.Destroy(tex);
                }
            }
            finally
            {
                SeasonalTheme.Enabled = was;
            }
        }
    }
}
