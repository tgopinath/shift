using UnityEngine;

namespace Shift.Audio
{
    /// <summary>
    /// Small synthesised sound effects, generated once at runtime. Placeholders until recorded
    /// audio arrives in Phase 5; they keep every action audible without shipping files.
    /// </summary>
    public static class ProceduralSfx
    {
        private const int Rate = 22050;
        private static AudioClip _poof, _thud, _click, _chime, _error;

        /// <summary>Transformation: a short filtered-noise "whoomp" with a falling pitch.</summary>
        public static AudioClip Poof => _poof ??= Make("sfx_poof", 0.32f, (t, n, dur) =>
        {
            float env = Mathf.Exp(-t * 11f);
            float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 120f, t / dur) * t);
            return (0.55f * n + 0.45f * tone) * env;
        });

        public static AudioClip Thud => _thud ??= Make("sfx_thud", 0.18f, (t, n, dur) =>
            Mathf.Sin(2f * Mathf.PI * 90f * t) * Mathf.Exp(-t * 26f) + 0.2f * n * Mathf.Exp(-t * 40f));

        public static AudioClip Click => _click ??= Make("sfx_click", 0.06f, (t, n, dur) =>
            Mathf.Sin(2f * Mathf.PI * 1800f * t) * Mathf.Exp(-t * 90f));

        public static AudioClip Chime => _chime ??= Make("sfx_chime", 0.9f, (t, n, dur) =>
            (Mathf.Sin(2f * Mathf.PI * 660f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 990f * t)) * 0.5f * Mathf.Exp(-t * 4f));

        public static AudioClip Error => _error ??= Make("sfx_error", 0.22f, (t, n, dur) =>
            Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 150f * t)) * 0.35f * Mathf.Exp(-t * 9f));

        private delegate float Synth(float t, float noise, float duration);

        private static AudioClip Make(string name, float seconds, Synth synth)
        {
            int samples = Mathf.CeilToInt(seconds * Rate);
            var data = new float[samples];
            uint seed = 0x2545F491u;
            for (int i = 0; i < samples; i++)
            {
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float noise = (seed / (float)uint.MaxValue) * 2f - 1f;
                float t = i / (float)Rate;
                float fade = Mathf.Clamp01((samples - i) / (Rate * 0.01f)); // 10 ms tail fade, no click
                data[i] = Mathf.Clamp(synth(t, noise, seconds) * fade, -1f, 1f) * 0.8f;
            }
            var clip = AudioClip.Create(name, samples, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Plays a clip at a world position through a pooled one-shot source.</summary>
        public static void PlayAt(AudioClip clip, Vector3 position, float volume = 1f)
        {
            if (clip == null) return;
            AudioSource.PlayClipAtPoint(clip, position, volume);
        }
    }
}
