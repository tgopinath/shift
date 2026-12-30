using System.Collections.Generic;
using Shift.Audio;
using Shift.Core;
using Shift.Disguise;
using Shift.Maps;
using Shift.Movement;
using Shift.Players;
using Shift.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Shift.Editor
{
    /// <summary>
    /// Generates Phase 2 content: layers, placeholder disguise props, the player prefab and the
    /// greybox Night Bazaar scene with a baked NavMesh. Re-runnable: assets are overwritten in place
    /// (GUIDs kept), so references stay valid. Placeholder art is replaced in Phase 5.
    /// </summary>
    public static partial class ContentBuilder
    {
        private const string Root = ShiftProjectSetup.Root;
        private const string MatDir = Root + "/Art/Materials";
        private const string DisguisePrefabDir = Root + "/Prefabs/Disguises";
        private const string DisguiseDataDir = Root + "/ScriptableObjects/Disguises";
        private const string PlayerPrefabPath = Root + "/Prefabs/Players/Player.prefab";
        private const string MovementSettingsPath = Root + "/ScriptableObjects/Characters/MovementSettings.asset";
        private const string CatalogPath = DisguiseDataDir + "/DisguiseCatalog.asset";
        public const string NightBazaarScene = Root + "/Scenes/NightBazaar/NightBazaar.unity";
        private const string NavMeshDataPath = Root + "/Scenes/NightBazaar/NightBazaar_NavMesh.asset";

        [MenuItem("SHIFT/Build Phase 2 Content")]
        public static void BuildAll()
        {
            EnsureLayers();
            var catalog = BuildDisguises();
            var player = BuildPlayerPrefab(catalog);
            BuildNightBazaar(player);
            AssetDatabase.SaveAssets();
            Debug.Log("[SHIFT] Phase 2 content built.");
        }

        // ---------------- layers ----------------

        public static void EnsureLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            void Set(int index, string name) => layers.GetArrayElementAtIndex(index).stringValue = name;
            Set(ShiftLayers.Player, ShiftLayers.PlayerName);
            Set(ShiftLayers.Environment, ShiftLayers.EnvironmentName);
            Set(ShiftLayers.Prop, ShiftLayers.PropName);
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------- materials ----------------

        private static readonly Dictionary<string, Material> MatCache = new Dictionary<string, Material>();

        private static Material Mat(string name, Color color, float smooth = 0.2f, bool emissive = false, float emissionBoost = 2.5f)
        {
            if (MatCache.TryGetValue(name, out var cached) && cached != null) return cached;
            string path = $"{MatDir}/M_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smooth);
            mat.enableInstancing = true;
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emissionBoost);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive; // glows light nearby static surfaces in the lightmap bake
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            MatCache[name] = mat;
            return mat;
        }

        private static Material ParticleMat()
        {
            string path = $"{MatDir}/M_ParticlePuff.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", Color.white);
            // Transparent, alpha-blended
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // Palette
        private static Material Wood => Mat("Wood", new Color(0.62f, 0.4f, 0.22f));
        private static Material WoodDark => Mat("WoodDark", new Color(0.36f, 0.22f, 0.13f));
        private static Material Cardboard => Mat("Cardboard", new Color(0.78f, 0.6f, 0.38f));
        private static Material Metal => Mat("Metal", new Color(0.3f, 0.3f, 0.36f), 0.5f);
        private static Material Clay => Mat("Clay", new Color(0.78f, 0.38f, 0.26f));
        private static Material Leaf => Mat("Leaf", new Color(0.26f, 0.6f, 0.36f));
        private static Material Wicker => Mat("Wicker", new Color(0.72f, 0.55f, 0.3f));
        private static Material Glow => Mat("LanternGlow", new Color(1f, 0.68f, 0.22f), 0.1f, true, 3f);
        private static Material Ceramic => Mat("Ceramic", new Color(0.32f, 0.5f, 0.82f), 0.6f);

        // ---------------- primitives ----------------

        private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool keepCollider = false, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Cylinder standing on y = baseY with diameter d and height h.</summary>
        private static GameObject Cyl(string name, Transform parent, float baseY, float d, float h, Material mat, float x = 0f, float z = 0f) =>
            Prim(PrimitiveType.Cylinder, name, parent, new Vector3(x, baseY + h * 0.5f, z), new Vector3(d, h * 0.5f, d), mat);

        private static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material mat) =>
            Prim(PrimitiveType.Cube, name, parent, center, size, mat);

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        // ---------------- disguises ----------------

        private struct Spec
        {
            public byte Id; public string Name; public Vector3 Size; public float Speed; public bool Jump; public Color Ui;
            public System.Action<Transform> Build;
        }

        private static List<Spec> Specs() => new List<Spec>
        {
            new Spec { Id = 1, Name = "Barrel", Size = new Vector3(0.7f, 1f, 0.7f), Speed = 0.65f, Jump = true, Ui = new Color(0.62f, 0.4f, 0.22f), Build = t =>
            {
                Cyl("Body", t, 0f, 0.7f, 1f, Wood);
                Cyl("RingLow", t, 0.18f, 0.72f, 0.06f, Metal);
                Cyl("RingHigh", t, 0.76f, 0.72f, 0.06f, Metal);
            }},
            new Spec { Id = 2, Name = "Small box", Size = new Vector3(0.5f, 0.4f, 0.5f), Speed = 0.9f, Jump = true, Ui = new Color(0.78f, 0.6f, 0.38f), Build = t =>
            {
                Box("Body", t, new Vector3(0, 0.2f, 0), new Vector3(0.5f, 0.4f, 0.5f), Cardboard);
                Box("Tape", t, new Vector3(0, 0.401f, 0), new Vector3(0.08f, 0.005f, 0.5f), Mat("Tape", new Color(0.86f, 0.8f, 0.6f)));
            }},
            new Spec { Id = 3, Name = "Large box", Size = new Vector3(1f, 0.9f, 1f), Speed = 0.6f, Jump = false, Ui = new Color(0.7f, 0.52f, 0.32f), Build = t =>
            {
                Box("Body", t, new Vector3(0, 0.45f, 0), new Vector3(1f, 0.9f, 1f), Cardboard);
                Box("Tape", t, new Vector3(0, 0.901f, 0), new Vector3(0.12f, 0.005f, 1f), Mat("Tape", new Color(0.86f, 0.8f, 0.6f)));
            }},
            new Spec { Id = 4, Name = "Chair", Size = new Vector3(0.5f, 0.95f, 0.5f), Speed = 0.75f, Jump = true, Ui = new Color(0.5f, 0.3f, 0.18f), Build = t =>
            {
                Box("Seat", t, new Vector3(0, 0.46f, 0), new Vector3(0.5f, 0.07f, 0.5f), Wood);
                for (int i = 0; i < 4; i++)
                    Box("Leg" + i, t, new Vector3((i % 2 == 0 ? -1 : 1) * 0.21f, 0.21f, (i < 2 ? -1 : 1) * 0.21f), new Vector3(0.06f, 0.42f, 0.06f), WoodDark);
                Box("Back", t, new Vector3(0, 0.72f, -0.22f), new Vector3(0.5f, 0.46f, 0.06f), Wood);
            }},
            new Spec { Id = 5, Name = "Small table", Size = new Vector3(0.9f, 0.75f, 0.6f), Speed = 0.6f, Jump = false, Ui = new Color(0.45f, 0.28f, 0.16f), Build = t =>
            {
                Box("Top", t, new Vector3(0, 0.72f, 0), new Vector3(0.9f, 0.06f, 0.6f), Wood);
                for (int i = 0; i < 4; i++)
                    Box("Leg" + i, t, new Vector3((i % 2 == 0 ? -1 : 1) * 0.39f, 0.35f, (i < 2 ? -1 : 1) * 0.24f), new Vector3(0.06f, 0.7f, 0.06f), WoodDark);
            }},
            new Spec { Id = 6, Name = "Plant pot", Size = new Vector3(0.6f, 1f, 0.6f), Speed = 0.7f, Jump = true, Ui = new Color(0.3f, 0.6f, 0.36f), Build = t =>
            {
                Cyl("Pot", t, 0f, 0.45f, 0.45f, Clay);
                Prim(PrimitiveType.Sphere, "Foliage", t, new Vector3(0, 0.72f, 0), new Vector3(0.6f, 0.56f, 0.6f), Leaf);
            }},
            new Spec { Id = 7, Name = "Fruit basket", Size = new Vector3(0.55f, 0.45f, 0.55f), Speed = 0.9f, Jump = true, Ui = new Color(0.9f, 0.45f, 0.25f), Build = t =>
            {
                Cyl("Basket", t, 0f, 0.55f, 0.28f, Wicker);
                var fruit = new[] { Mat("Orange", new Color(1f, 0.55f, 0.1f)), Mat("Apple", new Color(0.85f, 0.15f, 0.2f)), Mat("Lime", new Color(0.55f, 0.85f, 0.2f)) };
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f;
                    Prim(PrimitiveType.Sphere, "Fruit" + i, t, new Vector3(Mathf.Cos(a) * 0.14f, 0.32f, Mathf.Sin(a) * 0.14f), Vector3.one * 0.16f, fruit[i % 3]);
                }
                Prim(PrimitiveType.Sphere, "FruitTop", t, new Vector3(0, 0.38f, 0), Vector3.one * 0.15f, fruit[0]);
            }},
            new Spec { Id = 8, Name = "Lantern", Size = new Vector3(0.32f, 0.65f, 0.32f), Speed = 0.95f, Jump = true, Ui = new Color(1f, 0.7f, 0.25f), Build = t =>
            {
                Cyl("Base", t, 0f, 0.32f, 0.08f, Metal);
                Cyl("Glass", t, 0.08f, 0.26f, 0.42f, Glow);
                Cyl("Cap", t, 0.5f, 0.3f, 0.07f, Metal);
                Cyl("Handle", t, 0.57f, 0.06f, 0.08f, Metal);
            }},
            new Spec { Id = 9, Name = "Crate", Size = new Vector3(0.8f, 0.8f, 0.8f), Speed = 0.65f, Jump = true, Ui = new Color(0.55f, 0.36f, 0.2f), Build = t =>
            {
                Box("Body", t, new Vector3(0, 0.4f, 0), new Vector3(0.8f, 0.8f, 0.8f), Wood);
                for (int i = 0; i < 2; i++)
                {
                    float y = i == 0 ? 0.15f : 0.65f;
                    Box("PlankF" + i, t, new Vector3(0, y, 0.405f), new Vector3(0.8f, 0.1f, 0.02f), WoodDark);
                    Box("PlankB" + i, t, new Vector3(0, y, -0.405f), new Vector3(0.8f, 0.1f, 0.02f), WoodDark);
                    Box("PlankL" + i, t, new Vector3(-0.405f, y, 0), new Vector3(0.02f, 0.1f, 0.8f), WoodDark);
                    Box("PlankR" + i, t, new Vector3(0.405f, y, 0), new Vector3(0.02f, 0.1f, 0.8f), WoodDark);
                }
            }},
            new Spec { Id = 10, Name = "Vase", Size = new Vector3(0.4f, 0.7f, 0.4f), Speed = 0.85f, Jump = true, Ui = new Color(0.32f, 0.5f, 0.82f), Build = t =>
            {
                Prim(PrimitiveType.Sphere, "Bulb", t, new Vector3(0, 0.25f, 0), new Vector3(0.4f, 0.46f, 0.4f), Ceramic);
                Cyl("Neck", t, 0.4f, 0.18f, 0.24f, Ceramic);
                Cyl("Lip", t, 0.62f, 0.24f, 0.06f, Ceramic);
            }},
        };

        public const string PropsModelPath = Root + "/Art/Objects/ShiftProps.fbx";
        public const string MarketModelPath = Root + "/Art/Environment/ShiftMarket.fbx";
        public const string TownModelPath = Root + "/Art/Environment/ShiftTown.fbx";
        public const string TerraceModelPath = Root + "/Art/Environment/ShiftTerrace.fbx";
        private static Transform _terraceVisual;

        /// <summary>Terrace models are authored in map axes; this turn cancels the FBX axis conversion.</summary>
        private static readonly Quaternion MapAxes = Quaternion.Euler(0f, 180f, 0f);

        private static Transform TerraceVisual
        {
            get
            {
                if (_terraceVisual == null)
                {
                    _terraceVisual = new GameObject("TerraceVisual").transform;
                    _terraceVisual.SetParent(_env, false);
                    _terraceVisual.gameObject.isStatic = true;
                }
                return _terraceVisual;
            }
        }

        private static Material TerraceMat(string name)
        {
            if (_townOverride != null)
            {
                var themed = _townOverride("Terrace", name);
                if (themed != null) return themed;
            }
            switch (name)
            {
                case "Coping": return Mat("Coping", new Color(0.27f, 0.24f, 0.33f), 0.2f);
                case "CopingTop": return Mat("Stone", new Color(0.4f, 0.36f, 0.46f), 0.15f);
                default: return TownMat("Terrace", name);
            }
        }
        private static Transform _wallsVisual;

        private static Material TownMat(string model, string name)
        {
            if (_townOverride != null)
            {
                var themed = _townOverride(model, name);
                if (themed != null) return themed;
            }
            switch (name)
            {
                case "Plaster": return model == "Shop" ? Mat("ShopPlaster", new Color(0.82f, 0.7f, 0.6f), 0.1f) : Mat("WallPlaster", new Color(0.42f, 0.35f, 0.52f), 0.1f);
                case "Stone": return Mat("Stone", new Color(0.4f, 0.36f, 0.46f), 0.15f);
                case "Coping": return Mat("Coping", new Color(0.27f, 0.24f, 0.33f), 0.2f);
                case "Timber": return WoodDark;
                case "RoofTile": return Mat("RoofTile", new Color(0.66f, 0.27f, 0.22f), 0.25f);
                case "Door": return Mat("Door", new Color(0.45f, 0.26f, 0.15f), 0.2f);
                case "Window": return Mat("WindowGlow", new Color(1f, 0.76f, 0.42f), 0.3f, true, 1.3f);
                case "GateTrim": return Mat("GateArch", new Color(0.75f, 0.3f, 0.2f));
                case "Iron": return Mat("Iron", new Color(0.16f, 0.14f, 0.2f), 0.45f);
                default: return PropMat(name);
            }
        }

        /// <summary>
        /// Covers a box-shaped wall (its collider stays) with 4 m Blender wall sections, scaled to fit
        /// its length, height and thickness exactly.
        /// </summary>
        private static void SkinWall(GameObject wall)
        {
            var box = wall.GetComponent<BoxCollider>();
            if (box == null) return;
            Vector3 size = Vector3.Scale(box.size, wall.transform.lossyScale);
            bool alongX = size.x >= size.z;
            float length = alongX ? size.x : size.z, thickness = alongX ? size.z : size.x;
            int n = Mathf.Max(1, Mathf.RoundToInt(length / 4f));
            float seg = length / n;
            var rot = Quaternion.Euler(0f, alongX ? 0f : 90f, 0f);
            Vector3 dir = alongX ? Vector3.right : Vector3.forward;
            Vector3 baseCenter = wall.transform.position - Vector3.up * size.y * 0.5f;
            if (_wallsVisual == null) { _wallsVisual = new GameObject("WallsVisual").transform; _wallsVisual.SetParent(_env, false); _wallsVisual.gameObject.isStatic = true; }
            int placed = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = baseCenter + dir * (-length / 2 + seg * (i + 0.5f));
                placed += PlaceModel(TownModelPath, "Wall", _wallsVisual, pos, rot, new Vector3(seg / 4f, size.y / 3.4f, thickness / 0.6f), m => TownMat("Wall", m));
            }
            if (placed > 0) ColliderOnly(wall);
        }

        private static GameObject LoadModel(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return null;
            if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation || !importer.generateSecondaryUV)
            {
                importer.generateSecondaryUV = true; // lightmap UVs for the baked lighting
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        /// <summary>Instantiates the "Key__Material" parts of a Blender model under <paramref name="parent"/>.</summary>
        private static int PlaceModel(string path, string key, Transform parent, Vector3 worldPos, Quaternion worldRot, System.Func<string, Material> mats) =>
            PlaceModel(path, key, parent, worldPos, worldRot, Vector3.one, mats);

        private static int PlaceModel(string path, string key, Transform parent, Vector3 worldPos, Quaternion worldRot, Vector3 scale, System.Func<string, Material> mats)
        {
            var model = LoadModel(path);
            if (model == null) return 0;
            int parts = 0;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var bits = mf.name.Split(new[] { "__" }, System.StringSplitOptions.None);
                if (bits.Length != 2 || bits[0] != key) continue;
                var go = new GameObject(mf.name);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(worldPos + worldRot * Vector3.Scale(scale, mf.transform.localPosition), worldRot * mf.transform.localRotation);
                go.transform.localScale = Vector3.Scale(scale, mf.transform.localScale);
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mats(bits[1]);
                go.layer = ShiftLayers.Environment;
                parts++;
            }
            return parts;
        }

        /// <summary>Keeps a generated part's collider but stops it rendering (the Blender model draws instead).</summary>
        private static void ColliderOnly(GameObject go)
        {
            var mr = go.GetComponent<MeshRenderer>();
            var mf = go.GetComponent<MeshFilter>();
            if (mr != null) Object.DestroyImmediate(mr);
            if (mf != null) Object.DestroyImmediate(mf);
        }

        /// <summary>URP material for a material name used in Blender/make_props.py.</summary>
        private static Material PropMat(string name)
        {
            switch (name)
            {
                case "Wood": return Wood;
                case "WoodDark": return WoodDark;
                case "Metal": return Metal;
                case "Cardboard": return Cardboard;
                case "Tape": return Mat("Tape", new Color(0.86f, 0.8f, 0.6f));
                case "Clay": return Clay;
                case "Soil": return Mat("Soil", new Color(0.24f, 0.16f, 0.12f), 0.05f);
                case "Leaf": return Leaf;
                case "Wicker": return Wicker;
                case "Orange": return Mat("Orange", new Color(1f, 0.55f, 0.1f), 0.35f);
                case "Apple": return Mat("Apple", new Color(0.85f, 0.15f, 0.2f), 0.45f);
                case "Lime": return Mat("Lime", new Color(0.55f, 0.85f, 0.2f), 0.35f);
                case "LanternGlow": return Glow;
                case "Ceramic": return Ceramic;
                case "Gold": return Mat("Gold", new Color(1f, 0.78f, 0.32f), 0.7f);
                default: return Mat(name, Color.magenta);
            }
        }

        /// <summary>
        /// Builds a prop's visual from the Blender model (objects named "Prop__Material").
        /// Returns false when the model isn't there, so the primitive fallback is used.
        /// </summary>
        private static bool BuildFromModel(string propKey, Transform parent)
        {
            var importer = AssetImporter.GetAtPath(PropsModelPath) as ModelImporter;
            if (importer == null) return false;
            if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation || !importer.generateSecondaryUV)
            {
                importer.generateSecondaryUV = true; // lightmap UVs for the baked lighting
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PropsModelPath);
            if (model == null) return false;
            int parts = 0;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var bits = mf.name.Split(new[] { "__" }, System.StringSplitOptions.None);
                if (bits.Length != 2 || bits[0] != propKey) continue;
                var go = new GameObject(mf.name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = mf.transform.localPosition;
                go.transform.localRotation = mf.transform.localRotation;
                go.transform.localScale = mf.transform.localScale;
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = PropMat(bits[1]);
                parts++;
            }
            return parts > 0;
        }

        public static DisguiseCatalog BuildDisguises()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<DisguiseCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<DisguiseCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.disguises.Clear();

            foreach (var spec in Specs())
            {
                string file = spec.Name.Replace(" ", "");
                var root = new GameObject("Disguise_" + file);
                // Blender model (Blender/make_props.py); the primitive version is the fallback.
                string modelKey = string.Concat(System.Array.ConvertAll(spec.Name.Split(' '), w => char.ToUpperInvariant(w[0]) + w.Substring(1)));
                if (!BuildFromModel(modelKey, root.transform))
                {
                    Debug.LogWarning($"[SHIFT] No Blender model for {spec.Name} ({modelKey}); using primitives.");
                    spec.Build(root.transform);
                }
                var col = root.AddComponent<BoxCollider>();
                col.size = spec.Size;
                col.center = new Vector3(0f, spec.Size.y * 0.5f, 0f);
                root.AddComponent<DisguiseProp>().DisguiseId = spec.Id;
                MeshMerge.Merge(root, "Disguise_" + file);
                SetLayerRecursive(root, ShiftLayers.Prop);
                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;

                string prefabPath = $"{DisguisePrefabDir}/Disguise_{file}.prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);

                string defPath = $"{DisguiseDataDir}/D{spec.Id:00}_{file}.asset";
                var def = AssetDatabase.LoadAssetAtPath<DisguiseDefinition>(defPath);
                if (def == null)
                {
                    def = ScriptableObject.CreateInstance<DisguiseDefinition>();
                    AssetDatabase.CreateAsset(def, defPath);
                }
                def.id = spec.Id;
                def.displayName = spec.Name;
                def.prefab = prefab;
                def.size = spec.Size;
                def.moveSpeedMultiplier = spec.Speed;
                def.canJump = spec.Jump;
                def.uiColor = spec.Ui;
                EditorUtility.SetDirty(def);
                catalog.disguises.Add(def);
            }

            EditorUtility.SetDirty(catalog);
            var errors = catalog.Validate();
            if (errors.Count > 0) throw new System.InvalidOperationException("Disguise catalog invalid: " + string.Join("; ", errors));
            return catalog;
        }

        // ---------------- player ----------------

        public static GameObject BuildPlayerPrefab(DisguiseCatalog catalog)
        {
            var settings = AssetDatabase.LoadAssetAtPath<MovementSettings>(MovementSettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<MovementSettings>();
                AssetDatabase.CreateAsset(settings, MovementSettingsPath);
            }

            var root = new GameObject("Player");
            var cc = root.AddComponent<CharacterController>();
            cc.radius = settings.bodyRadius;
            cc.height = settings.bodyHeight;
            cc.center = new Vector3(0, settings.bodyHeight * 0.5f, 0);
            cc.slopeLimit = 46f;
            cc.stepOffset = 0.3f;
            cc.skinWidth = 0.04f;

            // Stylized character modelled in Blender (Blender/make_character.py) and animated by CharacterBuilder.
            var human = CharacterBuilder.Create((n, c, smooth) => Mat(n, c, smooth));
            human.transform.SetParent(root.transform, false);

            var disguiseRoot = new GameObject("DisguiseVisual");
            disguiseRoot.transform.SetParent(root.transform, false);

            root.AddComponent<PlayerRoot>();
            var motor = root.AddComponent<PlayerMotor>();
            motor.SetSettings(settings);
            var disguise = root.AddComponent<DisguiseController>();
            disguise.Configure(catalog, human, true, ParticleMat());
            var so = new SerializedObject(disguise);
            so.FindProperty("disguiseRoot").objectReferenceValue = disguiseRoot.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<Interactor>();
            root.AddComponent<FootstepAudio>();

            SetLayerRecursive(root, ShiftLayers.Player);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ---------------- Night Bazaar ----------------

        private static Transform _env, _props;
        private static int _propCount;

        public static void BuildNightBazaar(GameObject playerPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _propCount = 0;
            _terraceVisual = null;
            _wallsVisual = null;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.38f, 0.33f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.32f, 0.22f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.1f, 0.08f, 0.14f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.08f, 0.07f, 0.18f);
            RenderSettings.fogStartDistance = 22f;
            RenderSettings.fogEndDistance = 70f;
            RenderSettings.skybox = null;

            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.6f, 0.66f, 1f);
            moon.intensity = 0.75f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.75f;
            moon.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            // Mixed (Baked Indirect): direct light and shadows stay realtime, so the lighting-shift
            // event can still dim it; only its bounce light is baked.
            moon.lightmapBakeType = LightmapBakeType.Mixed;

            _env = new GameObject("Environment").transform;
            _props = new GameObject("Props").transform;

            BuildGroundAndWalls();
            BuildStreetStalls();
            BuildShops();
            BuildStorageRoom();
            BuildRooftop();
            BuildEscapeGate();
            BuildLanterns();
            BuildShrines();
            ScatterProps();
            BuildMapEvents(moon);
            MergeScene();

            // Player, camera, HUD
            var spawn = new GameObject("SpawnPoint").transform;
            spawn.SetPositionAndRotation(new Vector3(0f, 0f, -16f), Quaternion.identity);
            CreatePlayerRig(playerPrefab, spawn);

            CreateEventSystem();
            new GameObject("Ambience").AddComponent<AmbienceAudio>();
            BakeNavMesh(NavMeshDataPath);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(NightBazaarScene));
            EditorSceneManager.SaveScene(scene, NightBazaarScene);
            BakeLighting(LightingSettingsPath, 1024, 8f, BuildLightProbes);
            EditorSceneManager.SaveScene(scene, NightBazaarScene);
            Debug.Log($"[SHIFT] Night Bazaar built with {_propCount} props.");
        }

        /// <summary>The offline player at the spawn point, the follow camera and the HUD.</summary>
        private static void CreatePlayerRig(GameObject playerPrefab, Transform spawn)
        {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            player.AddComponent<OfflineOnly>(); // online sessions spawn networked players instead

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.05f, 0.15f);
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 90f;
            camGo.AddComponent<AudioListener>();
            var tpc = camGo.AddComponent<ThirdPersonCamera>();
            tpc.SetTarget(player.transform);
            camGo.transform.SetPositionAndRotation(spawn.position + new Vector3(0, 2.6f, -4.4f), Quaternion.Euler(15f, 0f, 0f));

            var proot = player.GetComponent<PlayerRoot>();
            var pso = new SerializedObject(proot);
            pso.FindProperty("lookComponent").objectReferenceValue = tpc;
            pso.ApplyModifiedPropertiesWithoutUndo();

            var hud = new GameObject("HUD");
            hud.AddComponent<TouchInputSource>();
            var gameHud = hud.AddComponent<GameHud>();
            var hso = new SerializedObject(gameHud);
            hso.FindProperty("player").objectReferenceValue = proot;
            hso.ApplyModifiedPropertiesWithoutUndo();
            pso = new SerializedObject(proot);
            pso.FindProperty("inputSourceComponent").objectReferenceValue = hud.GetComponent<TouchInputSource>();
            pso.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void CreateEventSystem()
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>(); // gets default UI actions on enable
        }

        private static GameObject Solid(string name, Vector3 center, Vector3 size, Material mat, Transform parent = null, Quaternion? rot = null)
        {
            var go = Prim(PrimitiveType.Cube, name, parent != null ? parent : _env, center, size, mat, true, rot);
            go.transform.SetPositionAndRotation(center, rot ?? Quaternion.identity); // center is in world space
            go.layer = ShiftLayers.Environment;
            go.isStatic = true;
            return go;
        }

        /// <summary>Visual-only geometry: no collider, so it neither blocks nor shapes the NavMesh.</summary>
        private static GameObject Decor(string name, Vector3 center, Vector3 size, Material mat)
        {
            var go = Prim(PrimitiveType.Cube, name, _env, center, size, mat);
            go.layer = ShiftLayers.Environment;
            go.isStatic = true;
            return go;
        }

        private static void BuildGroundAndWalls()
        {
            var ground = Solid("Ground", new Vector3(0, -0.25f, 0), new Vector3(44f, 0.5f, 44f), Mat("Cobble", new Color(0.2f, 0.19f, 0.27f), 0.15f));
            Decor("StreetPaving", new Vector3(0, 0.005f, 0), new Vector3(6.4f, 0.01f, 44f), Mat("Paving", new Color(0.3f, 0.27f, 0.36f), 0.25f));
            var wall = Mat("Wall", new Color(0.32f, 0.26f, 0.42f));
            const float h = 3.4f, t = 0.6f, half = 22f;
            _wallsVisual = null;
            SkinWall(Solid("Wall_S", new Vector3(0, h / 2, -half), new Vector3(44f + t, h, t), wall));
            SkinWall(Solid("Wall_W", new Vector3(-half, h / 2, 0), new Vector3(t, h, 44f), wall));
            SkinWall(Solid("Wall_E", new Vector3(half, h / 2, 0), new Vector3(t, h, 44f), wall));
            // North wall in two parts around the escape gate (x -2.5..2.5).
            SkinWall(Solid("Wall_N_W", new Vector3(-12.25f, h / 2, half), new Vector3(19.5f + t, h, t), wall));
            SkinWall(Solid("Wall_N_E", new Vector3(12.25f, h / 2, half), new Vector3(19.5f + t, h, t), wall));
        }

        private static readonly Color[] Canopies =
        {
            new Color(0.95f, 0.45f, 0.2f), new Color(0.85f, 0.25f, 0.5f), new Color(0.2f, 0.65f, 0.7f),
            new Color(0.95f, 0.75f, 0.25f), new Color(0.55f, 0.35f, 0.85f), new Color(0.3f, 0.75f, 0.45f),
        };

        private static readonly float[] StallZ = { -15f, -9f, -3.5f, 3.5f, 9f, 15f };
        private static readonly List<Transform> Stalls = new List<Transform>();
        private static readonly List<Light> StreetLights = new List<Light>();

        private static void BuildStreetStalls()
        {
            Stalls.Clear();
            int c = 0;
            foreach (int side in new[] { -1, 1 })
            foreach (float z in StallZ)
            {
                var stall = new GameObject($"Stall_{(side < 0 ? "W" : "E")}_{z:0}").transform;
                stall.SetParent(_env, false);
                stall.position = new Vector3(side * 5.6f, 0f, z);
                Stalls.Add(stall);
                // Stalls move during map events, so they mustn't shape the baked NavMesh.
                stall.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
                // Collision stays simple boxes (counter, posts, awning); the Blender stall is the visual.
                var parts = new List<GameObject>();
                var counter = Solid("Counter", stall.position + new Vector3(0, 0.5f, 0), new Vector3(1.2f, 1f, 3f), Wood, stall);
                counter.isStatic = false;
                parts.Add(counter);
                foreach (var dz in new[] { -1.4f, 1.4f })
                foreach (var dx in new[] { -0.75f, 0.75f })
                    parts.Add(Solid("Post", stall.position + new Vector3(dx, 1.22f, dz), new Vector3(0.12f, 2.44f, 0.12f), WoodDark, stall));
                var canopyMat = Mat("Canopy" + (c % Canopies.Length), Canopies[c % Canopies.Length], 0.1f);
                parts.Add(Solid("Canopy", stall.position + new Vector3(0, 2.7f, 0), new Vector3(2.2f, 0.08f, 3.4f), canopyMat, stall,
                    Quaternion.Euler(0f, 0f, side * 12f)));
                // Model front (+Z) turns to face the street: west stalls look east (+X), east stalls west.
                var facing = Quaternion.Euler(0f, side < 0 ? 90f : -90f, 0f);
                // Each stall sells one fruit (oranges and apples alternate down the street), so its
                // goods share a material and merge into a single draw.
                string fruit = c % 2 == 0 ? "Orange" : "Apple";
                int placed = PlaceModel(MarketModelPath, "Stall", stall, stall.position, facing, m => StallMat(m, canopyMat, fruit));
                if (placed > 0) foreach (var p in parts) ColliderOnly(p);
                c++;
            }
        }

        private static Material StallMat(string name, Material canopy, string fruit)
        {
            switch (name)
            {
                case "Canopy": return canopy;
                case "CanopyStripe": return Mat("CanopyStripe", new Color(0.96f, 0.92f, 0.82f), 0.1f);
                case "Sack": return Wood;        // burlap reads fine in the counter's wood tone; one fewer draw
                case "Orange":
                case "Apple": return PropMat(fruit);
                default: return PropMat(name);
            }
        }

        private static readonly List<Transform> ShopVisuals = new List<Transform>();

        private static void BuildShops()
        {
            ShopVisuals.Clear();
            // All shop visuals share one static root, so they merge into one draw per material.
            var shopsRoot = new GameObject("ShopsVisual").transform;
            shopsRoot.SetParent(_env, false);
            shopsRoot.gameObject.isStatic = true;
            ShopVisuals.Add(shopsRoot);
            var shopMat = Mat("Shop", new Color(0.4f, 0.3f, 0.48f));
            var roof = Mat("ShopRoof", new Color(0.55f, 0.22f, 0.25f));
            // West: two shops north of the cross alley. East: two shops south of it.
            var shops = new (float x, float z)[] { (-15f, 6.5f), (-15f, 15.5f), (15f, -6.5f), (15f, -15.5f) };
            foreach (var (x, z) in shops)
            {
                var body = Solid($"Shop_{x:0}_{z:0}", new Vector3(x, 1.6f, z), new Vector3(9f, 3.2f, 6f), shopMat);
                var roofSlab = Solid($"ShopRoof_{x:0}_{z:0}", new Vector3(x, 3.3f, z), new Vector3(9.4f, 0.2f, 6.4f), roof);
                // Blender shop (timber frame, gable roof, door, lit windows) faces the street; colliders stay.
                var visual = new GameObject($"ShopVisual_{x:0}_{z:0}").transform;
                visual.SetParent(shopsRoot, false);
                visual.gameObject.isStatic = true;
                var facing = Quaternion.Euler(0f, x < 0 ? 90f : -90f, 0f);
                if (PlaceModel(TownModelPath, "Shop", visual, new Vector3(x, 0f, z), facing, m => TownMat("Shop", m)) > 0)
                {
                    ColliderOnly(body);
                    ColliderOnly(roofSlab);
                }
                // Glowing sign between the door and the window.
                Decor($"ShopSign_{x:0}_{z:0}", new Vector3(x - Mathf.Sign(x) * 4.56f, 2.78f, z), new Vector3(0.08f, 0.45f, 1.5f), Glow);
            }
        }

        private static void BuildStorageRoom()
        {
            // North-east room: x 11..21, z 9..21, doorway on its west wall facing the alley.
            var mat = Mat("Storage", new Color(0.36f, 0.3f, 0.3f));
            const float h = 3.2f, t = 0.3f;
            SkinWall(Solid("Storage_S", new Vector3(16.35f, h / 2, 9f), new Vector3(10.7f, h, t), mat));
            SkinWall(Solid("Storage_W_S", new Vector3(11f, h / 2, 12.2f), new Vector3(t, h, 6.4f), mat));
            SkinWall(Solid("Storage_W_N", new Vector3(11f, h / 2, 19.15f), new Vector3(t, h, 5.1f), mat));
            Solid("Storage_Lintel", new Vector3(11f, 2.85f, 16f), new Vector3(t, 0.7f, 1.2f), Mat("Stone", new Color(0.4f, 0.36f, 0.46f), 0.15f));
            var storageRoof = Solid("Storage_Roof", new Vector3(16.35f, h + 0.1f, 15.35f), new Vector3(10.9f, 0.2f, 13f), Mat("ShopRoof", new Color(0.55f, 0.22f, 0.25f)));
            if (PlaceModel(TerraceModelPath, "FlatRoof", TerraceVisual, storageRoof.transform.position, MapAxes, TerraceMat) > 0)
                ColliderOnly(storageRoof);

            // Door in the 1.2 m gap (z 15.4..16.6), hinge at the south jamb.
            var frame = new GameObject("StorageDoor").transform;
            frame.SetParent(_env, false);
            frame.SetPositionAndRotation(new Vector3(11f, 0f, 15.35f), Quaternion.Euler(0f, -90f, 0f));
            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(frame, false);
            var leaf = Solid("Leaf", Vector3.zero, new Vector3(1.15f, 2.3f, 0.1f), WoodDark, hinge);
            leaf.transform.localPosition = new Vector3(0.6f, 1.15f, 0f);
            leaf.transform.localRotation = Quaternion.identity;
            leaf.isStatic = false;
            // Trigger volume across the doorway so the door stays reachable from both sides, open or shut.
            var reach = new GameObject("InteractVolume");
            reach.transform.SetParent(frame, false);
            reach.transform.localPosition = new Vector3(0.6f, 1.1f, 0f);
            reach.layer = 2; // Ignore Raycast: not solid, not baked into the NavMesh
            var trigger = reach.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.2f, 2.2f, 1.6f);
            var door = frame.gameObject.AddComponent<Door>();
            door.Configure(hinge, new Vector3(1.2f, 2.3f, 0.1f));
            // Door leaf must not carve the NavMesh as a wall.
            leaf.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            EnsureDoorLink(frame);
        }

        private static void BuildRooftop()
        {
            // South-west raised platform (x -21..-13, z -21..-14) at 2.4 m, ramp up from the north.
            var stone = Mat("Rooftop", new Color(0.42f, 0.34f, 0.5f));
            var platform = Solid("Rooftop", new Vector3(-17.35f, 1.2f, -17.85f), new Vector3(8.7f, 2.4f, 7.7f), stone);
            const float rise = 2.4f, run = 6f;
            float len = Mathf.Sqrt(rise * rise + run * run);
            float angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            var ramp = Solid("Ramp", new Vector3(-15f, rise / 2f - 0.12f, -14f + run / 2f), new Vector3(2.4f, 0.25f, len + 0.2f), WoodDark, null,
                Quaternion.Euler(angle, 0f, 0f));
            // Railing on the platform's open edges (leaves the ramp gap).
            var rail = Mat("Rail", new Color(0.25f, 0.2f, 0.3f));
            var rails = new[]
            {
                Solid("Rail_E", new Vector3(-13.05f, 2.85f, -17.85f), new Vector3(0.1f, 0.9f, 7.7f), rail),
                Solid("Rail_N_W", new Vector3(-18.95f, 2.85f, -14.05f), new Vector3(5.5f, 0.9f, 0.1f), rail),
                Solid("Rail_N_E", new Vector3(-13.4f, 2.85f, -14.05f), new Vector3(0.8f, 0.9f, 0.1f), rail),
            };
            // Blender terrace (stone walls, piers, plank deck, railings, lanterns) and plank ramp; colliders stay.
            if (PlaceModel(TerraceModelPath, "Terrace", TerraceVisual, new Vector3(-17.35f, 0f, -17.85f), MapAxes, TerraceMat) > 0)
            {
                ColliderOnly(platform);
                foreach (var r in rails) ColliderOnly(r);
            }
            if (PlaceModel(TerraceModelPath, "Ramp", TerraceVisual, ramp.transform.position, ramp.transform.rotation * MapAxes, TerraceMat) > 0)
                ColliderOnly(ramp);
        }

        private static void BuildEscapeGate()
        {
            var gate = new GameObject("EscapeGate").transform;
            gate.SetParent(_env, false);
            gate.position = new Vector3(0f, 0f, 22f);
            var pillar = Mat("GatePillar", new Color(0.45f, 0.35f, 0.25f));
            var pillarW = Solid("Pillar_W", new Vector3(-2.8f, 2f, 22f), new Vector3(0.8f, 4f, 0.8f), pillar, gate);
            var pillarE = Solid("Pillar_E", new Vector3(2.8f, 2f, 22f), new Vector3(0.8f, 4f, 0.8f), pillar, gate);
            var arch = Solid("Arch", new Vector3(0f, 4.2f, 22f), new Vector3(6.4f, 0.6f, 0.9f), Mat("GateArch", new Color(0.75f, 0.3f, 0.2f)), gate);
            // Blender gate: stone pillars with lanterns and a voussoir arch, facing into the market.
            if (PlaceModel(TownModelPath, "Gate", gate, new Vector3(0f, 0f, 22f), Quaternion.Euler(0f, 180f, 0f), m => TownMat("Gate", m)) > 0)
            {
                ColliderOnly(pillarW);
                ColliderOnly(pillarE);
                ColliderOnly(arch);
            }
            // Bars close the gate until the escape phase.
            // Unscaled group holding the bars' collider and their Blender model side by side; the gate
            // toggles the group, so opening it removes both.
            var barsGroup = new GameObject("GateBars (closed)");
            barsGroup.transform.SetParent(gate, false);
            barsGroup.transform.position = new Vector3(0f, 0f, 22f);
            var bars = Solid("GateBarsCollider", new Vector3(0f, 1.6f, 22f), new Vector3(4.8f, 3.2f, 0.2f), Mat("GateBars", new Color(0.2f, 0.2f, 0.25f), 0.6f), barsGroup.transform);
            if (PlaceModel(TownModelPath, "GateBars", barsGroup.transform, new Vector3(0f, 0f, 22f), Quaternion.Euler(0f, 180f, 0f), m => TownMat("GateBars", m)) > 0)
                ColliderOnly(bars);
            bars.isStatic = false;
            // Bars mustn't carve the NavMesh: the way out exists, it's just locked.
            bars.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

            // Exit courtyard beyond the gate (z 22..27), walled, with the escape zone at its far end.
            var court = Mat("Courtyard", new Color(0.28f, 0.24f, 0.34f), 0.2f);
            Solid("Courtyard_Ground", new Vector3(0f, -0.25f, 24.8f), new Vector3(5.6f, 0.5f, 5f), court, gate);
            var wall = Mat("Wall", new Color(0.32f, 0.26f, 0.42f));
            SkinWall(Solid("Courtyard_W", new Vector3(-3.1f, 1.7f, 24.8f), new Vector3(0.6f, 3.4f, 5f), wall, gate));
            SkinWall(Solid("Courtyard_E", new Vector3(3.1f, 1.7f, 24.8f), new Vector3(0.6f, 3.4f, 5f), wall, gate));
            SkinWall(Solid("Courtyard_N", new Vector3(0f, 1.7f, 27.6f), new Vector3(6.8f, 3.4f, 0.6f), wall, gate));
            Decor("EscapeGlow", new Vector3(0f, 0.02f, 25.6f), new Vector3(4.6f, 0.02f, 2.6f), Mat("EscapeGlow", new Color(0.4f, 1f, 0.7f), 0.1f, true, 1.5f));

            var zoneGo = new GameObject("EscapeZone");
            zoneGo.transform.SetParent(gate, false);
            zoneGo.transform.position = new Vector3(0f, 1f, 25.6f);
            zoneGo.layer = 2; // Ignore Raycast
            var zone = zoneGo.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.size = new Vector3(5f, 2.4f, 3.2f);

            var beacon = new GameObject("Beacon").AddComponent<Light>();
            beacon.transform.SetParent(gate, false);
            beacon.transform.position = new Vector3(0f, 3.5f, 24.5f);
            beacon.type = LightType.Point;
            beacon.color = new Color(0.45f, 1f, 0.7f);
            beacon.range = 10f;
            beacon.intensity = 3f;
            beacon.shadows = LightShadows.None;

            gate.gameObject.AddComponent<EscapeGate>().Configure(barsGroup, zone, beacon);
        }

        private static void BuildLanterns()
        {
            var poleMat = WoodDark;
            var parent = new GameObject("Lanterns").transform;
            parent.SetParent(_env, false);
            for (float z = -18f; z <= 18f; z += 6f)
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 p = new Vector3(side * 2.9f, 0f, z + (side > 0 ? 3f : 0f));
                if (Mathf.Abs(p.z) < 1.6f || p.z > 19.5f) continue; // keep the cross alley and gate clear
                var pole = Solid("Pole", p + new Vector3(0, 1.6f, 0), new Vector3(0.12f, 3.2f, 0.12f), poleMat, parent);
                if (PlaceModel(MarketModelPath, "LampPost", parent, p, Quaternion.identity,
                        m => m == "Iron" ? Mat("Iron", new Color(0.16f, 0.14f, 0.2f), 0.45f) : PropMat(m)) > 0)
                    ColliderOnly(pole);
                else
                    Prim(PrimitiveType.Sphere, "Lamp", parent, p + new Vector3(0, 3.25f, 0), Vector3.one * 0.45f, Glow).isStatic = true;
            }
            // Festoon strings across the street: sagging wire with coloured bulbs (visual only, no colliders).
            var bulbColors = new[] { new Color(1f, 0.7f, 0.3f), new Color(1f, 0.45f, 0.55f), new Color(0.55f, 0.85f, 1f), new Color(0.75f, 1f, 0.5f) };
            var wire = Mat("Wire", new Color(0.08f, 0.06f, 0.1f));
            for (float z = -15f; z <= 15f; z += 6f)
            {
                if (Mathf.Abs(z) < 1.6f) continue;
                Vector3 a = new Vector3(-2.9f, 3.15f, z), b = new Vector3(2.9f, 3.15f, z + 3f);
                const int bulbs = 9;
                Vector3 prev = a;
                for (int i = 1; i <= bulbs + 1; i++)
                {
                    float t = i / (float)(bulbs + 1);
                    Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * (0.7f * 4f * t * (1f - t));
                    Vector3 mid = (prev + p) * 0.5f;
                    var seg = Prim(PrimitiveType.Cube, "Wire", parent, mid, new Vector3(0.025f, 0.025f, Vector3.Distance(prev, p)), wire, false, Quaternion.LookRotation(p - prev));
                    seg.isStatic = true;
                    if (i <= bulbs)
                    {
                        var c = bulbColors[i % bulbColors.Length];
                        var bulb = Prim(PrimitiveType.Sphere, "Bulb", parent, p + Vector3.down * 0.06f, Vector3.one * 0.13f, Mat("Bulb" + (i % bulbColors.Length), c, 0.1f, true, 1.6f));
                        bulb.isStatic = true;
                    }
                    prev = p;
                }
            }

            StreetLights.Clear();
            // A few real lights for warm pools on the street (no shadows: mobile budget).
            foreach (float z in new[] { -13f, -4.5f, 4.5f, 13f })
            {
                var l = new GameObject("StreetLight").AddComponent<Light>();
                l.transform.SetParent(parent, false);
                l.type = LightType.Point;
                l.color = new Color(1f, 0.66f, 0.3f);
                l.range = 9f;
                l.intensity = 2.2f;
                l.shadows = LightShadows.None;
                l.transform.position = new Vector3(0f, 3.2f, z);
                StreetLights.Add(l);
            }
        }

        private static void BuildShrines()
        {
            var places = new (string name, Vector3 pos)[]
            {
                ("Shrine_Alley", new Vector3(9.5f, 0f, 0f)),
                ("Shrine_Rooftop", new Vector3(-19.5f, 2.4f, -19.5f)),
                ("Shrine_Storage", new Vector3(19.5f, 0f, 19.5f)),
            };
            var stone = Mat("ShrineStone", new Color(0.5f, 0.45f, 0.55f));
            var glass = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_ShrineGlass.mat");
            if (glass == null)
            {
                glass = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(glass, $"{MatDir}/M_ShrineGlass.mat");
            }
            glass.SetColor("_BaseColor", new Color(0.55f, 0.45f, 0.3f));
            glass.EnableKeyword("_EMISSION");
            glass.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(glass);

            foreach (var (name, pos) in places)
            {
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
                var station = root.gameObject.AddComponent<HoldStation>();
                station.Configure("Lantern shrine", 3f, bowl.GetComponent<Renderer>(), light);
            }
        }

        private static readonly Dictionary<byte, GameObject> PropPrefabs = new Dictionary<byte, GameObject>();

        private static void Place(byte id, Vector3 pos, float yaw, Transform parent = null)
        {
            if (!PropPrefabs.TryGetValue(id, out var prefab))
            {
                var catalog = AssetDatabase.LoadAssetAtPath<DisguiseCatalog>(CatalogPath);
                prefab = catalog.Get(id).prefab;
                PropPrefabs[id] = prefab;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent != null ? parent : _props);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.isStatic = parent == null;
            _propCount++;
        }

        private static void ScatterProps()
        {
            PropPrefabs.Clear();
            // Beside every stall: one item on the street side, one tucked behind.
            byte[] front = { 7, 1, 9, 6, 2, 10, 8, 1, 7, 9, 6, 3 };
            byte[] back = { 3, 9, 1, 4, 3, 1, 9, 2, 1, 5, 3, 9 };
            int i = 0;
            foreach (int side in new[] { -1, 1 })
            foreach (float z in StallZ)
            {
                // These ride with their stall when it moves.
                Place(front[i], new Vector3(side * 4.55f, 0f, z + 1.95f), i * 37f, Stalls[i]);
                Place(back[i], new Vector3(side * 7.0f, 0f, z - 1.0f), i * 53f, Stalls[i]);
                i++;
            }
            // Café corner on the cross alley.
            Place(5, new Vector3(-8.5f, 0f, 0.6f), 0f);
            Place(4, new Vector3(-8.5f, 0f, -0.4f), 180f);
            Place(4, new Vector3(-9.4f, 0f, 0.6f), 90f);
            Place(6, new Vector3(-10.8f, 0f, 1.3f), 0f);
            // Storage room stock.
            Place(9, new Vector3(13.0f, 0f, 20.0f), 0f);
            Place(9, new Vector3(14.0f, 0f, 20.0f), 10f);
            Place(3, new Vector3(16.5f, 0f, 19.6f), 0f);
            Place(2, new Vector3(18.0f, 0f, 17.0f), 30f);
            Place(1, new Vector3(13.0f, 0f, 11.0f), 0f);
            Place(1, new Vector3(14.0f, 0f, 11.2f), 0f);
            Place(5, new Vector3(18.5f, 0f, 12.5f), 90f);
            // Rooftop.
            Place(1, new Vector3(-20.0f, 2.4f, -16.0f), 0f);
            Place(8, new Vector3(-16.0f, 2.4f, -20.0f), 0f);
            Place(6, new Vector3(-14.0f, 2.4f, -20.0f), 0f);
            // Corridors behind the shops and along the walls.
            Place(9, new Vector3(-9.8f, 0f, 11.0f), 15f);
            Place(2, new Vector3(-10.6f, 0f, 19.5f), 40f);
            Place(10, new Vector3(10.6f, 0f, -11.0f), 0f);
            Place(1, new Vector3(10.5f, 0f, -19.5f), 0f);
            Place(7, new Vector3(20.5f, 0f, 0.5f), 0f);
            Place(3, new Vector3(-20.6f, 0f, 4.0f), 20f);
        }

        private static void BuildMapEvents(Light moon)
        {
            foreach (var st in Stalls) foreach (var t in st.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = false;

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
            var go = new GameObject("MapEvents");
            var director = go.AddComponent<MapEventDirector>();
            director.Configure(StreetLights.ToArray(), moon, Stalls.ToArray(),
                Object.FindObjectsByType<Door>(FindObjectsInactive.Include),
                SortedShrines(),
                new[] { new Vector3(16f, 0f, 15f), new Vector3(-9f, 0f, 0.5f), new Vector3(-17.4f, 2.4f, -17.9f), new Vector3(13f, 0f, 0f) },
                zone.transform, zoneLight);
        }

        /// <summary>Merges rendering of the generated scene geometry (colliders untouched).</summary>
        private static void MergeScene()
        {
            int i = 0;
            foreach (var st in Stalls)
            {
                var props = new List<Transform>();
                foreach (var p in st.GetComponentsInChildren<DisguiseProp>(true)) props.Add(p.transform);
                MeshMerge.Merge(st.gameObject, "Stall_" + i++, ShadowCastingMode.On, props.ToArray());
                // Small goods and the white awning stripes don't need their own shadow pass
                // (the coloured stripes still cast a striped shadow): saves 4 draws per stall.
                foreach (var r in st.GetComponentsInChildren<MeshRenderer>())
                    if (r.name.StartsWith("Merged_") && (r.name.Contains("Orange") || r.name.Contains("Apple") || r.name.Contains("CanopyStripe")))
                        r.shadowCastingMode = ShadowCastingMode.Off;
            }
            var lanterns = GameObject.Find("Lanterns");
            if (lanterns != null)
            {
                var lights = new List<Transform>();
                foreach (var l in lanterns.GetComponentsInChildren<Light>(true)) lights.Add(l.transform);
                lanterns.isStatic = true; // the bulb strings are lightmapped and light the street in the bake
                MeshMerge.Merge(lanterns, "Lanterns", ShadowCastingMode.Off, lights.ToArray());
            }
            if (_wallsVisual != null) MeshMerge.Merge(_wallsVisual.gameObject, "Walls", ShadowCastingMode.On);
            if (_terraceVisual != null) MeshMerge.Merge(_terraceVisual.gameObject, "Terrace", ShadowCastingMode.On);
            int si = 0;
            foreach (var sv in ShopVisuals)
            {
                MeshMerge.Merge(sv.gameObject, "Shops_" + si++, ShadowCastingMode.On);
                // Glowing windows and flat doors sit on the walls: no separate shadow pass needed.
                foreach (var r in sv.GetComponentsInChildren<MeshRenderer>())
                    if (r.name.Contains("WindowGlow") || r.name.Contains("M_Door")) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            var gate = GameObject.Find("EscapeGate");
            if (gate != null)
            {
                var bars = gate.transform.Find("GateBars (closed)");
                gate.isStatic = true; // arch and courtyard are lightmapped; the bars move and use probes
                MeshMerge.Merge(gate, "EscapeGate", ShadowCastingMode.On, bars, gate.transform.Find("Beacon"), gate.transform.Find("EscapeZone"));
            }
        }

        private static HoldStation[] SortedShrines()
        {
            var s = Object.FindObjectsByType<HoldStation>(FindObjectsInactive.Include);
            System.Array.Sort(s, (a, b) => string.CompareOrdinal(a.name, b.name));
            return s;
        }

        public const string LightingSettingsPath = Root + "/Scenes/NightBazaar/NightBazaarLighting.lighting";

        /// <summary>
        /// Bakes indirect light, ambient occlusion and the glow of emissive bulbs/windows into
        /// lightmaps for static geometry, plus light probes for moving things (players, stalls,
        /// props). Every light the map events change stays realtime; the moon is Mixed so its
        /// direct light and shadows stay realtime too.
        /// </summary>
        private static void BakeLighting(string settingsPath, int maxSize, float resolution, System.Action buildProbes)
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.lightmapBakeType != LightmapBakeType.Mixed) l.lightmapBakeType = LightmapBakeType.Realtime;

            int lightmapped = 0, probeLit = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                var mf = r.GetComponent<MeshFilter>();
                bool hasUv2 = mf != null && mf.sharedMesh != null && mf.sharedMesh.uv2 != null && mf.sharedMesh.uv2.Length > 0;
                if ((flags & StaticEditorFlags.ContributeGI) != 0 && hasUv2 && r.gameObject.activeInHierarchy)
                {
                    r.receiveGI = ReceiveGI.Lightmaps;
                    lightmapped++;
                }
                else
                {
                    // Static parts without lightmap UVs still block and bounce light but read the probes.
                    r.receiveGI = ReceiveGI.LightProbes;
                    if ((flags & StaticEditorFlags.ContributeGI) == 0) r.lightProbeUsage = LightProbeUsage.BlendProbes;
                    probeLit++;
                }
            }
            buildProbes();

            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(settingsPath);
            if (ls == null)
            {
                ls = new LightingSettings { name = System.IO.Path.GetFileNameWithoutExtension(settingsPath) };
                AssetDatabase.CreateAsset(ls, settingsPath);
            }
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU; // falls back to CPU when no GPU
            ls.lightmapResolution = resolution;
            ls.lightmapPadding = 2;
            ls.lightmapMaxSize = maxSize;
            ls.directionalityMode = LightmapsMode.NonDirectional; // cheaper on mobile
            ls.lightmapCompression = LightmapCompression.NormalQuality;
            ls.ao = true;
            ls.aoMaxDistance = 1.2f;
            ls.aoExponentIndirect = 0.6f;
            ls.aoExponentDirect = 0f;
            ls.directSampleCount = 32;
            ls.indirectSampleCount = 256;
            ls.environmentSampleCount = 256;
            ls.maxBounces = 2;
            ls.indirectScale = 2f; // keeps overall brightness level with the old realtime ambient (AO darkens corners)
            ls.filteringMode = LightingSettings.FilterMode.Auto;
            EditorUtility.SetDirty(ls);
            Lightmapping.lightingSettings = ls;

            Lightmapping.Clear();
            var t0 = System.DateTime.Now;
            if (!Lightmapping.Bake()) throw new System.InvalidOperationException("Lightmap bake failed.");
            Debug.Log($"[SHIFT] Lighting baked in {(System.DateTime.Now - t0).TotalSeconds:F0}s: {LightmapSettings.lightmaps.Length} lightmap(s), " +
                      $"{lightmapped} lightmapped renderers, {probeLit} probe-lit, {LightmapSettings.lightProbes?.count ?? 0} probes.");
        }

        /// <summary>A probe grid over the walkable area at standing heights, skipping points inside solid geometry.</summary>
        private static void BuildLightProbes()
        {
            Physics.SyncTransforms();
            var positions = new List<Vector3>();
            int mask = 1 << ShiftLayers.Environment;
            for (float x = -21f; x <= 21.01f; x += 3f)
            for (float z = -21f; z <= 27.01f; z += 3f)
            {
                if (z > 22f && Mathf.Abs(x) > 3f) continue; // only the gate courtyard lies north of the wall
                foreach (float y in new[] { 0.6f, 2.2f, 4.2f })
                {
                    var p = new Vector3(x, y, z);
                    if (!Physics.CheckSphere(p, 0.2f, mask, QueryTriggerInteraction.Ignore)) positions.Add(p);
                }
            }
            // Extra layer on the rooftop terrace (deck at 2.4 m).
            for (float x = -21f; x <= -14f; x += 2.5f)
            for (float z = -21f; z <= -14.5f; z += 2.5f)
            {
                var p = new Vector3(x, 3.1f, z);
                if (!Physics.CheckSphere(p, 0.2f, mask, QueryTriggerInteraction.Ignore)) positions.Add(p);
            }
            var go = new GameObject("LightProbes");
            go.AddComponent<LightProbeGroup>().probePositions = positions.ToArray();
        }

        private static void BakeNavMesh(string navMeshDataPath)
        {
            var go = new GameObject("NavMesh");
            var surface = go.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = (1 << ShiftLayers.Environment) | (1 << ShiftLayers.Prop);
            surface.BuildNavMesh();
            if (surface.navMeshData == null) throw new System.InvalidOperationException("NavMesh bake produced no data.");
            AssetDatabase.DeleteAsset(navMeshDataPath);
            AssetDatabase.CreateAsset(surface.navMeshData, navMeshDataPath);
        }
    }
}
