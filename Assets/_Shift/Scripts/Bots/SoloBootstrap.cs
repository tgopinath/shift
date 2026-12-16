using Shift.Core;
using Shift.Maps;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shift.Bots
{
    /// <summary>
    /// Starts a solo match when the menu asked for one (<see cref="SessionMode.SoloBots"/> &gt; 0) and an
    /// offline map has loaded. The map scenes stay unchanged: everything is added at runtime.
    /// </summary>
    public static class SoloBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (SessionMode.IsOnline || SessionMode.SoloBots <= 0) return;
            if (Object.FindAnyObjectByType<MapEventDirector>() == null) return; // not a map (title screen)
            if (Object.FindAnyObjectByType<SoloMatch>() != null) return;
            new GameObject("SoloMatch").AddComponent<SoloMatch>();
        }
    }
}
