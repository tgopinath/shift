using System.Collections;
using System.IO;
using NUnit.Framework;
using Shift.Cloud;
using Shift.Core;
using Shift.Economy;
using Shift.Match;
using Shift.UI;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>
    /// The cosmetics screens with a real cloud status: the game signs in as a guest and syncs against the
    /// Firebase emulators (Tools/cloud/emulators.sh), never the live project. Skipped without them.
    /// </summary>
    [Category("Emulator")]
    public class CloudScreenshotTests
    {
        [UnityTest]
        public IEnumerator CosmeticsScreens_ShowCloudStatus()
        {
            var ping = UnityWebRequest.Get("http://127.0.0.1:9099/");
            ping.timeout = 3;
            yield return ping.SendWebRequest();
            bool up = ping.result != UnityWebRequest.Result.ConnectionError;
            ping.Dispose();
            if (!up) Assert.Ignore("Firebase emulators not running (Tools/cloud/emulators.sh)");

            CloudConfig.EmulatorHost = "127.0.0.1";
            CloudSync.ClearStoredSession();
            CloudSync sync = null;
            try
            {
                yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
                yield return null;
                Assert.IsTrue(Services.TryGet<IProgressionService>(out var prog));
                // Some play so the screens show earned and in-progress items.
                var hider = new MatchPerformance { Team = Team.Hider, Won = true, Shelters = 2, Taunts = 2 };
                for (int i = 0; i < 6; i++) prog.ApplyGrant("shot-h" + i + System.Guid.NewGuid().ToString("N"), hider, RewardRules.For(hider));
                prog.Equip(25);
                prog.Equip(32);

                sync = CloudSync.Create();
                float until = Time.realtimeSinceStartup + 20f;
                while (sync.Status != CloudStatus.Synced && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(CloudStatus.Synced, sync.Status, sync.LastError);
                Assert.IsTrue(sync.IsGuest);
                StringAssert.StartsWith("Saved to cloud", sync.StatusText);

                var menu = Object.FindAnyObjectByType<MenuApp>();
                var canvas = menu.GetComponentInParent<Canvas>();
                var cam = Camera.main;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 1f;
                string dir = Path.Combine(Application.dataPath, "..", "Logs", "shots");
                Directory.CreateDirectory(dir);

                menu.Show(MenuApp.Screen.Character, push: false);
                menu.ShowCosmeticSlot(CosmeticSlot.Hat);
                for (int i = 0; i < 3; i++) yield return null;
                yield return Shot(cam, Path.Combine(dir, "cosmetics_character_cloud.png"));
                menu.ShowCosmeticSlot(CosmeticSlot.Trail);
                for (int i = 0; i < 3; i++) yield return null;
                yield return Shot(cam, Path.Combine(dir, "cosmetics_trails_cloud.png"));
                menu.Show(MenuApp.Screen.Inventory, push: false);
                menu.ShowCosmeticSlot(CosmeticSlot.Emote);
                for (int i = 0; i < 3; i++) yield return null;
                yield return Shot(cam, Path.Combine(dir, "cosmetics_inventory_emotes.png"));
                Assert.IsTrue(File.Exists(Path.Combine(dir, "cosmetics_character_cloud.png")));
            }
            finally
            {
                if (sync != null) Object.Destroy(sync.gameObject);
                CloudSync.ClearStoredSession();
                CloudConfig.EmulatorHost = null;
            }
        }

        private static IEnumerator Shot(Camera cam, string path)
        {
            const int w = 1920, h = 1080;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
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
