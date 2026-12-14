using Shift.Audio;
using UnityEngine;

namespace Shift.Maps
{
    /// <summary>The market's exit. Closed until the escape phase; the zone behind it is where hiders escape.</summary>
    public sealed class EscapeGate : MonoBehaviour
    {
        [SerializeField] private GameObject bars;
        [SerializeField] private BoxCollider escapeZone;
        [SerializeField] private Light beacon;

        public bool IsOpen { get; private set; }
        public BoxCollider Zone => escapeZone;

        public void Configure(GameObject barsObject, BoxCollider zone, Light light)
        {
            bars = barsObject;
            escapeZone = zone;
            beacon = light;
            SetOpen(false, silent: true);
        }

        private void Awake() => SetOpen(false, silent: true);

        public void SetOpen(bool open, bool silent = false)
        {
            if (bars != null) bars.SetActive(!open);
            if (beacon != null) beacon.enabled = open;
            if (open != IsOpen && !silent) ProceduralSfx.PlayAt(ProceduralSfx.Chime, transform.position, 1f);
            IsOpen = open;
        }

        /// <summary>True if a world point is inside the escape zone.</summary>
        public bool Contains(Vector3 point)
        {
            if (escapeZone == null) return false;
            Vector3 local = escapeZone.transform.InverseTransformPoint(point) - escapeZone.center;
            Vector3 half = escapeZone.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }
    }
}
