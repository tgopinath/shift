using Shift.Core;
using Shift.Players;
using Shift.SaveSystem;
using UnityEngine;

namespace Shift.Movement
{
    /// <summary>
    /// Orbit camera behind the player. Owns yaw/pitch (fed into the player's input), keeps out
    /// of walls with a sphere cast, and frames disguises by their height.
    /// </summary>
    public sealed class ThirdPersonCamera : MonoBehaviour, IPlayerLook
    {
        [SerializeField] private Transform target;
        [SerializeField] private float distance = 5.2f;
        [SerializeField] private float pivotHeight = 1.55f;
        [SerializeField] private float shoulderOffset = 0.65f;
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 70f;
        [SerializeField] private float collisionRadius = 0.22f;
        [SerializeField] private float followSharpness = 18f;

        private float _yaw;
        private float _pitch = 15f;
        private float _currentDistance;
        private Vector3 _pivot;
        private float _pivotHeightTarget;
        private Camera _cam;

        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public Transform Target => target;
        public Ray AimRay => _cam != null ? new Ray(transform.position, transform.forward) : new Ray(_pivot, Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.forward);

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _currentDistance = distance;
            _pivotHeightTarget = pivotHeight;
            if (target != null)
            {
                _yaw = target.eulerAngles.y;
                _pivot = target.position + Vector3.up * pivotHeight;
            }
        }

        public void SetTarget(Transform t)
        {
            target = t;
            if (t != null) { _yaw = t.eulerAngles.y; _pivot = t.position + Vector3.up * _pivotHeightTarget; }
        }

        /// <summary>Frames a body of the given height (human 1.8 m, or a disguise).</summary>
        public void SetFramingHeight(float bodyHeight)
        {
            _pivotHeightTarget = Mathf.Clamp(bodyHeight * 0.85f, 0.5f, 1.7f);
        }

        public static float ClampPitch(float pitch, float min, float max) => Mathf.Clamp(pitch, min, max);

        public void ApplyLookDelta(Vector2 deltaDegrees)
        {
            float s = ControlSettings.LookSensitivity;
            _yaw = Mathf.Repeat(_yaw + deltaDegrees.x * s, 360f);
            float dy = deltaDegrees.y * s * (ControlSettings.InvertY ? 1f : -1f);
            _pitch = ClampPitch(_pitch + dy, minPitch, maxPitch);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.unscaledDeltaTime;
            float k = 1f - Mathf.Exp(-followSharpness * dt);
            pivotHeight = Mathf.Lerp(pivotHeight, _pivotHeightTarget, k);
            _pivot = Vector3.Lerp(_pivot, target.position + Vector3.up * pivotHeight, k);

            var rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = _pivot + rot * Vector3.right * shoulderOffset;
            Vector3 back = rot * Vector3.back;

            float wanted = distance;
            if (Physics.SphereCast(pivot, collisionRadius, back, out var hit, distance, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore))
                wanted = Mathf.Max(0.4f, hit.distance - 0.05f);
            // Snap in when blocked, ease back out when clear.
            _currentDistance = wanted < _currentDistance ? wanted : Mathf.Lerp(_currentDistance, wanted, k * 0.5f);

            transform.SetPositionAndRotation(pivot + back * _currentDistance, rot);
        }
    }
}
