using UnityEngine;

namespace Shift.Core
{
    /// <summary>
    /// Source of simulation ticks. Offline it follows scaled game time; in multiplayer the
    /// Fusion adapter supplies Runner.Tick so cooldowns agree across peers.
    /// </summary>
    public interface ISimulationClock
    {
        int Tick { get; }
        int TickRate { get; }
    }

    public sealed class LocalSimulationClock : ISimulationClock
    {
        public const int DefaultTickRate = 30;

        public LocalSimulationClock(int tickRate = DefaultTickRate) { TickRate = tickRate; }

        public int TickRate { get; }

        // Scaled time, so pausing (timeScale 0) also pauses cooldowns.
        public int Tick => Mathf.FloorToInt(Time.timeSinceLevelLoad * TickRate);
    }

    /// <summary>Clock driven by hand. Used in tests.</summary>
    public sealed class ManualSimulationClock : ISimulationClock
    {
        public ManualSimulationClock(int tickRate = LocalSimulationClock.DefaultTickRate) { TickRate = tickRate; }
        public int Tick { get; set; }
        public int TickRate { get; }
        public void AdvanceSeconds(float seconds) => Tick += Ticks.FromSeconds(seconds, TickRate);
    }
}
