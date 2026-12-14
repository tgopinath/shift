using Shift.Match;
using UnityEngine;

namespace Shift.Abilities
{
    /// <summary>The abilities used in a match, by team (MVP: one each).</summary>
    [CreateAssetMenu(menuName = "SHIFT/Ability Set", fileName = "AbilitySet")]
    public sealed class AbilitySet : ScriptableObject
    {
        public AbilityDefinition seekerAbility;
        public AbilityDefinition hiderAbility;

        [Header("Capture")]
        [Min(0.5f)] public float captureRange = 3f;
        [Min(0.05f)] public float captureRadius = 0.35f;
        [Tooltip("Lockout after a wrong guess.")]
        [Min(0)] public float captureMissCooldownSeconds = 1.5f;
        [Min(0)] public float captureHitCooldownSeconds = 0.5f;

        [Header("Detection")]
        [Tooltip("How long a suspicious action stays detectable by the scanner.")]
        [Min(0)] public float suspicionMemorySeconds = 4f;

        public AbilityDefinition For(Team team) => team == Team.Seeker ? seekerAbility : team == Team.Hider ? hiderAbility : null;
    }
}
