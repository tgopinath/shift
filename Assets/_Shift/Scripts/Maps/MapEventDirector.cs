using System;
using System.Collections;
using System.Collections.Generic;
using Shift.Audio;
using Shift.Core;
using Shift.Match;
using UnityEngine;

namespace Shift.Maps
{
    public enum MapEventKind : byte
    {
        LightingShift = 0,
        MovingStalls = 1,
        DoorShift = 2,
        RestrictedZone = 3,
    }

    /// <summary>
    /// The Night Bazaar's dynamic events. Each event is a pure function of its index and the match
    /// seed, so every peer plays the same event at the same tick; the network layer only says how
    /// many have fired. Offline the director cycles events by itself every minute.
    /// </summary>
    public sealed class MapEventDirector : MonoBehaviour
    {
        public const int KindCount = 4;

        [Header("Lighting shift")]
        [SerializeField] private Light[] streetLights = Array.Empty<Light>();
        [SerializeField] private Light moon;
        [SerializeField] private float dimFactor = 0.18f;

        [Header("Moving stalls")]
        [SerializeField] private Transform[] movableStalls = Array.Empty<Transform>();
        [SerializeField] private Vector3 stallShift = new Vector3(0f, 0f, 1.2f);
        [SerializeField] private float stallMoveSeconds = 2.5f;

        [Header("Doors and objectives")]
        [SerializeField] private Door[] doors = Array.Empty<Door>();
        [SerializeField] private HoldStation[] shrines = Array.Empty<HoldStation>();

        [Header("Restricted zone")]
        [SerializeField] private Vector3[] zoneCenters = Array.Empty<Vector3>();
        [SerializeField] private float zoneRadius = 4.5f;
        [SerializeField] private Transform zoneVisual;
        [SerializeField] private Light zoneLight;

        [Header("Offline demo")]
        [SerializeField] private float offlineIntervalSeconds = 60f;

        private float[] _lightBase;
        private float _moonBase;
        private Vector3[] _stallHome;
        private bool _dim, _shifted;
        private int _zone = -1;
        private int _applied;
        private Coroutine _stallMove;
        private float _offlineNext;

        public static MapEventDirector Instance { get; private set; }
        public int Applied => _applied;
        public bool LightsDim => _dim;
        public bool StallsShifted => _shifted;
        public int ZoneIndex => _zone;
        public bool StallsMoving => _stallMove != null;
        public IReadOnlyList<Door> Doors => doors;
        public IReadOnlyList<HoldStation> Shrines => shrines;
        public IReadOnlyList<Transform> Stalls => movableStalls;
        /// <summary>
        /// When true something else (the solo match) decides when events fire, so the director stops
        /// cycling them by itself offline.
        /// </summary>
        public bool ExternallyDriven { get; set; }

        /// <summary>Raised when an event starts playing (index, kind) on this peer.</summary>
        public event Action<int, MapEventKind> EventStarted;
        /// <summary>Raised when moving geometry has settled: the authority then frees anyone trapped.</summary>
        public event Action GeometrySettled;

        public void Configure(Light[] lights, Light moonLight, Transform[] stalls, Door[] mapDoors, HoldStation[] mapShrines,
            Vector3[] zones, Transform zoneVis, Light zoneLamp)
        {
            streetLights = lights;
            moon = moonLight;
            movableStalls = stalls;
            doors = mapDoors;
            shrines = mapShrines;
            zoneCenters = zones;
            zoneVisual = zoneVis;
            zoneLight = zoneLamp;
        }

        private void Awake()
        {
            Instance = this;
            _lightBase = new float[streetLights.Length];
            for (int i = 0; i < streetLights.Length; i++) _lightBase[i] = streetLights[i] != null ? streetLights[i].intensity : 0f;
            _moonBase = moon != null ? moon.intensity : 0f;
            _stallHome = new Vector3[movableStalls.Length];
            for (int i = 0; i < movableStalls.Length; i++) _stallHome[i] = movableStalls[i].position;
            for (int i = 0; i < doors.Length; i++) if (doors[i] != null) doors[i].Index = i;
            for (int i = 0; i < shrines.Length; i++) if (shrines[i] != null) shrines[i].Index = i;
            ApplyZone(-1);
            _offlineNext = offlineIntervalSeconds;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (SessionMode.IsOnline || ExternallyDriven) return;
            if (Time.timeSinceLevelLoad >= _offlineNext)
            {
                _offlineNext += offlineIntervalSeconds;
                PlayNext((uint)Environment.TickCount, false);
            }
        }

        /// <summary>The event for a given index in a match, from the shared seed.</summary>
        public static MapEventKind KindFor(int index, uint seed)
        {
            var order = MapEventSchedule.Order(seed, KindCount, index + 1);
            return (MapEventKind)order[index];
        }

        /// <summary>Plays every event up to <paramref name="fired"/> that this peer hasn't shown yet.</summary>
        public void ApplyUpTo(int fired, uint seed, bool instantIfBehind)
        {
            if (fired < _applied) { ResetAll(); }
            while (_applied < fired)
            {
                bool late = instantIfBehind && _applied < fired - 1;
                Play(_applied, KindFor(_applied, seed), late);
                _applied++;
            }
        }

        private void PlayNext(uint seed, bool instant)
        {
            Play(_applied, KindFor(_applied, seed), instant);
            _applied++;
        }

        public void Play(int index, MapEventKind kind, bool instant)
        {
            EventStarted?.Invoke(index, kind);
            if (!instant) ProceduralSfx.PlayAt(ProceduralSfx.Chime, transform.position, 0.7f);
            switch (kind)
            {
                case MapEventKind.LightingShift:
                    _dim = !_dim;
                    StartCoroutine(TweenLights(_dim, instant ? 0f : 1.5f));
                    break;
                case MapEventKind.MovingStalls:
                    _shifted = !_shifted;
                    if (_stallMove != null) StopCoroutine(_stallMove);
                    _stallMove = StartCoroutine(MoveStalls(_shifted, instant ? 0f : stallMoveSeconds));
                    break;
                case MapEventKind.DoorShift:
                    // Offline the director flips doors itself; online the host writes the door mask.
                    if (MapNet.Authority == null)
                        foreach (var d in doors) if (d != null) d.SetOpen(!d.IsOpen, instant);
                    break;
                case MapEventKind.RestrictedZone:
                    ApplyZone(zoneCenters.Length == 0 ? -1 : (_zone + 1) % zoneCenters.Length);
                    break;
            }
        }

        /// <summary>Back to the starting layout (lobby, new match).</summary>
        public void ResetAll()
        {
            StopAllCoroutines();
            _stallMove = null;
            _dim = false;
            _shifted = false;
            for (int i = 0; i < streetLights.Length; i++) if (streetLights[i] != null) streetLights[i].intensity = _lightBase[i];
            if (moon != null) moon.intensity = _moonBase;
            for (int i = 0; i < movableStalls.Length; i++) movableStalls[i].position = _stallHome[i];
            Physics.SyncTransforms();
            ApplyZone(-1);
            _applied = 0;
        }

        public bool InRestrictedZone(Vector3 p)
        {
            if (_zone < 0 || _zone >= zoneCenters.Length) return false;
            Vector3 d = p - zoneCenters[_zone];
            d.y = 0f;
            return d.sqrMagnitude <= zoneRadius * zoneRadius;
        }

        private void ApplyZone(int index)
        {
            _zone = index;
            bool on = index >= 0 && index < zoneCenters.Length;
            if (zoneVisual != null)
            {
                zoneVisual.gameObject.SetActive(on);
                if (on) zoneVisual.position = zoneCenters[index] + Vector3.up * 0.03f;
            }
            if (zoneLight != null)
            {
                zoneLight.enabled = on;
                if (on) zoneLight.transform.position = zoneCenters[index] + Vector3.up * 3.5f;
            }
        }

        private IEnumerator TweenLights(bool dim, float seconds)
        {
            float k0 = dim ? 1f : dimFactor, k1 = dim ? dimFactor : 1f;
            // Flicker first, so everyone notices.
            if (seconds > 0f)
                for (int f = 0; f < 4; f++)
                {
                    SetLightFactor(f % 2 == 0 ? k1 : k0);
                    yield return new WaitForSeconds(0.08f);
                }
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                SetLightFactor(Mathf.Lerp(k0, k1, t / seconds));
                yield return null;
            }
            SetLightFactor(k1);
        }

        private void SetLightFactor(float k)
        {
            for (int i = 0; i < streetLights.Length; i++) if (streetLights[i] != null) streetLights[i].intensity = _lightBase[i] * k;
            if (moon != null) moon.intensity = _moonBase * Mathf.Lerp(0.55f, 1f, k);
        }

        private IEnumerator MoveStalls(bool shifted, float seconds)
        {
            var from = new Vector3[movableStalls.Length];
            for (int i = 0; i < movableStalls.Length; i++) from[i] = movableStalls[i].position;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                for (int i = 0; i < movableStalls.Length; i++)
                    movableStalls[i].position = Vector3.Lerp(from[i], Target(i, shifted), k);
                yield return null;
            }
            for (int i = 0; i < movableStalls.Length; i++) movableStalls[i].position = Target(i, shifted);
            Physics.SyncTransforms();
            _stallMove = null;
            GeometrySettled?.Invoke();
        }

        /// <summary>Alternate stalls slide opposite ways along the street, opening and closing gaps.</summary>
        private Vector3 Target(int i, bool shifted) => _stallHome[i] + (shifted ? (i % 2 == 0 ? stallShift : -stallShift) : Vector3.zero);
    }
}
