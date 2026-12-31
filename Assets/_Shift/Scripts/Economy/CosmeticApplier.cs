using Shift.Movement;
using UnityEngine;

namespace Shift.Economy
{
    /// <summary>Applies a body colour, hat and trail to a character (local preview, offline player, remote players).</summary>
    public sealed class CosmeticApplier : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static Material _trailMaterial;
        private GameObject _hat;
        private TrailRenderer _trail;
        private byte _color, _hatId, _trailId = CosmeticCatalog.DefaultTrail;

        public byte ColorId => _color;
        public byte HatId => _hatId;
        public byte TrailId => _trailId;
        public TrailRenderer Trail => _trail;

        public void Apply(byte colorId, byte hatId) => Apply(colorId, hatId, _trailId);

        public void Apply(byte colorId, byte hatId, byte trailId)
        {
            colorId = CosmeticCatalog.Sanitize(colorId, CosmeticSlot.Color);
            hatId = CosmeticCatalog.Sanitize(hatId, CosmeticSlot.Hat);
            trailId = CosmeticCatalog.Sanitize(trailId, CosmeticSlot.Trail);
            var anim = GetComponentInChildren<CharacterAnimator>(true);
            if (anim != null && CosmeticCatalog.TryGet(colorId, out var c)) anim.SetColor(c.Color);
            _color = colorId;
            if (trailId != _trailId || (_trail == null && trailId != CosmeticCatalog.DefaultTrail))
            {
                _trailId = trailId;
                BuildTrail(trailId);
            }
            if (hatId == _hatId && _hat != null) return;
            _hatId = hatId;
            if (_hat != null) Destroy(_hat);
            _hat = BuildHat(hatId);
        }

        /// <summary>A ribbon low behind the player. It only draws while moving, so a still disguise leaves nothing behind.</summary>
        private void BuildTrail(byte id)
        {
            if (_trail != null) { Destroy(_trail.gameObject); _trail = null; }
            if (id == CosmeticCatalog.DefaultTrail || !CosmeticCatalog.TryGet(id, out var c)) return;
            var go = new GameObject("Trail");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.25f, -0.15f);
            go.layer = gameObject.layer;
            var t = go.AddComponent<TrailRenderer>();
            t.time = id == 34 ? 0.9f : 0.55f;
            t.minVertexDistance = 0.08f;
            t.widthMultiplier = id == 33 || id == 35 ? 0.32f : 0.24f;
            t.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f));
            t.numCapVertices = 2;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.receiveShadows = false;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c.Color, 0f), new GradientColorKey(Color.Lerp(c.Color, c.Accent, 0.7f), 1f) },
                      new[] { new GradientAlphaKey(c.Color.a, 0f), new GradientAlphaKey(c.Color.a * 0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
            t.colorGradient = g;
            t.sharedMaterial = TrailMaterial();
            _trail = t;
        }

        private static Material TrailMaterial()
        {
            if (_trailMaterial != null) return _trailMaterial;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            _trailMaterial = new Material(shader) { name = "CosmeticTrail" };
            if (_trailMaterial.HasProperty("_Surface")) _trailMaterial.SetFloat("_Surface", 1f); // transparent
            _trailMaterial.SetOverrideTag("RenderType", "Transparent");
            _trailMaterial.renderQueue = 3000;
            _trailMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _trailMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _trailMaterial.SetInt("_ZWrite", 0);
            _trailMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return _trailMaterial;
        }

        private Transform _human;
        private bool _trailShown = true;
        private Vector3 _lastPos;

        private void LateUpdate()
        {
            if (_trail == null) return;
            // A teleport (spawn, rescue) would draw a ribbon across the map: start a fresh trail instead.
            if ((transform.position - _lastPos).sqrMagnitude > 4f) _trail.Clear();
            _lastPos = transform.position;
            if (_human == null) _human = transform.Find("HumanVisual");
            // Only a visible person leaves a trail: a disguised hider (a prop) or a caught player never does.
            bool show = _human == null || _human.gameObject.activeInHierarchy;
            if (show != _trailShown) { SetTrailVisible(show); _trailShown = show; }
        }

        /// <summary>Hide the trail while disguised (a prop must not leave a ribbon) or out of the match.</summary>
        public void SetTrailVisible(bool visible)
        {
            if (_trail == null) return;
            if (!visible) _trail.Clear();
            _trail.emitting = visible;
        }

        private GameObject BuildHat(byte id)
        {
            if (id == CosmeticCatalog.DefaultHat || !CosmeticCatalog.TryGet(id, out var c)) return null;
            Transform head = FindDeep(transform, "Head");
            Transform cap = FindDeep(transform, "Cap");
            if (head == null) return null;
            var baseRenderer = cap != null ? cap.GetComponent<Renderer>() : head.GetComponent<Renderer>();
            var mat = baseRenderer != null ? new Material(baseRenderer.sharedMaterial) : null;

            var root = new GameObject("Hat");
            root.transform.SetParent(head, false);
            // Top of the head in head-local space: the cap sits around +0.3 above the neck pivot.
            root.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            root.layer = head.gameObject.layer;

            void Part(PrimitiveType type, Vector3 pos, Vector3 scale, Color col)
            {
                var p = GameObject.CreatePrimitive(type);
                Destroy(p.GetComponent<Collider>());
                p.transform.SetParent(root.transform, false);
                p.transform.localPosition = pos;
                p.transform.localScale = scale;
                p.layer = root.layer;
                var r = p.GetComponent<Renderer>();
                if (mat != null) r.sharedMaterial = mat;
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor(BaseColorId, col);
                r.SetPropertyBlock(mpb);
            }

            switch (id)
            {
                case 21: // party cone: stacked shrinking discs read as a cone at game distance
                    for (int i = 0; i < 6; i++)
                    {
                        float k = 1f - i / 6f;
                        Part(PrimitiveType.Cylinder, new Vector3(0f, 0.05f + i * 0.06f, 0f), new Vector3(0.28f * k, 0.03f, 0.28f * k), i % 2 == 0 ? c.Color : Color.white);
                    }
                    Part(PrimitiveType.Sphere, new Vector3(0f, 0.42f, 0f), Vector3.one * 0.07f, new Color(1f, 0.85f, 0.3f));
                    break;
                case 22: // chef hat
                    Part(PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(0.36f, 0.06f, 0.36f), c.Color);
                    Part(PrimitiveType.Sphere, new Vector3(0f, 0.22f, 0f), new Vector3(0.44f, 0.3f, 0.44f), c.Color);
                    break;
                case 23: // lantern crown: ring with glowing points
                    Part(PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.4f, 0.04f, 0.4f), new Color(0.85f, 0.6f, 0.2f));
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i / 5f * Mathf.PI * 2f;
                        Part(PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * 0.17f, 0.13f, Mathf.Sin(a) * 0.17f), Vector3.one * 0.08f, c.Color);
                    }
                    break;
                case 25: // paper boat: a folded hull with a sail
                    Part(PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), new Vector3(0.46f, 0.08f, 0.2f), c.Color);
                    Part(PrimitiveType.Cube, new Vector3(-0.2f, 0.1f, 0f), new Vector3(0.12f, 0.08f, 0.18f), c.Color);
                    Part(PrimitiveType.Cube, new Vector3(0.2f, 0.1f, 0f), new Vector3(0.12f, 0.08f, 0.18f), c.Color);
                    Part(PrimitiveType.Cube, new Vector3(0f, 0.22f, 0f), new Vector3(0.02f, 0.24f, 0.16f), c.Accent);
                    break;
                case 26: // marigold ring: orange blooms on a green band
                    Part(PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(0.4f, 0.02f, 0.4f), c.Accent);
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i / 9f * Mathf.PI * 2f;
                        Part(PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * 0.19f, 0.07f, Mathf.Sin(a) * 0.19f), Vector3.one * 0.085f, i % 3 == 0 ? new Color(1f, 0.82f, 0.2f) : c.Color);
                    }
                    break;
                case 27: // station master's cap: crown, peak and a gold band
                    Part(PrimitiveType.Cylinder, new Vector3(0f, 0.1f, 0f), new Vector3(0.36f, 0.09f, 0.36f), c.Color);
                    Part(PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.37f, 0.02f, 0.37f), c.Accent);
                    Part(PrimitiveType.Cube, new Vector3(0f, 0.03f, 0.18f), new Vector3(0.26f, 0.02f, 0.14f), new Color(0.08f, 0.08f, 0.12f));
                    break;
                case 28: // tiffin stack: three steel tins and a handle
                    for (int i = 0; i < 3; i++)
                        Part(PrimitiveType.Cylinder, new Vector3(0f, 0.06f + i * 0.1f, 0f), new Vector3(0.26f, 0.045f, 0.26f), i % 2 == 0 ? c.Color : c.Accent);
                    Part(PrimitiveType.Cube, new Vector3(0f, 0.36f, 0f), new Vector3(0.2f, 0.03f, 0.03f), c.Accent);
                    break;
                case 29: // kite topper: a diamond kite on a short stick with a tail
                    Part(PrimitiveType.Cylinder, new Vector3(0f, 0.12f, 0f), new Vector3(0.025f, 0.12f, 0.025f), new Color(0.45f, 0.32f, 0.2f));
                    {
                        var kite = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        Destroy(kite.GetComponent<Collider>());
                        kite.transform.SetParent(root.transform, false);
                        kite.transform.localPosition = new Vector3(0f, 0.36f, 0f);
                        kite.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                        kite.transform.localScale = new Vector3(0.2f, 0.2f, 0.02f);
                        kite.layer = root.layer;
                        var r = kite.GetComponent<Renderer>();
                        if (mat != null) r.sharedMaterial = mat;
                        var mpb = new MaterialPropertyBlock();
                        mpb.SetColor(BaseColorId, c.Color);
                        r.SetPropertyBlock(mpb);
                    }
                    for (int i = 0; i < 3; i++) Part(PrimitiveType.Cube, new Vector3(0f, 0.2f - i * 0.05f, -0.02f), new Vector3(0.04f, 0.035f, 0.01f), c.Accent);
                    break;
                case 24: // Diya halo (Diwali gift): a ring of little clay lamps, each with a flame
                    Part(PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(0.42f, 0.02f, 0.42f), new Color(0.98f, 0.55f, 0.15f));
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i / 6f * Mathf.PI * 2f;
                        var at = new Vector3(Mathf.Cos(a) * 0.2f, 0.08f, Mathf.Sin(a) * 0.2f);
                        Part(PrimitiveType.Sphere, at, new Vector3(0.09f, 0.045f, 0.09f), new Color(0.62f, 0.28f, 0.14f));
                        Part(PrimitiveType.Sphere, at + new Vector3(0f, 0.055f, 0f), new Vector3(0.035f, 0.07f, 0.035f), new Color(1f, 0.85f, 0.35f));
                    }
                    break;
            }
            return root;
        }

        private static Transform FindDeep(Transform t, string name)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
            return null;
        }
    }
}
