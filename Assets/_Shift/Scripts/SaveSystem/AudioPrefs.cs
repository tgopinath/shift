using UnityEngine;

namespace Shift.SaveSystem
{
    /// <summary>Master volume, applied to the AudioListener and stored in PlayerPrefs.</summary>
    public static class AudioPrefs
    {
        private const string Key = "shift.audio.master";

        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(Key, 0.8f));
            set
            {
                float v = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(Key, v);
                AudioListener.volume = v;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Apply() => AudioListener.volume = MasterVolume;
    }
}
