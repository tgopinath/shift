using UnityEngine;

namespace Shift.Core
{
    /// <summary>
    /// Physics layers. The editor setup (SHIFT ▸ Setup Project) writes these names into
    /// ProjectSettings/TagManager at the indices below.
    /// </summary>
    public static class ShiftLayers
    {
        public const int Player = 6;
        public const int Environment = 7;
        public const int Prop = 8;

        public const string PlayerName = "Player";
        public const string EnvironmentName = "Environment";
        public const string PropName = "Prop";

        /// <summary>Solid world geometry a disguise or camera must not overlap.</summary>
        public static int SolidMask => (1 << Environment) | (1 << Prop) | (1 << 0);

        /// <summary>What counts as walkable ground.</summary>
        public static int GroundMask => (1 << Environment) | (1 << Prop) | (1 << 0);

        /// <summary>Everything except players: used for interaction overlap.</summary>
        public static int NotPlayerMask => ~(1 << Player);
    }
}
