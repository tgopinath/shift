using System;
using System.Collections.Generic;
using Shift.Core;
using UnityEngine;

namespace Shift.Players
{
    /// <summary>A player component that advances once per simulation step, in Order.</summary>
    public interface IPlayerSimulation
    {
        int Order { get; }
        void Simulate(PlayerRoot player, in PlayerInputData input, in ButtonEdges edges, float deltaTime);
    }

    /// <summary>Owns the camera angles that go into the input (the third-person camera implements it).</summary>
    public interface IPlayerLook
    {
        float Yaw { get; }
        float Pitch { get; }
        void ApplyLookDelta(Vector2 deltaDegrees);
        /// <summary>Camera ray used for aiming at props (copy disguise, interact).</summary>
        Ray AimRay { get; }
    }

    /// <summary>
    /// Entry point of a player. Reads input, applies it to the camera angles, and runs every
    /// <see cref="IPlayerSimulation"/> on this object in order. Offline it steps in Update;
    /// in Phase 3 the Fusion adapter calls <see cref="Step"/> from FixedUpdateNetwork instead.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerRoot : MonoBehaviour
    {
        [Tooltip("Optional: a component implementing IPlayerInputSource (e.g. the touch HUD).")]
        [SerializeField] private MonoBehaviour inputSourceComponent;
        [Tooltip("Optional: a component implementing IPlayerLook (the third-person camera).")]
        [SerializeField] private MonoBehaviour lookComponent;
        [SerializeField] private bool stepInUpdate = true;

        private readonly List<IPlayerSimulation> _systems = new List<IPlayerSimulation>();
        private IPlayerInputSource _input;
        private IPlayerLook _look;
        private ButtonEdges _edges;
        private float _fallbackYaw;

        public ISimulationClock Clock { get; private set; } = new LocalSimulationClock();
        public PlayerInputData LastInput { get; private set; }
        public IPlayerLook Look => _look;
        public bool InputEnabled { get; set; } = true;
        /// <summary>Offline the player steps itself each frame; online the network layer steps it per tick.</summary>
        public bool StepInUpdate { get => stepInUpdate; set => stepInUpdate = value; }

        /// <summary>Raised for short player-facing messages ("No room to disguise here").</summary>
        public event Action<string> Feedback;

        private void Awake()
        {
            if (inputSourceComponent is IPlayerInputSource s) _input = s;
            if (lookComponent is IPlayerLook l) _look = l;
            _fallbackYaw = transform.eulerAngles.y;
            CollectSystems();
        }

        public void CollectSystems()
        {
            _systems.Clear();
            foreach (var mb in GetComponents<MonoBehaviour>())
                if (mb is IPlayerSimulation sim) _systems.Add(sim);
            _systems.Sort((a, b) => a.Order.CompareTo(b.Order));
        }

        public void SetInputSource(IPlayerInputSource source) => _input = source;
        public IPlayerInputSource InputSource => _input;
        public void SetLook(IPlayerLook look) => _look = look;
        public void SetClock(ISimulationClock clock) => Clock = clock ?? throw new ArgumentNullException(nameof(clock));

        public T GetSystem<T>() where T : class
        {
            foreach (var s in _systems) if (s is T t) return t;
            return null;
        }

        private void Update()
        {
            if (stepInUpdate) Step(Time.deltaTime);
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            var raw = InputEnabled && _input != null ? _input.Read() : default;
            Step(raw, deltaTime);
        }

        public void Step(RawInput raw, float deltaTime)
        {
            if (_look != null) _look.ApplyLookDelta(raw.LookDeltaDegrees);
            else _fallbackYaw += raw.LookDeltaDegrees.x;

            var input = new PlayerInputData
            {
                Move = Vector2.ClampMagnitude(raw.Move, 1f),
                Yaw = _look != null ? _look.Yaw : _fallbackYaw,
                Pitch = _look != null ? _look.Pitch : 0f,
                Buttons = raw.Buttons,
                RequestedDisguise = raw.RequestedDisguise,
            };
            _edges.Update(input.Buttons);
            StepWithInput(input, _edges, deltaTime);
        }

        /// <summary>Runs the systems with input that already carries camera angles (network ticks).</summary>
        public void StepWithInput(in PlayerInputData input, in ButtonEdges edges, float deltaTime)
        {
            LastInput = input;
            for (int i = 0; i < _systems.Count; i++) _systems[i].Simulate(this, input, edges, deltaTime);
        }

        public void Say(string message)
        {
            if (!string.IsNullOrEmpty(message)) Feedback?.Invoke(message);
        }
    }
}
