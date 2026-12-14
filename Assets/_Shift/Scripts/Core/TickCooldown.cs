using System;

namespace Shift.Core
{
    /// <summary>
    /// Tick-based cooldown. Ticks come from the network simulation, so every peer that
    /// knows the same ReadyTick agrees on whether the cooldown has finished. Holds no
    /// reference to wall-clock time.
    /// </summary>
    [Serializable]
    public struct TickCooldown
    {
        /// <summary>First tick on which the action is available again. 0 = never started.</summary>
        public int ReadyTick;

        public bool IsReady(int currentTick) => currentTick >= ReadyTick;

        public int RemainingTicks(int currentTick) => Math.Max(0, ReadyTick - currentTick);

        /// <summary>Starts the cooldown. Returns false (and changes nothing) if it is still running.</summary>
        public bool TryStart(int currentTick, int durationTicks)
        {
            if (durationTicks < 0) throw new ArgumentOutOfRangeException(nameof(durationTicks));
            if (!IsReady(currentTick)) return false;
            ReadyTick = currentTick + durationTicks;
            return true;
        }

        /// <summary>0..1 progress towards ready, for UI fill bars.</summary>
        public float Progress01(int currentTick, int durationTicks)
        {
            if (durationTicks <= 0) return 1f;
            return 1f - Math.Min(1f, RemainingTicks(currentTick) / (float)durationTicks);
        }
    }

    public static class Ticks
    {
        /// <summary>Converts seconds to whole ticks, rounding up so a duration is never shortened.</summary>
        public static int FromSeconds(float seconds, int tickRate)
        {
            if (tickRate <= 0) throw new ArgumentOutOfRangeException(nameof(tickRate));
            if (seconds <= 0f) return 0;
            return (int)Math.Ceiling(seconds * tickRate - 1e-4);
        }

        public static float ToSeconds(int ticks, int tickRate)
        {
            if (tickRate <= 0) throw new ArgumentOutOfRangeException(nameof(tickRate));
            return ticks / (float)tickRate;
        }
    }
}
