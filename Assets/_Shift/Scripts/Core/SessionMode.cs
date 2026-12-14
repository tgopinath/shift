namespace Shift.Core
{
    /// <summary>Whether the current scene is running as part of a network session.</summary>
    public static class SessionMode
    {
        public static bool IsOnline { get; set; }

        /// <summary>Message to show on the title screen after an unplanned disconnect.</summary>
        public static string LastDisconnectMessage { get; set; }
    }
}
