using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Shift.Editor
{
    /// <summary>
    /// Renders the app icon (1024², set as the player icon) and the Play Store feature graphic
    /// (1024×500) from the game's own assets: Tools/unity.sh storeart.
    /// </summary>
    public static class StoreArt
    {
        public const string IconPath = ShiftProjectSetup.Root + "/Art/Icons/AppIcon.png";
        private static string StoreDir => Path.Combine(Application.dataPath, "..", "Docs", "store");

        [MenuItem("SHIFT/Render Store Art")]
        public static void RenderAll()
        {
            Directory.CreateDirectory(StoreDir);
            Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
            RenderIcon();
            RenderFeatureGraphic();
            ApplyIcon();
            Debug.Log("[SHIFT] Store art rendered to " + Path.GetFullPath(StoreDir));
        }

        private static void RenderIcon()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(ShiftProjectSetup.Root + "/Prefabs/Players/Player.prefab");
            var character = Object.Instantiate(player.transform.Find("HumanVisual").gameObject);
            character.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 160f, 0f));
            var disguise = AssetDatabase.LoadAssetAtPath<GameObject>(ShiftProjectSetup.Root + "/Prefabs/Disguises/Disguise_Barrel.prefab");
            var barrel = Object.Instantiate(disguise);
            barrel.transform.SetPositionAndRotation(new Vector3(0.75f, 0f, -0.25f), Quaternion.Euler(0f, 20f, 0f));

            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.transform.SetPositionAndRotation(new Vector3(0.2f, 0.95f, 1.2f), Quaternion.Euler(90f, 0f, 0f));
            disc.transform.localScale = new Vector3(2.6f, 0.01f, 2.6f);
            var glow = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            glow.SetColor("_BaseColor", new Color(1f, 0.71f, 0.28f));
            disc.GetComponent<Renderer>().sharedMaterial = glow;

            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.2f;
            key.color = new Color(1f, 0.92f, 0.85f);
            key.transform.rotation = Quaternion.Euler(35f, 25f, 0f); // from the camera side, upper left
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.4f, 0.6f);
            DynamicGI.UpdateEnvironment();

            var cam = new GameObject("IconCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.07f, 0.17f);
            cam.fieldOfView = 30f;
            cam.transform.SetPositionAndRotation(new Vector3(0.25f, 0.95f, -4.1f), Quaternion.Euler(2f, 0f, 0f));
            Save(cam, 1024, 1024, Path.Combine(Application.dataPath, "..", IconPath));
            File.Copy(Path.Combine(Application.dataPath, "..", IconPath), Path.Combine(StoreDir, "icon-1024.png"), true);
        }

        private static void RenderFeatureGraphic()
        {
            EditorSceneManager.OpenScene(ContentBuilder.NightBazaarScene);
            // The restricted zone is hidden at runtime until a map event shows it; hide it here too.
            var zone = GameObject.Find("RestrictedZoneVisual");
            if (zone != null) zone.SetActive(false);
            var zoneLight = GameObject.Find("RestrictedZoneLight");
            if (zoneLight != null) zoneLight.SetActive(false);
            var cam = new GameObject("FeatureCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.05f, 0.15f);
            cam.fieldOfView = 50f;
            cam.farClipPlane = 120f;
            cam.transform.SetPositionAndRotation(new Vector3(1.2f, 2.2f, -19.5f), Quaternion.Euler(6f, -4f, 0f));

            var canvasGo = new GameObject("TitleCanvas", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1024, 500);
            AddText(canvasGo.transform, "SHIFT", 150, new Color(1f, 0.71f, 0.28f), new Vector2(-250, 40));
            AddText(canvasGo.transform, "Hide. Disguise. Move. Survive.", 34, Color.white, new Vector2(-250, -70));
            Canvas.ForceUpdateCanvases();
            Save(cam, 1024, 500, Path.Combine(StoreDir, "feature-graphic-1024x500.png"));
            Object.DestroyImmediate(canvasGo);
            Object.DestroyImmediate(cam.gameObject);
        }

        private static void AddText(Transform parent, string text, int size, Color color, Vector2 pos)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(700, size * 1.4f);
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            go.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f);
        }

        private static void Save(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            // The first offscreen render after objects are created can reuse stale per-material data;
            // render a few times so every material's properties are uploaded before capturing.
            for (int i = 0; i < 3; i++) cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            rt.Release();
        }

        private static void ApplyIcon()
        {
            AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(IconPath);
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            AssetDatabase.SaveAssets();
        }
    }
}
