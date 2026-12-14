using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;
using UnityEngine;

namespace Shift.Editor
{
    /// <summary>Renders review shots of the Night Bazaar to Logs/shots (Tools/unity.sh shots).</summary>
    public static class Screenshots
    {
        [MenuItem("SHIFT/Capture Map Screenshots")]
        public static void CaptureMap()
        {
            EditorSceneManager.OpenScene(ContentBuilder.NightBazaarScene);
            string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
            Directory.CreateDirectory(dir);

            var views = new (string name, Vector3 pos, Vector3 euler, float fov)[]
            {
                ("map_overview", new Vector3(0f, 42f, -30f), new Vector3(58f, 0f, 0f), 60f),
                ("map_street", new Vector3(0f, 2.8f, -21f), new Vector3(10f, 0f, 0f), 60f),
                ("map_storage", new Vector3(6f, 4.5f, 6f), new Vector3(28f, 45f, 0f), 60f),
                ("map_rooftop", new Vector3(-8f, 6f, -6f), new Vector3(28f, 225f, 0f), 60f),
                ("map_topdown", new Vector3(0f, 60f, 0f), new Vector3(90f, 0f, 0f), 42f),
                ("character_front", new Vector3(0f, 1.1f, -13.8f), new Vector3(6f, 180f, 0f), 40f),
                ("map_gate", new Vector3(0f, 3.5f, 14f), new Vector3(12f, 0f, 0f), 60f),
            };

            // Prop lineup: all 10 disguises in a row on the street, for art review.
            var lineup = new GameObject("PropLineup");
            var catalog = AssetDatabase.LoadAssetAtPath<Shift.Disguise.DisguiseCatalog>(ShiftProjectSetup.Root + "/ScriptableObjects/Disguises/DisguiseCatalog.asset");
            float x = -4.7f;
            foreach (var d in catalog.disguises)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(d.prefab, lineup.transform);
                inst.transform.SetPositionAndRotation(new Vector3(x, 0f, -9.5f), Quaternion.Euler(0f, 200f, 0f));
                x += 1.05f;
            }
            var lineupLight = new GameObject("LineupLight").AddComponent<Light>();
            lineupLight.type = LightType.Point;
            lineupLight.range = 9f;
            lineupLight.intensity = 3f;
            lineupLight.color = new Color(1f, 0.85f, 0.7f);
            lineupLight.transform.position = new Vector3(0f, 2.5f, -11f);
            views = new List<(string, Vector3, Vector3, float)>(views)
            {
                ("props_lineup", new Vector3(0f, 1.6f, -15.2f), new Vector3(12f, 0f, 0f), 52f),
            }.ToArray();

            var go = new GameObject("ShotCamera");
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.05f, 0.15f);
            cam.farClipPlane = 200f;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);

            foreach (var v in views)
            {
                go.transform.SetPositionAndRotation(v.pos, Quaternion.Euler(v.euler));
                cam.fieldOfView = v.fov;
                for (int i = 0; i < 3; i++) cam.Render(); // warm-up: fresh objects need their material data uploaded
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, v.name + ".png"), tex.EncodeToPNG());
            }

            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Debug.Log("[SHIFT] Screenshots written to " + Path.GetFullPath(dir));
        }
    }
}
