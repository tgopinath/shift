using System.Collections.Generic;
using Fusion;
using Shift.Disguise;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Smoke Bomb cloud. Spawned by the host; everyone sees the particles. While it lasts, the host
    /// refuses captures whose line passes through it. Despawns itself when it expires.
    /// </summary>
    public sealed class SmokeCloud : NetworkBehaviour
    {
        public static readonly List<SmokeCloud> Active = new List<SmokeCloud>();

        [Networked] public Vector3 Center { get; set; }
        [Networked] public float Radius { get; set; }
        [Networked] public int ExpireTick { get; set; }

        private ParticleSystem _ps;

        public override void Spawned()
        {
            transform.position = Center;
            Active.Add(this);
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            _ps = Fx.Smoke(transform, Radius, content != null ? content.fxMaterial : null);
            Shift.Audio.ProceduralSfx.PlayAt(Shift.Audio.ProceduralSfx.Poof, Center, 1f);
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => Active.Remove(this);

        public override void FixedUpdateNetwork()
        {
            if (Object.HasStateAuthority && Runner.Tick >= ExpireTick) Runner.Despawn(Object);
        }

        public override void Render()
        {
            if (_ps == null) return;
            // Stop emitting a second before the end so the cloud thins out instead of popping.
            float left = (ExpireTick - (int)Runner.Tick) / (float)Runner.TickRate;
            var e = _ps.emission;
            e.enabled = left > 1f;
        }

        /// <summary>True if any active cloud covers part of the segment a→b.</summary>
        public static bool Blocks(Vector3 a, Vector3 b)
        {
            foreach (var c in Active)
                if (c != null && Shift.Detection.CaptureRules.SegmentHitsSphere(a, b, c.Center + Vector3.up, c.Radius)) return true;
            return false;
        }

        public static bool Contains(Vector3 point)
        {
            foreach (var c in Active)
                if (c != null && (point - (c.Center + Vector3.up)).sqrMagnitude <= c.Radius * c.Radius) return true;
            return false;
        }
    }
}
