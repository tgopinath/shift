using System.Collections.Generic;
using UnityEngine;

namespace Shift.Disguise
{
    /// <summary>All disguises available in a match, plus shared transform rules.</summary>
    [CreateAssetMenu(menuName = "SHIFT/Disguise Catalog", fileName = "DisguiseCatalog")]
    public sealed class DisguiseCatalog : ScriptableObject
    {
        public List<DisguiseDefinition> disguises = new List<DisguiseDefinition>();
        [Min(0)] public float transformCooldownSeconds = 3f;
        [Tooltip("Degrees per tap of a rotate button while disguised.")]
        [Range(5, 90)] public float rotateStepDegrees = 45f;

        public DisguiseDefinition Get(byte id)
        {
            if (id == 0) return null;
            for (int i = 0; i < disguises.Count; i++)
                if (disguises[i] != null && disguises[i].id == id) return disguises[i];
            return null;
        }

        /// <summary>Content problems (duplicate IDs, missing prefabs…). Empty when the catalog is usable.</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            var seen = new HashSet<byte>();
            foreach (var d in disguises)
            {
                if (d == null) { errors.Add("Empty slot in catalog."); continue; }
                if (d.id == 0) errors.Add($"{d.name}: ID 0 is reserved for 'no disguise'.");
                else if (!seen.Add(d.id)) errors.Add($"{d.name}: duplicate ID {d.id}.");
                if (d.prefab == null) errors.Add($"{d.name}: no prefab.");
                if (d.size.x <= 0f || d.size.y <= 0f || d.size.z <= 0f) errors.Add($"{d.name}: size must be positive.");
                if (string.IsNullOrWhiteSpace(d.displayName)) errors.Add($"{d.name}: no display name.");
            }
            return errors;
        }
    }
}
