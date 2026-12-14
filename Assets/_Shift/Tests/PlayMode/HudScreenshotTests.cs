using System.Collections;
using System.IO;
using NUnit.Framework;
using Shift.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>Renders the in-game view with the HUD to Logs/shots for visual review (16:9 and a tall 20:9 phone).</summary>
    public class HudScreenshotTests
    {
        [UnityTest]
        public IEnumerator CaptureHud()
        {
            yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
            for (int i = 0; i < 20; i++) yield return null;

            var hud = Object.FindAnyObjectByType<GameHud>();
            var canvas = hud.GetComponentInChildren<Canvas>();
            var cam = Camera.main;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;

            string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
            Directory.CreateDirectory(dir);
            yield return Shot(cam, 1920, 1080, Path.Combine(dir, "hud_16x9.png"));
            yield return Shot(cam, 2400, 1080, Path.Combine(dir, "hud_20x9.png"));

            hud.SetSelector(true);
            yield return null;
            yield return Shot(cam, 1920, 1080, Path.Combine(dir, "hud_selector.png"));
            hud.SetSelector(false);
            hud.SetMenu(true);
            yield return null;
            yield return Shot(cam, 1920, 1080, Path.Combine(dir, "hud_menu.png"));
            hud.SetMenu(false);
            Assert.IsTrue(File.Exists(Path.Combine(dir, "hud_16x9.png")));
        }

        [UnityTest]
        public IEnumerator CaptureMenus()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            yield return null;
            var menu = Object.FindAnyObjectByType<MenuApp>();
            var canvas = menu.GetComponentInParent<Canvas>();
            var cam = Camera.main;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
            Directory.CreateDirectory(dir);
            foreach (var s in new[] { MenuApp.Screen.Splash, MenuApp.Screen.Login, MenuApp.Screen.Home, MenuApp.Screen.Play, MenuApp.Screen.CreateRoom,
                         MenuApp.Screen.Matchmaking, MenuApp.Screen.JoinRoom, MenuApp.Screen.Character, MenuApp.Screen.Inventory,
                         MenuApp.Screen.Leaderboard, MenuApp.Screen.Profile, MenuApp.Screen.Settings, MenuApp.Screen.Loading })
            {
                menu.Show(s, push: false);
                for (int i = 0; i < 3; i++) yield return null;
                yield return Shot(cam, 1920, 1080, Path.Combine(dir, "menu_" + s.ToString().ToLowerInvariant() + ".png"));
            }
            Assert.IsTrue(File.Exists(Path.Combine(dir, "menu_home.png")));
        }

        private static IEnumerator Shot(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            // Let the CanvasScaler see the new target size.
            yield return null;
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
