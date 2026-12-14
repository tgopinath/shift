using System;
using UnityEngine;

namespace Shift.Players
{
    [Flags]
    public enum PlayerButtons : ushort
    {
        None = 0,
        Jump = 1 << 0,
        Run = 1 << 1,
        Disguise = 1 << 2,   // with RequestedDisguise: 0 = change back, otherwise that disguise ID
        RotateLeft = 1 << 3,
        RotateRight = 1 << 4,
        Interact = 1 << 5,
        Ability = 1 << 6,
        Capture = 1 << 7,
    }

    /// <summary>
    /// One frame of player intent. Built the same way offline and online: in Phase 3 this
    /// becomes the payload of Fusion's network input, so it carries absolute camera angles
    /// (not deltas) and held buttons (presses are derived by comparing with the previous frame).
    /// </summary>
    [Serializable]
    public struct PlayerInputData
    {
        public Vector2 Move;      // -1..1, camera-relative
        public float Yaw;         // camera yaw, degrees
        public float Pitch;       // camera pitch, degrees
        public PlayerButtons Buttons;
        public byte RequestedDisguise;

        public bool IsHeld(PlayerButtons b) => (Buttons & b) == b;
    }

    /// <summary>Held buttons → pressed-this-frame, the way Fusion's NetworkButtons does it.</summary>
    public struct ButtonEdges
    {
        private PlayerButtons _previous;

        public PlayerButtons Pressed { get; private set; }
        public PlayerButtons Released { get; private set; }

        public void Update(PlayerButtons current)
        {
            Pressed = current & ~_previous;
            Released = _previous & ~current;
            _previous = current;
        }

        public bool WasPressed(PlayerButtons b) => (Pressed & b) != 0;

        /// <summary>Edges from an explicit previous state (networked), so resimulation gives the same presses.</summary>
        public static ButtonEdges From(PlayerButtons previous, PlayerButtons current)
        {
            var e = new ButtonEdges { _previous = previous };
            e.Update(current);
            return e;
        }
    }

    /// <summary>Raw device input before camera angles are applied.</summary>
    public struct RawInput
    {
        public Vector2 Move;
        public Vector2 LookDeltaDegrees; // x = yaw, y = pitch
        public PlayerButtons Buttons;
        public byte RequestedDisguise;
    }

    public interface IPlayerInputSource
    {
        /// <summary>Called once per frame by the player. Implementations latch short taps so none are lost.</summary>
        RawInput Read();
    }

    /// <summary>Input fed by code: tests and bots.</summary>
    public sealed class ScriptedInputSource : IPlayerInputSource
    {
        public RawInput Next;
        public RawInput Read() => Next;
    }
}
