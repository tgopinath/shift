using UnityEngine;

namespace Shift.Core
{
    /// <summary>Removes this object when the scene is loaded for an online session (e.g. the offline prototype player).</summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class OfflineOnly : MonoBehaviour
    {
        private void Awake()
        {
            if (SessionMode.IsOnline) Destroy(gameObject);
        }
    }
}
