using System.Collections.Generic;
using UnityEngine;

namespace Shift.Match
{
    /// <summary>
    /// Taunt: a hider plays a sound and an emote that gives their position away for a moment, in
    /// exchange for points. Shared by the host, the offline match and the HUD.
    /// </summary>
    public static class TauntRules
    {
        public const float CooldownSeconds = 20f;
        /// <summary>How long the emote above the hider stays visible.</summary>
        public const float RevealSeconds = 2.5f;
        /// <summary>How far the taunt sound carries.</summary>
        public const float SoundRange = 32f;
        /// <summary>Only this many taunts per match earn points (no farming).</summary>
        public const int MaxRewardedPerMatch = 5;
        public const int EmoteCount = 4;

        public static bool CanTaunt(Team team, MatchPhase phase, bool isOut) =>
            team == Team.Hider && !isOut && (phase == MatchPhase.Hunting || phase == MatchPhase.Escape);

        public static string Emote(byte index)
        {
            switch (index % EmoteCount)
            {
                case 0: return "Catch me!";
                case 1: return "Over here!";
                case 2: return "Too slow!";
                default: return "Peekaboo!";
            }
        }
    }

    /// <summary>
    /// Paint-to-blend: a disguised hider takes the colour of the surface under them. The tint goes
    /// when they change disguise or turn back.
    /// </summary>
    public static class PaintRules
    {
        public const float CooldownSeconds = 12f;
        /// <summary>How strongly the sampled colour replaces the prop's own colours (0–1).</summary>
        public const float Strength = 0.8f;

        public static bool CanPaint(Team team, MatchPhase phase, bool isOut, bool disguised) =>
            disguised && !isOut && team == Team.Hider && phase != MatchPhase.Results && phase != MatchPhase.NotStarted;

        /// <summary>Packs an opaque colour into an int (0 = no paint), for networking.</summary>
        public static int Pack(byte r, byte g, byte b) => (1 << 24) | (r << 16) | (g << 8) | b;

        public static bool TryUnpack(int packed, out byte r, out byte g, out byte b)
        {
            r = (byte)((packed >> 16) & 0xFF);
            g = (byte)((packed >> 8) & 0xFF);
            b = (byte)(packed & 0xFF);
            return (packed & (1 << 24)) != 0;
        }
    }
}

namespace Shift.Match
{
    /// <summary>
    /// Shelter: a hider stacks the movable props around them into a short wall that blocks the seekers'
    /// view (and their grab) for a few seconds. Limited charges per match, so it is a panic button,
    /// not a fort. Building is noisy (the scanner hears it) and a seeker's shove knocks the wall down.
    /// Shared by the online host, the solo match, the bots and the HUD.
    /// </summary>
    public static class ShelterRules
    {
        public const int ChargesPerMatch = 2;
        public const float DurationSeconds = 8f;
        /// <summary>Minimum time between two shelters by the same hider.</summary>
        public const float CooldownSeconds = 15f;
        /// <summary>Props within this distance of the hider can be stacked.</summary>
        public const float GatherRadius = 5f;
        public const int MinProps = 2;
        public const int MaxProps = 4;
        /// <summary>How far in front of the hider the wall stands, metres.</summary>
        public const float WallDistance = 1.15f;
        public const float WallWidth = 2.2f;
        public const float WallHeight = 1.95f;
        public const float WallThickness = 0.5f;

        /// <summary>Only active hiders, only while the hunt is on (in Hiding nobody is looking yet).</summary>
        public static bool CanBuild(Team team, MatchPhase phase, bool isOut, int used) =>
            team == Team.Hider && !isOut && used < ChargesPerMatch && (phase == MatchPhase.Hunting || phase == MatchPhase.Escape);

        public static int ChargesLeft(int used) => System.Math.Max(0, ChargesPerMatch - used);

        /// <summary>Centre of the wall's footprint for a hider at <paramref name="hider"/> facing <paramref name="yawDegrees"/>.</summary>
        public static Vector3 WallCenter(Vector3 hider, float yawDegrees) =>
            hider + Quaternion.Euler(0f, yawDegrees, 0f) * Vector3.forward * WallDistance;

        /// <summary>
        /// Picks up to <see cref="MaxProps"/> props to stack, nearest first, within the gather radius.
        /// <paramref name="available"/>[i] false skips a prop (already in another shelter). Returns how
        /// many were picked into <paramref name="picked"/> (indices into <paramref name="props"/>), or 0
        /// when fewer than <see cref="MinProps"/> are close enough.
        /// </summary>
        public static int PickProps(Vector3 hider, IReadOnlyList<Vector3> props, IReadOnlyList<bool> available, int[] picked)
        {
            int n = 0;
            float r2 = GatherRadius * GatherRadius;
            var order = new List<(float d, int i)>();
            for (int i = 0; i < props.Count; i++)
            {
                if (available != null && i < available.Count && !available[i]) continue;
                Vector3 d = props[i] - hider;
                d.y = 0f;
                float sq = d.sqrMagnitude;
                if (sq <= r2) order.Add((sq, i));
            }
            order.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.i.CompareTo(b.i));
            for (int k = 0; k < order.Count && n < MaxProps && n < picked.Length; k++) picked[n++] = order[k].i;
            return n >= MinProps ? n : 0;
        }

        /// <summary>
        /// Where the stacked props go, in wall space (x across, y up, z = 0 on the wall line): two
        /// side by side at the bottom, then the rest on top, so 2–4 props make a wall of the same width.
        /// </summary>
        public static Vector3 SlotLocal(int slot, int count)
        {
            float half = WallWidth * 0.25f;
            switch (slot)
            {
                case 0: return new Vector3(-half, 0f, 0f);
                case 1: return new Vector3(half, 0f, 0f);
                case 2: return count == 3 ? new Vector3(0f, WallHeight * 0.5f, 0f) : new Vector3(-half, WallHeight * 0.5f, 0f);
                default: return new Vector3(half, WallHeight * 0.5f, 0f);
            }
        }

        /// <summary>The <paramref name="slot"/>th prop's world position in a wall built at <paramref name="center"/>.</summary>
        public static Vector3 SlotWorld(Vector3 center, float yawDegrees, int slot, int count) =>
            center + Quaternion.Euler(0f, yawDegrees, 0f) * SlotLocal(slot, count);

        /// <summary>Packs up to four prop indices (0–254) into one int for the network (0 = none).</summary>
        public static int PackProps(int[] picked, int count)
        {
            int packed = 0;
            for (int k = 0; k < count && k < 4; k++) packed |= ((picked[k] + 1) & 0xFF) << (8 * k);
            return packed;
        }

        public static int UnpackProps(int packed, int[] into)
        {
            int n = 0;
            for (int k = 0; k < 4; k++)
            {
                int v = (packed >> (8 * k)) & 0xFF;
                if (v == 0) break;
                into[n++] = v - 1;
            }
            return n;
        }
    }

    /// <summary>
    /// Shove: a seeker pushes whatever is right in front of them, a hider (knocked back, and a disguised
    /// one gives itself away by sliding) or a shelter (knocked down at once). Short reach, narrow cone,
    /// long cooldown, so it breaks a stand-off without replacing the catch.
    /// </summary>
    public static class ShoveRules
    {
        public const float Range = 2.6f;
        /// <summary>Half-angle of the cone in front of the seeker.</summary>
        public const float HalfAngleDegrees = 50f;
        public const float CooldownSeconds = 8f;
        /// <summary>Starting speed of the knock-back, m/s (it slows to a stop in about half a second).</summary>
        public const float KnockbackSpeed = 7f;
        /// <summary>How fast a push dies away, m/s².</summary>
        public const float PushDecay = 14f;
        /// <summary>A shoved player can't be shoved again for this long (no juggling).</summary>
        public const float ImmunitySeconds = 2f;

        public static bool CanShove(Team team, MatchPhase phase, bool isOut) =>
            team == Team.Seeker && !isOut && (phase == MatchPhase.Hunting || phase == MatchPhase.Escape);

        /// <summary>True if <paramref name="target"/> is within reach and inside the cone in front of the seeker.</summary>
        public static bool InCone(Vector3 seeker, float yawDegrees, Vector3 target, float range = Range)
        {
            Vector3 d = target - seeker;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist > range) return false;
            if (dist < 0.05f) return true;
            Vector3 fwd = Quaternion.Euler(0f, yawDegrees, 0f) * Vector3.forward;
            return Vector3.Angle(fwd, d) <= HalfAngleDegrees;
        }

        /// <summary>Knock-back velocity for a target: away from the seeker, flat, at full speed.</summary>
        public static Vector3 Knockback(Vector3 seeker, float yawDegrees, Vector3 target)
        {
            Vector3 d = target - seeker;
            d.y = 0f;
            if (d.sqrMagnitude < 0.0025f) d = Quaternion.Euler(0f, yawDegrees, 0f) * Vector3.forward;
            return d.normalized * KnockbackSpeed;
        }

        /// <summary>A push one step later: it slows down at <see cref="PushDecay"/> and stops.</summary>
        public static Vector3 Decay(Vector3 push, float dt) => Vector3.MoveTowards(push, Vector3.zero, PushDecay * dt);

        /// <summary>Total distance a push from full speed travels (for tuning and tests).</summary>
        public static float PushDistance => KnockbackSpeed * KnockbackSpeed / (2f * PushDecay);
    }
}
