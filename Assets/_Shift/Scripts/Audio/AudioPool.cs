using UnityEngine;

namespace Shift.Audio
{
    /// <summary>
    /// Fixed pool of 3D audio sources (brief §15: object pooling). Reuses the source that finishes
    /// first, so a burst of footsteps or effects never allocates GameObjects.
    /// </summary>
    public static class AudioPool
    {
        public const int Size = 24;
        private static AudioSource[] _sources;
        private static int _next;

        private static void Ensure()
        {
            if (_sources != null && _sources[0] != null) return;
            var root = new GameObject("AudioPool");
            Object.DontDestroyOnLoad(root);
            _sources = new AudioSource[Size];
            for (int i = 0; i < Size; i++)
            {
                var go = new GameObject("Voice" + i);
                go.transform.SetParent(root.transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 1f;
                s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = 1.5f;
                _sources[i] = s;
            }
        }

        public static AudioSource Play(AudioClip clip, Vector3 position, float volume, float pitch, float maxDistance)
        {
            Ensure();
            AudioSource pick = null;
            for (int i = 0; i < Size; i++)
            {
                var s = _sources[(_next + i) % Size];
                if (!s.isPlaying) { pick = s; _next = (_next + i + 1) % Size; break; }
            }
            if (pick == null) { pick = _sources[_next]; _next = (_next + 1) % Size; } // all busy: steal the oldest slot
            pick.transform.position = position;
            pick.clip = clip;
            pick.volume = volume;
            pick.pitch = pitch;
            pick.maxDistance = maxDistance;
            pick.Play();
            return pick;
        }

        public static int Playing
        {
            get
            {
                if (_sources == null) return 0;
                int n = 0;
                foreach (var s in _sources) if (s != null && s.isPlaying) n++;
                return n;
            }
        }
    }
}
