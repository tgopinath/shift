using UnityEngine;

namespace Shift.Core
{
    /// <summary>Applies runtime defaults once at startup (frame rate). Screen sleep is only disabled during a match, so menus follow the phone setting.</summary>
    public static class AppRuntimeConfig
    {
        public const int DefaultTargetFps = 60;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = DefaultTargetFps; // GraphicsPrefs then applies the chosen tier's target
        }
    }
}
