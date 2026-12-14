using System.Collections.Generic;
using Shift.Match;

namespace Shift.Networking
{
    public struct ResultRow
    {
        public string Name;
        public Team Team;
        public bool Captured;
        public bool Escaped;
        public int Captures;
        public bool IsLocal;
    }

    /// <summary>What the HUD needs to show a match, without touching network types.</summary>
    public interface IMatchView
    {
        bool InMatch { get; }
        MatchPhase Phase { get; }
        float SecondsLeft { get; }
        MatchOutcome Outcome { get; }
        OutcomeReason Reason { get; }
        Team LocalTeam { get; }
        bool LocalCaptured { get; }
        bool LocalEscaped { get; }
        int HidersLeft { get; }
        int HidersTotal { get; }
        string AbilityName { get; }
        float AbilityReady01 { get; }
        float CaptureReady01 { get; }
        string SpectatingName { get; }
        /// <summary>Seconds until the next map event while its warning is showing, otherwise negative.</summary>
        float MapWarningSeconds { get; }
        bool LocalInRestrictedZone { get; }
        int ShrinesLit { get; }
        int ShrinesTotal { get; }
        /// <summary>The reward the host granted the local player for the last match ("" until it arrives).</summary>
        string LastRewardText { get; }
        void SpectateNext();
        void GetResults(List<ResultRow> into);
    }

    public static class MatchText
    {
        public static string PhaseLabel(MatchPhase p)
        {
            switch (p)
            {
                case MatchPhase.Hiding: return "HIDE";
                case MatchPhase.Hunting: return "HUNT";
                case MatchPhase.Escape: return "ESCAPE";
                case MatchPhase.Results: return "RESULTS";
                default: return string.Empty;
            }
        }

        public static string Outcome(MatchOutcome o) =>
            o == MatchOutcome.HidersWin ? "HIDERS WIN" : o == MatchOutcome.SeekersWin ? "SEEKERS WIN" : string.Empty;

        public static string Reason(OutcomeReason r)
        {
            switch (r)
            {
                case OutcomeReason.HiderEscaped: return "A hider escaped through the gate";
                case OutcomeReason.AllHidersCaptured: return "Every hider was caught";
                case OutcomeReason.EscapeTimeExpired: return "Time ran out before anyone escaped";
                case OutcomeReason.AllSeekersLeft: return "All seekers left the room";
                case OutcomeReason.AllHidersLeft: return "All hiders left the room";
                default: return string.Empty;
            }
        }

        public static string Clock(float seconds)
        {
            int s = UnityEngine.Mathf.Max(0, UnityEngine.Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
