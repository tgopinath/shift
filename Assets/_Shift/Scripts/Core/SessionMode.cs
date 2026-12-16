namespace Shift.Core
{
    /// <summary>Whether the current scene is running as part of a network session.</summary>
    public static class SessionMode
    {
        public static bool IsOnline { get; set; }

        /// <summary>Message to show on the title screen after an unplanned disconnect.</summary>
        public static string LastDisconnectMessage { get; set; }

        /// <summary>
        /// Offline only: how many bots to play against (0 = free roam, no match). Set by the menu
        /// before it loads the map; the solo match reads it when the scene starts.
        /// </summary>
        public static int SoloBots { get; set; }

        /// <summary>Offline only: the role the player asked for (0 = random, 1 = hider, 2 = seeker).</summary>
        public static int SoloRole { get; set; }
    }
}
