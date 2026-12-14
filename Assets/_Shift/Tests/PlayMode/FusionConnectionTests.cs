using System;
using System.Collections;
using System.Threading.Tasks;
using Fusion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;

namespace Shift.Tests
{
    /// <summary>
    /// Live check against Photon Cloud: the App ID in PhotonAppSettings is valid and this
    /// Unity version can host a Fusion session. Needs internet; excluded with -testCategory "!Network".
    /// </summary>
    [Category("Network")]
    public class FusionConnectionTests
    {
        [UnityTest]
        public IEnumerator HostMode_CreatesAPhotonSession()
        {
            var go = new GameObject("SmokeRunner");
            var runner = go.AddComponent<NetworkRunner>();
            string session = "shift-smoke-" + Guid.NewGuid().ToString("N").Substring(0, 8);

            Task<StartGameResult> start = runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Host,
                SessionName = session,
                PlayerCount = 2,
                IsVisible = false,
                SceneManager = go.AddComponent<NetworkSceneManagerDefault>(),
            });

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!start.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;

            Assert.IsTrue(start.IsCompleted, "StartGame timed out after 60 s");
            var result = start.Result;
            Assert.IsTrue(result.Ok, $"StartGame failed: {result.ShutdownReason} {result.ErrorMessage}");
            Assert.IsTrue(runner.IsServer, "Host is the server");
            Assert.AreEqual(session, runner.SessionInfo.Name);
            Debug.Log($"[SHIFT] Fusion host session '{session}' in region '{runner.SessionInfo.Region}', tick rate {runner.TickRate}");

            var stop = runner.Shutdown();
            while (!stop.IsCompleted) yield return null;
            UnityEngine.Object.Destroy(go);
        }
    }
}
