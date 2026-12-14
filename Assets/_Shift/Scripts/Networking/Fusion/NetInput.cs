using Fusion;
using Shift.Core;
using Shift.Players;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>Network form of <see cref="PlayerInputData"/>: what a client sends the host each tick.</summary>
    public struct NetInput : INetworkInput
    {
        public Vector2 Move;
        public float Yaw;
        public float Pitch;
        public ushort Buttons;
        public byte RequestedDisguise;

        public PlayerInputData ToPlayerInput() => new PlayerInputData
        {
            Move = Vector2.ClampMagnitude(Move, 1f),
            Yaw = Yaw,
            Pitch = Pitch,
            Buttons = (PlayerButtons)Buttons,
            RequestedDisguise = RequestedDisguise,
        };
    }

    /// <summary>Simulation ticks from the Fusion runner, so cooldowns agree on every peer.</summary>
    public sealed class RunnerClock : ISimulationClock
    {
        private readonly NetworkRunner _runner;
        public RunnerClock(NetworkRunner runner) { _runner = runner; }
        public int Tick => _runner != null ? (int)_runner.Tick : 0;
        public int TickRate => _runner != null ? _runner.TickRate : LocalSimulationClock.DefaultTickRate;
    }
}
