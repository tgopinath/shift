using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shift.Bots;
using Shift.Core;
using Shift.Disguise;
using Shift.Maps;
using Shift.Match;
using Shift.Networking;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>
    /// Every map in <see cref="MapCatalog"/> (the Night Bazaar and the v0.9 maps) checked the same way:
    /// spawns, NavMesh reachability of the gate, shrines and every hiding spot, nothing out of bounds,
    /// fair sight lines, map events, bots playing a round, the render budget and review screenshots.
    /// </summary>
    public class MapTests
    {
        public static IEnumerable<string> Maps()
        {
            foreach (var m in MapCatalog.All) yield return m.Scene;
        }

        private static IEnumerator Load(string scene)
        {
            SessionMode.SoloBots = 0;
            SeasonalTheme.SetOverride(Festival.None);
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            yield return null;
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            SessionMode.SoloBots = 0;
            SessionMode.SoloRole = 0;
            SessionMode.IsOnline = false;
            SoloMatch.RulesOverride = null;
            SeasonalTheme.SetOverride(null);
        }

        // ---------------- helpers ----------------

        /// <summary>Inner playable rectangle from the ground and the east / north walls.</summary>
        private static Bounds PlayArea()
        {
            var ground = GameObject.Find("Ground").GetComponent<Collider>().bounds;
            var b = new Bounds(new Vector3(ground.center.x, 2f, ground.center.z), new Vector3(ground.size.x, 8f, ground.size.z));
            return b;
        }

        private static bool InPlayArea(Vector3 p, Bounds area, float margin = 0.2f)
        {
            if (p.y < -0.1f || p.y > 6f) return false;
            bool inside = Mathf.Abs(p.x - area.center.x) <= area.extents.x - margin && Mathf.Abs(p.z - area.center.z) <= area.extents.z - margin;
            if (inside) return true;
            // The gate courtyard behind the north wall.
            var gate = Object.FindAnyObjectByType<EscapeGate>();
            return gate != null && Mathf.Abs(p.x - gate.transform.position.x) < 2.9f && p.z > area.max.z - 1f && p.z < area.max.z + 5.8f;
        }

        private static Vector3 Spawn() => GameObject.Find("SpawnPoint").transform.position;

        private static bool OnNavMesh(Vector3 p, float radius, out Vector3 snapped)
        {
            bool ok = NavMesh.SamplePosition(p, out var hit, radius, NavMesh.AllAreas);
            snapped = ok ? hit.position : p;
            return ok;
        }

        private static bool Reachable(Vector3 from, Vector3 to, NavMeshPath path)
        {
            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path)) return false;
            return path.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>A walkable spot next to a prop or shrine (the NavMesh is cut around solid things).</summary>
        private static bool StandSpot(Vector3 at, out Vector3 spot)
        {
            if (OnNavMesh(at, 1.6f, out spot)) return true;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                if (OnNavMesh(at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.2f, 1.2f, out spot)) return true;
            }
            return false;
        }

        // ---------------- structure ----------------

        [UnityTest]
        public IEnumerator Map_HasEverythingTheMatchNeeds([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            Assert.IsNotNull(GameObject.Find("SpawnPoint"), "spawn point");
            Assert.IsNotNull(Object.FindAnyObjectByType<EscapeGate>(), "escape gate");
            var director = MapEventDirector.Instance;
            Assert.IsNotNull(director, "map events");
            Assert.AreEqual(3, director.Shrines.Count, "three shrines");
            Assert.GreaterOrEqual(director.Doors.Count, 1, "at least one door");
            Assert.GreaterOrEqual(director.Stalls.Count, 6, "movable cover for the moving-stalls event");
            Assert.GreaterOrEqual(Object.FindObjectsByType<DisguiseProp>(FindObjectsInactive.Exclude).Length, 30, "copyable props / hiding spots");
            Assert.AreEqual(1, Object.FindObjectsByType<Shift.Players.PlayerRoot>(FindObjectsInactive.Exclude).Length, "one offline player");
            Assert.IsNotNull(Camera.main, "camera");
            Assert.IsNotNull(Object.FindAnyObjectByType<Shift.UI.GameHud>(), "HUD");
            var tri = NavMesh.CalculateTriangulation();
            Assert.Greater(tri.vertices.Length, 100, "baked NavMesh is loaded");
        }

        [UnityTest]
        public IEnumerator Spawns_AreValid_ForAFullRoom([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            var area = PlayArea();
            var path = new NavMeshPath();
            OnNavMesh(Spawn(), 1f, out var origin);
            for (int i = 0; i < 16; i++)
            {
                SoloMatch.SpawnPose(i, out var p, out var rot);
                Assert.IsTrue(InPlayArea(p, area), $"spawn {i} in bounds");
                Assert.IsTrue(OnNavMesh(p, 0.6f, out var snapped), $"spawn {i} on the NavMesh");
                Assert.Less(Mathf.Abs(snapped.y - p.y), 0.3f, $"spawn {i} at {p} at ground height (NavMesh at {snapped})");
                Assert.IsFalse(Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.6f, 0.35f, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore),
                    $"spawn {i} is clear of walls and props");
                Assert.IsTrue(Reachable(origin, snapped, path), $"spawn {i} joins the rest of the map");
                FusionSpawnMatches(i, p, rot);
            }
        }

        // Online spawns use the same grid as solo spawns (FusionNetworkService.GetSpawnPose).
        private static void FusionSpawnMatches(int i, Vector3 p, Quaternion rot)
        {
            var spawn = GameObject.Find("SpawnPoint").transform;
            int col = i % 4, row = i / 4;
            Vector3 online = spawn.position + spawn.rotation * new Vector3((col - 1.5f) * 1.4f, 0.05f, -row * 1.6f);
            Assert.Less((online - p).magnitude, 0.01f);
        }

        [UnityTest]
        public IEnumerator NavMesh_ReachesGateShrinesAndEveryHidingSpot([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            var path = new NavMeshPath();
            Assert.IsTrue(OnNavMesh(Spawn(), 1f, out var origin), "spawn on the NavMesh");

            var gate = Object.FindAnyObjectByType<EscapeGate>();
            Assert.IsTrue(OnNavMesh(gate.Zone.bounds.center, 2f, out var exit), "escape zone on the NavMesh");
            Assert.IsTrue(Reachable(origin, exit, path), "spawn → escape zone (gate bars don't cut the NavMesh)");

            foreach (var shrine in MapEventDirector.Instance.Shrines)
            {
                Assert.IsTrue(StandSpot(shrine.transform.position, out var at), $"{shrine.name}: walkable ground beside it");
                Assert.IsTrue(Reachable(origin, at, path), $"{shrine.name} reachable from the spawn");
                Assert.Less(Vector3.Distance(at, shrine.transform.position), 2.2f, $"{shrine.name}: close enough to hold USE");
            }

            int n = 0;
            foreach (var prop in Object.FindObjectsByType<DisguiseProp>(FindObjectsInactive.Exclude))
            {
                Vector3 p = prop.transform.position;
                Assert.IsTrue(StandSpot(p, out var at), $"{prop.name} at {p}: walkable ground beside it");
                Assert.IsTrue(Reachable(origin, at, path), $"{prop.name} at {p}: reachable from the spawn");
                Assert.Less(new Vector2(at.x - p.x, at.z - p.z).magnitude, 2.4f, $"{prop.name} at {p}: a hider can stand next to it");
                n++;
            }
            Debug.Log($"[SHIFT] {scene}: gate, 3 shrines and {n} hiding spots reachable");
        }

        [UnityTest]
        public IEnumerator Nothing_IsOutOfBounds([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            var area = PlayArea();
            foreach (var prop in Object.FindObjectsByType<DisguiseProp>(FindObjectsInactive.Exclude))
            {
                Vector3 p = prop.transform.position;
                Assert.IsTrue(InPlayArea(p, area, 0.3f), $"{prop.name} at {p} inside the walls");
                // Standing on something (ground, platform), not floating or sunk.
                Assert.IsTrue(Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out var hit, 0.6f, 1 << ShiftLayers.Environment, QueryTriggerInteraction.Ignore),
                    $"{prop.name} at {p} rests on the ground");
                Assert.Less(Mathf.Abs(hit.point.y - p.y), 0.12f, $"{prop.name} at {p} sits on the surface");
            }
            foreach (var s in MapEventDirector.Instance.Shrines) Assert.IsTrue(InPlayArea(s.transform.position, area), s.name);
            foreach (var u in MapEventDirector.Instance.Stalls) Assert.IsTrue(InPlayArea(u.position, area, 1f), u.name);
            // The NavMesh never leaks outside the walls (no walkable area players could reach but not leave).
            var tri = NavMesh.CalculateTriangulation();
            foreach (var v in tri.vertices) Assert.IsTrue(InPlayArea(v, area, -0.5f), $"NavMesh vertex {v} out of bounds");
            // Walls all round: rays from the middle hit a wall before leaving the ground.
            Vector3 mid = new Vector3(area.center.x, 1.2f, area.center.z - 4f);
            for (int i = 0; i < 32; i++)
            {
                float a = i * Mathf.PI * 2f / 32f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                if (dir.z > 0.97f) continue; // straight at the gate opening
                var hits = Physics.RaycastAll(mid, dir, 80f, 1 << ShiftLayers.Environment, QueryTriggerInteraction.Ignore);
                float far = 0f;
                foreach (var h in hits) far = Mathf.Max(far, h.distance);
                Assert.Greater(hits.Length, 0, $"ray {i} hits a wall");
                Vector3 end = mid + dir * far;
                Assert.IsTrue(Mathf.Abs(end.x - area.center.x) <= area.extents.x + 0.5f && end.z <= area.max.z + 6f && end.z >= area.min.z - 0.5f,
                    $"ray {i} is stopped at the boundary");
            }
        }

        [UnityTest]
        public IEnumerator SightLines_AreFair([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            var props = Object.FindObjectsByType<DisguiseProp>(FindObjectsInactive.Exclude);
            var area = PlayArea();
            int mask = 1 << ShiftLayers.Environment;
            // Vantage points: walkable spots on a 2 m grid at eye height, on the ground and on raised
            // floors (terraces, decks, stages).
            // Only spots a player can actually reach: the bake also leaves unreachable NavMesh inside
            // solid boxes (Recast doesn't fill closed meshes), and an eye inside a collider sees through it.
            var eyes = new List<Vector3>();
            var path = new NavMeshPath();
            OnNavMesh(Spawn(), 1f, out var origin);
            void TryEye(Vector3 ground)
            {
                Vector3 eye = ground + Vector3.up * 1.6f;
                if (Physics.CheckSphere(ground + Vector3.up * 1f, 0.2f, mask, QueryTriggerInteraction.Ignore)) return;
                if (!Reachable(origin, ground, path)) return;
                eyes.Add(eye);
            }
            for (float x = area.min.x + 1f; x < area.max.x; x += 2f)
            for (float z = area.min.z + 1f; z < area.max.z; z += 2f)
            {
                if (OnNavMesh(new Vector3(x, 0.1f, z), 0.5f, out var g)) TryEye(g);
                foreach (float y in new[] { 1.6f, 2.0f, 2.4f, 3.0f, 3.2f })
                    if (OnNavMesh(new Vector3(x, y, z), 0.15f, out var up) && up.y > 1f) TryEye(up);
            }
            Assert.Greater(eyes.Count, 80);

            bool Visible(Vector3 eye, DisguiseProp p) => !Physics.Linecast(eye, p.transform.position + Vector3.up * 0.35f, mask, QueryTriggerInteraction.Ignore);

            // 1) From the spawn, seekers can't see most hiding spots.
            Vector3 spawnEye = Spawn() + Vector3.up * 1.7f;
            int fromSpawn = 0;
            foreach (var p in props) if (Visible(spawnEye, p)) fromSpawn++;
            float spawnShare = fromSpawn / (float)props.Length;
            // 2) No single vantage point overlooks almost every spot (that would make the map trivially easy).
            float worst = 0f;
            Vector3 worstEye = Vector3.zero;
            foreach (var e in eyes)
            {
                int c = 0;
                foreach (var p in props) if (Visible(e, p)) c++;
                float share = c / (float)props.Length;
                if (share > worst) { worst = share; worstEye = e; }
            }
            // 3) No spot is unfindable: each is in view from somewhere within 8 m.
            foreach (var p in props)
            {
                bool seen = false;
                foreach (var e in eyes)
                    if ((e - p.transform.position).sqrMagnitude < 64f && Visible(e, p)) { seen = true; break; }
                Assert.IsTrue(seen, $"{p.name} at {p.transform.position} can be found from nearby");
            }
            Debug.Log($"[SHIFT] {scene}: spawn sees {spawnShare:P0} of {props.Length} spots; best vantage {worstEye} sees {worst:P0}");
            Assert.LessOrEqual(spawnShare, 0.6f, "the spawn doesn't overlook most hiding spots");
            Assert.LessOrEqual(worst, 0.75f, "no vantage point overlooks nearly every hiding spot");
        }

        // ---------------- events and bots ----------------

        [UnityTest]
        public IEnumerator MapEvents_KeepTheMapPlayable([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            var director = MapEventDirector.Instance;
            director.ExternallyDriven = true;
            for (int k = 0; k < MapEventDirector.KindCount; k++) director.Play(k, (MapEventKind)k, instant: true);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsTrue(director.LightsDim);
            Assert.IsTrue(director.StallsShifted);
            Assert.GreaterOrEqual(director.ZoneIndex, 0);
            // Shifted cover never blocks the spawn or the way out.
            var path = new NavMeshPath();
            OnNavMesh(Spawn(), 1f, out var origin);
            OnNavMesh(Object.FindAnyObjectByType<EscapeGate>().Zone.bounds.center, 2f, out var exit);
            Assert.IsTrue(Reachable(origin, exit, path));
            for (int i = 0; i < 16; i++)
            {
                SoloMatch.SpawnPose(i, out var p, out _);
                Assert.IsFalse(Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.6f, 0.35f, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore),
                    $"spawn {i} clear with the cover moved");
            }
            // Moved cover stays inside the walls and off the shrines.
            var area = PlayArea();
            foreach (var u in director.Stalls)
            {
                Assert.IsTrue(InPlayArea(u.position, area, 1f), $"{u.name} stays in bounds when moved");
                foreach (var s in director.Shrines)
                    Assert.Greater(Vector3.Distance(u.position, s.transform.position), 1.5f, $"{u.name} clear of {s.name}");
            }
            director.ResetAll();
            Assert.IsFalse(director.StallsShifted);
        }

        [UnityTest]
        public IEnumerator Bots_PlayARound([ValueSource(nameof(Maps))] string scene)
        {
            SeasonalTheme.SetOverride(Festival.None);
            SessionMode.SoloBots = 7;
            SessionMode.SoloRole = 1; // the player hides and stays put; bots do the rest
            SoloMatch.RulesOverride = new MatchRules { HidingSeconds = 12f, HuntingSeconds = 25f, EscapeSeconds = 10f, ResultsSeconds = 2f, MapEventIntervalSeconds = 10f, MapEventWarningSeconds = 2f };
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            float end = Time.time + 5f;
            while ((SoloMatch.Instance == null || !SoloMatch.Instance.InMatch) && Time.time < end) yield return null;
            var m = SoloMatch.Instance;
            Assert.IsNotNull(m, "solo match started");
            Assert.AreEqual(8, m.Actors.Count);

            var start = new Dictionary<SoloActor, Vector3>();
            var travelled = new Dictionary<SoloActor, float>();
            foreach (var a in m.Actors) { start[a] = a.Position; travelled[a] = 0f; }
            var last = new Dictionary<SoloActor, Vector3>(start);
            var area = PlayArea();

            // Hiding phase: hider bots run off and disguise.
            end = Time.time + 14f;
            while (m.Phase == MatchPhase.Hiding && Time.time < end)
            {
                foreach (var a in m.Actors) { travelled[a] += Vector3.Distance(last[a], a.Position); last[a] = a.Position; }
                yield return new WaitForSeconds(0.25f);
            }
            Assert.AreEqual(MatchPhase.Hunting, m.Phase);
            int hiders = 0, hidden = 0;
            foreach (var a in m.Actors)
            {
                if (a.IsLocal || a.Team != Team.Hider) continue;
                hiders++;
                if (a.IsDisguised) hidden++;
                Assert.Greater(travelled[a], 1.5f, $"hider bot {a.Root.name} left the spawn (not stuck)");
            }
            Assert.GreaterOrEqual(hidden, Mathf.CeilToInt(hiders * 0.6f), $"most hider bots found a spot and disguised ({hidden}/{hiders})");

            // Hunting: seeker bots go looking.
            foreach (var a in m.Actors) { travelled[a] = 0f; last[a] = a.Position; }
            end = Time.time + 10f;
            while (Time.time < end && m.Phase == MatchPhase.Hunting)
            {
                foreach (var a in m.Actors)
                {
                    travelled[a] += Vector3.Distance(last[a], a.Position);
                    last[a] = a.Position;
                    if (!a.IsOut) Assert.IsTrue(InPlayArea(a.Position, area, -0.5f), $"{a.Root.name} at {a.Position} stays in bounds");
                }
                yield return new WaitForSeconds(0.25f);
            }
            foreach (var a in m.Actors)
                if (!a.IsLocal && a.Team == Team.Seeker) Assert.Greater(travelled[a], 4f, $"seeker bot {a.Root.name} patrols (not stuck)");

            // The round finishes on its own.
            end = Time.time + 40f;
            while (m.Phase != MatchPhase.Results && Time.time < end) yield return null;
            Assert.AreEqual(MatchPhase.Results, m.Phase);
            Assert.AreNotEqual(MatchOutcome.Undecided, m.Outcome);
        }

        // ---------------- performance ----------------

        [UnityTest]
        public IEnumerator Map_StaysWithinRenderBudget([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            var cam = Camera.main;
            var follow = cam.GetComponent<Shift.Movement.ThirdPersonCamera>();
            if (follow != null) follow.enabled = false;
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
            var area = PlayArea();
            Vector3 s = Spawn();
            var views = new (string name, Vector3 pos, Vector3 euler)[]
            {
                ("spawn", s + new Vector3(0f, 2.8f, -3f), new Vector3(10f, 0f, 0f)),
                ("north", new Vector3(0f, 2.8f, area.max.z - 2f), new Vector3(10f, 180f, 0f)),
                ("overview", new Vector3(0f, 18f, area.min.z - 4f), new Vector3(35f, 0f, 0f)),
                ("west", new Vector3(area.min.x + 2f, 2.2f, 0f), new Vector3(8f, 90f, 0f)),
                ("east", new Vector3(area.max.x - 2f, 2.2f, 0f), new Vector3(8f, -90f, 0f)),
            };
            var report = new System.Text.StringBuilder("view,visible_renderers,triangles,submissions\n");
            int worstTris = 0, worstSubs = 0;
            foreach (var v in views)
            {
                cam.transform.SetPositionAndRotation(v.pos, Quaternion.Euler(v.euler));
                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                int visible = 0, tris = 0, subs = 0;
                foreach (var r in renderers)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    Mesh mesh = mf != null ? mf.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
                    if (mesh == null) continue;
                    visible++;
                    for (int i = 0; i < mesh.subMeshCount; i++) tris += (int)(mesh.GetIndexCount(i) / 3);
                    subs += mesh.subMeshCount * (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off ? 2 : 1);
                }
                report.Append($"{v.name},{visible},{tris},{subs}\n");
                worstTris = Mathf.Max(worstTris, tris);
                worstSubs = Mathf.Max(worstSubs, subs);
                yield return null;
            }
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "..", "Logs"));
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "Logs", $"render-budget-{scene}.csv"), report.ToString());
            Debug.Log($"[SHIFT] Render budget {scene}\n" + report);
            int lights = 0;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (l.enabled && l.type == LightType.Point) lights++;
            Assert.LessOrEqual(lights, 16, "few realtime point lights (none cast shadows)");
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (l.type == LightType.Point) Assert.AreEqual(LightShadows.None, l.shadows, l.name);
            Assert.LessOrEqual(worstTris, PerformanceBudgetTests.TriangleBudget, "Triangle budget");
            Assert.LessOrEqual(worstSubs, PerformanceBudgetTests.SubmissionBudget, "Draw submissions before batching");
        }

        // ---------------- screenshots ----------------

        /// <summary>Phone (360×640 dp class, landscape) and tablet (768×1024, landscape) renders of each map with the HUD.</summary>
        [UnityTest]
        public IEnumerator Screenshots_PhoneAndTablet([ValueSource(nameof(Maps))] string scene)
        {
            yield return Load(scene);
            for (int i = 0; i < 10; i++) yield return null;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("no graphics device");
            var hud = Object.FindAnyObjectByType<Shift.UI.GameHud>();
            var canvas = hud.GetComponentInChildren<Canvas>();
            var cam = Camera.main;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
            Directory.CreateDirectory(dir);
            yield return Shots.Take(cam, 640, 360, Path.Combine(dir, $"map_{scene}_640x360.png"));
            yield return Shots.Take(cam, 1024, 768, Path.Combine(dir, $"map_{scene}_1024x768.png"));
            Assert.IsTrue(File.Exists(Path.Combine(dir, $"map_{scene}_640x360.png")));
        }

        /// <summary>The online lobby's map-vote panel, with stand-in services, at phone and tablet sizes.</summary>
        [UnityTest]
        public IEnumerator Screenshots_LobbyVotePanel()
        {
            Services.TryGet<ILobbyService>(out var realLobby);
            Services.TryGet<IMapVoteService>(out var realVotes);
            var lobby = new FakeLobby();
            var votes = new FakeVotes();
            Services.Register<ILobbyService>(lobby);
            Services.Register<IMapVoteService>(votes);
            SessionMode.IsOnline = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("TempleCourtyard", LoadSceneMode.Single);
                for (int i = 0; i < 10; i++) yield return null;
                var hud = Object.FindAnyObjectByType<Shift.UI.GameHud>();
                var panel = hud.transform.Find("HudCanvas/SafeArea/MapVotePanel");
                Assert.IsNotNull(panel, "vote panel built for online rooms");
                Assert.IsTrue(panel.gameObject.activeSelf);
                // Voting goes through the service; the host's Start then reads "Go to map".
                var row = panel.Find("Vote_SchoolYard").GetComponent<UnityEngine.UI.Button>();
                row.onClick.Invoke();
                Assert.AreEqual(5, votes.LocalVote);
                for (int i = 0; i < 20; i++) yield return null;
                var start = hud.transform.Find("HudCanvas/SafeArea/LobbyPanel/Start").GetComponentInChildren<UnityEngine.UI.Text>();
                Assert.AreEqual("Go to map", start.text);

                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var canvas = hud.GetComponentInChildren<Canvas>();
                    var cam = Camera.main;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = cam;
                    canvas.planeDistance = 1f;
                    string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
                    Directory.CreateDirectory(dir);
                    yield return Shots.Take(cam, 640, 360, Path.Combine(dir, "lobby_votes_640x360.png"));
                    yield return Shots.Take(cam, 1024, 768, Path.Combine(dir, "lobby_votes_1024x768.png"));
                    yield return Shots.Take(cam, 2400, 1080, Path.Combine(dir, "lobby_votes_20x9.png"));
                }
            }
            finally
            {
                SessionMode.IsOnline = false;
                if (realLobby != null) Services.Register(realLobby); else Services.Unregister<ILobbyService>();
                if (realVotes != null) Services.Register(realVotes); else Services.Unregister<IMapVoteService>();
            }
        }

        [UnityTest]
        public IEnumerator Screenshots_MenusWithMapPicker()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            yield return null;
            var menu = Object.FindAnyObjectByType<Shift.UI.MenuApp>();
            int saved = PlayerPrefs.GetInt(MapCatalog.SelectedMapKey, 1);
            try
            {
                // Picking a map updates the Play and Create-room screens and is what solo play loads.
                menu.Show(Shift.UI.MenuApp.Screen.Play, push: false);
                menu.Show(Shift.UI.MenuApp.Screen.Maps);
                menu.PickMap(MapCatalog.Get(3));
                Assert.AreEqual(Shift.UI.MenuApp.Screen.Play, menu.Current, "picking returns to the previous screen");
                Assert.AreEqual(3, MapCatalog.Selected.Id);

                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
                var canvas = menu.GetComponentInParent<Canvas>();
                var cam = Camera.main;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 1f;
                string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
                Directory.CreateDirectory(dir);
                foreach (var s in new[] { Shift.UI.MenuApp.Screen.Maps, Shift.UI.MenuApp.Screen.Play, Shift.UI.MenuApp.Screen.CreateRoom })
                {
                    menu.Show(s, push: false);
                    for (int i = 0; i < 3; i++) yield return null;
                    string n = s.ToString().ToLowerInvariant();
                    yield return Shots.Take(cam, 640, 360, Path.Combine(dir, $"menu_{n}_640x360.png"));
                    yield return Shots.Take(cam, 1024, 768, Path.Combine(dir, $"menu_{n}_1024x768.png"));
                    yield return Shots.Take(cam, 2400, 1080, Path.Combine(dir, $"menu_{n}_20x9.png"));
                }
            }
            finally { PlayerPrefs.SetInt(MapCatalog.SelectedMapKey, saved); }
        }

        // ---------------- stand-ins ----------------

        private sealed class FakeLobby : ILobbyService
        {
            public bool InSession => true;
            public bool IsHost => true;
            public string RoomCode => "MAPS42";
            public LobbyPhase Phase => LobbyPhase.Lobby;
            public int MaxPlayers => 8;
            public bool LocalReady => true;
            public void GetPlayers(List<LobbyPlayer> into)
            {
                into.Clear();
                into.Add(new LobbyPlayer { Id = 1, Name = "You", Ready = true, IsLocal = true, IsHost = true });
                into.Add(new LobbyPlayer { Id = 2, Name = "Priya", Ready = true });
                into.Add(new LobbyPlayer { Id = 3, Name = "Arun", Ready = false });
            }
            public void SetLocalReady(bool ready) { }
            public bool CanStart(out string reason) { reason = "Waiting for 1 to be ready"; return false; }
            public void StartMatch() { }
            public void ReturnToLobby() { }
            public string LocalAbilityName(Team team) => team == Team.Hider ? "Smoke Bomb" : "Echo Scanner";
            public void CycleLocalAbility(Team team) { }
        }

        private sealed class FakeVotes : IMapVoteService
        {
            private readonly List<byte> _others = new List<byte> { 3, 5 };
            public bool VotingAvailable => true;
            public byte CurrentMap => 2;
            public byte LocalVote { get; private set; }
            public bool Rotates => false;
            public void Vote(byte mapId) => LocalVote = mapId;
            public void GetVotes(List<byte> into) { into.Clear(); into.AddRange(_others); into.Add(LocalVote); }
            public byte PreviewNext(bool afterMatch)
            {
                var v = new List<byte>();
                GetVotes(v);
                return MapVote.Decide(v, CurrentMap, afterMatch && Rotates);
            }
        }
    }

    internal static class Shots
    {
        public static IEnumerator Take(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            yield return null; // let the CanvasScaler see the new size
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.Destroy(tex);
            rt.Release();
        }
    }
}
