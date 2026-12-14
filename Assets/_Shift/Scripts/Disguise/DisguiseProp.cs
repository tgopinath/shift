using UnityEngine;

namespace Shift.Disguise
{
    /// <summary>Marks a world object as a copyable disguise (aim at it to become the same thing).</summary>
    public sealed class DisguiseProp : MonoBehaviour
    {
        [SerializeField] private byte disguiseId;
        public byte DisguiseId { get => disguiseId; set => disguiseId = value; }
    }
}
