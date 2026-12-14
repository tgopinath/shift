using UnityEngine;

namespace Shift.Movement
{
    [CreateAssetMenu(menuName = "SHIFT/Movement Settings", fileName = "MovementSettings")]
    public sealed class MovementSettings : ScriptableObject
    {
        [Header("Speeds (m/s)")]
        [Min(0)] public float walkSpeed = 3.6f;
        [Min(0)] public float runSpeed = 6.2f;
        [Tooltip("Stick deflection at which a touch player starts running.")]
        [Range(0.5f, 1f)] public float runThreshold = 0.92f;
        [Min(0)] public float acceleration = 30f;
        [Min(0)] public float turnSpeedDegrees = 720f;

        [Header("Jump and gravity")]
        [Min(0)] public float jumpHeight = 1.25f;
        [Min(0)] public float gravity = 22f;
        [Min(0)] public float coyoteTime = 0.12f;
        [Min(0)] public float maxFallSpeed = 30f;

        [Header("Human body")]
        [Min(0.1f)] public float bodyRadius = 0.35f;
        [Min(0.5f)] public float bodyHeight = 1.8f;
    }
}
