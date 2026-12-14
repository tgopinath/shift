using System;

namespace Shift.Core
{
    /// <summary>
    /// Small seeded random generator (xorshift32) that produces the same sequence on every
    /// platform and runtime. Used wherever the host and clients must agree on a "random"
    /// result from a shared seed (team picks, map event order).
    /// </summary>
    public struct DeterministicRandom
    {
        private uint _state;

        public DeterministicRandom(uint seed)
        {
            // xorshift has a fixed point at 0; remap it.
            _state = seed == 0 ? 0x9E3779B9u : seed;
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>Returns a value in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be greater than minInclusive.");
            uint span = (uint)(maxExclusive - minInclusive);
            return minInclusive + (int)(NextUInt() % span);
        }

        /// <summary>Fisher–Yates shuffle of the array in place.</summary>
        public void Shuffle<T>(T[] items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }
    }
}
