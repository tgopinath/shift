using Shift.Match;
using UnityEngine;

namespace Shift.Abilities
{
    public enum AbilityKind : byte
    {
        None = 0,
        EchoScanner = 1,
        SmokeBomb = 2,
        Decoy = 3,          // later
        SpeedBoost = 4,     // later
        FreezeTrap = 5,     // later
        MotionDetector = 6, // later
    }

    /// <summary>Balance for one ability. Create via Assets ▸ Create ▸ SHIFT ▸ Ability.</summary>
    [CreateAssetMenu(menuName = "SHIFT/Ability", fileName = "Ability")]
    public sealed class AbilityDefinition : ScriptableObject
    {
        public AbilityKind kind = AbilityKind.EchoScanner;
        public string displayName = "Echo Scanner";
        public Team team = Team.Seeker;
        [Min(0)] public float cooldownSeconds = 15f;
        [Min(0)] public float durationSeconds = 3f;
        [Min(0)] public float radius = 10f;
        [Tooltip("Echo Scanner: random offset applied to each revealed position, metres.")]
        [Min(0)] public float fuzz = 1.5f;
    }
}
