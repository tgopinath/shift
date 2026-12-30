using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Shift.SaveSystem
{
    public enum GraphicsTier { Low = 0, Medium = 1, High = 2 }

    /// <summary>
    /// Three graphics tiers (brief §15): render scale, shadow distance and frame-rate target.
    /// The first launch picks a tier from the device's memory.
    /// </summary>
    public static class GraphicsPrefs
    {
        private const string Key = "shift.graphics.tier";

        public struct TierSettings
        {
            public float RenderScale;
            public float ShadowDistance;
            public int TargetFps;
        }

        public static TierSettings Settings(GraphicsTier t)
        {
            switch (t)
            {
                case GraphicsTier.Low: return new TierSettings { RenderScale = 0.75f, ShadowDistance = 0f, TargetFps = 30 };
                case GraphicsTier.Medium: return new TierSettings { RenderScale = 0.9f, ShadowDistance = 20f, TargetFps = 60 };
                default: return new TierSettings { RenderScale = 1f, ShadowDistance = 35f, TargetFps = 60 };
            }
        }

        /// <summary>Default tier for a device with this much RAM (MB).</summary>
        public static GraphicsTier Recommended(int systemMemoryMb) =>
            systemMemoryMb > 0 && systemMemoryMb < 3500 ? GraphicsTier.Low : systemMemoryMb < 6500 ? GraphicsTier.Medium : GraphicsTier.High;

#if UNITY_WEBGL && !UNITY_EDITOR
        // Browsers report the page's memory, not the device's.
        private static GraphicsTier DefaultTier => Application.isMobilePlatform ? GraphicsTier.Medium : GraphicsTier.High;
#else
        private static GraphicsTier DefaultTier => Recommended(SystemInfo.systemMemorySize);
#endif

        public static GraphicsTier Tier
        {
            get => (GraphicsTier)PlayerPrefs.GetInt(Key, (int)DefaultTier);
            set { PlayerPrefs.SetInt(Key, (int)value); Apply(); }
        }

        /// <summary>The tier in effect this session (the governor may lower it below the saved one).</summary>
        public static GraphicsTier Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Apply() => ApplySession(Tier);

        /// <summary>Applies a tier for this session only (used by the frame-rate governor).</summary>
        public static void ApplySession(GraphicsTier tier)
        {
            Active = tier;
            var s = Settings(tier);
#if UNITY_WEBGL && !UNITY_EDITOR
            Application.targetFrameRate = -1; // the browser paces frames
#else
            Application.targetFrameRate = s.TargetFps;
#endif
#if !UNITY_EDITOR
            // Mutating the pipeline asset is fine in a player; in the Editor it would rewrite the asset file.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = s.RenderScale;
                urp.shadowDistance = s.ShadowDistance;
            }
#endif
        }
    }

    /// <summary>
    /// Thermal and battery guard (brief §15): if the game can't hold its frame-rate target for ten
    /// seconds, drop one graphics tier for the rest of the session. Never raises the tier on its own.
    /// </summary>
    public sealed class FrameRateGovernor : MonoBehaviour
    {
        private const float Window = 5f;
        private float _elapsed;
        private int _frames;
        private int _badWindows;

        public static event System.Action<GraphicsTier> Lowered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (Application.isEditor || Application.isBatchMode) return; // keep Editor runs and tests deterministic
            var go = new GameObject("FrameRateGovernor");
            DontDestroyOnLoad(go);
            go.AddComponent<FrameRateGovernor>();
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            _frames++;
            if (_elapsed < Window) return;
            float fps = _frames / _elapsed;
            _elapsed = 0f;
            _frames = 0;
            int target = GraphicsPrefs.Settings(GraphicsPrefs.Active).TargetFps;
            _badWindows = fps < target * 0.8f ? _badWindows + 1 : 0;
            if (_badWindows < 2 || GraphicsPrefs.Active == GraphicsTier.Low) return;
            _badWindows = 0;
            var lower = (GraphicsTier)((int)GraphicsPrefs.Active - 1);
            GraphicsPrefs.ApplySession(lower);
            Debug.Log($"[SHIFT] Frame rate {fps:0} below target {target}; graphics lowered to {lower} for this session.");
            Lowered?.Invoke(lower);
        }

        /// <summary>Pure decision used by tests: should this run of windows step the tier down?</summary>
        public static bool ShouldLower(float[] windowFps, int targetFps)
        {
            int bad = 0;
            foreach (var f in windowFps)
            {
                bad = f < targetFps * 0.8f ? bad + 1 : 0;
                if (bad >= 2) return true;
            }
            return false;
        }
    }

    /// <summary>Player-arranged positions for on-screen buttons (anchored offsets, by button name).</summary>
    public static class ControlLayout
    {
        private const string Key = "shift.controls.layout";

        [System.Serializable]
        private sealed class Store { public System.Collections.Generic.List<string> names = new(); public System.Collections.Generic.List<Vector2> positions = new(); }

        private static Store _cache;
        private static Store Data => _cache ??= JsonUtility.FromJson<Store>(PlayerPrefs.GetString(Key, "{}")) ?? new Store();

        public static bool TryGet(string button, out Vector2 position)
        {
            int i = Data.names.IndexOf(button);
            position = i >= 0 ? Data.positions[i] : default;
            return i >= 0;
        }

        public static void Set(string button, Vector2 position)
        {
            int i = Data.names.IndexOf(button);
            if (i >= 0) Data.positions[i] = position;
            else { Data.names.Add(button); Data.positions.Add(position); }
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(Data));
        }

        public static void Reset()
        {
            _cache = new Store();
            PlayerPrefs.DeleteKey(Key);
        }

        public static int Count => Data.names.Count;
    }
}
