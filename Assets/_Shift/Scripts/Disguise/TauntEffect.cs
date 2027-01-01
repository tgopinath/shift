using System.Collections;
using Shift.Audio;
using UnityEngine;

namespace Shift.Disguise
{
    /// <summary>
    /// What everyone sees and hears when a hider taunts: a slide whistle from their spot, a burst of
    /// sparks and a bouncing speech label above them for a couple of seconds. Built at runtime (no
    /// assets); one short-lived object per taunt.
    /// </summary>
    public static class TauntEffect
    {
        private static Font _font;

        public static void Play(Vector3 position, string text, float seconds, float soundRange, Material sparkMaterial)
        {
            ProceduralSfx.PlayAt(ProceduralSfx.Taunt, position + Vector3.up, 1f, Random.Range(0.95f, 1.08f), soundRange);
            var go = new GameObject("TauntEmote");
            go.transform.position = position;
            var runner = go.AddComponent<TauntEmote>();
            runner.Begin(text, seconds, sparkMaterial);
        }

        internal static Font Font => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        private sealed class TauntEmote : MonoBehaviour
        {
            private Transform _label;
            private float _seconds;

            public void Begin(string text, float seconds, Material sparks)
            {
                _seconds = Mathf.Max(0.5f, seconds);
                _label = new GameObject("Label").transform;
                _label.SetParent(transform, false);
                _label.localPosition = Vector3.up * 2.1f;
                MakeText(_label, text, new Color(0.05f, 0.03f, 0.12f), new Vector3(0.025f, -0.025f, 0.02f));
                MakeText(_label, text, new Color(1f, 0.71f, 0.28f), Vector3.zero);
                Burst(sparks);
                StartCoroutine(Animate());
            }

            private static void MakeText(Transform parent, string text, Color color, Vector3 offset)
            {
                var go = new GameObject("Text");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = offset;
                var tm = go.AddComponent<TextMesh>();
                var font = Baniantree.Lang.CurrentFont ?? Font;
                tm.font = font;
                tm.text = Baniantree.Lang.T(text);
                tm.fontSize = 64;
                tm.characterSize = 0.045f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.fontStyle = FontStyle.Bold;
                tm.color = color;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }

            private void Burst(Material mat)
            {
                var go = new GameObject("Sparks");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Vector3.up * 0.9f;
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.3f), new Color(1f, 0.4f, 0.6f));
                main.gravityModifier = 0.6f;
                main.maxParticles = 40;
                var emission = ps.emission;
                emission.rateOverTime = 0f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Hemisphere;
                shape.radius = 0.3f;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                if (mat != null) go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
                ps.Emit(30);
            }

            private IEnumerator Animate()
            {
                var cam = Camera.main;
                for (float t = 0f; t < _seconds; t += Time.deltaTime)
                {
                    float pop = t < 0.25f ? Mathf.Lerp(0.2f, 1.15f, t / 0.25f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((t - 0.25f) / 0.2f));
                    float fadeOut = Mathf.Clamp01((_seconds - t) / 0.3f);
                    _label.localScale = Vector3.one * pop * fadeOut;
                    _label.localPosition = Vector3.up * (2.1f + 0.12f * Mathf.Sin(t * 9f));
                    if (cam == null) cam = Camera.main;
                    if (cam != null) _label.rotation = Quaternion.LookRotation(_label.position - cam.transform.position);
                    yield return null;
                }
                Destroy(gameObject);
            }
        }
    }
}
