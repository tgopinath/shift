using System.Collections.Generic;
using UnityEngine;

namespace Shift.Match
{
    /// <summary>Designer-facing match balance. Create via Assets ▸ Create ▸ SHIFT ▸ Match Settings.</summary>
    [CreateAssetMenu(menuName = "SHIFT/Match Settings", fileName = "MatchSettings")]
    public sealed class MatchSettings : ScriptableObject
    {
        [Header("Phases (seconds)")]
        [Min(1)] public float hidingSeconds = 45f;
        [Min(1)] public float huntingSeconds = 240f;
        [Min(1)] public float escapeSeconds = 45f;
        [Min(1)] public float resultsSeconds = 10f;

        [Header("Map events")]
        [Min(1)] public float mapEventIntervalSeconds = 60f;
        [Min(0)] public float mapEventWarningSeconds = 5f;

        [Header("Players")]
        [Range(2, 30)] public int minPlayers = 2;
        [Range(2, 30)] public int maxPlayers = 16;

        [Tooltip("From MinPlayers upward, use this many seekers. Sorted ascending.")]
        public List<SeekerBand> seekerBands = new List<SeekerBand>
        {
            new SeekerBand(2, 1),
            new SeekerBand(5, 2),
            new SeekerBand(11, 3),
            new SeekerBand(21, 4),
        };

        public float TotalSeconds => hidingSeconds + huntingSeconds + escapeSeconds;

        public MatchRules ToRules()
        {
            var rules = new MatchRules
            {
                HidingSeconds = hidingSeconds,
                HuntingSeconds = huntingSeconds,
                EscapeSeconds = escapeSeconds,
                ResultsSeconds = resultsSeconds,
                MapEventIntervalSeconds = mapEventIntervalSeconds,
                MapEventWarningSeconds = mapEventWarningSeconds,
                MinPlayers = minPlayers,
                MaxPlayers = maxPlayers,
                SeekerBands = seekerBands.ToArray(),
            };
            rules.Validate();
            return rules;
        }

        private void OnValidate()
        {
            if (maxPlayers < minPlayers) maxPlayers = minPlayers;
            seekerBands.Sort((a, b) => a.MinPlayers.CompareTo(b.MinPlayers));
        }
    }
}
