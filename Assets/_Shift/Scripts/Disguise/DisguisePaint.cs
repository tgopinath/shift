using System.Collections.Generic;
using Shift.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shift.Disguise
{
    /// <summary>
    /// Paint-to-blend: finds the colour of the surface under a point and tints a worn disguise with it.
    /// Uses the surface's material colour (its albedo), not the lit pixel, so the tinted prop is lit the
    /// same way as everything else and doesn't come out too dark. No textures are read and nothing is
    /// rendered, so it costs one raycast and a short list scan, only when a player paints.
    /// </summary>
    public static class DisguisePaint
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly List<Renderer> SceneRenderers = new List<Renderer>();
        private static Scene _cachedScene;
        private static MaterialPropertyBlock _mpb;

        /// <summary>Colour used when nothing sensible is under the player (the market's cobbles).</summary>
        public static readonly Color Fallback = new Color(0.2f, 0.19f, 0.27f);

        /// <summary>Samples the surface under <paramref name="feet"/>. False if there's no ground within reach.</summary>
        public static bool TrySample(Vector3 feet, out Color color)
        {
            color = Fallback;
            var origin = feet + Vector3.up * 0.6f;
            if (!Physics.Raycast(origin, Vector3.down, out var hit, 2.5f, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore))
                return false;
            var r = SurfaceRenderer(hit.collider, hit.point);
            if (r != null && TryMaterialColor(r.sharedMaterial, out var c)) color = c;
            color.a = 1f;
            return true;
        }

        /// <summary>The renderer that draws the surface at a point: the collider's own, else the flattest visual whose top is at that height.</summary>
        public static Renderer SurfaceRenderer(Collider collider, Vector3 point)
        {
            Refresh();
            Renderer best = null;
            float bestArea = float.MaxValue;
            // Visual-only surfaces (paving) and merged meshes have no collider of their own: pick the
            // smallest renderer whose top face sits at the hit height.
            foreach (var r in SceneRenderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (Mathf.Abs(b.max.y - point.y) > 0.12f) continue;
                if (point.x < b.min.x - 0.02f || point.x > b.max.x + 0.02f || point.z < b.min.z - 0.02f || point.z > b.max.z + 0.02f) continue;
                float area = b.size.x * b.size.z;
                if (area < bestArea) { bestArea = area; best = r; }
            }
            if (best != null) return best;
            if (collider != null)
            {
                var own = collider.GetComponent<Renderer>();
                if (own != null && own.enabled) return own;
            }
            return null;
        }

        public static bool TryMaterialColor(Material m, out Color c)
        {
            c = Fallback;
            if (m == null) return false;
            if (m.HasProperty(BaseColorId)) { c = m.GetColor(BaseColorId); return true; }
            if (m.HasProperty(LegacyColorId)) { c = m.GetColor(LegacyColorId); return true; }
            return false;
        }

        /// <summary>Blends each part's own colour towards <paramref name="tint"/>; null removes the paint.</summary>
        public static void ApplyTint(GameObject visual, Color? tint, float strength)
        {
            if (visual == null) return;
            _mpb ??= new MaterialPropertyBlock();
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (!tint.HasValue) { r.SetPropertyBlock(null); continue; }
                TryMaterialColor(r.sharedMaterial, out var own);
                var c = Color.Lerp(own, tint.Value, Mathf.Clamp01(strength));
                c.a = own.a;
                _mpb.Clear();
                _mpb.SetColor(BaseColorId, c);
                r.SetPropertyBlock(_mpb);
            }
        }

        public static Color Unpack(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        public static void Pack(Color c, out byte r, out byte g, out byte b)
        {
            Color32 c32 = c;
            r = c32.r; g = c32.g; b = c32.b;
        }

        private static void Refresh()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene == _cachedScene && SceneRenderers.Count > 0 && SceneRenderers[0] != null) return;
            _cachedScene = scene;
            SceneRenderers.Clear();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                if (r.gameObject.layer != ShiftLayers.Player) SceneRenderers.Add(r);
        }
    }
}
