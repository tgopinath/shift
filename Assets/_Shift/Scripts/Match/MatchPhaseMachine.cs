using System;

namespace Shift.Match
{
    /// <summary>
    /// Tick-driven match flow: Hiding → Hunting → Escape → Results. Runs on the host; the
    /// host copies Phase/PhaseStartTick/PhaseEndTick/Outcome into networked state, and clients
    /// rebuild their view with <see cref="Restore"/>. Phase changes are anchored to the planned
    /// end tick, not the tick the change was noticed on, so the clock never drifts.
    /// </summary>
    public sealed class MatchPhaseMachine
    {
        private readonly MatchRules _rules;
        private readonly int _tickRate;

        public MatchPhase Phase { get; private set; } = MatchPhase.NotStarted;
        public int PhaseStartTick { get; private set; }
        public int PhaseEndTick { get; private set; }
        public int HuntingStartTick { get; private set; } = -1;
        public MatchOutcome Outcome { get; private set; } = MatchOutcome.Undecided;
        public OutcomeReason Reason { get; private set; } = OutcomeReason.None;

        public event Action<MatchPhase> PhaseChanged;

        public MatchPhaseMachine(MatchRules rules, int tickRate)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (tickRate <= 0) throw new ArgumentOutOfRangeException(nameof(tickRate));
            _rules.Validate();
            _tickRate = tickRate;
        }

        public int TickRate => _tickRate;

        public void Start(int tick)
        {
            if (Phase != MatchPhase.NotStarted) throw new InvalidOperationException("The match has already started.");
            Enter(MatchPhase.Hiding, tick);
        }

        /// <summary>Advances the match. Returns true when the phase changed this call.</summary>
        public bool Tick(int tick, in MatchStatus status)
        {
            if (Phase == MatchPhase.NotStarted || Phase == MatchPhase.Results) return false;

            bool expired = tick >= PhaseEndTick;
            var outcome = WinEvaluator.Evaluate(Phase, expired, status, out var reason);
            if (outcome != MatchOutcome.Undecided)
            {
                Outcome = outcome;
                Reason = reason;
                Enter(MatchPhase.Results, tick);
                return true;
            }

            if (!expired) return false;

            switch (Phase)
            {
                case MatchPhase.Hiding: Enter(MatchPhase.Hunting, PhaseEndTick); return true;
                case MatchPhase.Hunting: Enter(MatchPhase.Escape, PhaseEndTick); return true;
                default: return false; // Escape expiry is handled by WinEvaluator above.
            }
        }

        public int RemainingTicks(int tick) => Math.Max(0, PhaseEndTick - tick);

        public float RemainingSeconds(int tick) => RemainingTicks(tick) / (float)_tickRate;

        /// <summary>True once the results screen has been shown for its full duration.</summary>
        public bool IsResultsOver(int tick) => Phase == MatchPhase.Results && tick >= PhaseEndTick;

        /// <summary>Rebuilds state from networked values (clients, reconnects, host restarts).</summary>
        public void Restore(MatchPhase phase, int phaseStartTick, int phaseEndTick, int huntingStartTick,
            MatchOutcome outcome, OutcomeReason reason)
        {
            Phase = phase;
            PhaseStartTick = phaseStartTick;
            PhaseEndTick = phaseEndTick;
            HuntingStartTick = huntingStartTick;
            Outcome = outcome;
            Reason = reason;
        }

        private void Enter(MatchPhase phase, int startTick)
        {
            Phase = phase;
            PhaseStartTick = startTick;
            PhaseEndTick = startTick + DurationTicks(phase);
            if (phase == MatchPhase.Hunting) HuntingStartTick = startTick;
            PhaseChanged?.Invoke(phase);
        }

        private int DurationTicks(MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.Hiding: return _rules.HidingTicks(_tickRate);
                case MatchPhase.Hunting: return _rules.HuntingTicks(_tickRate);
                case MatchPhase.Escape: return _rules.EscapeTicks(_tickRate);
                case MatchPhase.Results: return _rules.ResultsTicks(_tickRate);
                default: return 0;
            }
        }
    }
}
