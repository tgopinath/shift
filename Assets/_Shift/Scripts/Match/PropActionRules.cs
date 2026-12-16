namespace Shift.Match
{
    /// <summary>
    /// Taunt: a hider plays a sound and an emote that gives their position away for a moment, in
    /// exchange for points. Shared by the host, the offline match and the HUD.
    /// </summary>
    public static class TauntRules
    {
        public const float CooldownSeconds = 20f;
        /// <summary>How long the emote above the hider stays visible.</summary>
        public const float RevealSeconds = 2.5f;
        /// <summary>How far the taunt sound carries.</summary>
        public const float SoundRange = 32f;
        /// <summary>Only this many taunts per match earn points (no farming).</summary>
        public const int MaxRewardedPerMatch = 5;
        public const int EmoteCount = 4;

        public static bool CanTaunt(Team team, MatchPhase phase, bool isOut) =>
            team == Team.Hider && !isOut && (phase == MatchPhase.Hunting || phase == MatchPhase.Escape);

        public static string Emote(byte index)
        {
            switch (index % EmoteCount)
            {
                case 0: return "Catch me!";
                case 1: return "Over here!";
                case 2: return "Too slow!";
                default: return "Peekaboo!";
            }
        }
    }

    /// <summary>
    /// Paint-to-blend: a disguised hider takes the colour of the surface under them. The tint goes
    /// when they change disguise or turn back.
    /// </summary>
    public static class PaintRules
    {
        public const float CooldownSeconds = 12f;
        /// <summary>How strongly the sampled colour replaces the prop's own colours (0–1).</summary>
        public const float Strength = 0.8f;

        public static bool CanPaint(Team team, MatchPhase phase, bool isOut, bool disguised) =>
            disguised && !isOut && team == Team.Hider && phase != MatchPhase.Results && phase != MatchPhase.NotStarted;

        /// <summary>Packs an opaque colour into an int (0 = no paint), for networking.</summary>
        public static int Pack(byte r, byte g, byte b) => (1 << 24) | (r << 16) | (g << 8) | b;

        public static bool TryUnpack(int packed, out byte r, out byte g, out byte b)
        {
            r = (byte)((packed >> 16) & 0xFF);
            g = (byte)((packed >> 8) & 0xFF);
            b = (byte)(packed & 0xFF);
            return (packed & (1 << 24)) != 0;
        }
    }
}
