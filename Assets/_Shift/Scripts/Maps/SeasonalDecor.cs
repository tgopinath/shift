using System.Collections.Generic;
using Shift.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Shift.Maps
{
    /// <summary>
    /// Festival decorations, added at runtime to a map while a festival is on (see
    /// <see cref="SeasonalTheme"/>): diyas, rangoli and a marigold garland over the gate for Diwali;
    /// kolam, Pongal pots and sugarcane for Pongal. Everything is low-poly, built in code in the same
    /// flat-colour style as the rest of the market, merged into one mesh per colour (about seven
    /// draws and under 6k triangles), has no colliders and casts no shadows, so gameplay, the NavMesh
    /// and the phone budget are unchanged.
    /// </summary>
    public sealed class SeasonalDecor : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var festival = SeasonalTheme.Current;
            if (festival == Festival.None) return;
            var director = FindAnyObjectByType<MapEventDirector>();
            if (director == null || FindAnyObjectByType<SeasonalDecor>() != null) return;
            Build(festival, director);
        }

        public Festival Festival { get; private set; }
        public int Triangles { get; private set; }
        public int Parts { get; private set; }

        private readonly Dictionary<string, List<CombineInstance>> _groups = new Dictionary<string, List<CombineInstance>>();
        private readonly Dictionary<string, (Color color, bool glow)> _looks = new Dictionary<string, (Color, bool)>();

        /// <summary>Builds the decorations for a festival around the map's landmarks.</summary>
        public static SeasonalDecor Build(Festival festival, MapEventDirector director)
        {
            var go = new GameObject("FestivalDecor_" + festival);
            var decor = go.AddComponent<SeasonalDecor>();
            decor.Festival = festival;
            var spawn = GameObject.Find("SpawnPoint");
            Vector3 spawnPos = spawn != null ? spawn.transform.position : new Vector3(0f, 0f, -16f);
            var gate = FindAnyObjectByType<EscapeGate>();
            var shrines = new List<Vector3>();
            if (director != null)
                foreach (var s in director.Shrines) if (s != null) shrines.Add(s.transform.position);

            if (festival == Festival.Diwali) decor.Diwali(spawnPos, gate != null ? gate.transform.position : (Vector3?)null, shrines);
            else if (festival == Festival.Pongal) decor.Pongal(spawnPos, gate != null ? gate.transform.position : (Vector3?)null, shrines);
            decor.Bake();
            return decor;
        }

        // ---------------- layouts ----------------

        private void Diwali(Vector3 spawn, Vector3? gate, List<Vector3> shrines)
        {
            Look("clay", new Color(0.62f, 0.3f, 0.15f), false);
            Look("flame", new Color(1f, 0.72f, 0.25f), true);
            Look("pink", new Color(0.93f, 0.3f, 0.55f), false);
            Look("yellow", new Color(0.98f, 0.8f, 0.2f), false);
            Look("orange", new Color(0.98f, 0.5f, 0.12f), false);
            Look("white", new Color(0.95f, 0.93f, 0.88f), false);
            Look("leaf", new Color(0.22f, 0.55f, 0.25f), false);

            Rangoli(spawn + new Vector3(0f, 0f, 3.2f), 1.2f);
            for (int i = -3; i <= 3; i++) if (i != 0) Diya(spawn + new Vector3(i * 0.55f, 0f, 1.6f));
            foreach (var s in shrines)
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8f * Mathf.PI * 2f;
                    Diya(s + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.25f);
                }
            }
            if (gate.HasValue)
            {
                Vector3 g = gate.Value;
                for (int i = 0; i < 4; i++)
                {
                    Diya(g + new Vector3(-1.9f, 0f, -1.2f - i * 1.4f));
                    Diya(g + new Vector3(1.9f, 0f, -1.2f - i * 1.4f));
                }
                Garland(g + new Vector3(-2.3f, 3.1f, -0.45f), g + new Vector3(2.3f, 3.1f, -0.45f), 0.55f, 22);
            }
        }

        private void Pongal(Vector3 spawn, Vector3? gate, List<Vector3> shrines)
        {
            Look("white", new Color(0.96f, 0.95f, 0.9f), false);
            Look("red", new Color(0.82f, 0.2f, 0.2f), false);
            Look("yellow", new Color(0.98f, 0.78f, 0.18f), false);
            Look("clay", new Color(0.66f, 0.33f, 0.16f), false);
            Look("cane", new Color(0.36f, 0.55f, 0.2f), false);
            Look("node", new Color(0.25f, 0.33f, 0.14f), false);
            Look("leaf", new Color(0.3f, 0.62f, 0.26f), false);

            Kolam(spawn + new Vector3(0f, 0f, 3.2f), 5, 0.42f);
            PongalPot(spawn + new Vector3(-2.2f, 0f, 2.6f));
            PongalPot(spawn + new Vector3(2.2f, 0f, 2.6f));
            foreach (var s in shrines)
            {
                Kolam(s + new Vector3(0f, 0f, -1.6f), 3, 0.36f);
                PongalPot(s + new Vector3(1.3f, 0f, -0.6f));
            }
            if (gate.HasValue)
            {
                Vector3 g = gate.Value;
                Sugarcane(g + new Vector3(-2.2f, 0f, -0.9f), -12f);
                Sugarcane(g + new Vector3(-2.45f, 0f, -0.75f), -6f);
                Sugarcane(g + new Vector3(2.2f, 0f, -0.9f), 12f);
                Sugarcane(g + new Vector3(2.45f, 0f, -0.75f), 6f);
            }
        }

        // ---------------- pieces ----------------

        private void Diya(Vector3 at)
        {
            Add("clay", Meshes.Diya, at, Quaternion.identity, Vector3.one);
            Add("flame", Meshes.Flame, at + Vector3.up * 0.04f, Quaternion.identity, Vector3.one);
        }

        private void Rangoli(Vector3 center, float radius)
        {
            center.y = Mathf.Max(center.y, 0f);
            Add("pink", Meshes.Disc, center + Vector3.up * 0.02f, Quaternion.identity, new Vector3(radius, 1f, radius));
            Add("yellow", Meshes.Disc, center + Vector3.up * 0.024f, Quaternion.identity, new Vector3(radius * 0.72f, 1f, radius * 0.72f));
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * 360f;
                var rot = Quaternion.Euler(0f, a, 0f);
                Add("orange", Meshes.Petal, center + Vector3.up * 0.028f + rot * Vector3.forward * radius * 0.42f, rot, new Vector3(radius * 0.16f, 1f, radius * 0.34f));
            }
            Add("white", Meshes.Disc, center + Vector3.up * 0.032f, Quaternion.identity, new Vector3(radius * 0.2f, 1f, radius * 0.2f));
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f;
                Add("white", Meshes.Dot, center + new Vector3(Mathf.Cos(a) * radius * 0.86f, 0.03f, Mathf.Sin(a) * radius * 0.86f), Quaternion.identity, Vector3.one * 0.06f);
            }
        }

        private void Garland(Vector3 from, Vector3 to, float sag, int beads)
        {
            for (int i = 0; i < beads; i++)
            {
                float t = i / (beads - 1f);
                Vector3 p = Vector3.Lerp(from, to, t) + Vector3.down * sag * 4f * t * (1f - t);
                Add(i % 3 == 2 ? "yellow" : "orange", Meshes.Bead, p, Quaternion.identity, Vector3.one);
            }
            Add("leaf", Meshes.Bead, from + Vector3.down * 0.25f, Quaternion.identity, new Vector3(1f, 2.2f, 1f));
            Add("leaf", Meshes.Bead, to + Vector3.down * 0.25f, Quaternion.identity, new Vector3(1f, 2.2f, 1f));
        }

        /// <summary>A kolam: a grid of rice-flour dots with loops drawn around them, plus a red border.</summary>
        private void Kolam(Vector3 center, int grid, float spacing)
        {
            center.y = Mathf.Max(center.y, 0f);
            float half = (grid - 1) * spacing * 0.5f;
            for (int x = 0; x < grid; x++)
            for (int z = 0; z < grid; z++)
            {
                Vector3 c = center + new Vector3(x * spacing - half, 0.022f, z * spacing - half);
                Add("white", Meshes.Dot, c, Quaternion.identity, Vector3.one * 0.035f);
                if ((x + z) % 2 == 0)
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k / 8f * Mathf.PI * 2f;
                        Add("white", Meshes.Dot, c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * spacing * 0.45f, Quaternion.identity, Vector3.one * 0.022f);
                    }
            }
            float edge = half + spacing * 0.6f;
            for (int i = 0; i < 4; i++)
            {
                var rot = Quaternion.Euler(0f, i * 90f, 0f);
                Add("red", Meshes.Disc, center + Vector3.up * 0.018f + rot * new Vector3(0f, 0f, edge), rot, new Vector3(edge, 1f, 0.05f));
                Add("yellow", Meshes.Disc, center + Vector3.up * 0.02f + rot * new Vector3(edge, 0f, edge), Quaternion.identity, Vector3.one * 0.09f);
            }
        }

        private void PongalPot(Vector3 at)
        {
            Add("clay", Meshes.Pot, at, Quaternion.identity, Vector3.one);
            Add("white", Meshes.Bead, at + Vector3.up * 0.47f, Quaternion.identity, new Vector3(3.6f, 1.4f, 3.6f)); // rice boiling over
            Add("yellow", Meshes.Disc, at + Vector3.up * 0.3f, Quaternion.identity, new Vector3(0.27f, 1f, 0.27f));
            for (int i = 0; i < 3; i++) // turmeric leaves tied round the neck
            {
                var rot = Quaternion.Euler(-60f, i * 120f, 0f);
                Add("leaf", Meshes.Petal, at + Vector3.up * 0.4f + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * 0.12f, rot, new Vector3(0.06f, 1f, 0.22f));
            }
        }

        private void Sugarcane(Vector3 at, float lean)
        {
            var rot = Quaternion.Euler(0f, 0f, lean);
            Add("cane", Meshes.Stalk, at, rot, Vector3.one);
            for (int i = 1; i < 6; i++) Add("node", Meshes.Disc, at + rot * Vector3.up * (i * 0.38f), rot, new Vector3(0.06f, 1f, 0.06f));
            for (int i = 0; i < 3; i++)
            {
                var leaf = rot * Quaternion.Euler(-35f, i * 120f, 0f);
                Add("leaf", Meshes.Petal, at + rot * Vector3.up * 2.15f, leaf, new Vector3(0.07f, 1f, 0.5f));
            }
        }

        // ---------------- merging ----------------

        private void Look(string key, Color color, bool glow) => _looks[key] = (color, glow);

        private void Add(string key, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            if (!_groups.TryGetValue(key, out var list)) _groups[key] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rot, scale) });
            Parts++;
        }

        private void Bake()
        {
            var litSource = FindMaterial(false);
            var glowSource = FindMaterial(true) ?? litSource;
            foreach (var kv in _groups)
            {
                var look = _looks.TryGetValue(kv.Key, out var l) ? l : (color: Color.white, glow: false);
                var mesh = new Mesh { name = "Festival_" + kv.Key };
                mesh.indexFormat = IndexFormat.UInt32;
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                Triangles += mesh.triangles.Length / 3;

                var go = new GameObject("Festival_" + kv.Key);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                r.sharedMaterial = MakeMaterial(look.glow ? glowSource : litSource, look.color, look.glow);
            }
        }

        private static Material MakeMaterial(Material source, Color color, bool glow)
        {
            var m = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "M_Festival";
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            if (m.HasProperty("_EmissionColor"))
            {
                if (glow) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", color * 2.2f); }
                else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            }
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return m;
        }

        /// <summary>A scene material to copy, so the decorations use a shader variant the build already has.</summary>
        private static Material FindMaterial(bool emissive)
        {
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || !m.shader.name.Contains("Lit")) continue;
                if (m.IsKeywordEnabled("_EMISSION") != emissive) continue;
                if (m.IsKeywordEnabled("_ALPHATEST_ON") || m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) continue;
                return m;
            }
            return null;
        }

        /// <summary>Small procedural meshes (lathed outlines), shared by every decoration.</summary>
        public static class Meshes
        {
            private static Mesh _dot;
            /// <summary>Unit dot (radius 1) facing up, 5 sides: for the many small marks in kolams.</summary>
            public static Mesh Dot => _dot ??= Lathe("Dot", 5, new Vector2(1f, 0f), new Vector2(0f, 0f));
            private static Mesh _diya, _flame, _disc, _petal, _bead, _pot, _stalk;

            public static Mesh Diya => _diya ??= Lathe("Diya", 8, new Vector2(0f, 0f), new Vector2(0.07f, 0f), new Vector2(0.095f, 0.03f), new Vector2(0.07f, 0.045f), new Vector2(0f, 0.035f));
            public static Mesh Flame => _flame ??= Lathe("Flame", 6, new Vector2(0f, 0f), new Vector2(0.022f, 0.025f), new Vector2(0.014f, 0.065f), new Vector2(0f, 0.1f));
            /// <summary>Unit disc (radius 1) facing up, 12 sides.</summary>
            public static Mesh Disc => _disc ??= Lathe("Disc", 12, new Vector2(1f, 0f), new Vector2(0f, 0f));
            /// <summary>A pointed leaf/petal shape, unit length along +Z.</summary>
            public static Mesh Petal => _petal ??= MakePetal();
            public static Mesh Bead => _bead ??= Lathe("Bead", 6, new Vector2(0f, -0.06f), new Vector2(0.045f, -0.035f), new Vector2(0.06f, 0f), new Vector2(0.045f, 0.035f), new Vector2(0f, 0.06f));
            public static Mesh Pot => _pot ??= Lathe("Pot", 10, new Vector2(0f, 0f), new Vector2(0.14f, 0.01f), new Vector2(0.24f, 0.14f), new Vector2(0.22f, 0.3f), new Vector2(0.13f, 0.4f), new Vector2(0.16f, 0.45f), new Vector2(0f, 0.45f));
            public static Mesh Stalk => _stalk ??= Lathe("Stalk", 6, new Vector2(0f, 0f), new Vector2(0.045f, 0f), new Vector2(0.04f, 2.2f), new Vector2(0f, 2.2f));

            /// <summary>Spins an outline (x = radius, y = height, bottom to top) around the Y axis.</summary>
            public static Mesh Lathe(string name, int sides, params Vector2[] outline)
            {
                var verts = new List<Vector3>();
                var tris = new List<int>();
                for (int i = 0; i < outline.Length; i++)
                    for (int s = 0; s < sides; s++)
                    {
                        float a = s / (float)sides * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Cos(a) * outline[i].x, outline[i].y, Mathf.Sin(a) * outline[i].x));
                    }
                for (int i = 0; i < outline.Length - 1; i++)
                    for (int s = 0; s < sides; s++)
                    {
                        int a = i * sides + s, b = i * sides + (s + 1) % sides;
                        int c = (i + 1) * sides + s, d = (i + 1) * sides + (s + 1) % sides;
                        // A ring of radius 0 is a single point: skip the triangles that would collapse on it.
                        if (outline[i].x > 0f) { tris.Add(a); tris.Add(c); tris.Add(b); }
                        if (outline[i + 1].x > 0f) { tris.Add(b); tris.Add(c); tris.Add(d); }
                    }
                var mesh = new Mesh { name = name };
                mesh.SetVertices(verts);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }

            private static Mesh MakePetal()
            {
                var mesh = new Mesh { name = "Petal" };
                mesh.SetVertices(new List<Vector3>
                {
                    new Vector3(0f, 0f, -0.5f), new Vector3(-0.5f, 0f, -0.1f), new Vector3(0.5f, 0f, -0.1f),
                    new Vector3(-0.35f, 0f, 0.2f), new Vector3(0.35f, 0f, 0.2f), new Vector3(0f, 0f, 0.5f),
                });
                mesh.SetTriangles(new[] { 0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4 }, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
