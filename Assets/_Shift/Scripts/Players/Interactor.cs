using Shift.Core;
using UnityEngine;

namespace Shift.Players
{
    /// <summary>
    /// Finds the nearest usable thing in front of the player and runs it on Interact:
    /// tap kinds on press, hold kinds after the button is held for their duration.
    /// </summary>
    public sealed class Interactor : MonoBehaviour, IPlayerSimulation
    {
        [SerializeField] private float reach = 1.6f;
        [SerializeField] private float forwardOffset = 0.7f;

        private readonly Collider[] _hits = new Collider[16];
        private float _held;
        private IInteractable _holdTarget;

        public int Order => 300;
        public IInteractable Current { get; private set; }
        /// <summary>True on the step an interaction was used (a suspicious action for hiders).</summary>
        public bool UsedThisStep { get; private set; }
        public float HoldProgress01 => _holdTarget != null && _holdTarget.HoldSeconds > 0f ? Mathf.Clamp01(_held / _holdTarget.HoldSeconds) : 0f;

        public void Simulate(PlayerRoot player, in PlayerInputData input, in ButtonEdges edges, float dt)
        {
            UsedThisStep = false;
            Current = FindBest(player);

            if (Current == null) { ResetHold(); return; }

            if (Current.Kind == InteractionKind.Tap)
            {
                ResetHold();
                if (edges.WasPressed(PlayerButtons.Interact)) UsedThisStep = TryUse(player, Current);
                return;
            }

            // Hold: progress while the button stays down on the same target.
            if (!input.IsHeld(PlayerButtons.Interact)) { ResetHold(); return; }
            if (_holdTarget != null && !ReferenceEquals(_holdTarget, Current)) ResetHold();

            if (_holdTarget == null)
            {
                if (!Current.CanInteract(player, out var reason)) { if (edges.WasPressed(PlayerButtons.Interact)) player.Say(reason); return; }
                _holdTarget = Current;
            }

            _held += dt;
            if (_held >= _holdTarget.HoldSeconds)
            {
                var target = _holdTarget;
                ResetHold();
                UsedThisStep = TryUse(player, target);
            }
        }

        private void ResetHold()
        {
            _held = 0f;
            _holdTarget = null;
        }

        private static bool TryUse(PlayerRoot player, IInteractable target)
        {
            if (target.CanInteract(player, out var reason)) { target.Interact(player); return true; }
            player.Say(reason);
            return false;
        }

        private IInteractable FindBest(PlayerRoot player)
        {
            Vector3 probe = transform.position + Vector3.up * 0.9f + FlatForward(player) * forwardOffset;
            int n = Physics.OverlapSphereNonAlloc(probe, reach, _hits, ShiftLayers.NotPlayerMask, QueryTriggerInteraction.Collide);
            IInteractable best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var it = _hits[i].GetComponentInParent<IInteractable>();
                if (it == null) continue;
                float d = (it.transform.position - probe).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = it; }
            }
            return best;
        }

        private Vector3 FlatForward(PlayerRoot player)
        {
            float yaw = player.LastInput.Yaw;
            return Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        }
    }
}
