using System.Collections.Generic;
using Shift.Match;
using UnityEngine;

namespace Shift.Abilities
{
    /// <summary>The abilities each team can pick from (first entry is the default), plus capture and detection tuning.</summary>
    [CreateAssetMenu(menuName = "SHIFT/Ability Set", fileName = "AbilitySet")]
    public sealed class AbilitySet : ScriptableObject
    {
        public List<AbilityDefinition> seekerAbilities = new List<AbilityDefinition>();
        public List<AbilityDefinition> hiderAbilities = new List<AbilityDefinition>();

        [Header("Capture")]
        [Min(0.5f)] public float captureRange = 3f;
        [Min(0.05f)] public float captureRadius = 0.35f;
        [Tooltip("Lockout after a wrong guess.")]
        [Min(0)] public float captureMissCooldownSeconds = 1.5f;
        [Min(0)] public float captureHitCooldownSeconds = 0.5f;

        [Header("Detection")]
        [Tooltip("How long a suspicious action stays detectable by the scanner.")]
        [Min(0)] public float suspicionMemorySeconds = 4f;

        public IReadOnlyList<AbilityDefinition> Options(Team team) => team == Team.Seeker ? seekerAbilities : hiderAbilities;

        /// <summary>The team's ability of the chosen kind, or the team default if that kind isn't on the list.</summary>
        public AbilityDefinition For(Team team, AbilityKind chosen = AbilityKind.None)
        {
            var list = Options(team);
            if (team == Team.None || list.Count == 0) return null;
            foreach (var a in list) if (a != null && a.kind == chosen) return a;
            return list[0];
        }

        /// <summary>The next option after <paramref name="current"/> for a team (lobby picker).</summary>
        public AbilityKind Next(Team team, AbilityKind current)
        {
            var list = Options(team);
            if (list.Count == 0) return AbilityKind.None;
            int i = 0;
            for (; i < list.Count; i++) if (list[i] != null && list[i].kind == current) break;
            return list[(i + 1) % list.Count].kind;
        }
    }
}
