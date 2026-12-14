using UnityEngine;

namespace Shift.UI
{
    /// <summary>SHIFT design tokens: dark navy/purple base, warm amber highlights.</summary>
    public static class UiTheme
    {
        public static readonly Color Navy = Hex(0x12122B);
        public static readonly Color NavyPanel = new Color(0.07f, 0.07f, 0.17f, 0.92f);
        public static readonly Color Purple = Hex(0x3B2A6B);
        public static readonly Color PurpleLight = Hex(0x5B45A0);
        public static readonly Color Amber = Hex(0xFFB547);
        public static readonly Color Orange = Hex(0xFF7A3D);
        public static readonly Color Text = new Color(0.96f, 0.95f, 1f);
        public static readonly Color TextDim = new Color(0.75f, 0.72f, 0.88f);
        public static readonly Color ButtonIdle = new Color(0.13f, 0.11f, 0.28f, 0.93f);
        public static readonly Color ButtonPressed = new Color(0.35f, 0.27f, 0.62f, 0.95f);
        public static readonly Color Danger = Hex(0xFF5470);

        public const int FontBody = 36;
        public const int FontButton = 34;
        public const int FontTitle = 64;
        public const float Spacing = 24f;

        private static Font _font;
        public static Font Font => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }

    /// <summary>Procedural sprites (rounded rectangle, circle) so the HUD needs no texture files.</summary>
    public static class UiSprites
    {
        private static Sprite _rounded, _circle;

        public static Sprite Rounded => _rounded != null ? _rounded : (_rounded = Make(64, 22, true));
        public static Sprite Circle => _circle != null ? _circle : (_circle = Make(128, 64, false));

        private static Sprite Make(int size, int radius, bool nineSlice)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                float a = Mathf.Clamp01(radius - d + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var border = nineSlice ? new Vector4(radius, radius, radius, radius) : Vector4.zero;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }
    }
}
