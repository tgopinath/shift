using System;
using Shift.Core;

namespace Shift.Match
{
    /// <summary>
    /// When map events fire during the hunting phase, and in what order. Event i fires at
    /// huntingStart + (i + 1) × interval, for every slot that falls strictly before hunting ends
    /// (4-minute hunt, 60 s interval → events at 1:00, 2:00 and 3:00).
    /// The host stores the index of the last event it ran in networked state; <see cref="TryGetDue"/>
    /// only ever returns the next index, so an event cannot run twice.
    /// </summary>
    public sealed class MapEventSchedule
    {
        public int HuntingStartTick { get; }
        public int HuntingTicks { get; }
        public int IntervalTicks { get; }
        public int WarningTicks { get; }
        public int Count { get; }

        public MapEventSchedule(int huntingStartTick, int huntingTicks, int intervalTicks, int warningTicks)
        {
            if (huntingTicks <= 0) throw new ArgumentOutOfRangeException(nameof(huntingTicks));
            if (intervalTicks <= 0) throw new ArgumentOutOfRangeException(nameof(intervalTicks));
            if (warningTicks < 0 || warningTicks >= intervalTicks) throw new ArgumentOutOfRangeException(nameof(warningTicks));
            HuntingStartTick = huntingStartTick;
            HuntingTicks = huntingTicks;
            IntervalTicks = intervalTicks;
            WarningTicks = warningTicks;
            Count = (huntingTicks - 1) / intervalTicks;
        }

        public static MapEventSchedule FromRules(MatchRules rules, int huntingStartTick, int tickRate) =>
            new MapEventSchedule(huntingStartTick, rules.HuntingTicks(tickRate),
                Ticks.FromSeconds(rules.MapEventIntervalSeconds, tickRate),
                Ticks.FromSeconds(rules.MapEventWarningSeconds, tickRate));

        public int FireTick(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            return HuntingStartTick + (index + 1) * IntervalTicks;
        }

        public int WarningTick(int index) => FireTick(index) - WarningTicks;

        /// <summary>
        /// Returns the event that should run now, given the last one that ran (-1 = none).
        /// Call repeatedly until it returns false to catch up after a stall.
        /// </summary>
        public bool TryGetDue(int tick, int lastFiredIndex, out int index)
        {
            index = lastFiredIndex + 1;
            if (index < 0 || index >= Count) return false;
            return tick >= FireTick(index);
        }

        /// <summary>True during the warning window before an event; gives the seconds-left countdown source.</summary>
        public bool IsWarning(int tick, int lastFiredIndex, out int index, out int ticksUntilFire)
        {
            index = lastFiredIndex + 1;
            ticksUntilFire = 0;
            if (index < 0 || index >= Count) return false;
            int fire = FireTick(index);
            if (tick < fire - WarningTicks || tick >= fire) return false;
            ticksUntilFire = fire - tick;
            return true;
        }

        /// <summary>
        /// Deterministic event order from a shared seed: shuffled bags of the pool, with no event
        /// repeated back-to-back across bag boundaries (when the pool has more than one event).
        /// </summary>
        public static int[] Order(uint seed, int poolSize, int count)
        {
            if (poolSize <= 0) throw new ArgumentOutOfRangeException(nameof(poolSize));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            var rng = new DeterministicRandom(seed);
            var result = new int[count];
            var bag = new int[poolSize];
            int filled = 0, previous = -1;
            while (filled < count)
            {
                for (int i = 0; i < poolSize; i++) bag[i] = i;
                rng.Shuffle(bag);
                if (poolSize > 1 && bag[0] == previous) (bag[0], bag[poolSize - 1]) = (bag[poolSize - 1], bag[0]);
                for (int i = 0; i < poolSize && filled < count; i++) result[filled++] = bag[i];
                previous = result[filled - 1];
            }
            return result;
        }
    }
}
