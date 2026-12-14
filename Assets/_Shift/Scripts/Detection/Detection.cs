using System;
using System.Collections.Generic;
using Shift.Core;
using UnityEngine;

namespace Shift.Detection
{
    [Flags]
    public enum SuspicionCue : byte
    {
        None = 0,
        Running = 1 << 0,
        Jumping = 1 << 1,
        MovingDisguised = 1 << 2,
        Transformed = 1 << 3,
        Interacted = 1 << 4,
        RestrictedZone = 1 << 5,
    }

    /// <summary>
    /// Host-only record of each hider's last suspicious action. Never replicated: sending it to
    /// clients would reveal which props are players.
    /// </summary>
    public sealed class SuspicionTracker
    {
        private readonly Dictionary<int, int> _lastTick = new Dictionary<int, int>();

        public void Report(int playerId, SuspicionCue cue, int tick)
        {
            if (cue == SuspicionCue.None) return;
            _lastTick[playerId] = tick;
        }

        public bool IsSuspicious(int playerId, int tick, int memoryTicks) =>
            _lastTick.TryGetValue(playerId, out var t) && tick - t <= memoryTicks;

        public void Forget(int playerId) => _lastTick.Remove(playerId);
        public void Clear() => _lastTick.Clear();

        /// <summary>Which cues a hider showed this step.</summary>
        public static SuspicionCue Evaluate(bool running, bool jumped, bool moving, bool disguised, bool transformedThisStep, bool interacted)
        {
            var c = SuspicionCue.None;
            if (running) c |= SuspicionCue.Running;
            if (jumped) c |= SuspicionCue.Jumping;
            if (moving && disguised) c |= SuspicionCue.MovingDisguised;
            if (transformedThisStep) c |= SuspicionCue.Transformed;
            if (interacted) c |= SuspicionCue.Interacted;
            return c;
        }
    }

    public struct ScanCandidate
    {
        public int PlayerId;
        public Vector3 Position;
        public bool Suspicious;
        public bool Active; // not captured / escaped
    }

    /// <summary>
    /// Echo Scanner: reveals <i>where suspicious activity happened</i> near the seeker, never exact
    /// positions or identities. Quiet, still hiders are not revealed at all.
    /// </summary>
    public static class EchoScan
    {
        public const int MaxPings = 6;

        public static int Select(Vector3 origin, float radius, IReadOnlyList<ScanCandidate> candidates, float fuzz, uint seed, Vector3[] pingsOut)
        {
            var rng = new DeterministicRandom(seed);
            int n = 0;
            float r2 = radius * radius;
            for (int i = 0; i < candidates.Count && n < pingsOut.Length; i++)
            {
                var c = candidates[i];
                if (!c.Active || !c.Suspicious) continue;
                Vector3 d = c.Position - origin;
                if (d.sqrMagnitude > r2) continue;
                // Uniform-ish offset inside a disc, so the ping marks an area, not a prop.
                float angle = rng.Range(0, 3600) * 0.1f * Mathf.Deg2Rad;
                float dist = Mathf.Sqrt(rng.Range(0, 1001) / 1000f) * fuzz;
                pingsOut[n++] = c.Position + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
            }
            return n;
        }
    }

    /// <summary>Capture geometry checks shared by the host and tests.</summary>
    public static class CaptureRules
    {
        /// <summary>True if the segment a→b passes through the sphere (smoke blocks the seeker's grab).</summary>
        public static bool SegmentHitsSphere(Vector3 a, Vector3 b, Vector3 center, float radius)
        {
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(center - a, ab) / len2) : 0f;
            Vector3 closest = a + ab * t;
            return (closest - center).sqrMagnitude <= radius * radius;
        }

        /// <summary>The grabbed point must be within reach of the seeker's body, not just of the camera.</summary>
        public static bool InReach(Vector3 seekerPosition, Vector3 hitPoint, float range)
        {
            Vector3 d = hitPoint - seekerPosition;
            d.y = 0f;
            return d.magnitude <= range;
        }
    }
}
