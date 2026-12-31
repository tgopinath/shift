namespace Shift.Bots
{
    /// <summary>
    /// How bots learn when a move pays off: a running success rate (exponential moving average) that
    /// scales how often they try it. Bots share one learner per move for the whole session, so after a
    /// few rounds a shelter that keeps getting knocked down is built less often, and a shove that keeps
    /// landing is tried more. It never drops to zero, so a bot still tries now and then and can recover.
    /// </summary>
    public sealed class UsageLearner
    {
        public const float Alpha = 0.25f;
        public const float MinRate = 0.15f;

        /// <summary>Running success rate, 0–1 (starts at 0.5: no opinion yet).</summary>
        public float Rate { get; private set; } = 0.5f;
        public int Tries { get; private set; }
        public int Successes { get; private set; }

        public void Record(bool success)
        {
            Tries++;
            if (success) Successes++;
            Rate += Alpha * ((success ? 1f : 0f) - Rate);
            if (Rate < MinRate) Rate = MinRate;
        }

        /// <summary>Chance to use the move now: the base chance scaled by how well it has gone (×0.3 … ×1.5).</summary>
        public float Chance(float baseChance) => UnityEngine.Mathf.Clamp01(baseChance * (0.3f + 1.2f * Rate));

        public void Reset()
        {
            Rate = 0.5f;
            Tries = Successes = 0;
        }

        /// <summary>Shared by all bots in this session.</summary>
        public static readonly UsageLearner Shelters = new UsageLearner();
        public static readonly UsageLearner Shoves = new UsageLearner();
    }
}
