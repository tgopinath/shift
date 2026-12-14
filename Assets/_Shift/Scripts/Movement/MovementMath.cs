using UnityEngine;

namespace Shift.Movement
{
    /// <summary>Engine-light movement maths, kept separate so it is unit-tested.</summary>
    public static class MovementMath
    {
        /// <summary>Camera-relative stick → world direction on the ground plane (magnitude ≤ 1).</summary>
        public static Vector3 WorldDirection(Vector2 stick, float cameraYawDegrees)
        {
            var dir = Quaternion.Euler(0f, cameraYawDegrees, 0f) * new Vector3(stick.x, 0f, stick.y);
            return Vector3.ClampMagnitude(dir, 1f);
        }

        /// <summary>Target speed for a stick deflection: proportional walk, and run past the threshold or with the Run button.</summary>
        public static float TargetSpeed(float stickMagnitude, bool runHeld, MovementSettings s, float multiplier, out bool running)
        {
            stickMagnitude = Mathf.Clamp01(stickMagnitude);
            running = stickMagnitude > 0.1f && (runHeld || stickMagnitude >= s.runThreshold);
            float speed = running ? s.runSpeed : s.walkSpeed * stickMagnitude;
            return speed * Mathf.Max(0f, multiplier);
        }

        /// <summary>Launch speed that reaches the given height under the given gravity.</summary>
        public static float JumpVelocity(float height, float gravity) => Mathf.Sqrt(2f * Mathf.Max(0f, height) * Mathf.Max(0f, gravity));

        /// <summary>Capsule that best fits a box-shaped disguise standing on its base.</summary>
        public static void CapsuleForBox(Vector3 size, out float radius, out float height)
        {
            radius = Mathf.Clamp(Mathf.Min(size.x, size.z) * 0.5f, 0.15f, 0.75f);
            height = Mathf.Max(size.y, radius * 2f + 0.01f);
        }
    }
}
