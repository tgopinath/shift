using Fusion;
using Shift.Movement;
using Shift.Players;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Gathers the local player's input every frame (touch HUD + camera) and hands it to Fusion
    /// once per tick. Held buttons repeat on every tick; presses between ticks are kept until sent,
    /// so a tap is never lost or doubled when frames and ticks don't line up.
    /// </summary>
    public sealed class LocalInputCollector : MonoBehaviour
    {
        private IPlayerInputSource _source;
        private ThirdPersonCamera _camera;
        private Vector2 _move;
        private PlayerButtons _held;
        private PlayerButtons _pressedSinceTick;
        private byte _requestedDisguise;

        /// <summary>When set, replaces device input (automated tests and bots).</summary>
        public RawInput? Override { get; set; }
        /// <summary>When set, replaces the camera yaw/pitch sent to the host (automated tests).</summary>
        public Vector2? AimOverride { get; set; }

        public void Bind(IPlayerInputSource source, ThirdPersonCamera camera)
        {
            _source = source;
            _camera = camera;
        }

        private void Update()
        {
            RawInput raw;
            if (Override.HasValue) raw = Override.Value;
            else if (_source != null) raw = _source.Read();
            else return;

            if (_camera != null) _camera.ApplyLookDelta(raw.LookDeltaDegrees);
            _move = raw.Move;
            _pressedSinceTick |= raw.Buttons & ~_held;
            _held = raw.Buttons;
            if ((raw.Buttons & PlayerButtons.Disguise) != 0) _requestedDisguise = raw.RequestedDisguise;
        }

        public void Provide(NetworkInput input)
        {
            var buttons = _held | _pressedSinceTick;
            input.Set(new NetInput
            {
                Move = _move,
                Yaw = AimOverride.HasValue ? AimOverride.Value.x : _camera != null ? _camera.Yaw : 0f,
                Pitch = AimOverride.HasValue ? AimOverride.Value.y : _camera != null ? _camera.Pitch : 0f,
                Buttons = (ushort)buttons,
                RequestedDisguise = _requestedDisguise,
            });
            _pressedSinceTick = PlayerButtons.None;
        }
    }
}
