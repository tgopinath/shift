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
        private static AudioClip _poof, _thud, _click, _chime, _error, _step, _scrape, _land, _warning, _victory, _defeat, _horn, _ambience, _taunt, _pop;
        private static AudioSource _ui;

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

        /// <summary>Footstep: a short, soft thump with a little grit.</summary>
        public static AudioClip Step => _step ??= Make("sfx_step", 0.09f, (t, n, dur) =>
            (Mathf.Sin(2f * Mathf.PI * 140f * t) * 0.6f + n * 0.4f) * Mathf.Exp(-t * 55f));

        /// <summary>A disguised prop sliding along the ground.</summary>
        public static AudioClip Scrape => _scrape ??= Make("sfx_scrape", 0.22f, (t, n, dur) =>
            n * 0.5f * Mathf.Sin(Mathf.PI * t / dur) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 31f * t)));

        public static AudioClip Land => _land ??= Make("sfx_land", 0.16f, (t, n, dur) =>
            (Mathf.Sin(2f * Mathf.PI * 75f * t) + 0.35f * n) * Mathf.Exp(-t * 28f));

        /// <summary>Map-change warning beep.</summary>
        public static AudioClip Warning => _warning ??= Make("sfx_warning", 0.18f, (t, n, dur) =>
            Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.55f * Mathf.Clamp01(t * 60f) * Mathf.Exp(-t * 8f));

        public static AudioClip Horn => _horn ??= Make("sfx_horn", 0.9f, (t, n, dur) =>
        {
            float env = Mathf.Clamp01(t * 12f) * Mathf.Exp(-t * 2.2f);
            return (Mathf.Sin(2f * Mathf.PI * 196f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 294f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 392f * t)) * 0.4f * env;
        });

        /// <summary>Taunt: a cheeky two-part slide whistle ("wheee-oo") that carries across the market.</summary>
        public static AudioClip Taunt => _taunt ??= Make("sfx_taunt", 0.75f, (t, n, dur) =>
        {
            // Integrate the pitch glide so the phase stays continuous.
            float up = 0.42f;
            float phase = t < up
                ? 2f * Mathf.PI * (700f * t + 900f * t * t / (2f * up))
                : 2f * Mathf.PI * (700f * up + 450f * up + 1600f * (t - up) - 800f * (t - up) * (t - up) / (dur - up));
            float env = Mathf.Clamp01(t * 40f) * (t < up ? 1f : Mathf.Exp(-(t - up) * 5f));
            return (Mathf.Sin(phase) * 0.5f + 0.06f * n) * env;
        });

        /// <summary>Quick-chat message: a soft bubble pop.</summary>
        public static AudioClip Pop => _pop ??= Make("sfx_pop", 0.12f, (t, n, dur) =>
            Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(500f, 1100f, t / dur) * t) * 0.45f * Mathf.Exp(-t * 30f));

        /// <summary>Rising major arpeggio.</summary>
        public static AudioClip Victory => _victory ??= Make("sfx_victory", 1.4f, (t, n, dur) =>
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            int i = Mathf.Min(notes.Length - 1, (int)(t / 0.18f));
            float local = t - i * 0.18f;
            float env = (i == notes.Length - 1 ? Mathf.Exp(-local * 2.5f) : Mathf.Exp(-local * 9f));
            return (Mathf.Sin(2f * Mathf.PI * notes[i] * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[i] * t)) * 0.45f * env;
        });

        /// <summary>Falling minor phrase.</summary>
        public static AudioClip Defeat => _defeat ??= Make("sfx_defeat", 1.3f, (t, n, dur) =>
        {
            float[] notes = { 392f, 349.23f, 311.13f, 261.63f };
            int i = Mathf.Min(notes.Length - 1, (int)(t / 0.22f));
            float local = t - i * 0.22f;
            float env = (i == notes.Length - 1 ? Mathf.Exp(-local * 2f) : Mathf.Exp(-local * 7f));
            return Mathf.Sin(2f * Mathf.PI * notes[i] * t) * 0.45f * env;
        });

        /// <summary>Seamless 12 s market bed: murmuring crowd (band-limited noise swells) over a warm drone.</summary>
        public static AudioClip Ambience => _ambience ??= MakeLoop("amb_market", 12f);

        /// <summary>Non-positional sound for UI and stingers.</summary>
        public static void Play2D(AudioClip clip, float volume = 1f)
        {
            if (clip == null) return;
            if (_ui == null)
            {
                var go = new GameObject("UiAudio");
                Object.DontDestroyOnLoad(go);
                _ui = go.AddComponent<AudioSource>();
                _ui.spatialBlend = 0f;
                _ui.playOnAwake = false;
            }
            _ui.PlayOneShot(clip, volume);
        }

        private static AudioClip MakeLoop(string name, float seconds)
        {
            int samples = Mathf.CeilToInt(seconds * Rate);
            var data = new float[samples];
            uint seed = 0x9E3779B9u;
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < samples; i++)
            {
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float noise = (seed / (float)uint.MaxValue) * 2f - 1f;
                lp1 += (noise - lp1) * 0.08f;   // murmur band
                lp2 += (lp1 - lp2) * 0.3f;
                float t = i / (float)Rate;
                float phase = t / seconds * Mathf.PI * 2f; // whole cycles over the loop, so it wraps cleanly
                float swell = 0.55f + 0.25f * Mathf.Sin(phase * 3f) + 0.2f * Mathf.Sin(phase * 7f + 1.3f);
                float drone = 0.12f * Mathf.Sin(2f * Mathf.PI * 110f * t) + 0.07f * Mathf.Sin(2f * Mathf.PI * 165f * t) * (0.5f + 0.5f * Mathf.Sin(phase * 2f));
                data[i] = Mathf.Clamp((lp2 * 2.2f * swell + drone) * 0.6f, -1f, 1f);
            }
            // Crossfade the ends so the loop has no click.
            int fade = Rate / 4;
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                data[i] = data[i] * k + data[samples - fade + i] * (1f - k);
            }
            var clip = AudioClip.Create(name, samples - fade, 1, Rate, false);
            var trimmed = new float[samples - fade];
            System.Array.Copy(data, trimmed, trimmed.Length);
            clip.SetData(trimmed, 0);
            return clip;
        }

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

        /// <summary>Plays a clip at a world position through a pooled one-shot source (no per-sound allocations).</summary>
        public static void PlayAt(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f, float maxDistance = 30f)
        {
            if (clip == null) return;
            AudioPool.Play(clip, position, volume, pitch, maxDistance);
        }
    }
}
