using System.IO;
using Shift.Match;
using Shift.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Shift.Editor
{
    /// <summary>
    /// Re-runnable project setup: player settings, default config assets and the Bootstrap test
    /// scene. Run from the menu (SHIFT ▸ Setup Project) or batch mode (Tools/unity.sh setup).
    /// </summary>
    public static class ShiftProjectSetup
    {
        public const string Root = "Assets/_Shift";
        public const string BootstrapScene = Root + "/Scenes/Bootstrap/Bootstrap.unity";
        public const string MatchSettingsPath = Root + "/ScriptableObjects/MatchSettings/DefaultMatchSettings.asset";
        public const string Version = "0.7.5";
        public const int VersionCode = 12;

        [MenuItem("SHIFT/Setup Project")]
        public static void SetupAll()
        {
            ApplyPlayerSettings();
            EnsureMatchSettings();
            ContentBuilder.EnsureLayers();
            ContentBuilder.BuildAll();
            NetworkContentBuilder.BuildAll();
            CreateBootstrapScene();
            ApplyBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[SHIFT] Project setup complete.");
        }

        public static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "BANIANTREEE";
            PlayerSettings.productName = "SHIFT";
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.baniantreee.shift");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.baniantreee.shift");

            PlayerSettings.Android.bundleVersionCode = VersionCode;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });

            // Third-person action game: landscape only, either way up.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            PlayerSettings.runInBackground = true; // keeps the network tick alive briefly when backgrounded
            PlayerSettings.colorSpace = ColorSpace.Linear;
        }

        public static MatchSettings EnsureMatchSettings()
        {
            var existing = AssetDatabase.LoadAssetAtPath<MatchSettings>(MatchSettingsPath);
            if (existing != null) return existing;
            var asset = ScriptableObject.CreateInstance<MatchSettings>();
            AssetDatabase.CreateAsset(asset, MatchSettingsPath);
            return asset;
        }

        public static void CreateBootstrapScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.06f, 0.16f); // deep navy night sky
            cam.fieldOfView = 55f;
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 6f, -10f), Quaternion.Euler(28f, 0f, 0f));

            // Moonlight
            var lightGo = new GameObject("Moonlight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.62f, 0.66f, 1f);
            light.intensity = 0.9f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.18f, 0.36f);

            // Greybox ground and a few market props, so the scene reads on a phone.
            var ground = Mat("Ground", new Color(0.22f, 0.2f, 0.3f));
            var crate = Mat("Crate", new Color(0.78f, 0.52f, 0.28f));
            var lantern = Mat("Lantern", new Color(1f, 0.72f, 0.25f), emissive: true);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Ground";
            floor.transform.localScale = new Vector3(4f, 1f, 4f);
            floor.GetComponent<Renderer>().sharedMaterial = ground;
            floor.isStatic = true;

            var props = new GameObject("Props");
            for (int i = 0; i < 6; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = "Crate_" + i;
                c.transform.SetParent(props.transform);
                c.transform.position = new Vector3(-5f + i * 2f, 0.5f, 2f + (i % 2) * 1.5f);
                c.transform.rotation = Quaternion.Euler(0f, i * 17f, 0f);
                c.GetComponent<Renderer>().sharedMaterial = crate;
                c.isStatic = true;

                var l = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                l.name = "Lantern_" + i;
                l.transform.SetParent(props.transform);
                l.transform.position = new Vector3(-5f + i * 2f, 2.6f, 2.8f);
                l.transform.localScale = Vector3.one * 0.4f;
                Object.DestroyImmediate(l.GetComponent<Collider>());
                l.GetComponent<Renderer>().sharedMaterial = lantern;
            }

            // Status overlay (legacy uGUI Text: needs no font import in batch mode).
            var canvasGo = new GameObject("StatusCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var textGo = new GameObject("StatusText");
            textGo.transform.SetParent(canvasGo.transform, false);
            var rt = textGo.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-30f, 20f);
            rt.sizeDelta = new Vector2(1200f, 260f);
            var text = textGo.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 40;
            text.color = new Color(1f, 0.8f, 0.35f);
            text.text = "SHIFT";
            text.fontSize = 20;
            text.alignment = TextAnchor.LowerRight;
            text.color = new Color(0.75f, 0.72f, 0.88f);
            canvasGo.AddComponent<BootstrapStatus>().Bind(text);
            canvasGo.AddComponent<GraphicRaycaster>();
            var menu = canvasGo.AddComponent<MenuApp>();
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/Players/Player.prefab");
            var mso = new SerializedObject(menu);
            mso.FindProperty("characterSource").objectReferenceValue = playerPrefab;
            mso.ApplyModifiedPropertiesWithoutUndo();
            textGo.transform.SetAsLastSibling();
            textGo.SetActive(Debug.isDebugBuild);
            ContentBuilder.CreateEventSystem();

            Directory.CreateDirectory(Path.GetDirectoryName(BootstrapScene));
            EditorSceneManager.SaveScene(scene, BootstrapScene);

            // Remove the template's sample scene once ours exists.
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/SampleScene.unity") != null)
            {
                AssetDatabase.DeleteAsset("Assets/Scenes/SampleScene.unity");
                AssetDatabase.DeleteAsset("Assets/Scenes");
            }
        }

        public static void ApplyBuildScenes()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootstrapScene, true),
                new EditorBuildSettingsScene(ContentBuilder.NightBazaarScene, true),
            };
        }

        private static Material Mat(string name, Color color, bool emissive = false)
        {
            string path = $"{Root}/Art/Materials/M_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.25f);
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * 2.2f);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
