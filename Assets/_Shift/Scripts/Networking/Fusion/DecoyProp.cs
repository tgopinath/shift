using System.Collections.Generic;
using Fusion;
using Shift.Core;
using Shift.Disguise;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Hider's Decoy: a copy of their current disguise that shuffles forward, then sits still. Its
    /// motion is computed from networked start values, so every peer sees the same path. A seeker who
    /// grabs it wastes a catch (miss cooldown) and the decoy pops. Scans treat it as a moving hider.
    /// </summary>
    public sealed class DecoyProp : NetworkBehaviour
    {
        public static readonly List<DecoyProp> Active = new List<DecoyProp>();

        [Networked] public byte DisguiseId { get; set; }
        [Networked] public Vector3 Start { get; set; }
        [Networked] public Vector3 Direction { get; set; }
        [Networked] public float Yaw { get; set; }
        [Networked] public int StartTick { get; set; }
        [Networked] public int ExpireTick { get; set; }

        public const float WalkSeconds = 3f;
        public const float WalkDistance = 4f;

        private BoxCollider _box;

        public bool IsMoving => Runner != null && ((int)Runner.Tick - StartTick) < WalkSeconds * Runner.TickRate;

        public override void Spawned()
        {
            Active.Add(this);
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            DisguiseDefinition def = null;
            if (content != null && content.playerPrefab != null)
            {
                var catalog = content.playerPrefab.GetComponent<DisguiseController>()?.Catalog;
                def = catalog != null ? catalog.Get(DisguiseId == 0 ? (byte)1 : DisguiseId) : null;
            }
            if (def != null && def.prefab != null)
            {
                var vis = Instantiate(def.prefab, transform, false);
                foreach (var c in vis.GetComponentsInChildren<Collider>()) Destroy(c);
                foreach (var p in vis.GetComponentsInChildren<DisguiseProp>()) Destroy(p);
                _box = gameObject.AddComponent<BoxCollider>();
                _box.size = def.size;
                _box.center = new Vector3(0f, def.size.y * 0.5f, 0f);
            }
            // On the Player layer so a seeker's grab can hit it, like a real disguised player.
            foreach (var t in GetComponentsInChildren<Transform>()) t.gameObject.layer = ShiftLayers.Player;
            Place();
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => Active.Remove(this);

        public override void FixedUpdateNetwork()
        {
            if (Object.HasStateAuthority && Runner.Tick >= ExpireTick) { Runner.Despawn(Object); return; }
            Place();
        }

        public override void Render() => Place();

        private void Place()
        {
            if (Runner == null) return;
            float t = Mathf.Clamp01(((int)Runner.Tick - StartTick) / (WalkSeconds * Runner.TickRate));
            transform.SetPositionAndRotation(Start + Direction * (WalkDistance * t), Quaternion.Euler(0f, Yaw, 0f));
        }

        /// <summary>Host: a seeker grabbed the decoy.</summary>
        public void HostPop()
        {
            if (!Object.HasStateAuthority) return;
            RPC_Pop(transform.position);
            Runner.Despawn(Object);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Pop(Vector3 at) => Shift.Audio.ProceduralSfx.PlayAt(Shift.Audio.ProceduralSfx.Poof, at, 1f);
    }
}
