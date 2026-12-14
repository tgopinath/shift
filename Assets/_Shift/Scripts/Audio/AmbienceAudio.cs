using UnityEngine;

namespace Shift.Audio
{
    /// <summary>Plays the looping market ambience in the scene (non-positional, low volume).</summary>
    public sealed class AmbienceAudio : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float volume = 0.35f;

        private void Start()
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.clip = ProceduralSfx.Ambience;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = volume;
            src.Play();
        }
    }
}
