namespace Shift.Match
{
    /// <summary>
    /// Decides the match result from host-side counts. Clients never submit an outcome;
    /// they only display what the host wrote to networked state.
    /// </summary>
    public static class WinEvaluator
    {
        public static MatchOutcome Evaluate(MatchPhase phase, bool phaseTimeExpired, in MatchStatus s, out OutcomeReason reason)
        {
            reason = OutcomeReason.None;
            if (phase == MatchPhase.NotStarted || phase == MatchPhase.Results) return MatchOutcome.Undecided;

            if (s.HidersEscaped > 0) { reason = OutcomeReason.HiderEscaped; return MatchOutcome.HidersWin; }

            if (s.HidersRemaining <= 0)
            {
                reason = s.HidersCaptured > 0 ? OutcomeReason.AllHidersCaptured : OutcomeReason.AllHidersLeft;
                return MatchOutcome.SeekersWin;
            }

            if (s.SeekersConnected <= 0) { reason = OutcomeReason.AllSeekersLeft; return MatchOutcome.HidersWin; }

            if (phase == MatchPhase.Escape && phaseTimeExpired)
            {
                reason = OutcomeReason.EscapeTimeExpired;
                return MatchOutcome.SeekersWin;
            }

            return MatchOutcome.Undecided;
        }

    }
}
