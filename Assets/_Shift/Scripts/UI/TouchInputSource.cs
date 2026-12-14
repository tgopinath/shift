using Shift.Players;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Shift.UI
{
    /// <summary>
    /// Merges the on-screen controls with keyboard and mouse (for the Editor and desktop test
    /// builds) into one <see cref="RawInput"/> per frame.
    /// Keyboard: WASD move, Shift run, Space jump, E interact, F disguise menu, X change back,
    /// 1–0 disguise directly, Q/R rotate, G ability, C or middle mouse capture, right mouse drag to look, Esc menu.
    /// </summary>
    public sealed class TouchInputSource : MonoBehaviour, IPlayerInputSource
    {
        public VirtualJoystick joystick;
        public TouchLookArea lookArea;
        public TouchButton jump;
        public TouchButton interact;
        public TouchButton rotateLeft;
        public TouchButton rotateRight;
        public TouchButton ability;
        public TouchButton capture;
        public float mouseDegreesPerPixel = 0.12f;

        private static readonly Key[] DigitKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
            Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0,
        };

        private byte _pendingDisguise;
        private bool _pendingDisguisePress;

        /// <summary>Asks to become a disguise (0 = change back) on the next frame.</summary>
        public void RequestDisguise(byte id)
        {
            _pendingDisguise = id;
            _pendingDisguisePress = true;
        }

        public RawInput Read()
        {
            var raw = new RawInput();
            PlayerButtons b = PlayerButtons.None;

            if (joystick != null) raw.Move = joystick.Value;
            if (lookArea != null) raw.LookDeltaDegrees = lookArea.ConsumeDegrees();
            if (jump != null && jump.ReadAndClear()) b |= PlayerButtons.Jump;
            if (interact != null && interact.ReadAndClear()) b |= PlayerButtons.Interact;
            if (rotateLeft != null && rotateLeft.ReadAndClear()) b |= PlayerButtons.RotateLeft;
            if (rotateRight != null && rotateRight.ReadAndClear()) b |= PlayerButtons.RotateRight;
            if (ability != null && ability.ReadAndClear()) b |= PlayerButtons.Ability;
            if (capture != null && capture.ReadAndClear()) b |= PlayerButtons.Capture;

            ReadKeyboardMouse(ref raw, ref b);

            if (_pendingDisguisePress)
            {
                b |= PlayerButtons.Disguise;
                raw.RequestedDisguise = _pendingDisguise;
                _pendingDisguisePress = false;
            }

            raw.Buttons = b;
            return raw;
        }

        private void ReadKeyboardMouse(ref RawInput raw, ref PlayerButtons b)
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1f;
                if (k != Vector2.zero) raw.Move = Vector2.ClampMagnitude(k, 1f) * (kb.leftShiftKey.isPressed ? 1f : 0.7f);
                if (kb.leftShiftKey.isPressed) b |= PlayerButtons.Run;
                if (kb.spaceKey.isPressed) b |= PlayerButtons.Jump;
                if (kb.eKey.isPressed) b |= PlayerButtons.Interact;
                if (kb.qKey.isPressed) b |= PlayerButtons.RotateLeft;
                if (kb.rKey.isPressed) b |= PlayerButtons.RotateRight;
                if (kb.gKey.isPressed) b |= PlayerButtons.Ability;
                if (kb.cKey.isPressed) b |= PlayerButtons.Capture;
                if (kb.xKey.wasPressedThisFrame) RequestDisguise(0);
                for (int i = 0; i < DigitKeys.Length; i++)
                    if (kb[DigitKeys[i]].wasPressedThisFrame) RequestDisguise((byte)(i + 1));
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
                raw.LookDeltaDegrees += mouse.delta.ReadValue() * mouseDegreesPerPixel;
            if (mouse != null && mouse.middleButton.isPressed) b |= PlayerButtons.Capture;
        }
    }
}
