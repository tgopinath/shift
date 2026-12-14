using Shift.Players;
using UnityEngine;

namespace Shift.Movement
{
    /// <summary>
    /// CharacterController movement: camera-relative walk/run, jump with coyote time, gravity.
    /// Other systems (disguise) change the body shape, speed multiplier and facing rule.
    /// Exposes what it did this step (running, jumped, moving) for the seeker detection system.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour, IPlayerSimulation
    {
        [SerializeField] private MovementSettings settings;

        private CharacterController _cc;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _timeSinceGrounded = 10f;

        public int Order => 100;
        public MovementSettings Settings => settings;
        public CharacterController Controller => _cc;

        /// <summary>Multiplies all move speeds (disguises move slower).</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>Temporary boost from abilities (Speed Boost), on top of the disguise multiplier.</summary>
        public float BonusMultiplier { get; set; } = 1f;
        public bool CanJump { get; set; } = true;
        /// <summary>When true the body turns to face the move direction; disguised players keep their chosen facing.</summary>
        public bool FaceMoveDirection { get; set; } = true;

        public bool IsGrounded { get; private set; }
        public bool IsMoving { get; private set; }
        public bool IsRunning { get; private set; }
        public bool JumpedThisStep { get; private set; }
        public Vector3 Velocity => _horizontalVelocity + Vector3.up * _verticalVelocity;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (settings == null) settings = ScriptableObject.CreateInstance<MovementSettings>();
            ResetBodyShape();
        }

        public void SetSettings(MovementSettings s) => settings = s;

        public void Simulate(PlayerRoot player, in PlayerInputData input, in ButtonEdges edges, float dt)
        {
            JumpedThisStep = false;

            bool grounded = _cc.isGrounded;
            _timeSinceGrounded = grounded ? 0f : _timeSinceGrounded + dt;

            // Horizontal
            Vector3 wish = MovementMath.WorldDirection(input.Move, input.Yaw);
            float target = MovementMath.TargetSpeed(wish.magnitude, input.IsHeld(PlayerButtons.Run), settings, SpeedMultiplier * BonusMultiplier, out bool running);
            Vector3 targetVel = wish.sqrMagnitude > 1e-6f ? wish.normalized * target : Vector3.zero;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVel, settings.acceleration * dt);

            // Vertical
            if (grounded && _verticalVelocity < 0f) _verticalVelocity = -2f; // keep contact on slopes and steps
            bool canCoyote = _timeSinceGrounded <= settings.coyoteTime;
            if (CanJump && edges.WasPressed(PlayerButtons.Jump) && canCoyote && _verticalVelocity <= 0.01f)
            {
                _verticalVelocity = MovementMath.JumpVelocity(settings.jumpHeight, settings.gravity);
                _timeSinceGrounded = 10f;
                JumpedThisStep = true;
            }
            _verticalVelocity = Mathf.Max(_verticalVelocity - settings.gravity * dt, -settings.maxFallSpeed);

            var flags = _cc.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * dt);
            if ((flags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f) _verticalVelocity = 0f;

            IsGrounded = _cc.isGrounded;
            Vector3 flat = new Vector3(_cc.velocity.x, 0f, _cc.velocity.z);
            IsMoving = flat.sqrMagnitude > 0.05f;
            IsRunning = running && IsMoving;

            if (FaceMoveDirection && wish.sqrMagnitude > 0.01f)
            {
                var face = Quaternion.LookRotation(new Vector3(wish.x, 0f, wish.z));
                transform.rotation = Quaternion.RotateTowards(transform.rotation, face, settings.turnSpeedDegrees * dt);
            }
        }

        /// <summary>Everything the motor carries between steps, so the network layer can roll it back for prediction.</summary>
        public struct State
        {
            public Vector3 HorizontalVelocity;
            public float VerticalVelocity;
            public float TimeSinceGrounded;
        }

        public State GetState() => new State
        {
            HorizontalVelocity = _horizontalVelocity,
            VerticalVelocity = _verticalVelocity,
            TimeSinceGrounded = _timeSinceGrounded,
        };

        public void SetState(in State s)
        {
            _horizontalVelocity = s.HorizontalVelocity;
            _verticalVelocity = s.VerticalVelocity;
            _timeSinceGrounded = s.TimeSinceGrounded;
        }

        public void SetBodyShape(float radius, float height)
        {
            _cc.radius = radius;
            _cc.height = height;
            _cc.center = new Vector3(0f, height * 0.5f, 0f);
            _cc.stepOffset = Mathf.Min(0.3f, height * 0.4f);
            _cc.skinWidth = Mathf.Clamp(radius * 0.1f, 0.02f, 0.06f);
        }

        public void ResetBodyShape() => SetBodyShape(settings.bodyRadius, settings.bodyHeight);

        /// <summary>Moves the player without physics (spawn, rescue from moving geometry).</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _cc.enabled = true;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
        }
    }
}
