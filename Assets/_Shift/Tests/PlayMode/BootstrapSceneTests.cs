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
        public IEnumerator PlayButton_LoadsNightBazaar()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            yield return null;
            var menu = Object.FindAnyObjectByType<BootstrapMenu>();
            Assert.IsNotNull(menu);
            Assert.IsNotNull(GameObject.Find("Play"), "Play button exists");
            menu.Play();
            for (int i = 0; i < 30 && SceneManager.GetActiveScene().name != "NightBazaar"; i++) yield return null;
            Assert.AreEqual("NightBazaar", SceneManager.GetActiveScene().name);
        }
    }
}
