using System.Collections.Generic;
using Shift.Core;
using Shift.Disguise;
using Shift.Maps;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shift.Editor
{
    /// <summary>
    /// Builds the maps after the Night Bazaar (Temple Courtyard, Railway Station, Beach Boardwalk,
    /// School Yard) from one kit: walled ground with the escape gate on the north wall, buildings,
    /// rooms with a working door, raised platforms with a ramp, movable cover that slides during map
    /// events, three shrines, copyable props, lights, a baked NavMesh and baked lighting. Every map
    /// keeps the Night Bazaar's rules: the gate is north, the spawn is south facing north, so bots,
    /// festival decorations and the match code work unchanged. SHIFT ▸ Build Maps (re)builds them.
    /// </summary>
    public static partial class ContentBuilder
    {
        // ---------------- theme ----------------

        private sealed class MapTheme
        {
            public string Key;
            public float HalfX = 22f, HalfZ = 22f;
            public Color AmbientSky, AmbientEquator, AmbientGround, Fog, Background;
            public float FogStart = 24f, FogEnd = 74f;
            public Color SunColor; public float SunIntensity; public Vector3 SunEuler;
            public Color Ground, Plaster, Stone, Coping, Roof, Trim;
            public Color LampColor = new Color(1f, 0.66f, 0.3f);
            /// <summary>Direction movable cover slides during the "moving stalls" event.</summary>
            public Vector3 UnitShift = new Vector3(0f, 0f, 1.2f);
        }

        private static MapTheme _theme;
        private static System.Func<string, string, Material> _townOverride;
        private static Transform _static;
        private static readonly List<Transform> Units = new List<Transform>();
        private static readonly List<Light> MapLights = new List<Light>();
        private static readonly List<(Vector3 center, Vector2 size, float top)> Platforms = new List<(Vector3, Vector2, float)>();
        private static Light _sun;

        private static Material TM(string name, Color c, float smooth = 0.2f, bool emissive = false, float boost = 2.5f) =>
            Mat(_theme.Key + "_" + name, c, smooth, emissive, boost);

        private static Material ThemeWindow => TM("Window", new Color(1f, 0.82f, 0.5f), 0.3f, true, 1.3f);

        public static string MapScenePath(string key) => $"{Root}/Scenes/{key}/{key}.unity";

        [MenuItem("SHIFT/Build Maps")]
        public static void BuildMaps()
        {
            EnsureLayers();
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (player == null) throw new System.InvalidOperationException("Player prefab missing: run SHIFT ▸ Setup Project first.");
            BuildTempleCourtyard(player);
            BuildRailwayStation(player);
            BuildBeachBoardwalk(player);
            BuildSchoolYard(player);
            RenderThumbnail(NightBazaarScene, "NightBazaar", 22f);
            AddMapsToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[SHIFT] Maps built.");
        }

        /// <summary>Batch entry: one map by scene name (Tools/unity.sh map TempleCourtyard).</summary>
        public static void BuildMapFromCommandLine()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shiftMap");
            string key = i >= 0 && i + 1 < args.Length ? args[i + 1] : "all";
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            switch (key)
            {
                case "TempleCourtyard": BuildTempleCourtyard(player); break;
                case "RailwayStation": BuildRailwayStation(player); break;
                case "BeachBoardwalk": BuildBeachBoardwalk(player); break;
                case "SchoolYard": BuildSchoolYard(player); break;
                case "doorlinks": AddDoorLinksToNightBazaar(); return;
                case "thumbs":
                    foreach (var m in MapCatalog.All)
                        if (m.Id != MapCatalog.NightBazaarId) RenderThumbnail(MapScenePath(m.Scene), m.Scene, 22f);
                    RenderThumbnail(NightBazaarScene, "NightBazaar", 22f);
                    break;
                default: BuildMaps(); return;
            }
            AddMapsToBuildSettings();
            AssetDatabase.SaveAssets();
        }

        /// <summary>Bootstrap first, then every map in catalog order (build index = catalog order).</summary>
        public static void AddMapsToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ShiftProjectSetup.BootstrapScene, true) };
            foreach (var m in MapCatalog.All)
            {
                string path = m.Id == MapCatalog.NightBazaarId ? NightBazaarScene : MapScenePath(m.Scene);
                if (System.IO.File.Exists(path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ---------------- kit ----------------

        private static UnityEngine.SceneManagement.Scene BeginMap(MapTheme t)
        {
            _theme = t;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _propCount = 0;
            _terraceVisual = null;
            _wallsVisual = null;
            Units.Clear();
            MapLights.Clear();
            Platforms.Clear();
            StreetLights.Clear();
            ShopVisuals.Clear();
            PropPrefabs.Clear();

            var plaster = TM("Plaster", t.Plaster, 0.1f);
            var stone = TM("Stone", t.Stone, 0.15f);
            var coping = TM("Coping", t.Coping, 0.2f);
            var roof = TM("RoofTile", t.Roof, 0.25f);
            var trim = TM("Trim", t.Trim);
            _townOverride = (model, name) =>
            {
                switch (name)
                {
                    case "Plaster": return plaster;
                    case "Stone":
                    case "CopingTop": return stone;
                    case "Coping": return coping;
                    case "RoofTile": return roof;
                    case "GateTrim": return trim;
                    case "Window": return ThemeWindow;
                    default: return null;
                }
            };

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = t.AmbientSky;
            RenderSettings.ambientEquatorColor = t.AmbientEquator;
            RenderSettings.ambientGroundColor = t.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = t.Fog;
            RenderSettings.fogStartDistance = t.FogStart;
            RenderSettings.fogEndDistance = t.FogEnd;
            RenderSettings.skybox = null;

            _sun = new GameObject("Moonlight").AddComponent<Light>(); // named like the Night Bazaar's: map events dim it
            _sun.type = LightType.Directional;
            _sun.color = t.SunColor;
            _sun.intensity = t.SunIntensity;
            _sun.shadows = LightShadows.Soft;
            _sun.shadowStrength = 0.75f;
            _sun.transform.rotation = Quaternion.Euler(t.SunEuler);
            _sun.lightmapBakeType = LightmapBakeType.Mixed;

            _env = new GameObject("Environment").transform;
            _props = new GameObject("Props").transform;
            _static = new GameObject("StaticGeometry").transform;
            _static.SetParent(_env, false);
            _static.gameObject.isStatic = true;
            return scene;
        }

        private static GameObject S(string name, Vector3 center, Vector3 size, Material mat, Quaternion? rot = null) =>
            Solid(name, center, size, mat, _static, rot);

        /// <summary>Visual-only static box (no collider).</summary>
        private static GameObject D(string name, Vector3 center, Vector3 size, Material mat, Quaternion? rot = null)
        {
            var go = Prim(PrimitiveType.Cube, name, _static, center, size, mat, false, rot);
            go.layer = ShiftLayers.Environment;
            go.isStatic = true;
            return go;
        }

        private static GameObject Pillar(string name, Vector3 basePos, float d, float h, Material mat, bool collide = true)
        {
            var go = Prim(PrimitiveType.Cylinder, name, _static, basePos + Vector3.up * h * 0.5f, new Vector3(d, h * 0.5f, d), mat, collide);
            go.layer = ShiftLayers.Environment;
            go.isStatic = true;
            return go;
        }

        private static void GroundAndWalls(Material ground)
        {
            float hx = _theme.HalfX, hz = _theme.HalfZ;
            S("Ground", new Vector3(0, -0.25f, 0), new Vector3(hx * 2f, 0.5f, hz * 2f), ground);
            var wall = TM("Wall", _theme.Plaster);
            const float h = 3.4f, t = 0.6f;
            SkinWall(Solid("Wall_S", new Vector3(0, h / 2, -hz), new Vector3(hx * 2f + t, h, t), wall, _env));
            SkinWall(Solid("Wall_W", new Vector3(-hx, h / 2, 0), new Vector3(t, h, hz * 2f), wall, _env));
            SkinWall(Solid("Wall_E", new Vector3(hx, h / 2, 0), new Vector3(t, h, hz * 2f), wall, _env));
            float len = hx - 2.5f, cx = (hx + 2.5f) * 0.5f;
            SkinWall(Solid("Wall_N_W", new Vector3(-cx, h / 2, hz), new Vector3(len + t, h, t), wall, _env));
            SkinWall(Solid("Wall_N_E", new Vector3(cx, h / 2, hz), new Vector3(len + t, h, t), wall, _env));
        }

        /// <summary>The Night Bazaar's escape gate and courtyard, moved to this map's north wall.</summary>
        private static void Gate()
        {
            BuildEscapeGate();
            var gate = GameObject.Find("EscapeGate").transform;
            var glow = _env.Find("EscapeGlow");
            if (glow != null) glow.SetParent(gate, true);
            gate.position += new Vector3(0f, 0f, _theme.HalfZ - 22f);
        }

        /// <summary>A solid building block with a roof cap and lit window strips on the given faces.</summary>
        private static void Building(string name, Vector3 c, Vector3 size, Material body, Material roof, params Vector3[] windowFaces)
        {
            S(name, new Vector3(c.x, size.y * 0.5f, c.z), size, body);
            S(name + "_Roof", new Vector3(c.x, size.y + 0.1f, c.z), new Vector3(size.x + 0.4f, 0.2f, size.z + 0.4f), roof);
            foreach (var f in windowFaces)
            {
                bool alongX = Mathf.Abs(f.z) > 0.5f;
                float len = alongX ? size.x : size.z;
                Vector3 face = new Vector3(c.x + f.x * (size.x * 0.5f + 0.03f), 0f, c.z + f.z * (size.z * 0.5f + 0.03f));
                int n = Mathf.Max(1, Mathf.FloorToInt(len / 3f));
                for (int i = 0; i < n; i++)
                {
                    float u = -len * 0.5f + len * (i + 0.5f) / n;
                    Vector3 p = face + (alongX ? new Vector3(u, 0, 0) : new Vector3(0, 0, u));
                    D(name + "_Win" + i, p + Vector3.up * 2.0f, alongX ? new Vector3(1.4f, 0.9f, 0.05f) : new Vector3(0.05f, 0.9f, 1.4f), ThemeWindow);
                }
            }
        }

        /// <summary>
        /// A roofed room against the outer walls (or free-standing) with a 1.2 m doorway and a working
        /// door. Walls are listed explicitly (start, end) so rooms can reuse the outer wall.
        /// </summary>
        private static void Room(string name, (Vector3 a, Vector3 b)[] walls, Vector3 doorJamb, bool doorAlongX, Rect roofXZ, Material wallMat, Material roofMat)
        {
            const float h = 3.2f, t = 0.3f;
            int i = 0;
            var pieces = new List<(Vector3 a, Vector3 b)>();
            foreach (var (a, b) in walls)
            {
                bool alongX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.z - a.z);
                // Cut the 1.2 m doorway out of the wall the door sits in.
                bool hasDoor = alongX == doorAlongX && (alongX ? Mathf.Abs(a.z - doorJamb.z) < 0.01f && doorJamb.x > Mathf.Min(a.x, b.x) && doorJamb.x < Mathf.Max(a.x, b.x)
                                                            : Mathf.Abs(a.x - doorJamb.x) < 0.01f && doorJamb.z > Mathf.Min(a.z, b.z) && doorJamb.z < Mathf.Max(a.z, b.z));
                if (!hasDoor) { pieces.Add((a, b)); continue; }
                Vector3 lo = alongX ? (a.x < b.x ? a : b) : (a.z < b.z ? a : b), hi = lo == a ? b : a;
                Vector3 gapEnd = doorJamb + (alongX ? new Vector3(1.2f, 0f, 0f) : new Vector3(0f, 0f, 1.2f));
                pieces.Add((lo, doorJamb));
                pieces.Add((gapEnd, hi));
            }
            foreach (var (a, b) in pieces)
            {
                Vector3 mid = (a + b) * 0.5f;
                bool alongX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.z - a.z);
                float len = alongX ? Mathf.Abs(b.x - a.x) : Mathf.Abs(b.z - a.z);
                if (len < 0.05f) continue;
                SkinWall(Solid($"{name}_Wall{i++}", new Vector3(mid.x, h / 2, mid.z), alongX ? new Vector3(len, h, t) : new Vector3(t, h, len), wallMat, _env));
            }
            Vector3 lintel = doorJamb + (doorAlongX ? new Vector3(0.6f, 0f, 0f) : new Vector3(0f, 0f, 0.6f));
            S(name + "_Lintel", new Vector3(lintel.x, 2.85f, lintel.z), doorAlongX ? new Vector3(1.2f, 0.7f, t) : new Vector3(t, 0.7f, 1.2f), TM("Stone", _theme.Stone, 0.15f));
            S(name + "_Roof", new Vector3(roofXZ.center.x, h + 0.1f, roofXZ.center.y), new Vector3(roofXZ.width, 0.2f, roofXZ.height), roofMat);

            var frame = new GameObject(name + "Door").transform;
            frame.SetParent(_env, false);
            frame.SetPositionAndRotation(doorJamb, Quaternion.Euler(0f, doorAlongX ? 0f : -90f, 0f));
            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(frame, false);
            var leaf = Solid("Leaf", Vector3.zero, new Vector3(1.15f, 2.3f, 0.1f), WoodDark, hinge);
            leaf.transform.localPosition = new Vector3(0.6f, 1.15f, 0f);
            leaf.transform.localRotation = Quaternion.identity;
            leaf.isStatic = false;
            var reach = new GameObject("InteractVolume");
            reach.transform.SetParent(frame, false);
            reach.transform.localPosition = new Vector3(0.6f, 1.1f, 0f);
            reach.layer = 2;
            var trigger = reach.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.2f, 2.2f, 1.6f);
            frame.gameObject.AddComponent<Door>().Configure(hinge, new Vector3(1.2f, 2.3f, 0.1f));
            leaf.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            EnsureDoorLink(frame);

            var lamp = new GameObject(name + "_Lamp").AddComponent<Light>();
            lamp.transform.SetParent(_env, false);
            lamp.transform.position = new Vector3(roofXZ.center.x, 2.7f, roofXZ.center.y);
            lamp.type = LightType.Point;
            lamp.color = _theme.LampColor;
            lamp.range = 7f;
            lamp.intensity = 1.6f;
            lamp.shadows = LightShadows.None;
        }

        /// <summary>
        /// A 1.2 m doorway is narrower than the NavMesh agent's clearance (2 × 0.5 m radius), so the bake
        /// leaves rooms cut off. A link through each doorway lets bots path in and out; a closed door
        /// still blocks them physically, and they press USE when stuck, which opens it.
        /// </summary>
        public static void EnsureDoorLink(Transform doorFrame)
        {
            if (doorFrame.Find("NavLink") != null) return;
            var go = new GameObject("NavLink");
            go.transform.SetParent(doorFrame, false);
            var link = go.AddComponent<NavMeshLink>();
            link.startPoint = new Vector3(0.6f, 0f, -1.1f);
            link.endPoint = new Vector3(0.6f, 0f, 1.1f);
            link.width = 0.8f;
            link.bidirectional = true;
        }

        /// <summary>Adds the doorway links to the Night Bazaar without rebuilding it (its storage room was unreachable for bots).</summary>
        [MenuItem("SHIFT/Add Door Links To Night Bazaar")]
        public static void AddDoorLinksToNightBazaar()
        {
            var scene = EditorSceneManager.OpenScene(NightBazaarScene, OpenSceneMode.Single);
            int n = 0;
            foreach (var d in Object.FindObjectsByType<Door>(FindObjectsInactive.Include)) { EnsureDoorLink(d.transform); n++; }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[SHIFT] Night Bazaar: links through {n} doorway(s).");
        }

        /// <summary>A solid raised platform with railings and a ramp leaving one edge.</summary>
        private static void Platform(string name, Rect xz, float height, Vector3 rampDir, float rampRun, float rampOffset, Material mat, Material rampMat)
        {
            Vector3 c = new Vector3(xz.center.x, 0f, xz.center.y);
            S(name, c + Vector3.up * height * 0.5f, new Vector3(xz.width, height, xz.height), mat);
            Platforms.Add((c, new Vector2(xz.width, xz.height), height));
            // Ramp from the edge midpoint (+ offset along the edge) down and away.
            Vector3 along = new Vector3(rampDir.z, 0f, -rampDir.x);
            float halfDepth = Mathf.Abs(rampDir.x) > 0.5f ? xz.width * 0.5f : xz.height * 0.5f;
            Vector3 edge = c + rampDir * halfDepth + along * rampOffset;
            float len = Mathf.Sqrt(height * height + rampRun * rampRun);
            float angle = Mathf.Atan2(height, rampRun) * Mathf.Rad2Deg;
            var rot = Quaternion.LookRotation(rampDir) * Quaternion.Euler(angle, 0f, 0f);
            S(name + "_Ramp", edge + rampDir * rampRun * 0.5f + Vector3.up * (height / 2f - 0.12f), new Vector3(2.4f, 0.25f, len + 0.2f), rampMat, rot);
            // Railings on all four edges, with a gap where the ramp lands.
            var rail = TM("Rail", _theme.Coping);
            float y = height + 0.45f;
            foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                Vector3 ed = new Vector3(dir.z, 0f, -dir.x);
                float hd = Mathf.Abs(dir.x) > 0.5f ? xz.width * 0.5f : xz.height * 0.5f;
                float span = Mathf.Abs(dir.x) > 0.5f ? xz.height : xz.width;
                Vector3 mid = c + dir * (hd - 0.05f);
                bool isRampEdge = Vector3.Dot(dir, rampDir) > 0.9f;
                if (!isRampEdge)
                {
                    S($"{name}_Rail_{dir}", mid + Vector3.up * y, Mathf.Abs(dir.x) > 0.5f ? new Vector3(0.1f, 0.9f, span) : new Vector3(span, 0.9f, 0.1f), rail);
                    continue;
                }
                // Two pieces either side of the 2.6 m ramp gap.
                float g0 = rampOffset - 1.3f, g1 = rampOffset + 1.3f, a = -span * 0.5f, b = span * 0.5f;
                if (g0 - a > 0.2f) RailPiece($"{name}_RailA", mid, ed, a, g0, y, dir, rail);
                if (b - g1 > 0.2f) RailPiece($"{name}_RailB", mid, ed, g1, b, y, dir, rail);
            }
        }

        private static void RailPiece(string name, Vector3 mid, Vector3 along, float from, float to, float y, Vector3 dir, Material rail)
        {
            Vector3 p = mid + along * ((from + to) * 0.5f) + Vector3.up * y;
            float len = to - from;
            S(name, p, Mathf.Abs(dir.x) > 0.5f ? new Vector3(0.1f, 0.9f, len) : new Vector3(len, 0.9f, 0.1f), rail);
        }

        /// <summary>The Night Bazaar's market stall (Blender model), as a movable unit.</summary>
        private static Transform StallUnit(string name, Vector3 pos, float yaw, Color canopy, string goods, byte propId, Vector3 propOffset)
        {
            var unit = NewUnit(name, pos);
            var parts = new List<GameObject>();
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var counter = Solid("Counter", pos + rot * new Vector3(0, 0.5f, 0), Vector3.zero, Wood, unit, rot);
            counter.transform.localScale = new Vector3(3f, 1f, 1.2f);
            counter.isStatic = false;
            parts.Add(counter);
            foreach (var dz in new[] { -0.75f, 0.75f })
            foreach (var dx in new[] { -1.4f, 1.4f })
                parts.Add(Solid("Post", pos + rot * new Vector3(dx, 1.22f, dz), new Vector3(0.12f, 2.44f, 0.12f), WoodDark, unit));
            var canopyMat = TM("Canopy_" + ColorUtility.ToHtmlStringRGB(canopy), canopy, 0.1f);
            var awning = Solid("Canopy", pos + rot * new Vector3(0, 2.7f, 0), Vector3.zero, canopyMat, unit, rot * Quaternion.Euler(-12f, 0f, 0f));
            awning.transform.localScale = new Vector3(3.4f, 0.08f, 2.2f);
            parts.Add(awning);
            int placed = PlaceModel(MarketModelPath, "Stall", unit, pos, rot, m => StallMat(m, canopyMat, goods));
            if (placed > 0) foreach (var p in parts) ColliderOnly(p);
            foreach (var t in unit.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = false;
            Place(propId, pos + rot * propOffset, yaw + 25f, unit);
            return unit;
        }

        /// <summary>A hand cart: box body on two wheels with a small canopy. One collider box.</summary>
        private static Transform CartUnit(string name, Vector3 pos, float yaw, Color body, Color canopy, byte propId, Vector3 propOffset)
        {
            var unit = NewUnit(name, pos);
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var bodyMat = TM("Cart_" + ColorUtility.ToHtmlStringRGB(body), body, 0.3f);
            var canopyMat = TM("Canopy_" + ColorUtility.ToHtmlStringRGB(canopy), canopy, 0.1f);
            var col = new GameObject("Collider");
            col.transform.SetParent(unit, false);
            col.transform.SetPositionAndRotation(pos + Vector3.up * 0.6f, rot);
            col.layer = ShiftLayers.Environment;
            var box = col.AddComponent<BoxCollider>();
            box.size = new Vector3(1.8f, 1.2f, 1.1f);
            Prim(PrimitiveType.Cube, "Body", unit, Vector3.zero, Vector3.one, bodyMat).transform.SetPositionAndRotation(pos + rot * new Vector3(0, 0.75f, 0), rot);
            unit.Find("Body").localScale = new Vector3(1.7f, 0.7f, 1.0f);
            foreach (float side in new[] { -0.55f, 0.55f })
            {
                var w = Prim(PrimitiveType.Cylinder, "Wheel", unit, Vector3.zero, new Vector3(0.7f, 0.05f, 0.7f), WoodDark);
                w.transform.SetPositionAndRotation(pos + rot * new Vector3(0.35f, 0.35f, side), rot * Quaternion.Euler(90f, 0f, 0f));
            }
            foreach (float dx in new[] { -0.75f, 0.75f })
            {
                var post = Prim(PrimitiveType.Cube, "Post", unit, Vector3.zero, new Vector3(0.06f, 1.1f, 0.06f), WoodDark);
                post.transform.SetPositionAndRotation(pos + rot * new Vector3(dx, 1.65f, 0f), rot);
            }
            var top = Prim(PrimitiveType.Cube, "Canopy", unit, Vector3.zero, new Vector3(2.0f, 0.08f, 1.3f), canopyMat);
            top.transform.SetPositionAndRotation(pos + rot * new Vector3(0, 2.22f, 0), rot);
            var goods = Prim(PrimitiveType.Cube, "Goods", unit, Vector3.zero, new Vector3(1.4f, 0.18f, 0.7f), canopyMat);
            goods.transform.SetPositionAndRotation(pos + rot * new Vector3(0, 1.18f, 0), rot);
            Place(propId, pos + rot * propOffset, yaw + 40f, unit);
            return unit;
        }

        /// <summary>A tall box (kiosk, notice board, luggage stack). One collider box.</summary>
        private static Transform BlockUnit(string name, Vector3 pos, float yaw, Vector3 size, Color body, Color sign, byte propId, Vector3 propOffset)
        {
            var unit = NewUnit(name, pos);
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var bodyMat = TM("Block_" + ColorUtility.ToHtmlStringRGB(body), body, 0.3f);
            var signMat = TM("Sign_" + ColorUtility.ToHtmlStringRGB(sign), sign, 0.2f, true, 1.2f);
            var b = Solid("Body", pos + Vector3.up * size.y * 0.5f, Vector3.zero, bodyMat, unit, rot);
            b.transform.localScale = size;
            b.isStatic = false;
            var s = Prim(PrimitiveType.Cube, "Sign", unit, Vector3.zero, new Vector3(size.x * 0.8f, size.y * 0.35f, 0.04f), signMat);
            s.transform.SetPositionAndRotation(pos + rot * new Vector3(0f, size.y * 0.62f, size.z * 0.5f + 0.03f), rot);
            var s2 = Prim(PrimitiveType.Cube, "SignBack", unit, Vector3.zero, new Vector3(size.x * 0.8f, size.y * 0.35f, 0.04f), signMat);
            s2.transform.SetPositionAndRotation(pos + rot * new Vector3(0f, size.y * 0.62f, -size.z * 0.5f - 0.03f), rot);
            Place(propId, pos + rot * propOffset, yaw + 15f, unit);
            return unit;
        }

        private static Transform NewUnit(string name, Vector3 pos)
        {
            var unit = new GameObject(name).transform;
            unit.SetParent(_env, false);
            unit.position = pos;
            unit.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true; // slides during map events
            Units.Add(unit);
            return unit;
        }

        private static void Tree(string name, Vector3 pos, Color leaf, float height = 3.4f)
        {
            Pillar(name + "_Trunk", pos, 0.35f, height, WoodDark);
            var crown = Prim(PrimitiveType.Sphere, name + "_Crown", _static, pos + Vector3.up * (height + 0.3f), new Vector3(2.6f, 1.8f, 2.6f), TM("Leaf_" + ColorUtility.ToHtmlStringRGB(leaf), leaf, 0.1f));
            crown.isStatic = true;
        }

        private static void Lamp(Vector3 p)
        {
            var parent = GameObject.Find("Lanterns")?.transform;
            if (parent == null) { parent = new GameObject("Lanterns").transform; parent.SetParent(_env, false); }
            var pole = Solid("Pole", p + new Vector3(0, 1.6f, 0), new Vector3(0.12f, 3.2f, 0.12f), WoodDark, parent);
            if (PlaceModel(MarketModelPath, "LampPost", parent, p, Quaternion.identity,
                    m => m == "Iron" ? Mat("Iron", new Color(0.16f, 0.14f, 0.2f), 0.45f) : PropMat(m)) > 0)
                ColliderOnly(pole);
            else
                Prim(PrimitiveType.Sphere, "Lamp", parent, p + new Vector3(0, 3.25f, 0), Vector3.one * 0.45f, Glow).isStatic = true;
        }

        private static void MapLight(Vector3 p, float range = 9f, float intensity = 2.2f, Color? color = null)
        {
            var l = new GameObject("StreetLight").AddComponent<Light>();
            l.transform.SetParent(_env, false);
            l.type = LightType.Point;
            l.color = color ?? _theme.LampColor;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.transform.position = p;
            MapLights.Add(l);
        }

        private static void Shrine(string name, Vector3 pos)
        {
            var stone = Mat("ShrineStone", new Color(0.5f, 0.45f, 0.55f));
            var glass = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_ShrineGlass.mat");
            var root = new GameObject(name).transform;
            root.SetParent(_env, false);
            root.position = pos;
            Solid("Plinth", pos + new Vector3(0, 0.45f, 0), new Vector3(0.7f, 0.9f, 0.7f), stone, root);
            var bowl = Prim(PrimitiveType.Sphere, "Flame", root, new Vector3(0, 1.1f, 0), Vector3.one * 0.45f, glass);
            var light = new GameObject("Glow").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = new Vector3(0, 1.4f, 0);
            light.type = LightType.Point;
            light.range = 5f;
            light.intensity = 2.5f;
            light.color = new Color(1f, 0.7f, 0.25f);
            light.shadows = LightShadows.None;
            root.gameObject.AddComponent<HoldStation>().Configure("Lantern shrine", 3f, bowl.GetComponent<Renderer>(), light);
        }

        private static void P(byte id, float x, float z, float yaw = 0f, float y = 0f) => Place(id, new Vector3(x, y, z), yaw);

        /// <summary>Map events, mesh merging, the player rig, NavMesh and lighting bakes, then save and thumbnail.</summary>
        private static void FinishMap(UnityEngine.SceneManagement.Scene scene, Vector3 spawnPos, Vector3[] zoneCenters, Color background)
        {
            string key = _theme.Key;
            foreach (var u in Units) foreach (var tr in u.GetComponentsInChildren<Transform>(true)) tr.gameObject.isStatic = false;
            // Map events: dimmable lights, the sun, movable cover, doors, shrines, restricted zones.
            var zone = Prim(PrimitiveType.Cylinder, "RestrictedZoneVisual", _env, Vector3.zero, new Vector3(9f, 0.01f, 9f),
                Mat("RestrictedZone", new Color(1f, 0.2f, 0.3f), 0.1f, true, 1.2f));
            var zoneLight = new GameObject("RestrictedZoneLight").AddComponent<Light>();
            zoneLight.type = LightType.Point;
            zoneLight.color = new Color(1f, 0.25f, 0.3f);
            zoneLight.range = 8f;
            zoneLight.intensity = 2.5f;
            zoneLight.shadows = LightShadows.None;
            zone.SetActive(false);
            zoneLight.enabled = false;
            var director = new GameObject("MapEvents").AddComponent<MapEventDirector>();
            director.Configure(MapLights.ToArray(), _sun, Units.ToArray(),
                Object.FindObjectsByType<Door>(FindObjectsInactive.Include), SortedShrines(), zoneCenters, zone.transform, zoneLight);
            var so = new SerializedObject(director);
            so.FindProperty("stallShift").vector3Value = _theme.UnitShift;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Merge rendering: one mesh per material per group (mobile draw calls).
            int i = 0;
            foreach (var u in Units)
            {
                var props = new List<Transform>();
                foreach (var p in u.GetComponentsInChildren<DisguiseProp>(true)) props.Add(p.transform);
                MeshMerge.Merge(u.gameObject, $"{key}_Unit_{i++}", ShadowCastingMode.On, props.ToArray());
                foreach (var r in u.GetComponentsInChildren<MeshRenderer>())
                    if (r.name.StartsWith("Merged_") && (r.name.Contains("Orange") || r.name.Contains("Apple") || r.name.Contains("CanopyStripe") || r.name.Contains("Sign")))
                        r.shadowCastingMode = ShadowCastingMode.Off;
            }
            var lanterns = GameObject.Find("Lanterns");
            if (lanterns != null)
            {
                lanterns.isStatic = true;
                MeshMerge.Merge(lanterns, key + "_Lanterns", ShadowCastingMode.Off);
            }
            if (_wallsVisual != null) MeshMerge.Merge(_wallsVisual.gameObject, key + "_Walls", ShadowCastingMode.On);
            if (_terraceVisual != null) MeshMerge.Merge(_terraceVisual.gameObject, key + "_Terrace", ShadowCastingMode.On);
            int si = 0;
            foreach (var sv in ShopVisuals)
            {
                MeshMerge.Merge(sv.gameObject, $"{key}_Shops_{si++}", ShadowCastingMode.On);
                foreach (var r in sv.GetComponentsInChildren<MeshRenderer>())
                    if (r.name.Contains("WindowGlow") || r.name.Contains("Window") || r.name.Contains("M_Door")) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            var gate = GameObject.Find("EscapeGate");
            if (gate != null)
            {
                var bars = gate.transform.Find("GateBars (closed)");
                gate.isStatic = true;
                MeshMerge.Merge(gate, key + "_EscapeGate", ShadowCastingMode.On, bars, gate.transform.Find("Beacon"), gate.transform.Find("EscapeZone"));
            }
            MeshMerge.Merge(_static.gameObject, key + "_Static", ShadowCastingMode.On);
            foreach (var r in _static.GetComponentsInChildren<MeshRenderer>())
                if (r.sharedMaterial != null && (r.sharedMaterial.name.Contains("Window") || r.sharedMaterial.name.Contains("Water") || r.sharedMaterial.name.Contains("Line")))
                    r.shadowCastingMode = ShadowCastingMode.Off;

            var spawn = new GameObject("SpawnPoint").transform;
            spawn.SetPositionAndRotation(spawnPos, Quaternion.identity);
            CreatePlayerRig(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), spawn);
            var cam = Object.FindAnyObjectByType<Camera>();
            if (cam != null) cam.backgroundColor = background;
            CreateEventSystem();
            new GameObject("Ambience").AddComponent<Shift.Audio.AmbienceAudio>();

            string dir = $"{Root}/Scenes/{key}";
            System.IO.Directory.CreateDirectory(dir);
            BakeNavMesh($"{dir}/{key}_NavMesh.asset");
            string path = MapScenePath(key);
            EditorSceneManager.SaveScene(scene, path);
            BakeLighting($"{dir}/{key}Lighting.lighting", 512, 6f, BuildMapLightProbes);
            EditorSceneManager.SaveScene(scene, path);
            _townOverride = null;
            Debug.Log($"[SHIFT] {key} built: {_propCount} props, {Units.Count} movable units, {MapLights.Count} map lights.");
            RenderThumbnail(path, key, Mathf.Max(_theme.HalfX, _theme.HalfZ));
        }

        private static void BuildMapLightProbes()
        {
            Physics.SyncTransforms();
            float hx = _theme.HalfX, hz = _theme.HalfZ;
            var positions = new List<Vector3>();
            int mask = 1 << ShiftLayers.Environment;
            for (float x = -hx + 1f; x <= hx - 0.99f; x += 3f)
            for (float z = -hz + 1f; z <= hz + 5.01f; z += 3f)
            {
                if (z > hz && Mathf.Abs(x) > 3f) continue;
                foreach (float y in new[] { 0.6f, 2.2f, 4.2f })
                {
                    var p = new Vector3(x, y, z);
                    if (!Physics.CheckSphere(p, 0.2f, mask, QueryTriggerInteraction.Ignore)) positions.Add(p);
                }
            }
            foreach (var (c, size, top) in Platforms)
                for (float x = -size.x * 0.5f + 0.8f; x <= size.x * 0.5f - 0.79f; x += 2.5f)
                for (float z = -size.y * 0.5f + 0.8f; z <= size.y * 0.5f - 0.79f; z += 2.5f)
                {
                    var p = c + new Vector3(x, top + 0.7f, z);
                    if (!Physics.CheckSphere(p, 0.2f, mask, QueryTriggerInteraction.Ignore)) positions.Add(p);
                }
            var go = new GameObject("LightProbes");
            go.AddComponent<LightProbeGroup>().probePositions = positions.ToArray();
        }

        /// <summary>A 3/4 overview of a map for the menu's map picker (Resources/MapThumbs).</summary>
        public static void RenderThumbnail(string scenePath, string key, float half)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var go = new GameObject("ThumbCam");
            var cam = go.AddComponent<Camera>();
            var main = Object.FindAnyObjectByType<Shift.Movement.ThirdPersonCamera>();
            var bg = main != null ? main.GetComponent<Camera>().backgroundColor : new Color(0.06f, 0.05f, 0.15f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
            cam.fieldOfView = 42f;
            cam.farClipPlane = 200f;
            go.transform.position = new Vector3(0f, half * 1.75f, -half * 1.9f);
            go.transform.LookAt(new Vector3(0f, 0f, 1.5f));
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            const int w = 640, h = 360;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            // The first render after opening a scene in batch mode comes out with flat, tinted
            // materials (assets still loading), so render a warm-up frame and keep the second.
            cam.Render();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            RenderSettings.fog = fog;
            string dir = $"{Root}/Resources/MapThumbs";
            System.IO.Directory.CreateDirectory(dir);
            string path = $"{dir}/{key}.png";
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 512;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
        }

        private static Rect R(float x0, float x1, float z0, float z1) => Rect.MinMaxRect(x0, z0, x1, z1);

        // ---------------- Temple Courtyard ----------------

        private static void BuildTempleCourtyard(GameObject player)
        {
            var scene = BeginMap(new MapTheme
            {
                Key = "TempleCourtyard",
                AmbientSky = new Color(0.55f, 0.42f, 0.52f), AmbientEquator = new Color(0.44f, 0.31f, 0.32f), AmbientGround = new Color(0.16f, 0.11f, 0.1f),
                Fog = new Color(0.34f, 0.21f, 0.26f), Background = new Color(0.3f, 0.18f, 0.24f),
                SunColor = new Color(1f, 0.72f, 0.5f), SunIntensity = 0.85f, SunEuler = new Vector3(26f, 125f, 0f),
                Ground = new Color(0.6f, 0.48f, 0.37f), Plaster = new Color(0.8f, 0.6f, 0.42f), Stone = new Color(0.66f, 0.55f, 0.43f),
                Coping = new Color(0.48f, 0.34f, 0.27f), Roof = new Color(0.62f, 0.26f, 0.16f), Trim = new Color(0.85f, 0.45f, 0.15f),
                LampColor = new Color(1f, 0.64f, 0.28f),
            });
            var ground = TM("Ground", _theme.Ground, 0.15f);
            var granite = TM("Path", new Color(0.46f, 0.41f, 0.38f), 0.25f);
            var pillar = TM("Pillar", new Color(0.82f, 0.7f, 0.55f), 0.2f);
            var stone = TM("Stone", _theme.Stone, 0.15f);
            var roof = TM("RoofTile", _theme.Roof, 0.25f);
            var water = TM("Water", new Color(0.16f, 0.48f, 0.56f), 0.85f, true, 0.35f);
            GroundAndWalls(ground);
            D("Path", new Vector3(0, 0.005f, 0), new Vector3(5f, 0.01f, 44f), granite);
            Gate();

            // Mandapa: a pillared hall with a flat roof; the aisle runs through it to the gate.
            foreach (float x in new[] { -5f, -1.7f, 1.7f, 5f })
            foreach (float z in new[] { -2f, 2f, 6f })
                Pillar($"Hall_Pillar_{x:0.0}_{z:0}", new Vector3(x, 0f, z), 0.7f, 3.6f, pillar);
            S("Hall_Roof", new Vector3(0f, 3.75f, 2f), new Vector3(12.6f, 0.3f, 10.6f), roof);
            D("Hall_Tier", new Vector3(0f, 4.2f, 2f), new Vector3(8f, 0.6f, 6.6f), stone);
            D("Hall_Tier2", new Vector3(0f, 4.75f, 2f), new Vector3(4.4f, 0.5f, 3.6f), TM("Trim", _theme.Trim));
            Prim(PrimitiveType.Sphere, "Hall_Finial", _static, new Vector3(0f, 5.25f, 2f), new Vector3(0.6f, 0.8f, 0.6f), Mat("Gold", new Color(1f, 0.78f, 0.32f), 0.7f)).isStatic = true;

            // Cloisters along the east and west walls: pillars and a roof to walk under.
            foreach (int side in new[] { -1, 1 })
            {
                for (float z = -6f; z <= 12.01f; z += 3.6f)
                    Pillar($"Cloister_{side}_{z:0}", new Vector3(side * 17.5f, 0f, z), 0.55f, 3.1f, pillar);
                S($"Cloister_Roof_{side}", new Vector3(side * 19.55f, 3.25f, 3f), new Vector3(4.3f, 0.3f, 21f), roof);
            }

            // Stepped water tank (north-east): a stone rim to hide against.
            S("Tank_Rim", new Vector3(11f, 0.25f, 12f), new Vector3(7f, 0.5f, 7f), stone);
            D("Tank_Step", new Vector3(11f, 0.505f, 12f), new Vector3(5.8f, 0.02f, 5.8f), TM("Coping", _theme.Coping, 0.2f));
            D("Tank_Water", new Vector3(11f, 0.52f, 12f), new Vector3(4.8f, 0.02f, 4.8f), water);

            // Lamp store (south-east room against the outer walls), door on its north wall.
            Room("LampStore", new[] { (new Vector3(13f, 0f, -14f), new Vector3(21.7f, 0f, -14f)), (new Vector3(13f, 0f, -21.7f), new Vector3(13f, 0f, -14f)) },
                new Vector3(14.4f, 0f, -14f), true, R(12.85f, 21.7f, -21.7f, -13.85f), TM("Wall", _theme.Plaster), roof);
            // The gopuram terrace: the Night Bazaar's rooftop terrace in temple stone, ramp from the north.
            BuildRooftop();
            Platforms.Add((new Vector3(-17.35f, 0f, -17.85f), new Vector2(8.7f, 7.7f), 2.4f));

            // Flower carts and stalls that slide along the processional path.
            StallUnit("FlowerStall_W1", new Vector3(-3.9f, 0f, -9f), 90f, new Color(0.98f, 0.62f, 0.15f), "Orange", 7, new Vector3(1.9f, 0f, 1.2f));
            StallUnit("FlowerStall_E1", new Vector3(3.9f, 0f, -6f), -90f, new Color(0.9f, 0.25f, 0.35f), "Apple", 10, new Vector3(1.9f, 0f, -1.3f));
            StallUnit("FlowerStall_W2", new Vector3(-3.9f, 0f, 11f), 90f, new Color(0.95f, 0.85f, 0.3f), "Orange", 6, new Vector3(-1.9f, 0f, 1.3f));
            StallUnit("FlowerStall_E2", new Vector3(3.9f, 0f, 14f), -90f, new Color(0.85f, 0.35f, 0.75f), "Apple", 8, new Vector3(1.9f, 0f, 1.3f));
            CartUnit("Cart_1", new Vector3(-10f, 0f, -2f), 0f, new Color(0.55f, 0.32f, 0.2f), new Color(0.98f, 0.55f, 0.1f), 1, new Vector3(1.4f, 0f, 0f));
            CartUnit("Cart_2", new Vector3(10f, 0f, -2f), 180f, new Color(0.5f, 0.3f, 0.18f), new Color(0.95f, 0.85f, 0.35f), 9, new Vector3(1.4f, 0f, 0f));
            CartUnit("Cart_3", new Vector3(-9f, 0f, 16f), 90f, new Color(0.55f, 0.32f, 0.2f), new Color(0.85f, 0.25f, 0.3f), 2, new Vector3(1.6f, 0f, 0.2f));
            CartUnit("Cart_4", new Vector3(6.5f, 0f, 18f), 0f, new Color(0.5f, 0.3f, 0.18f), new Color(0.9f, 0.5f, 0.85f), 3, new Vector3(-1.6f, 0f, 0f));

            Tree("Neem_1", new Vector3(-10f, 0f, 8f), new Color(0.32f, 0.5f, 0.25f));
            Tree("Neem_2", new Vector3(-9f, 0f, -9f), new Color(0.3f, 0.52f, 0.28f));
            Tree("Neem_3", new Vector3(8f, 0f, -11f), new Color(0.34f, 0.5f, 0.24f));
            Tree("Neem_4", new Vector3(-4f, 0f, 18.5f), new Color(0.3f, 0.48f, 0.26f));
            foreach (int side in new[] { -1, 1 })
            foreach (float z in new[] { -12f, -3.7f, 18f })
                Lamp(new Vector3(side * 2.9f, 0f, z));
            MapLight(new Vector3(0f, 3.2f, -12f));
            MapLight(new Vector3(0f, 3.1f, 2f));
            MapLight(new Vector3(0f, 3.2f, 13f));
            MapLight(new Vector3(-19.5f, 2.8f, 3f), 8f, 1.8f);
            MapLight(new Vector3(19.5f, 2.8f, 3f), 8f, 1.8f);
            MapLight(new Vector3(11f, 2.6f, 12f), 8f, 1.8f);

            Shrine("Shrine_Hall", new Vector3(3.35f, 0f, 4f));
            Shrine("Shrine_Store", new Vector3(19.5f, 0f, -19.5f));
            Shrine("Shrine_Terrace", new Vector3(-19.5f, 2.4f, -19.5f));

            // Props: hall bays, cloisters, tank edge, store, terrace, corners.
            P(10, -3.35f, 0f, 20f); P(8, 3.35f, 0f); P(6, -3.35f, 4f); P(5, -6.3f, 2f, 90f); P(4, 6.4f, 0.4f, -90f); P(7, -0.6f, 7.6f);
            P(1, -19.6f, -4f); P(8, -19.8f, -0.4f); P(10, -19.6f, 3.2f); P(6, -19.4f, 7f); P(9, -19.6f, 10.8f, 15f);
            P(3, 19.6f, -4f, 10f); P(6, 19.4f, 0f); P(8, 19.8f, 3.6f); P(1, 19.6f, 7.2f); P(10, 19.6f, 10.8f);
            P(9, 6.8f, 9.6f, 30f); P(2, 15f, 15.9f); P(6, 15.2f, 8.2f); P(1, 7f, 15.5f);
            P(9, 15f, -20.6f); P(9, 16.1f, -20.5f, 12f); P(8, 20.6f, -15.4f); P(10, 17.5f, -15f); P(5, 18.5f, -17.4f, 90f);
            P(1, -20f, -16f, 0f, 2.4f); P(8, -16f, -20f, 0f, 2.4f); P(6, -14f, -20f, 0f, 2.4f);
            P(3, -20.5f, 18f, 20f); P(2, -16f, 20.6f); P(9, 20.5f, 20.5f); P(6, 14f, 20.6f);
            P(7, -11f, -19.5f); P(4, 10.5f, -6.2f, 200f); P(2, -12.5f, 4f); P(10, 12.4f, 5.6f);

            FinishMap(scene, new Vector3(0f, 0f, -15f),
                new[] { new Vector3(0f, 0f, 2f), new Vector3(-19.5f, 0f, 3f), new Vector3(11f, 0f, 12f), new Vector3(-17.4f, 2.4f, -17.9f) },
                _theme.Background);
        }

        // ---------------- Railway Station ----------------

        private static void BuildRailwayStation(GameObject player)
        {
            var scene = BeginMap(new MapTheme
            {
                Key = "RailwayStation",
                AmbientSky = new Color(0.3f, 0.36f, 0.52f), AmbientEquator = new Color(0.2f, 0.24f, 0.33f), AmbientGround = new Color(0.06f, 0.07f, 0.1f),
                Fog = new Color(0.07f, 0.1f, 0.17f), Background = new Color(0.05f, 0.08f, 0.15f), FogStart = 20f, FogEnd = 68f,
                SunColor = new Color(0.6f, 0.75f, 1f), SunIntensity = 0.7f, SunEuler = new Vector3(50f, 30f, 0f),
                Ground = new Color(0.38f, 0.38f, 0.42f), Plaster = new Color(0.62f, 0.34f, 0.28f), Stone = new Color(0.52f, 0.5f, 0.52f),
                Coping = new Color(0.3f, 0.3f, 0.34f), Roof = new Color(0.32f, 0.36f, 0.44f), Trim = new Color(0.86f, 0.74f, 0.3f),
                LampColor = new Color(1f, 0.8f, 0.5f), UnitShift = new Vector3(1.2f, 0f, 0f),
            });
            var ground = TM("Ground", _theme.Ground, 0.2f);
            var ballast = TM("Ballast", new Color(0.26f, 0.23f, 0.23f), 0.05f);
            var rail = TM("RailSteel", new Color(0.55f, 0.55f, 0.6f), 0.7f);
            var sleeper = TM("Sleeper", new Color(0.3f, 0.22f, 0.16f), 0.1f);
            var edge = TM("EdgeLine", new Color(0.95f, 0.82f, 0.2f), 0.2f, true, 0.4f);
            var train = TM("Train", new Color(0.18f, 0.34f, 0.56f), 0.45f);
            var trainStripe = TM("TrainStripe", new Color(0.92f, 0.78f, 0.3f), 0.3f);
            var trainRoof = TM("TrainRoof", new Color(0.62f, 0.64f, 0.68f), 0.5f);
            var steel = TM("Steel", new Color(0.36f, 0.4f, 0.46f), 0.5f);
            var roof = TM("RoofTile", _theme.Roof, 0.25f);
            GroundAndWalls(ground);
            Gate();

            // The line: ballast, sleepers and rails across the station (z -8..0).
            D("Ballast", new Vector3(0f, 0.006f, -4f), new Vector3(43.4f, 0.012f, 7.6f), ballast);
            for (float x = -21f; x <= 21.01f; x += 1.2f) D("Sleeper", new Vector3(x, 0.02f, -4f), new Vector3(0.24f, 0.03f, 2.4f), sleeper);
            D("Rail_A", new Vector3(0f, 0.06f, -4.72f), new Vector3(43.4f, 0.08f, 0.08f), rail);
            D("Rail_B", new Vector3(0f, 0.06f, -3.28f), new Vector3(43.4f, 0.08f, 0.08f), rail);
            D("Edge_S", new Vector3(0f, 0.012f, -8.1f), new Vector3(43.4f, 0.01f, 0.3f), edge);
            D("Edge_N", new Vector3(0f, 0.012f, 0.1f), new Vector3(43.4f, 0.01f, 0.3f), edge);

            // A parked train of two carriages, with a 3 m gap between them to slip through.
            foreach (var (name, x0, x1) in new[] { ("Carriage_A", -19f, -7f), ("Carriage_B", -4f, 8f) })
            {
                float cx = (x0 + x1) * 0.5f, len = x1 - x0;
                S(name, new Vector3(cx, 1.5f, -4f), new Vector3(len, 3f, 2.8f), train);
                D(name + "_Roof", new Vector3(cx, 3.12f, -4f), new Vector3(len - 0.2f, 0.25f, 2.4f), trainRoof);
                foreach (float side in new[] { -1.42f, 1.42f })
                {
                    D(name + "_Stripe", new Vector3(cx, 0.9f, -4f + side), new Vector3(len - 0.1f, 0.18f, 0.03f), trainStripe);
                    for (float x = x0 + 1.2f; x < x1 - 0.8f; x += 1.7f)
                        D(name + "_Window", new Vector3(x + 0.6f, 1.95f, -4f + side * 1.005f), new Vector3(1.1f, 0.7f, 0.03f), ThemeWindow);
                }
            }

            // Ticket office (south-west room against the outer walls), door on its east wall.
            Room("TicketOffice", new[] { (new Vector3(-21.7f, 0f, -12f), new Vector3(-13f, 0f, -12f)), (new Vector3(-13f, 0f, -21.7f), new Vector3(-13f, 0f, -12f)) },
                new Vector3(-13f, 0f, -16.6f), false, R(-21.7f, -12.85f, -21.7f, -11.85f), TM("Wall", _theme.Plaster), roof);

            // Waiting shelter on the north platform: steel columns and a roof.
            foreach (float x in new[] { -12f, -6f, 0f, 6f })
                Pillar("Shelter_Col", new Vector3(x, 0f, 8.6f), 0.25f, 3.1f, steel);
            S("Shelter_Roof", new Vector3(-3f, 3.2f, 7.2f), new Vector3(20f, 0.2f, 5.2f), roof);

            // Station shops by the gate, facing the platform.
            foreach (float x in new[] { -11f, 11f })
                Building($"Shop_{x:0}", new Vector3(x, 0f, 15.2f), new Vector3(6f, 3.4f, 8.4f), TM("Wall", _theme.Plaster), roof, Vector3.back);

            // Footbridge over the line (east): deck at 3.2 m, ramps down both ends.
            const float deck = 3.2f;
            S("Bridge_Deck", new Vector3(18.2f, deck - 0.1f, -4f), new Vector3(3.6f, 0.2f, 14f), steel);
            Platforms.Add((new Vector3(18.2f, 0f, -4f), new Vector2(3.6f, 14f), deck));
            foreach (float z in new[] { -9f, -4f, 1f }) Pillar("Bridge_Pier", new Vector3(18.2f, 0f, z), 0.4f, deck - 0.2f, steel);
            foreach (var (dz, sign) in new[] { (-11f, -1f), (3f, 1f) })
            {
                const float run = 6.8f;
                float len = Mathf.Sqrt(deck * deck + run * run), angle = Mathf.Atan2(deck, run) * Mathf.Rad2Deg;
                var dir = new Vector3(0f, 0f, sign);
                S("Bridge_Ramp", new Vector3(18.2f, deck / 2f - 0.12f, dz + sign * run * 0.5f), new Vector3(2.4f, 0.25f, len + 0.2f), steel,
                    Quaternion.LookRotation(dir) * Quaternion.Euler(angle, 0f, 0f));
            }
            var railMat = TM("Rail", _theme.Coping);
            foreach (float x in new[] { 16.45f, 19.95f }) S("Bridge_Rail", new Vector3(x, deck + 0.45f, -4f), new Vector3(0.1f, 0.9f, 14f), railMat);

            // Kiosks, luggage carts and benches that slide along the platforms.
            BlockUnit("Kiosk_1", new Vector3(-8f, 0f, -12f), 0f, new Vector3(1.6f, 2.3f, 1.4f), new Color(0.75f, 0.3f, 0.25f), new Color(1f, 0.85f, 0.4f), 2, new Vector3(1.4f, 0f, 0.4f));
            BlockUnit("Kiosk_2", new Vector3(7f, 0f, -12.5f), 0f, new Vector3(1.6f, 2.3f, 1.4f), new Color(0.25f, 0.5f, 0.35f), new Color(0.6f, 0.95f, 1f), 10, new Vector3(-1.4f, 0f, -0.3f));
            CartUnit("Luggage_1", new Vector3(-6f, 0f, -17.5f), 0f, new Color(0.4f, 0.42f, 0.46f), new Color(0.75f, 0.55f, 0.3f), 3, new Vector3(1.6f, 0f, 0f));
            CartUnit("Luggage_2", new Vector3(11f, 0f, -17f), 0f, new Color(0.4f, 0.42f, 0.46f), new Color(0.35f, 0.55f, 0.75f), 9, new Vector3(-1.6f, 0f, 0f));
            BlockUnit("Kiosk_3", new Vector3(-9f, 0f, 2.6f), 0f, new Vector3(1.6f, 2.3f, 1.4f), new Color(0.65f, 0.45f, 0.2f), new Color(1f, 0.7f, 0.35f), 7, new Vector3(1.4f, 0f, 0.3f));
            CartUnit("Luggage_3", new Vector3(4f, 0f, 2.4f), 0f, new Color(0.4f, 0.42f, 0.46f), new Color(0.7f, 0.35f, 0.3f), 1, new Vector3(1.6f, 0f, 0.2f));
            BlockUnit("Board_1", new Vector3(10f, 0f, 6.5f), 0f, new Vector3(2.4f, 1.9f, 0.3f), new Color(0.2f, 0.22f, 0.28f), new Color(0.4f, 0.9f, 0.6f), 6, new Vector3(0f, 0f, -0.9f));
            CartUnit("Luggage_4", new Vector3(-17f, 0f, 5.5f), 90f, new Color(0.4f, 0.42f, 0.46f), new Color(0.75f, 0.55f, 0.3f), 2, new Vector3(0.3f, 0f, 1.5f));

            foreach (float x in new[] { -16f, -2f, 12f }) Lamp(new Vector3(x, 0f, -8.9f));
            foreach (float x in new[] { -15f, 1.5f }) Lamp(new Vector3(x, 0f, 0.9f));
            MapLight(new Vector3(-10f, 3.2f, -13f), 9f, 2.2f, new Color(1f, 0.78f, 0.45f));
            MapLight(new Vector3(6f, 3.2f, -14f), 9f, 2.2f, new Color(1f, 0.78f, 0.45f));
            MapLight(new Vector3(-3f, 2.95f, 6.5f), 9f, 2.2f, new Color(0.85f, 0.92f, 1f));
            MapLight(new Vector3(12f, 3.2f, 3f), 9f, 2f);
            MapLight(new Vector3(-14f, 3.2f, 10f), 9f, 2f);
            MapLight(new Vector3(18.2f, 5f, -4f), 8f, 1.8f, new Color(0.85f, 0.92f, 1f));

            Shrine("Shrine_Bridge", new Vector3(18.2f, deck, -4f));
            Shrine("Shrine_Office", new Vector3(-17.5f, 0f, -16f));
            Shrine("Shrine_Shelter", new Vector3(-15f, 0f, 7.5f));

            // Props: concourse, office, shelter benches, platform ends, behind the shops.
            P(5, -2f, 6.8f); P(4, -3f, 6.4f, 180f); P(4, -1f, 7.4f); P(5, 3.5f, 7f, 90f); P(10, -10.5f, 7.6f); P(6, 7.2f, 9.6f);
            P(9, -20.6f, -19f); P(3, -18.5f, -18.8f, 10f); P(5, -15f, -13.2f, 90f); P(4, -16f, -13.4f, 180f); P(2, -20.6f, -13f);
            P(1, -14f, -9.6f); P(7, -4.4f, -9.8f); P(9, 5.2f, -19.6f, 20f); P(8, 14f, -9.8f); P(6, 20.6f, -19f); P(2, 15.5f, -19.6f);
            P(3, 21f, 6.5f); P(1, 20.6f, 11f); P(9, 16.5f, 15f, 15f); P(8, 4.3f, 18.8f); P(10, -4.3f, 18.8f); P(6, -16.5f, 15.5f); P(3, -20.6f, 18.8f);
            P(1, -21f, -1f); P(8, -20.9f, 1.8f); P(9, 9.8f, -1.4f, 30f); P(2, -5.5f, 1.4f); P(7, 13.2f, -11f);
            P(8, 18.2f, -9f, 0f, deck); P(1, 18.9f, 1f, 0f, deck);

            FinishMap(scene, new Vector3(0f, 0f, -14f),
                new[] { new Vector3(-8f, 0f, -14f), new Vector3(-3f, 0f, 6f), new Vector3(18.2f, deck, -4f), new Vector3(-5.5f, 0f, -4f) },
                _theme.Background);
        }

        // ---------------- Beach Boardwalk ----------------

        private static void BuildBeachBoardwalk(GameObject player)
        {
            var scene = BeginMap(new MapTheme
            {
                Key = "BeachBoardwalk",
                AmbientSky = new Color(0.66f, 0.5f, 0.62f), AmbientEquator = new Color(0.62f, 0.43f, 0.38f), AmbientGround = new Color(0.24f, 0.17f, 0.14f),
                Fog = new Color(0.58f, 0.39f, 0.44f), Background = new Color(0.62f, 0.4f, 0.45f), FogStart = 26f, FogEnd = 82f,
                SunColor = new Color(1f, 0.62f, 0.4f), SunIntensity = 1.0f, SunEuler = new Vector3(18f, 200f, 0f),
                Ground = new Color(0.86f, 0.74f, 0.52f), Plaster = new Color(0.78f, 0.76f, 0.7f), Stone = new Color(0.7f, 0.66f, 0.6f),
                Coping = new Color(0.45f, 0.5f, 0.55f), Roof = new Color(0.94f, 0.92f, 0.88f), Trim = new Color(0.2f, 0.6f, 0.75f),
                LampColor = new Color(1f, 0.74f, 0.45f), UnitShift = new Vector3(1.2f, 0f, 0f),
            });
            var sand = TM("Ground", _theme.Ground, 0.05f);
            var boards = TM("Boardwalk", new Color(0.6f, 0.43f, 0.28f), 0.15f);
            var hull = TM("BoatHull", new Color(0.22f, 0.45f, 0.62f), 0.4f);
            var hullRed = TM("BoatHullRed", new Color(0.78f, 0.28f, 0.22f), 0.4f);
            var white = TM("RoofTile", _theme.Roof, 0.2f);
            GroundAndWalls(sand);
            Gate();
            D("Boardwalk", new Vector3(0f, 0.012f, 8f), new Vector3(43.4f, 0.024f, 4.4f), boards);
            D("Boardwalk_Path", new Vector3(0f, 0.01f, -6f), new Vector3(3f, 0.02f, 32f), boards);
            for (float x = -21f; x <= 21.01f; x += 0.9f) D("Board_Gap", new Vector3(x, 0.026f, 8f), new Vector3(0.04f, 0.004f, 4.4f), TM("BoardGap", new Color(0.35f, 0.24f, 0.16f)));

            // Beach huts along the north, with lanes between them.
            var hutColors = new[] { new Color(0.95f, 0.5f, 0.45f), new Color(0.45f, 0.75f, 0.85f), new Color(0.98f, 0.85f, 0.45f),
                new Color(0.55f, 0.8f, 0.55f), new Color(0.8f, 0.6f, 0.9f), new Color(1f, 0.7f, 0.4f) };
            int hi = 0;
            foreach (float x in new[] { -19f, -14f, -9f, 9f, 14f, 19f })
            {
                var m = TM("Hut" + hi, hutColors[hi], 0.2f);
                S($"Hut_{hi}", new Vector3(x, 1.3f, 14f), new Vector3(3f, 2.6f, 3f), m);
                D($"Hut_{hi}_Roof", new Vector3(x, 2.85f, 14f), new Vector3(3.5f, 0.5f, 3.5f), white);
                D($"Hut_{hi}_Door", new Vector3(x, 1.0f, 12.47f), new Vector3(1f, 2f, 0.05f), TM("Trim", _theme.Trim));
                hi++;
            }

            // Changing rooms (east), door on the west wall.
            Room("ChangingRoom", new[] { (new Vector3(13f, 0f, -10f), new Vector3(13f, 0f, -2f)), (new Vector3(13f, 0f, -2f), new Vector3(21.7f, 0f, -2f)), (new Vector3(13f, 0f, -10f), new Vector3(21.7f, 0f, -10f)) },
                new Vector3(13f, 0f, -6.6f), false, R(12.85f, 21.7f, -10.15f, -1.85f), TM("Wall", _theme.Plaster), white);

            // Lifeguard tower (south-west): a 3 m deck with a ramp down to the east.
            Platform("LifeguardTower", R(-17f, -13f, -13f, -9f), 3f, Vector3.right, 7f, 0f, TM("Tower", new Color(0.92f, 0.9f, 0.86f), 0.2f), boards);
            D("Tower_Flag", new Vector3(-16.6f, 5f, -12.6f), new Vector3(0.05f, 1.2f, 0.8f), TM("Flag", new Color(0.95f, 0.25f, 0.2f), 0.1f));
            Pillar("Tower_Mast", new Vector3(-16.6f, 3f, -12.6f), 0.08f, 2.6f, Metal, false);

            // Upturned boats and umbrellas on the sand.
            foreach (var (x, z, yaw, red) in new[] { (-6f, -15f, 20f, false), (8f, -17f, -15f, true), (16f, -15.5f, 75f, false), (-19f, -2f, 90f, true), (5f, -4f, 70f, false), (-9f, -3.5f, -30f, true) })
            {
                var rot = Quaternion.Euler(0f, yaw, 0f);
                S("Boat", new Vector3(x, 0.5f, z), new Vector3(1.7f, 1f, 4.4f), red ? hullRed : hull, rot);
                D("Boat_Keel", new Vector3(x, 1.03f, z), new Vector3(0.2f, 0.08f, 4.2f), WoodDark, rot);
            }
            foreach (var (x, z, c) in new[] { (-11f, -17f, 0), (11f, -12f, 1), (-3f, -9f, 2), (17f, -19.5f, 3), (-17.5f, -19.5f, 4) })
            {
                Pillar("Umbrella_Pole", new Vector3(x, 0f, z), 0.1f, 2.4f, Metal);
                var canopy = Prim(PrimitiveType.Sphere, "Umbrella", _static, new Vector3(x, 2.45f, z), new Vector3(2.6f, 0.5f, 2.6f), TM("Hut" + c, hutColors[c], 0.2f));
                canopy.isStatic = true;
            }

            // Snack carts along the boardwalk and on the sand.
            CartUnit("Snack_1", new Vector3(-16f, 0f, 7.6f), 0f, new Color(0.95f, 0.95f, 0.92f), new Color(0.95f, 0.45f, 0.4f), 7, new Vector3(1.5f, 0f, -0.9f));
            CartUnit("Snack_2", new Vector3(-8f, 0f, 8.4f), 0f, new Color(0.95f, 0.95f, 0.92f), new Color(0.4f, 0.75f, 0.85f), 10, new Vector3(-1.5f, 0f, 0.9f));
            CartUnit("Snack_3", new Vector3(8f, 0f, 7.6f), 0f, new Color(0.95f, 0.95f, 0.92f), new Color(0.98f, 0.85f, 0.4f), 6, new Vector3(1.5f, 0f, -0.9f));
            CartUnit("Snack_4", new Vector3(16f, 0f, 8.4f), 0f, new Color(0.95f, 0.95f, 0.92f), new Color(0.55f, 0.8f, 0.55f), 8, new Vector3(-1.5f, 0f, 0.9f));
            StallUnit("JuiceStall", new Vector3(-6f, 0f, 1.5f), 0f, new Color(0.98f, 0.55f, 0.2f), "Orange", 7, new Vector3(2.2f, 0f, 0f));
            StallUnit("FruitStall", new Vector3(8f, 0f, 1f), 0f, new Color(0.9f, 0.3f, 0.4f), "Apple", 9, new Vector3(-2.2f, 0f, 0.2f));
            CartUnit("Snack_5", new Vector3(-12f, 0f, -7f), 90f, new Color(0.95f, 0.95f, 0.92f), new Color(0.8f, 0.6f, 0.9f), 1, new Vector3(0.2f, 0f, 1.5f));
            CartUnit("Snack_6", new Vector3(11f, 0f, -16.5f), 0f, new Color(0.95f, 0.95f, 0.92f), new Color(1f, 0.7f, 0.4f), 2, new Vector3(1.5f, 0f, 0.6f));

            foreach (var (x, z) in new[] { (-4f, 18.5f), (4.5f, 18.6f), (-20f, 6f), (20f, 5f), (-6.5f, -20.5f), (20.2f, -12.5f) })
                Tree("Palm", new Vector3(x, 0f, z), new Color(0.28f, 0.58f, 0.3f), 4.2f);
            foreach (float x in new[] { -12f, -4f, 4f, 12f }) Lamp(new Vector3(x, 0f, 10.6f));
            MapLight(new Vector3(-12f, 3.2f, 8f));
            MapLight(new Vector3(12f, 3.2f, 8f));
            MapLight(new Vector3(0f, 3.2f, -8f));
            MapLight(new Vector3(-15f, 5.2f, -11f), 8f, 1.8f);
            MapLight(new Vector3(0f, 3.2f, 17.5f), 9f, 2f);

            Shrine("Shrine_Huts", new Vector3(-11.5f, 0f, 18.5f));
            Shrine("Shrine_Rooms", new Vector3(19.5f, 0f, -4f));
            Shrine("Shrine_Tower", new Vector3(-15f, 3f, -11f));

            // Props: behind the huts, the boardwalk, the rooms, the sand, the tower.
            P(9, -20.5f, 19.5f); P(1, -16.5f, 17.5f); P(3, -6.5f, 20.6f, 15f); P(6, -2f, 15.5f); P(10, 6.8f, 15.6f); P(2, 11.5f, 19f); P(9, 16.5f, 20.6f); P(8, 20.6f, 17.5f);
            P(4, -12f, 12.4f, 180f); P(5, -11.3f, 11.4f); P(4, 11.4f, 11.6f, 90f); P(5, 12.3f, 11.4f, 90f); P(8, -1.8f, 10.8f);
            P(3, 20.6f, -9.1f); P(2, 15f, -9.2f); P(10, 17f, -2.8f); P(5, 18.5f, -6.2f, 90f);
            P(6, -14f, -12f, 0f, 3f); P(8, -16.3f, -9.6f, 0f, 3f);
            P(1, -4.8f, -17.5f); P(7, 6.5f, -19.6f); P(9, 14.2f, -19.8f, 25f); P(2, -20.6f, -20.6f); P(3, -14.5f, -5f, 30f); P(10, 3.3f, -9.4f); P(6, -20.6f, -8f); P(1, 9f, -6.5f);
            P(8, -20.7f, 12.3f); P(1, 20.7f, 2f); P(7, -2.6f, 4.8f); P(9, 2.6f, -1.2f);

            FinishMap(scene, new Vector3(0f, 0f, -15f),
                new[] { new Vector3(0f, 0f, 8f), new Vector3(-15f, 3f, -11f), new Vector3(17f, 0f, -6f), new Vector3(6f, 0f, 18f) },
                _theme.Background);
        }

        // ---------------- School Yard ----------------

        private static void BuildSchoolYard(GameObject player)
        {
            var scene = BeginMap(new MapTheme
            {
                Key = "SchoolYard",
                AmbientSky = new Color(0.42f, 0.42f, 0.62f), AmbientEquator = new Color(0.3f, 0.3f, 0.37f), AmbientGround = new Color(0.1f, 0.1f, 0.1f),
                Fog = new Color(0.18f, 0.2f, 0.31f), Background = new Color(0.14f, 0.16f, 0.27f),
                SunColor = new Color(0.86f, 0.8f, 1f), SunIntensity = 0.75f, SunEuler = new Vector3(40f, -60f, 0f),
                Ground = new Color(0.3f, 0.3f, 0.33f), Plaster = new Color(0.86f, 0.78f, 0.62f), Stone = new Color(0.6f, 0.58f, 0.55f),
                Coping = new Color(0.36f, 0.38f, 0.44f), Roof = new Color(0.36f, 0.42f, 0.52f), Trim = new Color(0.2f, 0.45f, 0.7f),
                LampColor = new Color(1f, 0.9f, 0.7f),
            });
            var asphalt = TM("Ground", _theme.Ground, 0.15f);
            var court = TM("Court", new Color(0.25f, 0.44f, 0.4f), 0.2f);
            var line = TM("Line", new Color(0.95f, 0.95f, 0.9f), 0.2f);
            var grass = TM("Grass", new Color(0.3f, 0.5f, 0.3f), 0.05f);
            var brick = TM("Brick", new Color(0.64f, 0.36f, 0.28f), 0.15f);
            var cream = TM("Wall", _theme.Plaster);
            var roof = TM("RoofTile", _theme.Roof, 0.25f);
            var steel = TM("Steel", new Color(0.4f, 0.45f, 0.52f), 0.5f);
            var play = TM("PlayFrame", new Color(0.95f, 0.55f, 0.2f), 0.3f);
            GroundAndWalls(asphalt);
            Gate();
            D("Court", new Vector3(-2f, 0.006f, -6f), new Vector3(12f, 0.012f, 8f), court);
            D("Court_Mid", new Vector3(-2f, 0.014f, -6f), new Vector3(0.1f, 0.01f, 8f), line);
            D("Court_Ring", new Vector3(-2f, 0.014f, -6f), new Vector3(2.4f, 0.01f, 0.1f), line);
            D("Grass_N", new Vector3(4f, 0.008f, 15f), new Vector3(10f, 0.012f, 6f), grass);

            // Classroom blocks (west, south-east), lit windows facing the yard.
            Building("BlockA", new Vector3(-17.85f, 0f, 3f), new Vector3(7.7f, 3.6f, 22f), brick, roof, Vector3.right);
            Building("BlockB", new Vector3(15.85f, 0f, -17.85f), new Vector3(11.7f, 3.6f, 7.7f), brick, roof, Vector3.forward, Vector3.left);

            // Library and canteen in the middle of the yard: they break the long sight lines from the gate path.
            Building("Library", new Vector3(6.5f, 0f, -5f), new Vector3(4.4f, 3.2f, 4f), brick, roof, Vector3.left, Vector3.back);
            Building("Canteen", new Vector3(-8.5f, 0f, 1f), new Vector3(5f, 3.2f, 4f), cream, roof, Vector3.right, Vector3.forward);

            // Staff room (north-east), door on its west wall.
            Room("StaffRoom", new[] { (new Vector3(14f, 0f, 8f), new Vector3(14f, 0f, 16f)), (new Vector3(14f, 0f, 8f), new Vector3(21.7f, 0f, 8f)), (new Vector3(14f, 0f, 16f), new Vector3(21.7f, 0f, 16f)) },
                new Vector3(14f, 0f, 11.4f), false, R(13.85f, 21.7f, 7.85f, 16.15f), cream, roof);

            // Stage (north-west) with a ramp to the yard, and the playground climbing frame with its slide.
            Platform("Stage", R(-12f, -4f, 14f, 20f), 1.6f, Vector3.back, 5f, 0f, TM("Stage", new Color(0.55f, 0.36f, 0.24f), 0.2f), WoodDark);
            D("Stage_Back", new Vector3(-8f, 3.2f, 20.2f), new Vector3(8f, 3.2f, 0.2f), TM("Curtain", new Color(0.6f, 0.15f, 0.2f), 0.1f));
            Platform("ClimbingFrame", R(4f, 8f, 1f, 5f), 2f, Vector3.left, 6f, 0f, play, TM("Slide", new Color(0.25f, 0.55f, 0.85f), 0.5f));
            foreach (var (x, z) in new[] { (4.1f, 1.1f), (7.9f, 1.1f), (4.1f, 4.9f), (7.9f, 4.9f) }) Pillar("Frame_Post", new Vector3(x, 2f, z), 0.12f, 1.4f, steel, false);
            D("Frame_Top", new Vector3(6f, 3.45f, 3f), new Vector3(4f, 0.08f, 4f), play);

            // Bike shed along the south wall.
            foreach (float x in new[] { -14f, -9f, -4f }) Pillar("Shed_Post", new Vector3(x, 0f, -18.6f), 0.15f, 2.5f, steel);
            S("Shed_Roof", new Vector3(-9f, 2.6f, -20.1f), new Vector3(10.4f, 0.15f, 3.4f), roof);
            for (float x = -13f; x <= -5f; x += 1.6f) D("Bike", new Vector3(x, 0.5f, -20.9f), new Vector3(0.06f, 0.7f, 1.4f), TM("Bike", new Color(0.8f, 0.25f, 0.25f), 0.4f));

            // Basketball hoops.
            foreach (float z in new[] { -10.3f, -1.7f })
            {
                Pillar("Hoop_Pole", new Vector3(-2f, 0f, z), 0.15f, 3f, steel);
                D("Hoop_Board", new Vector3(-2f, 3.2f, z + Mathf.Sign(-6f - z) * 0.2f), new Vector3(1.6f, 1f, 0.06f), TM("Board", new Color(0.92f, 0.92f, 0.95f), 0.4f));
            }

            // Planters with trees.
            foreach (var (x, z) in new[] { (8f, 12f), (-4f, 4f), (10f, -8f), (-10f, -12f) })
            {
                Pillar("Planter", new Vector3(x, 0f, z), 1.7f, 0.6f, TM("Planter", new Color(0.55f, 0.52f, 0.5f), 0.2f));
                Tree("SchoolTree", new Vector3(x, 0.6f, z), new Color(0.3f, 0.55f, 0.3f), 3f);
            }

            // Notice boards and sports trolleys that slide about the yard.
            BlockUnit("Notice_1", new Vector3(-10f, 0f, -4f), 0f, new Vector3(2.4f, 1.9f, 0.3f), new Color(0.45f, 0.3f, 0.2f), new Color(0.95f, 0.9f, 0.6f), 4, new Vector3(0.6f, 0f, 0.9f));
            BlockUnit("Notice_2", new Vector3(11f, 0f, -2f), 90f, new Vector3(2.4f, 1.9f, 0.3f), new Color(0.45f, 0.3f, 0.2f), new Color(0.7f, 0.9f, 1f), 5, new Vector3(0.6f, 0f, 0.9f));
            CartUnit("Trolley_1", new Vector3(-5f, 0f, 9f), 0f, new Color(0.25f, 0.45f, 0.7f), new Color(0.95f, 0.75f, 0.2f), 3, new Vector3(1.6f, 0f, 0f));
            CartUnit("Trolley_2", new Vector3(3f, 0f, 9.5f), 0f, new Color(0.7f, 0.25f, 0.25f), new Color(0.5f, 0.85f, 0.5f), 2, new Vector3(-1.6f, 0f, 0f));
            BlockUnit("Lockers_1", new Vector3(-12f, 0f, 6f), 90f, new Vector3(2.6f, 2f, 0.6f), new Color(0.3f, 0.5f, 0.65f), new Color(0.85f, 0.85f, 0.9f), 9, new Vector3(0f, 0f, 1.2f));
            BlockUnit("Notice_3", new Vector3(12.5f, 0f, 4f), 0f, new Vector3(2.4f, 1.9f, 0.3f), new Color(0.45f, 0.3f, 0.2f), new Color(1f, 0.75f, 0.75f), 10, new Vector3(0f, 0f, -0.9f));
            CartUnit("Trolley_3", new Vector3(7f, 0f, -12.5f), 0f, new Color(0.25f, 0.45f, 0.7f), new Color(0.95f, 0.5f, 0.2f), 1, new Vector3(-1.6f, 0f, 0f));
            BlockUnit("Lockers_2", new Vector3(-12f, 0f, -16f), 0f, new Vector3(2.6f, 2f, 0.6f), new Color(0.3f, 0.5f, 0.65f), new Color(0.85f, 0.85f, 0.9f), 6, new Vector3(1.8f, 0f, 0f));

            foreach (var (x, z) in new[] { (-12f, -9f), (12f, -11f), (-1.5f, 13f), (10f, 17.5f) }) Lamp(new Vector3(x, 0f, z));
            MapLight(new Vector3(-2f, 3.4f, -6f));
            MapLight(new Vector3(6f, 3.6f, 8f));
            MapLight(new Vector3(-8f, 3.6f, 12f));
            MapLight(new Vector3(-12f, 3.4f, -1f));
            MapLight(new Vector3(10f, 3.4f, -10f));

            Shrine("Shrine_Shed", new Vector3(-11.5f, 0f, -20.3f));
            Shrine("Shrine_Stage", new Vector3(-8f, 1.6f, 18.2f));
            Shrine("Shrine_Staff", new Vector3(19.5f, 0f, 13.5f));

            // Props: classrooms' fronts, the staff room, the stage, the shed, the yard edges.
            P(4, -13.5f, -6f, -90f); P(5, -13.5f, -3.4f, 90f); P(4, -13.4f, 9f, -90f); P(9, -13.5f, 12.5f); P(2, -13.4f, -1f);
            P(5, 18f, 12f, 90f); P(4, 17f, 12f, 90f); P(4, 19f, 12.3f, -90f); P(6, 21f, 9f); P(10, 21f, 15.2f); P(3, 15f, 15.2f);
            P(4, -10.5f, 16f, 0f, 1.6f); P(4, -9.6f, 16f, 0f, 1.6f); P(6, -5f, 19.3f, 0f, 1.6f); P(8, -11.4f, 19.3f, 0f, 1.6f);
            P(1, -15f, -20.6f); P(2, -6.5f, -19.5f); P(9, -4.8f, -20.8f, 20f);
            P(6, 5f, 19.5f); P(1, 20.6f, 20.6f); P(3, 20.6f, -1f, 15f); P(9, 21f, 5.5f); P(10, 0.5f, -20.6f); P(7, 6.2f, 0.4f); P(2, 9.2f, 3f); P(8, 9.4f, -13.2f);
            P(3, 13.2f, -12.8f); P(6, -5.5f, 21f); P(7, -13.4f, 4.5f); P(1, 2.5f, 6.2f);
            P(8, 6f, 3f, 0f, 2f);
            P(6, 3.7f, -7.6f); P(1, -5.4f, -1.9f); P(9, -10f, -1.6f, 15f);

            FinishMap(scene, new Vector3(2f, 0f, -13f),
                new[] { new Vector3(-8f, 1.6f, 17f), new Vector3(-2f, 0f, -6f), new Vector3(18f, 0f, 12f), new Vector3(6f, 2f, 3f) },
                _theme.Background);
        }
    }
}
