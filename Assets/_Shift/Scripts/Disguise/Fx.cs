using System.Collections;
using Shift.Audio;
using UnityEngine;

namespace Shift.Disguise
{
    /// <summary>Small runtime-built effects for abilities, shared by online play and the solo match.</summary>
    public static class Fx
    {
        private static FxRunner _runner;

        private static FxRunner Runner
        {
            get
            {
                if (_runner == null)
                {
                    var go = new GameObject("FxRunner");
                    Object.DontDestroyOnLoad(go);
                    _runner = go.AddComponent<FxRunner>();
                }
                return _runner;
            }
        }

        /// <summary>Expanding ring on the ground: everyone sees and hears a scanner pulse.</summary>
        public static void ScanPulse(Vector3 origin, float radius, Material mat)
        {
            ProceduralSfx.PlayAt(ProceduralSfx.Chime, origin, 0.9f);
            Runner.StartCoroutine(Ring(origin, radius, mat));
        }

        /// <summary>Pulsing marker where suspicious activity was sensed (seen only by the scanning seeker).</summary>
        public static void Ping(Vector3 position, float seconds, Material mat)
        {
            Runner.StartCoroutine(Marker(position, seconds, mat));
        }

        public static ParticleSystem Smoke(Transform parent, float radius, Material mat)
        {
            var go = new GameObject("SmokeParticles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.9f, radius * 1.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.78f, 0.76f, 0.86f, 0.85f), new Color(0.58f, 0.55f, 0.7f, 0.9f));
            main.maxParticles = 90;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 26f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius * 0.6f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (mat != null) r.sharedMaterial = mat;
            ps.Emit(40);
            ps.Play();
            return ps;
        }

        private static IEnumerator Ring(Vector3 origin, float radius, Material mat)
        {
            var go = new GameObject("ScanRing");
            var lr = go.AddComponent<LineRenderer>();
            const int segments = 64;
            lr.positionCount = segments;
            lr.loop = true;
            lr.useWorldSpace = true;
            lr.widthMultiplier = 0.25f;
            if (mat != null) lr.sharedMaterial = mat;
            const float dur = 0.9f;
            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                if (lr == null) yield break; // the scene changed (map change, leaving) mid-effect
                float k = t / dur;
                float r = Mathf.Lerp(0.5f, radius, 1f - (1f - k) * (1f - k));
                var c = new Color(0.55f, 0.85f, 1f, 1f - k);
                lr.startColor = lr.endColor = c;
                for (int i = 0; i < segments; i++)
                {
                    float a = i / (float)segments * Mathf.PI * 2f;
                    lr.SetPosition(i, origin + new Vector3(Mathf.Cos(a) * r, 0.15f, Mathf.Sin(a) * r));
                }
                yield return null;
            }
            if (go != null) Object.Destroy(go);
        }

        private static IEnumerator Marker(Vector3 position, float seconds, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ScanPing";
            Object.Destroy(go.GetComponent<Collider>());
            var rend = go.GetComponent<Renderer>();
            if (mat != null) rend.sharedMaterial = mat;
            var mpb = new MaterialPropertyBlock();
            go.transform.position = position + Vector3.up * 0.6f;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (go == null) yield break; // the scene changed mid-effect
                float pulse = 0.6f + 0.25f * Mathf.Sin(t * 10f);
                go.transform.localScale = Vector3.one * pulse;
                float fade = Mathf.Clamp01((seconds - t) / 0.6f);
                mpb.SetColor("_BaseColor", new Color(1f, 0.55f, 0.2f, 0.75f * fade));
                rend.SetPropertyBlock(mpb);
                yield return null;
            }
            if (go != null) Object.Destroy(go);
        }

        private sealed class FxRunner : MonoBehaviour { }
    }
}
