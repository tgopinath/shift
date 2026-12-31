using System.Collections.Generic;
using Shift.Audio;
using Shift.Core;
using Shift.Match;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shift.Disguise
{
    /// <summary>
    /// Every copyable prop in the loaded map in a fixed order (by position in the scene hierarchy),
    /// so a prop can be named by its index over the network: every peer loads the same scene and gets
    /// the same list, whatever moved since.
    /// </summary>
    public static class PropRegistry
    {
        private static readonly List<DisguiseProp> List = new List<DisguiseProp>();
        private static readonly List<Vector3> Positions = new List<Vector3>();
        private static readonly List<bool> Free = new List<bool>();
        private static bool _hooked, _dirty = true;

        public static IReadOnlyList<DisguiseProp> All
        {
            get
            {
                Hook();
                if (_dirty || List.Exists(p => p == null)) Rebuild();
                return List;
            }
        }

        public static int IndexOf(DisguiseProp p) => p == null ? -1 : ((List<DisguiseProp>)All).IndexOf(p);
        public static DisguiseProp Get(int index) => index >= 0 && index < All.Count ? List[index] : null;

        /// <summary>Current positions of all props and whether each is free to stack (not in a shelter, visible).</summary>
        public static void Snapshot(out IReadOnlyList<Vector3> positions, out IReadOnlyList<bool> free)
        {
            var all = All;
            Positions.Clear();
            Free.Clear();
            foreach (var p in all)
            {
                Positions.Add(p != null ? p.transform.position : new Vector3(1e6f, 0f, 1e6f));
                Free.Add(p != null && p.gameObject.activeInHierarchy && !Shelter.IsBorrowed(p));
            }
            positions = Positions;
            free = Free;
        }

        public static void MarkDirty() => _dirty = true;

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            SceneManager.sceneLoaded += (_, __) => _dirty = true;
            SceneManager.sceneUnloaded += _ => _dirty = true;
        }

        private static void Rebuild()
        {
            _dirty = false;
            List.Clear();
            var found = Object.FindObjectsByType<DisguiseProp>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var keyed = new List<(string key, DisguiseProp p)>(found.Length);
            foreach (var p in found)
            {
                if (p == null || p.GetComponentInParent<Shelter>() != null) continue;
                keyed.Add((Key(p.transform), p));
            }
            keyed.Sort((a, b) => string.CompareOrdinal(a.key, b.key));
            foreach (var k in keyed) List.Add(k.p);
        }

        private static string Key(Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x != null; x = x.parent) parts.Add(x.GetSiblingIndex().ToString("D4"));
            parts.Add(t.gameObject.scene.name ?? string.Empty);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }

    /// <summary>
    /// A hider's shelter: nearby props are picked up (hidden where they stood) and stacked into a short
    /// wall in front of the hider, with a sacking sheet behind them. The wall has one solid collider on
    /// the Environment layer, so it blocks seekers' sight, the catch and the scanner's line like any
    /// wall. When it expires or a seeker shoves it, the props tumble back to where they were.
    /// Pure presentation plus a collider: online the host decides when one exists (NetworkPlayer
    /// state), offline the solo match does; both call <see cref="Build"/> and <see cref="Collapse"/>.
    /// </summary>
    public sealed class Shelter : MonoBehaviour
    {
        public static readonly List<Shelter> Active = new List<Shelter>();
        private static readonly Collider[] Overlaps = new Collider[24];
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly List<DisguiseProp> _borrowed = new List<DisguiseProp>();
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
        private readonly List<Collider> _hiddenColliders = new List<Collider>();
        private readonly List<(Transform piece, Vector3 from, Vector3 to)> _pieces = new List<(Transform, Vector3, Vector3)>();
        private float _builtAt, _until;
        private bool _collapsing;
        private Material _puff;

        /// <summary>Who built it (player ID online, actor index offline); used to find "my" shelter.</summary>
        public int Owner { get; private set; }
        public Vector3 Center { get; private set; }
        public float Yaw { get; private set; }
        public BoxCollider Blocker { get; private set; }
        public IReadOnlyList<DisguiseProp> Props => _borrowed;
        public float SecondsLeft => Mathf.Max(0f, _until - Time.time);
        public bool IsStanding => !_collapsing && this != null;

        public static Vector3 HalfExtents => new Vector3(ShelterRules.WallWidth * 0.5f, ShelterRules.WallHeight * 0.5f, ShelterRules.WallThickness * 0.5f);

        public static bool IsBorrowed(DisguiseProp p)
        {
            foreach (var s in Active) if (s != null && s._borrowed.Contains(p)) return true;
            return false;
        }

        public static Shelter OwnedBy(int owner)
        {
            foreach (var s in Active) if (s != null && s.Owner == owner && !s._collapsing) return s;
            return null;
        }

        /// <summary>
        /// Where a wall would stand for a hider at <paramref name="hider"/> facing <paramref name="yaw"/>,
        /// on the ground and clear of walls and other players. False if there's no room.
        /// </summary>
        public static bool TryPlace(Vector3 hider, float yaw, IReadOnlyList<DisguiseProp> willBorrow, GameObject builder, out Vector3 center)
        {
            center = ShelterRules.WallCenter(hider, yaw);
            // Stand it on whatever is under it (a platform, a ramp), not in the air.
            if (Physics.Raycast(center + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, ShiftLayers.GroundMask, QueryTriggerInteraction.Ignore))
                center.y = hit.point.y;
            else return false;
            if (Mathf.Abs(center.y - hider.y) > 0.8f) return false; // a ledge or a drop in front: no wall there

            var rot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 half = HalfExtents - new Vector3(0.05f, 0.1f, 0.05f);
            Vector3 boxCenter = center + Vector3.up * (ShelterRules.WallHeight * 0.5f + 0.08f);
            int mask = ShiftLayers.SolidMask | (1 << ShiftLayers.Player);
            int n = Physics.OverlapBoxNonAlloc(boxCenter, half, Overlaps, rot, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Overlaps[i];
                if (c == null) continue;
                if (builder != null && c.transform.IsChildOf(builder.transform)) continue;
                var prop = c.GetComponentInParent<DisguiseProp>();
                if (prop != null && willBorrow != null && Contains(willBorrow, prop)) continue; // it's being picked up
                if (c.gameObject.layer == 0 && c.isTrigger) continue;
                return false; // a wall, a stall, a closed door or another player
            }
            return true;
        }

        private static bool Contains(IReadOnlyList<DisguiseProp> list, DisguiseProp p)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == p) return true;
            return false;
        }

        /// <summary>Builds the wall and hides the borrowed props. <paramref name="seconds"/> &gt; 0 makes it fall down on its own.</summary>
        public static Shelter Build(Vector3 center, float yaw, IReadOnlyList<DisguiseProp> props, DisguiseCatalog catalog, float seconds, int owner, Material puff = null)
        {
            var go = new GameObject("Shelter");
            go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            var s = go.AddComponent<Shelter>();
            s.Owner = owner;
            s.Center = center;
            s.Yaw = yaw;
            s._puff = puff;
            s._builtAt = Time.time;
            s._until = seconds > 0f ? Time.time + seconds : float.PositiveInfinity;
            s.Assemble(props, catalog);
            Active.Add(s);
            ProceduralSfx.PlayAt(ProceduralSfx.Scrape, center, 0.9f, 0.8f, 26f);
            ProceduralSfx.PlayAt(ProceduralSfx.Thud, center, 0.7f, 1.1f, 26f);
            return s;
        }

        private void Assemble(IReadOnlyList<DisguiseProp> props, DisguiseCatalog catalog)
        {
            gameObject.layer = ShiftLayers.Environment;
            // One solid box for the whole wall: what you see is what blocks.
            Blocker = gameObject.AddComponent<BoxCollider>();
            Blocker.center = new Vector3(0f, ShelterRules.WallHeight * 0.5f, 0f);
            Blocker.size = HalfExtents * 2f;

            // The sacking sheet the props are stacked against.
            var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sheet.name = "Sheet";
            Destroy(sheet.GetComponent<Collider>());
            sheet.transform.SetParent(transform, false);
            sheet.transform.localPosition = new Vector3(0f, ShelterRules.WallHeight * 0.5f, ShelterRules.WallThickness * 0.25f);
            sheet.transform.localScale = new Vector3(ShelterRules.WallWidth, ShelterRules.WallHeight, 0.06f);
            sheet.layer = ShiftLayers.Environment;
            Tint(sheet.GetComponent<Renderer>(), new Color(0.62f, 0.5f, 0.34f));
            // Two poles hold it up.
            for (int side = -1; side <= 1; side += 2)
            {
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = "Pole";
                Destroy(pole.GetComponent<Collider>());
                pole.transform.SetParent(transform, false);
                pole.transform.localPosition = new Vector3(side * ShelterRules.WallWidth * 0.5f, ShelterRules.WallHeight * 0.5f + 0.05f, ShelterRules.WallThickness * 0.25f);
                pole.transform.localScale = new Vector3(0.08f, ShelterRules.WallHeight * 0.5f + 0.05f, 0.08f);
                pole.layer = ShiftLayers.Environment;
                Tint(pole.GetComponent<Renderer>(), new Color(0.42f, 0.3f, 0.2f));
            }

            int count = Mathf.Min(props.Count, ShelterRules.MaxProps);
            for (int i = 0; i < count; i++)
            {
                var p = props[i];
                if (p == null) continue;
                _borrowed.Add(p);
                Vector3 home = p.transform.position;
                foreach (var r in p.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; _hiddenRenderers.Add(r); }
                foreach (var c in p.GetComponentsInChildren<Collider>()) if (c.enabled) { c.enabled = false; _hiddenColliders.Add(c); }

                var def = catalog != null ? catalog.Get(p.DisguiseId) : null;
                var piece = MakePiece(def, p);
                Vector3 slot = ShelterRules.SlotLocal(i, count) + new Vector3(0f, 0f, -ShelterRules.WallThickness * 0.15f);
                piece.SetParent(transform, false);
                piece.localRotation = Quaternion.Euler(0f, i * 37f % 30f - 15f, 0f);
                Vector3 from = transform.InverseTransformPoint(home);
                piece.localPosition = from;
                _pieces.Add((piece, from, slot));
            }
            PropRegistry.MarkDirty();
        }

        private Transform MakePiece(DisguiseDefinition def, DisguiseProp source)
        {
            GameObject piece;
            if (def != null && def.prefab != null) piece = Instantiate(def.prefab);
            else
            {
                piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
            }
            piece.name = "Piece";
            foreach (var c in piece.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var dp in piece.GetComponentsInChildren<DisguiseProp>()) Destroy(dp);
            foreach (var t in piece.GetComponentsInChildren<Transform>()) t.gameObject.layer = ShiftLayers.Environment;
            // Shrink big props so the stack keeps the wall's size; never grow small ones.
            Vector3 size = def != null ? def.size : Vector3.one * 0.6f;
            float fit = Mathf.Min(1f, (ShelterRules.WallHeight * 0.5f) / Mathf.Max(0.01f, size.y), (ShelterRules.WallWidth * 0.5f) / Mathf.Max(0.01f, Mathf.Max(size.x, size.z)));
            piece.transform.localScale *= fit;
            return piece.transform;
        }

        private static void Tint(Renderer r, Color c)
        {
            if (r == null) return;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor(BaseColorId, c);
            mpb.SetColor("_Color", c);
            r.SetPropertyBlock(mpb);
        }

        private void Update()
        {
            // The props fly up into the stack in a third of a second.
            float t = Mathf.Clamp01((Time.time - _builtAt) / 0.35f);
            float e = 1f - (1f - t) * (1f - t);
            foreach (var (piece, from, to) in _pieces)
            {
                if (piece == null) continue;
                Vector3 p = Vector3.Lerp(from, to, e);
                p.y += Mathf.Sin(e * Mathf.PI) * 0.6f;
                piece.localPosition = p;
            }
            if (!_collapsing && Time.time >= _until) Collapse(knocked: false);
        }

        /// <summary>Takes the wall down and puts the props back. <paramref name="knocked"/>: a seeker shoved it (louder).</summary>
        public void Collapse(bool knocked)
        {
            if (_collapsing) return;
            _collapsing = true;
            Active.Remove(this);
            if (Blocker != null) Blocker.enabled = false;
            foreach (var r in _hiddenRenderers) if (r != null) r.enabled = true;
            foreach (var c in _hiddenColliders) if (c != null) c.enabled = true;
            _hiddenRenderers.Clear();
            _hiddenColliders.Clear();
            _borrowed.Clear();
            PropRegistry.MarkDirty();
            ProceduralSfx.PlayAt(knocked ? ProceduralSfx.Thud : ProceduralSfx.Poof, transform.position + Vector3.up, knocked ? 1f : 0.7f, knocked ? 0.8f : 1f, 26f);
            if (knocked) ProceduralSfx.PlayAt(ProceduralSfx.Scrape, transform.position, 0.8f, 0.7f, 26f);
            if (_puff != null) Fx.Ping(transform.position + Vector3.up * 0.4f, 0.6f, _puff);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (!_collapsing)
            {
                // Scene change or a test tearing down: never leave props hidden.
                foreach (var r in _hiddenRenderers) if (r != null) r.enabled = true;
                foreach (var c in _hiddenColliders) if (c != null) c.enabled = true;
            }
            Active.Remove(this);
        }

        /// <summary>Removes every shelter at once (new round).</summary>
        public static void CollapseAll()
        {
            for (int i = Active.Count - 1; i >= 0; i--) if (Active[i] != null) Active[i].Collapse(false);
            Active.Clear();
        }
    }
}

namespace Shift.Disguise
{
    /// <summary>What everyone sees and hears when a seeker shoves.</summary>
    public static class ShoveFx
    {
        public static void Play(Vector3 seeker, float yaw, bool landed, Material mat, string shout = null)
        {
            Vector3 front = seeker + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 1.2f;
            ProceduralSfx.PlayAt(ProceduralSfx.Scrape, seeker, 0.7f, 1.7f, 20f);
            if (landed) ProceduralSfx.PlayAt(ProceduralSfx.Thud, front, 1f, 0.9f, 24f);
            if (mat != null) Fx.Ping(front + Vector3.up * 0.2f, 0.45f, mat);
            if (landed && !string.IsNullOrEmpty(shout)) TauntEffect.Play(seeker, shout, 1.2f, 12f, mat);
            ShovesSeen++;
        }

        /// <summary>Shoves this device has shown (tests).</summary>
        public static int ShovesSeen { get; private set; }
    }
}
