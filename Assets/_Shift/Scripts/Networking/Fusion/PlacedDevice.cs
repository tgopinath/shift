using System.Collections.Generic;
using Fusion;
using Shift.Abilities;
using Shift.Core;
using Shift.Match;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// A seeker's placed device: Freeze Trap (freezes the first hider that steps on it) or Motion
    /// Detector (tells its owner when a hider moves nearby, without saying who or exactly where).
    /// Only seekers see devices. All checks run on the host.
    /// </summary>
    public sealed class PlacedDevice : NetworkBehaviour
    {
        public static readonly List<PlacedDevice> Active = new List<PlacedDevice>();

        [Networked] public AbilityKind Kind { get; set; }
        [Networked] public PlayerRef Owner { get; set; }
        [Networked] public Vector3 Position { get; set; }
        [Networked] public float Radius { get; set; }
        [Networked] public int ArmedTick { get; set; }
        [Networked] public int ExpireTick { get; set; }
        [Networked] public float EffectSeconds { get; set; }
        [Networked] private int NextAlertTick { get; set; }

        private GameObject _visual;

        public override void Spawned()
        {
            transform.position = Position;
            Active.Add(this);
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            _visual = BuildVisual(Kind, Radius, content != null ? content.fxMaterial : null);
            _visual.transform.SetParent(transform, false);
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => Active.Remove(this);

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority) return;
            int tick = Runner.Tick;
            if (tick >= ExpireTick) { Runner.Despawn(Object); return; }
            if (tick < ArmedTick) return;

            float r2 = Radius * Radius;
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || !p.IsActiveHider) continue;
                Vector3 d = p.transform.position - Position;
                d.y = 0f;
                if (d.sqrMagnitude > r2) continue;

                if (Kind == AbilityKind.FreezeTrap)
                {
                    p.FrozenUntilTick = tick + Ticks.FromSeconds(EffectSeconds, Runner.TickRate);
                    p.RPC_Frozen(EffectSeconds);
                    NotifyOwner("Your trap caught something!");
                    Runner.Despawn(Object);
                    return;
                }
                if (Kind == AbilityKind.MotionDetector && p.IsMovingNow && tick >= NextAlertTick)
                {
                    NextAlertTick = tick + Ticks.FromSeconds(3f, Runner.TickRate);
                    NotifyOwner("Motion near your sensor");
                    RPC_Blink();
                }
            }
        }

        private void NotifyOwner(string message)
        {
            foreach (var p in NetworkPlayer.All)
                if (p != null && p.Object != null && p.Object.InputAuthority == Owner) { p.SendNotice(message, Position); break; }
        }

        /// <summary>Seekers see a flash on the device; hiders never see devices at all.</summary>
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Blink()
        {
            if (_visual != null && _visual.activeSelf) Shift.Audio.ProceduralSfx.PlayAt(Shift.Audio.ProceduralSfx.Click, Position, 0.8f);
        }

        public override void Render()
        {
            // Visible only to seekers (and while spectating as a caught hider, which follows seekers).
            bool show = FusionNetworkService.Instance != null && FusionNetworkService.Instance.LocalTeam == Team.Seeker;
            if (_visual != null && _visual.activeSelf != show) _visual.SetActive(show);
        }

        private static GameObject BuildVisual(AbilityKind kind, float radius, Material fx)
        {
            var root = new GameObject(kind == AbilityKind.FreezeTrap ? "FreezeTrapVisual" : "MotionSensorVisual");
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(root.transform, false);
            disc.transform.localScale = new Vector3(radius * 2f, 0.005f, radius * 2f);
            disc.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            var rend = disc.GetComponent<Renderer>();
            if (fx != null) rend.sharedMaterial = fx;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", kind == AbilityKind.FreezeTrap ? new Color(0.4f, 0.8f, 1f, 0.25f) : new Color(1f, 0.85f, 0.3f, 0.18f));
            rend.SetPropertyBlock(mpb);

            var core = GameObject.CreatePrimitive(kind == AbilityKind.FreezeTrap ? PrimitiveType.Cube : PrimitiveType.Sphere);
            UnityEngine.Object.Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(root.transform, false);
            core.transform.localScale = new Vector3(0.3f, 0.15f, 0.3f);
            core.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            var coreRend = core.GetComponent<Renderer>();
            if (fx != null) coreRend.sharedMaterial = fx;
            var mpb2 = new MaterialPropertyBlock();
            mpb2.SetColor("_BaseColor", kind == AbilityKind.FreezeTrap ? new Color(0.5f, 0.9f, 1f, 0.9f) : new Color(1f, 0.8f, 0.2f, 0.9f));
            coreRend.SetPropertyBlock(mpb2);
            return root;
        }
    }
}
