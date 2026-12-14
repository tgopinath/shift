using System;
using UnityEngine;

namespace Shift.SaveSystem
{
    /// <summary>Player control preferences, stored in PlayerPrefs.</summary>
    public static class ControlSettings
    {
        public const float MinSensitivity = 0.2f;
        public const float MaxSensitivity = 3f;
        public const float DefaultSensitivity = 1f;

        private const string KeySensitivity = "shift.controls.sensitivity";
        private const string KeyInvertY = "shift.controls.invertY";
        private const string KeyVibration = "shift.controls.vibration";

        public static event Action Changed;

        public static float LookSensitivity
        {
            get => Clamp(PlayerPrefs.GetFloat(KeySensitivity, DefaultSensitivity));
            set { PlayerPrefs.SetFloat(KeySensitivity, Clamp(value)); Changed?.Invoke(); }
        }

        public static bool InvertY
        {
            get => PlayerPrefs.GetInt(KeyInvertY, 0) == 1;
            set { PlayerPrefs.SetInt(KeyInvertY, value ? 1 : 0); Changed?.Invoke(); }
        }

        public static bool Vibration
        {
            get => PlayerPrefs.GetInt(KeyVibration, 1) == 1;
            set { PlayerPrefs.SetInt(KeyVibration, value ? 1 : 0); Changed?.Invoke(); }
        }

        public static float Clamp(float sensitivity) =>
            float.IsNaN(sensitivity) ? DefaultSensitivity : Mathf.Clamp(sensitivity, MinSensitivity, MaxSensitivity);

        public static void Save() => PlayerPrefs.Save();

        /// <summary>Short buzz for feedback, if the player allows it.</summary>
        public static void Buzz()
        {
#if UNITY_ANDROID || UNITY_IOS
            if (Vibration) Handheld.Vibrate();
#endif
        }
    }
}
