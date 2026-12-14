using System;
using Shift.Core;

namespace Shift.Match
{
    /// <summary>
    /// Plain, engine-free copy of the match configuration. Built from the MatchSettings
    /// ScriptableObject so the rules can be unit-tested without assets.
    /// </summary>
    public sealed class MatchRules
    {
        public float HidingSeconds = 45f;
        public float HuntingSeconds = 240f;
        public float EscapeSeconds = 45f;
        public float ResultsSeconds = 10f;
        public float MapEventIntervalSeconds = 60f;
        public float MapEventWarningSeconds = 5f;
        public int MinPlayers = 2;
        public int MaxPlayers = 16;

        public SeekerBand[] SeekerBands =
        {
            new SeekerBand(2, 1),
            new SeekerBand(5, 2),
            new SeekerBand(11, 3),
            new SeekerBand(21, 4),
        };

        public float TotalSeconds => HidingSeconds + HuntingSeconds + EscapeSeconds;

        public int HidingTicks(int tickRate) => Ticks.FromSeconds(HidingSeconds, tickRate);
        public int HuntingTicks(int tickRate) => Ticks.FromSeconds(HuntingSeconds, tickRate);
        public int EscapeTicks(int tickRate) => Ticks.FromSeconds(EscapeSeconds, tickRate);
        public int ResultsTicks(int tickRate) => Ticks.FromSeconds(ResultsSeconds, tickRate);

        /// <summary>Throws if the configuration cannot produce a playable match.</summary>
        public void Validate()
        {
            if (HidingSeconds <= 0 || HuntingSeconds <= 0 || EscapeSeconds <= 0)
                throw new InvalidOperationException("Every phase must last longer than 0 seconds.");
            if (MinPlayers < 2) throw new InvalidOperationException("A match needs at least 2 players.");
            if (MaxPlayers < MinPlayers) throw new InvalidOperationException("MaxPlayers must be at least MinPlayers.");
            if (MapEventIntervalSeconds <= MapEventWarningSeconds)
                throw new InvalidOperationException("The map event interval must be longer than its warning.");
            if (SeekerBands == null || SeekerBands.Length == 0)
                throw new InvalidOperationException("At least one seeker band is required.");
            for (int i = 0; i < SeekerBands.Length; i++)
            {
                if (SeekerBands[i].Seekers < 1) throw new InvalidOperationException("Every band needs at least 1 seeker.");
                if (i > 0 && SeekerBands[i].MinPlayers <= SeekerBands[i - 1].MinPlayers)
                    throw new InvalidOperationException("Seeker bands must be sorted by MinPlayers, with no duplicates.");
            }
        }
    }
}
