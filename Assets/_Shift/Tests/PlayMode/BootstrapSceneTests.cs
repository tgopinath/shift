using System.Collections;
using NUnit.Framework;
using Shift.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    public class BootstrapSceneTests
    {
        [UnityTest]
        public IEnumerator BootstrapScene_LoadsAndRenders()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            for (int i = 0; i < 10; i++) yield return null;

            Assert.IsNotNull(Camera.main, "Bootstrap scene needs a main camera");
            var status = Object.FindAnyObjectByType<BootstrapStatus>();
            Assert.IsNotNull(status, "Status overlay missing");
            Assert.Greater(status.SmoothedFps, 0f);
            Assert.AreEqual(60, Application.targetFrameRate);
        }

        [UnityTest]
        public IEnumerator Menu_NavigatesScreens_AndPracticeLoadsNightBazaar()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            yield return null;
            var menu = Object.FindAnyObjectByType<MenuApp>();
            Assert.IsNotNull(menu);
            foreach (MenuApp.Screen s in System.Enum.GetValues(typeof(MenuApp.Screen)))
            {
                menu.Show(s);
                yield return null;
                Assert.AreEqual(s, menu.Current);
            }
            menu.Show(MenuApp.Screen.Home, push: false);
            menu.Show(MenuApp.Screen.Settings);
            menu.Back();
            Assert.AreEqual(MenuApp.Screen.Home, menu.Current, "Back returns to the previous screen");
            menu.PlayOffline();
            for (int i = 0; i < 30 && SceneManager.GetActiveScene().name != "NightBazaar"; i++) yield return null;
            Assert.AreEqual("NightBazaar", SceneManager.GetActiveScene().name);
        }
    }
}
