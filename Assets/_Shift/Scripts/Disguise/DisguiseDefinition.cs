using UnityEngine;

namespace Shift.Disguise
{
    /// <summary>One object a hider can become. The ID is what goes over the network.</summary>
    [CreateAssetMenu(menuName = "SHIFT/Disguise Definition", fileName = "Disguise")]
    public sealed class DisguiseDefinition : ScriptableObject
    {
        [Tooltip("Unique, 1–255. 0 means 'no disguise'. Never reuse an ID once shipped.")]
        public byte id = 1;
        public string displayName = "Barrel";
        [Tooltip("Visual prefab, pivot at the base centre. Colliders on it are ignored when worn.")]
        public GameObject prefab;
        [Tooltip("Bounding box when worn, metres (x width, y height, z depth).")]
        public Vector3 size = new Vector3(0.7f, 1f, 0.7f);
        [Range(0.1f, 1.5f)] public float moveSpeedMultiplier = 0.7f;
        public bool canJump = true;
        [Tooltip("UI tint for the selector button.")]
        public Color uiColor = new Color(0.8f, 0.55f, 0.3f);
    }
}
