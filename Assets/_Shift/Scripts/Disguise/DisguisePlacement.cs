using Shift.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Shift.Disguise
{
    public enum PlacementResult
    {
        Ok,
        OnCooldown,
        UnknownDisguise,
        AlreadyThat,
        Airborne,
        Blocked,
        NoGround,
        OffNavMesh,
    }

    /// <summary>
    /// Space checks for becoming (or leaving) a disguise. Run by the authority: offline that is
    /// this device, online the host. The player's own collider is on the Player layer, which
    /// the masks leave out.
    /// </summary>
    public static class DisguisePlacement
    {
        public const float GroundClearance = 0.04f;
        public const float Shrink = 0.01f;

        public static PlacementResult CheckBox(Vector3 feet, Quaternion rotation, Vector3 size, bool requireNavMesh)
        {
            Vector3 half = new Vector3(
                Mathf.Max(0.01f, size.x * 0.5f - Shrink),
                Mathf.Max(0.01f, size.y * 0.5f - Shrink),
                Mathf.Max(0.01f, size.z * 0.5f - Shrink));
            Vector3 center = feet + Vector3.up * (size.y * 0.5f + GroundClearance);
            if (Physics.CheckBox(center, half, rotation, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore))
                return PlacementResult.Blocked;
            return CheckGroundAndNav(feet, requireNavMesh);
        }

        public static PlacementResult CheckCapsule(Vector3 feet, float radius, float height, bool requireNavMesh)
        {
            Vector3 bottom = feet + Vector3.up * (radius + GroundClearance);
            Vector3 top = feet + Vector3.up * Mathf.Max(radius + GroundClearance, height - radius);
            if (Physics.CheckCapsule(bottom, top, radius - Shrink, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore))
                return PlacementResult.Blocked;
            return CheckGroundAndNav(feet, requireNavMesh);
        }

        private static PlacementResult CheckGroundAndNav(Vector3 feet, bool requireNavMesh)
        {
            if (!Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, 0.7f, ShiftLayers.GroundMask, QueryTriggerInteraction.Ignore))
                return PlacementResult.NoGround;
            if (requireNavMesh)
            {
                if (!NavMesh.SamplePosition(feet, out var hit, 0.8f, NavMesh.AllAreas)) return PlacementResult.OffNavMesh;
                Vector3 d = hit.position - feet;
                if (new Vector2(d.x, d.z).magnitude > 0.6f) return PlacementResult.OffNavMesh;
            }
            return PlacementResult.Ok;
        }

        public static string Message(PlacementResult r)
        {
            switch (r)
            {
                case PlacementResult.OnCooldown: return "Still recharging";
                case PlacementResult.UnknownDisguise: return "That object can't be copied";
                case PlacementResult.AlreadyThat: return "You're already that";
                case PlacementResult.Airborne: return "Land first";
                case PlacementResult.Blocked: return "No room here";
                case PlacementResult.NoGround: return "Needs solid ground";
                case PlacementResult.OffNavMesh: return "Can't hide here";
                default: return string.Empty;
            }
        }
    }
}
