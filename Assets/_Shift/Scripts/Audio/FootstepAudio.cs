using UnityEngine;

namespace Shift.Audio
{
    /// <summary>
    /// Footsteps, prop scrapes, jumps and landings from how the object actually moves, so it works
    /// the same for the local player, remote players and the offline prototype.
    /// </summary>
    public sealed class FootstepAudio : MonoBehaviour
    {
        [SerializeField] private float walkStride = 0.6f;
        [SerializeField] private float runStride = 0.85f;
        [SerializeField] private float runSpeed = 4.8f;

        private Vector3 _last;
        private float _distance;
        private float _vy;
        private bool _airborne;
        private float _airTime;

        /// <summary>Set by the disguise system: props scrape instead of stepping.</summary>
        public bool Disguised { get; set; }

        private void OnEnable() => _last = transform.position;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 p = transform.position;
            Vector3 delta = p - _last;
            _last = p;
            if (delta.sqrMagnitude > 25f) return; // teleport

            float vy = delta.y / dt;
            Vector3 flat = new Vector3(delta.x, 0f, delta.z);
            float speed = flat.magnitude / dt;

            // Air detection from vertical motion: rising fast = jump; settle after falling = land.
            if (!_airborne && vy > 2.5f) { _airborne = true; _airTime = 0f; ProceduralSfx.PlayAt(ProceduralSfx.Click, p, 0.25f); }
            if (_airborne)
            {
                _airTime += dt;
                if (_vy < -1.5f && Mathf.Abs(vy) < 0.3f && _airTime > 0.15f)
                {
                    _airborne = false;
                    ProceduralSfx.PlayAt(ProceduralSfx.Land, p, Mathf.Clamp01(-_vy / 8f) * 0.8f + 0.2f);
                }
            }
            _vy = vy;
            if (_airborne || speed < 0.4f) { _distance = 0f; return; }

            bool running = speed > runSpeed;
            _distance += flat.magnitude;
            float stride = running ? runStride : walkStride;
            if (_distance < stride) return;
            _distance -= stride;
            var clip = Disguised ? ProceduralSfx.Scrape : ProceduralSfx.Step;
            float vol = (running ? 0.7f : 0.4f) * (Disguised ? 0.8f : 1f);
            var src = PlayVaried(clip, p, vol);
        }

        private static AudioSource PlayVaried(AudioClip clip, Vector3 at, float volume)
        {
            var go = new GameObject("Step");
            go.transform.position = at;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.pitch = Random.Range(0.88f, 1.12f);
            src.spatialBlend = 1f;
            src.minDistance = 1.5f;
            src.maxDistance = 22f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.Play();
            Destroy(go, clip.length + 0.1f);
            return src;
        }
    }
}
