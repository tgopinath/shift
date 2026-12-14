using System.IO;
using System.Text.RegularExpressions;
using Fusion;
using Shift.Abilities;
using Shift.Core;
using Shift.Match;
using Shift.Networking.Fusion;
using UnityEditor;
using UnityEngine;

namespace Shift.Editor
{
    /// <summary>
    /// Phase 3 network content: the networked player and session prefabs, the Resources asset the
    /// service loads, and the Fusion project settings SHIFT relies on (woven assemblies, player count).
    /// The Photon SDK folder is git-ignored, so these settings are re-applied here, not committed.
    /// </summary>
    public static class NetworkContentBuilder
    {
        private const string Root = ShiftProjectSetup.Root;
        private const string NetPrefabDir = Root + "/Prefabs/Network";
        private const string NetPlayerPath = NetPrefabDir + "/NetworkPlayer.prefab";
        private const string SessionPath = NetPrefabDir + "/SessionState.prefab";
        private const string SmokePath = NetPrefabDir + "/SmokeCloud.prefab";
        private const string DevicePath = NetPrefabDir + "/PlacedDevice.prefab";
        private const string DecoyPath = NetPrefabDir + "/DecoyProp.prefab";
        private const string AbilityDir = Root + "/ScriptableObjects/Abilities";
        private const string FxMaterialPath = Root + "/Art/Materials/M_AbilityFx.mat";
        private const string ContentPath = Root + "/Resources/" + NetworkContent.ResourcePath + ".asset";
        private const string FusionConfigPath = "Assets/Photon/Fusion/Resources/NetworkProjectConfig.fusion";

        public static readonly string[] WovenAssemblies = { "Assembly-CSharp", "Assembly-CSharp-firstpass", "Shift.Networking.Fusion" };

        [MenuItem("SHIFT/Build Network Content")]
        public static void BuildAll()
        {
            ApplyFusionConfig();
            Directory.CreateDirectory(NetPrefabDir);
            Directory.CreateDirectory(Path.GetDirectoryName(ContentPath));

            var netPlayer = BuildNetworkPlayer();
            var session = BuildSessionPrefab();
            var smoke = BuildSmokePrefab();
            var device = BuildSimplePrefab<PlacedDevice>("PlacedDevice", DevicePath);
            var decoy = BuildSimplePrefab<DecoyProp>("DecoyProp", DecoyPath);
            var abilities = BuildAbilities();
            var fx = BuildFxMaterial();

            var content = AssetDatabase.LoadAssetAtPath<NetworkContent>(ContentPath);
            if (content == null)
            {
                content = ScriptableObject.CreateInstance<NetworkContent>();
                AssetDatabase.CreateAsset(content, ContentPath);
            }
            content.playerPrefab = netPlayer;
            content.sessionPrefab = session;
            content.titleSceneBuildIndex = 0;
            content.gameSceneBuildIndex = 1;
            content.maxPlayers = 16;
            content.minPlayersToStart = 2;
            content.matchSettings = AssetDatabase.LoadAssetAtPath<MatchSettings>(ShiftProjectSetup.MatchSettingsPath);
            content.smokePrefab = smoke;
            content.devicePrefab = device;
            content.decoyPrefab = decoy;
            content.abilities = abilities;
            content.fxMaterial = fx;
            EditorUtility.SetDirty(content);
            AssetDatabase.SaveAssets();
            Debug.Log("[SHIFT] Network content built.");
        }

        /// <summary>Weave SHIFT's network assembly and allow 16 players by default.</summary>
        public static void ApplyFusionConfig()
        {
            if (!File.Exists(FusionConfigPath))
                throw new FileNotFoundException("Fusion is not imported (NetworkProjectConfig missing). Import the Fusion 2.1 SDK first.");
            string json = File.ReadAllText(FusionConfigPath);
            string list = "[\n        " + string.Join(",\n        ", System.Array.ConvertAll(WovenAssemblies, a => "\"" + a + "\"")) + "\n    ]";
            json = Regex.Replace(json, "\"AssembliesToWeave\"\\s*:\\s*\\[[^\\]]*\\]", "\"AssembliesToWeave\": " + list);
            json = Regex.Replace(json, "\"PlayerCount\"\\s*:\\s*\\d+", "\"PlayerCount\": 16");
            File.WriteAllText(FusionConfigPath, json);
            AssetDatabase.ImportAsset(FusionConfigPath, ImportAssetOptions.ForceUpdate);
        }

        private static GameObject BuildNetworkPlayer()
        {
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/Players/Player.prefab");
            if (basePrefab == null) throw new FileNotFoundException("Player prefab missing; run Build Phase 2 Content first.");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "NetworkPlayer";
            go.AddComponent<NetworkObject>();
            go.AddComponent<NetworkCharacterController>(); // replicated, interpolated transform for a CharacterController
            go.AddComponent<Shift.Networking.Fusion.NetworkPlayer>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, NetPlayerPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject BuildSimplePrefab<T>(string name, string path) where T : Component
        {
            var go = new GameObject(name);
            go.AddComponent<NetworkObject>();
            go.AddComponent<T>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject BuildSmokePrefab()
        {
            var go = new GameObject("SmokeCloud");
            go.AddComponent<NetworkObject>();
            go.AddComponent<SmokeCloud>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, SmokePath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static AbilityDefinition Ability(string file, AbilityKind kind, string name, Team team, float cooldown, float duration, float radius, float fuzz)
        {
            Directory.CreateDirectory(AbilityDir);
            string path = $"{AbilityDir}/{file}.asset";
            var a = AssetDatabase.LoadAssetAtPath<AbilityDefinition>(path);
            if (a == null) { a = ScriptableObject.CreateInstance<AbilityDefinition>(); AssetDatabase.CreateAsset(a, path); }
            a.kind = kind; a.displayName = name; a.team = team;
            a.cooldownSeconds = cooldown; a.durationSeconds = duration; a.radius = radius; a.fuzz = fuzz;
            EditorUtility.SetDirty(a);
            return a;
        }

        private static AbilitySet BuildAbilities()
        {
            var echo = Ability("EchoScanner", AbilityKind.EchoScanner, "Echo Scanner", Team.Seeker, 15f, 3f, 10f, 1.5f);
            var freeze = Ability("FreezeTrap", AbilityKind.FreezeTrap, "Freeze Trap", Team.Seeker, 30f, 3f, 1.2f, 0f);
            var motion = Ability("MotionDetector", AbilityKind.MotionDetector, "Motion Detector", Team.Seeker, 35f, 0f, 5f, 0f);
            var smoke = Ability("SmokeBomb", AbilityKind.SmokeBomb, "Smoke Bomb", Team.Hider, 25f, 6f, 2.6f, 0f);
            var decoy = Ability("Decoy", AbilityKind.Decoy, "Decoy", Team.Hider, 30f, 15f, 0f, 0f);
            var speed = Ability("SpeedBoost", AbilityKind.SpeedBoost, "Speed Boost", Team.Hider, 20f, 3f, 0f, 0f);
            string path = $"{AbilityDir}/AbilitySet.asset";
            var set = AssetDatabase.LoadAssetAtPath<AbilitySet>(path);
            if (set == null) { set = ScriptableObject.CreateInstance<AbilitySet>(); AssetDatabase.CreateAsset(set, path); }
            set.seekerAbilities = new System.Collections.Generic.List<AbilityDefinition> { echo, freeze, motion };
            set.hiderAbilities = new System.Collections.Generic.List<AbilityDefinition> { smoke, decoy, speed };
            EditorUtility.SetDirty(set);
            return set;
        }

        private static Material BuildFxMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(FxMaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(mat, FxMaterialPath);
            }
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildSessionPrefab()
        {
            var go = new GameObject("SessionState");
            go.AddComponent<NetworkObject>();
            go.AddComponent<Shift.Networking.Fusion.SessionState>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, SessionPath);
            Object.DestroyImmediate(go);
            return prefab;
        }
    }
}
