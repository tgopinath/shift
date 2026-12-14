using UnityEngine;

namespace Shift.Movement
{
    /// <summary>
    /// Reconstructs the third-person camera ray from yaw/pitch, so the host can check a seeker's
    /// grab along what that seeker saw under the crosshair (without trusting a client hit result).
    /// </summary>
    public static class AimMath
    {
        public const float PivotHeight = 1.55f;
        public const float ShoulderOffset = 0.65f;
        public const float Distance = 5.2f;

        public static Ray CameraRay(Vector3 playerPosition, float yaw, float pitch,
            float pivotHeight = PivotHeight, float shoulder = ShoulderOffset, float distance = Distance)
        {
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pivot = playerPosition + Vector3.up * pivotHeight + rot * Vector3.right * shoulder;
            Vector3 cam = pivot + rot * Vector3.back * distance;
            return new Ray(cam, rot * Vector3.forward);
        }
    }
}
