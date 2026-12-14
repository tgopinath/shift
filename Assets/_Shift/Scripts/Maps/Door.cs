using System.Collections;
using Shift.Audio;
using Shift.Core;
using Shift.Players;
using UnityEngine;

namespace Shift.Maps
{
    /// <summary>
    /// Hinged door. Tap Interact to open or close. It refuses to close on anyone standing in its
    /// swing, so a player can't be shut inside geometry. Map events can drive it with SetOpen.
    /// </summary>
    public sealed class Door : MonoBehaviour, IInteractable
    {
        [SerializeField] private Transform hinge;
        [SerializeField] private float openAngle = 100f;
        [SerializeField] private float swingSeconds = 0.45f;
        [SerializeField] private Vector3 doorSize = new Vector3(1.4f, 2.4f, 0.12f);
        [SerializeField] private bool startOpen;
        [SerializeField] private bool locked;

        private Coroutine _swing;

        public bool IsOpen { get; private set; }
        /// <summary>Position in the map's door list (set by MapEventDirector), used for networking.</summary>
        public int Index { get; set; } = -1;
        public bool IsMoving => _swing != null;
        public bool Locked { get => locked; set => locked = value; }

        public string Prompt => IsOpen ? "Close door" : "Open door";
        public InteractionKind Kind => InteractionKind.Tap;
        public float HoldSeconds => 0f;

        private void Awake()
        {
            if (hinge == null) hinge = transform;
            IsOpen = startOpen;
            hinge.localRotation = Quaternion.Euler(0f, IsOpen ? openAngle : 0f, 0f);
        }

        public void Configure(Transform hingeTransform, Vector3 size)
        {
            hinge = hingeTransform;
            doorSize = size;
        }

        public bool CanInteract(PlayerRoot player, out string reason)
        {
            reason = null;
            if (locked) { reason = "Locked"; return false; }
            if (IsMoving) { reason = string.Empty; return false; }
            if (IsOpen && SwingBlocked()) { reason = "Someone's in the way"; return false; }
            return true;
        }

        public void Interact(PlayerRoot player)
        {
            if (MapNet.Authority != null && Index >= 0) MapNet.Authority.RequestDoor(Index, !IsOpen);
            else SetOpen(!IsOpen);
        }

        /// <summary>Opens or closes. Returns false if closing is blocked by a player.</summary>
        public bool SetOpen(bool open, bool instant = false, bool force = false)
        {
            if (open == IsOpen && !IsMoving) return true;
            if (!open && !force && SwingBlocked()) return false;
            IsOpen = open;
            if (_swing != null) StopCoroutine(_swing);
            float target = open ? openAngle : 0f;
            if (instant || !isActiveAndEnabled)
            {
                hinge.localRotation = Quaternion.Euler(0f, target, 0f);
                _swing = null;
            }
            else _swing = StartCoroutine(Swing(target));
            ProceduralSfx.PlayAt(ProceduralSfx.Thud, transform.position, 0.6f);
            return true;
        }

        /// <summary>True when a player stands where the closed door would be.</summary>
        public bool SwingBlocked()
        {
            // The swept quarter-circle is approximated by a box the door's width on each side of the frame.
            Vector3 center = transform.position + transform.rotation * new Vector3(doorSize.x * 0.5f, doorSize.y * 0.5f, 0f);
            Vector3 half = new Vector3(doorSize.x * 0.5f, doorSize.y * 0.5f - 0.05f, doorSize.x * 0.5f);
            return Physics.CheckBox(center, half, transform.rotation, 1 << ShiftLayers.Player, QueryTriggerInteraction.Ignore);
        }

        private IEnumerator Swing(float targetAngle)
        {
            float start = hinge.localEulerAngles.y;
            if (start > 180f) start -= 360f;
            for (float t = 0f; t < swingSeconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / swingSeconds);
                hinge.localRotation = Quaternion.Euler(0f, Mathf.Lerp(start, targetAngle, k), 0f);
                yield return null;
            }
            hinge.localRotation = Quaternion.Euler(0f, targetAngle, 0f);
            _swing = null;
        }
    }
}
