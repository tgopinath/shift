using System.Collections;
using NUnit.Framework;
using Shift.Maps;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>Night Bazaar dynamic events, played offline in the real scene.</summary>
    public class MapEventTests
    {
        private MapEventDirector _d;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
            yield return null;
            _d = Object.FindAnyObjectByType<MapEventDirector>();
            Assert.IsNotNull(_d, "Map needs a MapEventDirector");
        }

        [Test]
        public void KindFor_IsDeterministic_AndCoversAllKindsInFirstFour()
        {
            var seen = new System.Collections.Generic.HashSet<MapEventKind>();
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(MapEventDirector.KindFor(i, 77), MapEventDirector.KindFor(i, 77));
                seen.Add(MapEventDirector.KindFor(i, 77));
            }
            Assert.AreEqual(4, seen.Count);
        }

        [UnityTest]
        public IEnumerator LightingShift_DimsTheStreetAndBack()
        {
            var light = GameObject.Find("StreetLight").GetComponent<Light>();
            float before = light.intensity;
            _d.Play(0, MapEventKind.LightingShift, instant: false);
            yield return new WaitForSeconds(2.2f);
            Assert.IsTrue(_d.LightsDim);
            Assert.Less(light.intensity, before * 0.5f);
            _d.Play(1, MapEventKind.LightingShift, instant: true);
            yield return null;
            Assert.AreEqual(before, light.intensity, 0.01f);
        }

        [UnityTest]
        public IEnumerator MovingStalls_SlideTogetherWithTheirProps_ThenSettle()
        {
            var stall = GameObject.Find("Stall_W_-15").transform;
            var prop = stall.GetComponentInChildren<Shift.Disguise.DisguiseProp>();
            Assert.IsNotNull(prop, "Stall props ride with the stall");
            Vector3 s0 = stall.position, p0 = prop.transform.position;
            bool settled = false;
            _d.GeometrySettled += () => settled = true;
            _d.Play(0, MapEventKind.MovingStalls, instant: false);
            Assert.IsTrue(_d.StallsMoving);
            yield return new WaitForSeconds(2.8f);
            Assert.IsTrue(settled, "Settled event fires so the host can free trapped players");
            Assert.AreEqual(1.2f, Vector3.Distance(stall.position, s0), 0.01f);
            Assert.AreEqual(stall.position - s0, prop.transform.position - p0);
            _d.ResetAll();
            Assert.AreEqual(s0, stall.position);
        }

        [UnityTest]
        public IEnumerator DoorShift_TogglesDoorsOffline_AndZoneMoves()
        {
            var door = Object.FindAnyObjectByType<Door>();
            bool open = door.IsOpen;
            _d.Play(0, MapEventKind.DoorShift, instant: true);
            yield return null;
            Assert.AreNotEqual(open, door.IsOpen);

            Assert.AreEqual(-1, _d.ZoneIndex);
            _d.Play(1, MapEventKind.RestrictedZone, instant: true);
            Assert.AreEqual(0, _d.ZoneIndex);
            Assert.IsTrue(_d.InRestrictedZone(new Vector3(16f, 0f, 15f)), "First zone is the storage room");
            Assert.IsFalse(_d.InRestrictedZone(new Vector3(0f, 0f, -16f)));
            _d.ResetAll();
            Assert.AreEqual(-1, _d.ZoneIndex);
            Assert.AreEqual(0, _d.Applied);
        }

        [UnityTest]
        public IEnumerator Stalls_UseBlenderModel_WithCollidersKept()
        {
            var stall = GameObject.Find("Stall_E_9").transform;
            var counter = stall.Find("Counter");
            Assert.IsNotNull(counter.GetComponent<BoxCollider>(), "Counter still collides");
            Assert.IsNull(counter.GetComponent<MeshRenderer>(), "…but the model draws instead of the box");
            bool hasModel = false;
            foreach (var r in stall.GetComponentsInChildren<MeshRenderer>())
                if (r.name.StartsWith("Merged_")) hasModel = true;
            Assert.IsTrue(hasModel, "Merged Blender stall meshes present");
            // Facing: an east-side stall's model front looks west, toward the street.
            Assert.Less(stall.position.x, 6f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Buildings_UseBlenderModels_AndGateBarsToggle()
        {
            var wall = GameObject.Find("Wall_S");
            Assert.IsNotNull(wall.GetComponent<BoxCollider>(), "Perimeter wall still collides");
            Assert.IsNull(wall.GetComponent<MeshRenderer>(), "…drawn by the tiled wall sections");
            Assert.IsNotNull(GameObject.Find("WallsVisual"));
            GameObject shop = null;
            foreach (var c in Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Exclude))
                if (c.name.StartsWith("Shop_")) { shop = c.gameObject; break; }
            Assert.IsNotNull(shop, "Shop colliders exist");
            Assert.IsNull(shop.GetComponent<MeshRenderer>(), "…drawn by the Blender shop");
            Assert.IsNotNull(GameObject.Find("ShopsVisual"));

            foreach (var n in new[] { "Rooftop", "Ramp", "Rail_E", "Storage_Roof" })
            {
                var go = GameObject.Find(n);
                Assert.IsNotNull(go.GetComponent<BoxCollider>(), n + " still collides");
                Assert.IsNull(go.GetComponent<MeshRenderer>(), n + " is drawn by the Blender terrace models");
            }
            Assert.IsNotNull(GameObject.Find("TerraceVisual"));
            // The rooftop is still walkable: a ray straight down onto the deck hits the platform collider at 2.4 m.
            Assert.IsTrue(Physics.Raycast(new Vector3(-17f, 6f, -18f), Vector3.down, out var hit, 10f));
            Assert.AreEqual(2.4f, hit.point.y, 0.02f);

            var gate = Object.FindAnyObjectByType<EscapeGate>();
            var bars = gate.transform.Find("GateBars (closed)");
            Assert.IsTrue(bars.gameObject.activeSelf);
            Assert.IsNotNull(bars.GetComponentInChildren<BoxCollider>(), "Bars block the way while closed");
            Assert.IsNotNull(bars.GetComponentInChildren<MeshRenderer>(), "Bars model is drawn");
            Assert.AreEqual(Vector3.one, bars.lossyScale, "Bars group is unscaled");
            gate.SetOpen(true, silent: true);
            Assert.IsFalse(bars.gameObject.activeSelf, "Opening the gate removes the bars (model and collider)");
            gate.SetOpen(false, silent: true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BakedLighting_LightmapsStatics_ProbesForMovers_EventLightsStayRealtime()
        {
            yield return null;
            Assert.Greater(LightmapSettings.lightmaps.Length, 0, "Scene loads with its baked lightmaps");
            Assert.IsNotNull(LightmapSettings.lightProbes, "Light probes are baked");
            Assert.Greater(LightmapSettings.lightProbes.count, 100);

            var walls = GameObject.Find("WallsVisual").GetComponentInChildren<MeshRenderer>();
            Assert.GreaterOrEqual(walls.lightmapIndex, 0, "Static walls read the lightmap");

            // Disguise props must be lit exactly like a disguised player (light probes), or the lighting gives hiders away.
            foreach (var prop in Object.FindObjectsByType<Shift.Disguise.DisguiseProp>(FindObjectsInactive.Exclude))
                foreach (var r in prop.GetComponentsInChildren<MeshRenderer>())
                    Assert.IsTrue(r.lightmapIndex < 0 || r.lightmapIndex >= 0xFFFE, $"{prop.name} uses probes, not lightmaps");

            var moon = GameObject.Find("Moonlight").GetComponent<Light>();
            Assert.AreEqual(LightmapBakeType.Mixed, moon.bakingOutput.lightmapBakeType, "Moon: realtime direct + baked bounce");
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (l != moon)
                    Assert.AreEqual(LightmapBakeType.Realtime, l.bakingOutput.lightmapBakeType, $"{l.name} stays realtime so events can change it");
        }

        [UnityTest]
        public IEnumerator ApplyUpTo_CatchesUpOnce()
        {
            _d.ApplyUpTo(3, 5, instantIfBehind: true);
            Assert.AreEqual(3, _d.Applied);
            _d.ApplyUpTo(3, 5, instantIfBehind: true);
            Assert.AreEqual(3, _d.Applied, "No replays");
            _d.ApplyUpTo(0, 5, instantIfBehind: true);
            Assert.AreEqual(0, _d.Applied, "A new match resets");
            yield return null;
        }
    }
}
