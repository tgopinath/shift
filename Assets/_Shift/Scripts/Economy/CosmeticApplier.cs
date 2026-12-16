using Shift.Movement;
using UnityEngine;

namespace Shift.Economy
{
    /// <summary>Applies a body colour and hat to a character (local preview, offline player, remote players).</summary>
    public sealed class CosmeticApplier : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private GameObject _hat;
        private byte _color, _hatId;

        public byte ColorId => _color;
        public byte HatId => _hatId;

        public void Apply(byte colorId, byte hatId)
        {
            colorId = CosmeticCatalog.Sanitize(colorId, CosmeticSlot.Color);
            hatId = CosmeticCatalog.Sanitize(hatId, CosmeticSlot.Hat);
            var anim = GetComponentInChildren<CharacterAnimator>(true);
            if (anim != null && CosmeticCatalog.TryGet(colorId, out var c)) anim.SetColor(c.Color);
            _color = colorId;
            if (hatId == _hatId && _hat != null) return;
            _hatId = hatId;
            if (_hat != null) Destroy(_hat);
            _hat = BuildHat(hatId);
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
