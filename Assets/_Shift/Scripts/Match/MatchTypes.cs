namespace Shift.Match
{
    public enum Team : byte
    {
        None = 0,
        Hider = 1,
        Seeker = 2,
    }

    /// <summary>
    /// In-match phases. Lobby and loading are handled by the session layer; the phase machine
    /// starts at Hiding once every player has loaded.
    /// </summary>
    public enum MatchPhase : byte
    {
        NotStarted = 0,
        Hiding = 1,
        Hunting = 2,
        Escape = 3,
        Results = 4,
    }

    public enum MatchOutcome : byte
    {
        Undecided = 0,
        HidersWin = 1,
        SeekersWin = 2,
    }

    public enum OutcomeReason : byte
    {
        None = 0,
        HiderEscaped = 1,
        AllHidersCaptured = 2,
        EscapeTimeExpired = 3,
        AllSeekersLeft = 4,
        AllHidersLeft = 5,
    }

    /// <summary>A player-count threshold and the seeker count used from that size upward.</summary>
    [System.Serializable]
    public struct SeekerBand
    {
        public int MinPlayers;
        public int Seekers;

        public SeekerBand(int minPlayers, int seekers)
        {
            MinPlayers = minPlayers;
            Seekers = seekers;
        }
    }

    /// <summary>
    /// Counts the host feeds to the rules each tick. Disconnected players are not counted.
    /// </summary>
    public struct MatchStatus
    {
        public int HidersRemaining;   // connected, not captured, not escaped
        public int HidersEscaped;
        public int HidersCaptured;
        public int SeekersConnected;
        public int HidersAtStart;
    }
}
