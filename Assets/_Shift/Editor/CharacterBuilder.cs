using System.Collections.Generic;
using Shift.Core;
using Shift.Movement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Shift.Editor
{
    /// <summary>
    /// Turns the Blender-made character (Art/Characters/ShiftCharacter.fbx, built by
    /// Blender/make_character.py) into the player's visual: URP materials, nine animation clips
    /// generated from the rest pose (idle, walk, run, jump, fall, capture, victory, defeat,
    /// transform) and an Animator Controller with a speed blend tree.
    /// </summary>
    public static class CharacterBuilder
    {
        private const string Root = ShiftProjectSetup.Root;
        public const string ModelPath = Root + "/Art/Characters/ShiftCharacter.fbx";
        private const string AnimDir = Root + "/Art/Animations";
        private const string ControllerPath = AnimDir + "/ShiftCharacter.controller";
        private const string MatDir = Root + "/Art/Materials";

        private sealed class Rig
        {
            public Transform Root, Body, Head, HandL, HandR, FootL, FootR;
            public readonly Dictionary<Transform, (Vector3 pos, Quaternion rot, Vector3 scale)> Rest = new();
            public string Path(Transform t) => AnimationUtility.CalculateTransformPath(t, Root);
        }

        public static void ConfigureImport()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null) throw new System.IO.FileNotFoundException("Character model missing. Run Blender/make_character.py.", ModelPath);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importCameras = false;
            importer.importLights = false;
            importer.globalScale = 1f;
            importer.SaveAndReimport();
        }

        /// <summary>Instantiates the character, ready to be parented under a player as "HumanVisual".</summary>
        public static GameObject Create(System.Func<string, Color, float, Material> mat)
        {
            ConfigureImport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "HumanVisual";
            RebuildHierarchy(go.transform);

            var body = mat("PlayerBody", new Color(0.2f, 0.75f, 0.78f), 0.35f);
            var skin = mat("Skin", new Color(0.98f, 0.86f, 0.72f), 0.3f);
            var eye = mat("Eye", new Color(0.08f, 0.06f, 0.12f), 0.85f);
            var scarf = mat("Scarf", new Color(1f, 0.62f, 0.2f), 0.2f);
            var shoe = mat("Shoe", new Color(0.22f, 0.16f, 0.34f), 0.3f);
            var tint = new List<Renderer>();
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.name;
                r.sharedMaterial = n.StartsWith("Eye") ? eye : n.StartsWith("Scarf") ? scarf : n.StartsWith("Foot") ? shoe
                    : n == "Head" || n.StartsWith("Hand") ? skin : body;
                if (n == "Body" || n == "Cap") tint.Add(r);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            var animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = BuildController(go.transform);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            go.AddComponent<CharacterAnimator>().Configure(tint.ToArray());
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ShiftLayers.Player;
            return go;
        }

        /// <summary>The FBX is flat (see make_character.py); nest parts so the head rides the body.</summary>
        private static void RebuildHierarchy(Transform root)
        {
            Transform F(string n) { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
            var body = F("Body"); var head = F("Head");
            foreach (var n in new[] { "Head", "Scarf", "ScarfTail" }) { var t = F(n); if (t != null && body != null) t.SetParent(body, true); }
            foreach (var n in new[] { "Cap", "Eye_L", "Eye_R" }) { var t = F(n); if (t != null && head != null) t.SetParent(head, true); }
        }

        // ---------------- controller ----------------

        private static AnimatorController BuildController(Transform root)
        {
            var rig = FindRig(root);
            System.IO.Directory.CreateDirectory(AnimDir);
            var idle = Save(Idle(rig), "Idle");
            var walk = Save(Walk(rig, 0.62f, 1f), "Walk");
            var run = Save(Walk(rig, 0.42f, 1.7f), "Run");
            var jump = Save(Jump(rig), "Jump");
            var fall = Save(Fall(rig), "Fall");
            var capture = Save(Capture(rig), "Capture");
            var victory = Save(Victory(rig), "Victory");
            var defeat = Save(Defeat(rig), "Defeat");
            var transform = Save(TransformPop(rig), "Transform");

            AssetDatabase.DeleteAsset(ControllerPath);
            var c = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            c.AddParameter("Speed", AnimatorControllerParameterType.Float);
            c.AddParameter("VerticalSpeed", AnimatorControllerParameterType.Float);
            c.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            c.AddParameter("Capture", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Transform", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Victory", AnimatorControllerParameterType.Bool);
            c.AddParameter("Defeat", AnimatorControllerParameterType.Bool);
            var ps = c.parameters;
            ps[2].defaultBool = true; // Grounded
            c.parameters = ps;

            var sm = c.layers[0].stateMachine;
            var loco = c.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 2.6f);
            tree.AddChild(run, 5.6f);
            sm.defaultState = loco;

            var sJump = sm.AddState("Jump"); sJump.motion = jump;
            var sFall = sm.AddState("Fall"); sFall.motion = fall;
            var sCapture = sm.AddState("Capture"); sCapture.motion = capture;
            var sVictory = sm.AddState("Victory"); sVictory.motion = victory;
            var sDefeat = sm.AddState("Defeat"); sDefeat.motion = defeat;
            var sTransform = sm.AddState("Transform"); sTransform.motion = transform;

            Tr(loco, sJump, 0.08f, (AnimatorConditionMode.IfNot, "Grounded", 0), (AnimatorConditionMode.Greater, "VerticalSpeed", 0.8f));
            Tr(loco, sFall, 0.15f, (AnimatorConditionMode.IfNot, "Grounded", 0), (AnimatorConditionMode.Less, "VerticalSpeed", -1.5f));
            Tr(sJump, sFall, 0.15f, (AnimatorConditionMode.Less, "VerticalSpeed", -0.2f));
            Tr(sJump, loco, 0.1f, (AnimatorConditionMode.If, "Grounded", 0), (AnimatorConditionMode.Less, "VerticalSpeed", 0.2f));
            Tr(sFall, loco, 0.1f, (AnimatorConditionMode.If, "Grounded", 0));

            AnyTr(sm, sCapture, 0.05f, (AnimatorConditionMode.If, "Capture", 0));
            AnyTr(sm, sTransform, 0.02f, (AnimatorConditionMode.If, "Transform", 0));
            AnyTr(sm, sVictory, 0.2f, (AnimatorConditionMode.If, "Victory", 0));
            AnyTr(sm, sDefeat, 0.2f, (AnimatorConditionMode.If, "Defeat", 0));
            ExitTr(sCapture, loco, 0.9f);
            ExitTr(sTransform, loco, 0.95f);
            Tr(sVictory, loco, 0.2f, (AnimatorConditionMode.IfNot, "Victory", 0));
            Tr(sDefeat, loco, 0.2f, (AnimatorConditionMode.IfNot, "Defeat", 0));
            EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            return c;
        }

        private static void Tr(AnimatorState from, AnimatorState to, float dur, params (AnimatorConditionMode mode, string p, float v)[] cond)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = dur;
            foreach (var c in cond) t.AddCondition(c.mode, c.v, c.p);
        }

        private static void AnyTr(AnimatorStateMachine sm, AnimatorState to, float dur, params (AnimatorConditionMode mode, string p, float v)[] cond)
        {
            var t = sm.AddAnyStateTransition(to);
            t.hasExitTime = false;
            t.duration = dur;
            t.canTransitionToSelf = false;
            foreach (var c in cond) t.AddCondition(c.mode, c.v, c.p);
        }

        private static void ExitTr(AnimatorState from, AnimatorState to, float exitTime)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = 0.12f;
        }

        // ---------------- rig ----------------

        private static Rig FindRig(Transform root)
        {
            Transform Find(string n)
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
                throw new System.InvalidOperationException($"Character part '{n}' not found in {ModelPath}");
            }
            var rig = new Rig { Root = root, Body = Find("Body"), Head = Find("Head"), HandL = Find("Hand_L"), HandR = Find("Hand_R"), FootL = Find("Foot_L"), FootR = Find("Foot_R") };
            foreach (var t in new[] { rig.Body, rig.Head, rig.HandL, rig.HandR, rig.FootL, rig.FootR })
                rig.Rest[t] = (t.localPosition, t.localRotation, t.localScale);
            return rig;
        }

        private static AnimationClip Save(AnimationClip clip, string name)
        {
            string path = $"{AnimDir}/{name}.anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                existing.name = name;
                return existing;
            }
            clip.name = name;
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        /// <summary>Samples per-part offsets (position, euler, scale multipliers) into curves over one cycle.</summary>
        private delegate void Pose(float phase01, out Vector3 pos, out Vector3 euler, out Vector3 scale);

        private static void Animate(AnimationClip clip, Rig rig, Transform part, float length, Pose pose, int samples = 24)
        {
            var rest = rig.Rest[part];
            string path = rig.Path(part);
            var px = new AnimationCurve(); var py = new AnimationCurve(); var pz = new AnimationCurve();
            var rx = new AnimationCurve(); var ry = new AnimationCurve(); var rz = new AnimationCurve(); var rw = new AnimationCurve();
            var sx = new AnimationCurve(); var sy = new AnimationCurve(); var sz = new AnimationCurve();
            for (int i = 0; i <= samples; i++)
            {
                float k = i / (float)samples;
                float time = k * length;
                pose(k, out var dp, out var de, out var ds);
                Vector3 p = rest.pos + dp;
                Quaternion q = rest.rot * Quaternion.Euler(de);
                Vector3 s = Vector3.Scale(rest.scale, ds);
                px.AddKey(time, p.x); py.AddKey(time, p.y); pz.AddKey(time, p.z);
                rx.AddKey(time, q.x); ry.AddKey(time, q.y); rz.AddKey(time, q.z); rw.AddKey(time, q.w);
                sx.AddKey(time, s.x); sy.AddKey(time, s.y); sz.AddKey(time, s.z);
            }
            clip.SetCurve(path, typeof(Transform), "m_LocalPosition.x", px);
            clip.SetCurve(path, typeof(Transform), "m_LocalPosition.y", py);
            clip.SetCurve(path, typeof(Transform), "m_LocalPosition.z", pz);
            clip.SetCurve(path, typeof(Transform), "m_LocalRotation.x", rx);
            clip.SetCurve(path, typeof(Transform), "m_LocalRotation.y", ry);
            clip.SetCurve(path, typeof(Transform), "m_LocalRotation.z", rz);
            clip.SetCurve(path, typeof(Transform), "m_LocalRotation.w", rw);
            clip.SetCurve(path, typeof(Transform), "m_LocalScale.x", sx);
            clip.SetCurve(path, typeof(Transform), "m_LocalScale.y", sy);
            clip.SetCurve(path, typeof(Transform), "m_LocalScale.z", sz);
        }

        private static AnimationClip NewClip(bool loop)
        {
            var clip = new AnimationClip { frameRate = 30 };
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        private static void Still(AnimationClip clip, Rig rig, float length, params Transform[] parts)
        {
            foreach (var t in parts)
                Animate(clip, rig, t, length, (float k, out Vector3 p, out Vector3 e, out Vector3 s) => { p = Vector3.zero; e = Vector3.zero; s = Vector3.one; }, 2);
        }

        private const float TwoPi = Mathf.PI * 2f;

        private static AnimationClip Idle(Rig r)
        {
            var c = NewClip(true);
            const float L = 2f;
            Animate(c, r, r.Body, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            {
                float b = Mathf.Sin(k * TwoPi);
                p = new Vector3(0f, 0.012f * b, 0f); e = Vector3.zero; s = new Vector3(1f - 0.01f * b, 1f + 0.025f * b, 1f - 0.01f * b);
            });
            Animate(c, r, r.Head, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(0f, 0f, 3f * Mathf.Sin(k * TwoPi + 0.6f)); s = Vector3.one; });
            Animate(c, r, r.HandL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, 0.01f * Mathf.Sin(k * TwoPi), 0f); e = Vector3.zero; s = Vector3.one; });
            Animate(c, r, r.HandR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, 0.01f * Mathf.Sin(k * TwoPi + 0.4f), 0f); e = Vector3.zero; s = Vector3.one; });
            Still(c, r, L, r.FootL, r.FootR);
            return c;
        }

        private static AnimationClip Walk(Rig r, float length, float intensity)
        {
            var c = NewClip(true);
            float lean = 6f * intensity;
            Animate(c, r, r.Body, length, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            {
                float bob = Mathf.Abs(Mathf.Sin(k * TwoPi));
                p = new Vector3(0f, 0.04f * intensity * bob, 0f);
                e = new Vector3(lean, 0f, 4f * Mathf.Sin(k * TwoPi));
                s = Vector3.one;
            });
            Animate(c, r, r.Head, length, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(-lean * 0.5f, 0f, -3f * Mathf.Sin(k * TwoPi)); s = Vector3.one; });
            float swing = 28f * intensity;
            Animate(c, r, r.FootL, length, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            {
                float a = Mathf.Sin(k * TwoPi);
                p = new Vector3(0f, 0.05f * intensity * Mathf.Max(0f, a), 0f); e = new Vector3(-swing * a, 0f, 0f); s = Vector3.one;
            });
            Animate(c, r, r.FootR, length, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            {
                float a = Mathf.Sin(k * TwoPi + Mathf.PI);
                p = new Vector3(0f, 0.05f * intensity * Mathf.Max(0f, a), 0f); e = new Vector3(-swing * a, 0f, 0f); s = Vector3.one;
            });
            Animate(c, r, r.HandL, length, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(swing * 0.8f * Mathf.Sin(k * TwoPi), 0f, 0f); s = Vector3.one; });
            Animate(c, r, r.HandR, length, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(swing * 0.8f * Mathf.Sin(k * TwoPi + Mathf.PI), 0f, 0f); s = Vector3.one; });
            return c;
        }

        private static AnimationClip Jump(Rig r)
        {
            var c = NewClip(false);
            const float L = 0.3f;
            Animate(c, r, r.Body, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { float t = Mathf.SmoothStep(0, 1, k); p = Vector3.zero; e = new Vector3(-6f * t, 0f, 0f); s = new Vector3(1f - 0.08f * t, 1f + 0.12f * t, 1f - 0.08f * t); });
            Animate(c, r, r.HandL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(0f, 0f, -70f * Mathf.SmoothStep(0, 1, k)); s = Vector3.one; });
            Animate(c, r, r.HandR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(0f, 0f, 70f * Mathf.SmoothStep(0, 1, k)); s = Vector3.one; });
            Animate(c, r, r.FootL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, 0.06f * k, 0f); e = new Vector3(25f * k, 0f, 0f); s = Vector3.one; });
            Animate(c, r, r.FootR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, 0.03f * k, 0f); e = new Vector3(-15f * k, 0f, 0f); s = Vector3.one; });
            Still(c, r, L, r.Head);
            return c;
        }

        private static AnimationClip Fall(Rig r)
        {
            var c = NewClip(true);
            const float L = 0.5f;
            Animate(c, r, r.HandL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(0f, 0f, -80f - 12f * Mathf.Sin(k * TwoPi)); s = Vector3.one; });
            Animate(c, r, r.HandR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(0f, 0f, 80f + 12f * Mathf.Sin(k * TwoPi)); s = Vector3.one; });
            Animate(c, r, r.FootL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(15f * Mathf.Sin(k * TwoPi), 0f, 0f); s = Vector3.one; });
            Animate(c, r, r.FootR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(-15f * Mathf.Sin(k * TwoPi), 0f, 0f); s = Vector3.one; });
            Animate(c, r, r.Body, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(-4f, 0f, 0f); s = new Vector3(0.97f, 1.04f, 0.97f); });
            Still(c, r, L, r.Head);
            return c;
        }

        /// <summary>Seeker's grab: lunge forward with both hands, then recover.</summary>
        private static AnimationClip Capture(Rig r)
        {
            var c = NewClip(false);
            const float L = 0.45f;
            float Lunge(float k) => k < 0.35f ? Mathf.SmoothStep(0, 1, k / 0.35f) : Mathf.SmoothStep(1, 0, (k - 0.35f) / 0.65f);
            Animate(c, r, r.Body, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { float t = Lunge(k); p = new Vector3(0f, -0.03f * t, 0.12f * t); e = new Vector3(22f * t, 0f, 0f); s = Vector3.one; });
            Animate(c, r, r.HandL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { float t = Lunge(k); p = new Vector3(0.08f * t, 0.15f * t, 0.3f * t); e = new Vector3(-80f * t, 0f, 0f); s = Vector3.one; });
            Animate(c, r, r.HandR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { float t = Lunge(k); p = new Vector3(-0.08f * t, 0.15f * t, 0.3f * t); e = new Vector3(-80f * t, 0f, 0f); s = Vector3.one; });
            Still(c, r, L, r.Head, r.FootL, r.FootR);
            return c;
        }

        private static AnimationClip Victory(Rig r)
        {
            var c = NewClip(true);
            const float L = 0.7f;
            Animate(c, r, r.Body, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            {
                float hop = Mathf.Abs(Mathf.Sin(k * Mathf.PI));
                p = new Vector3(0f, 0.22f * hop, 0f); e = Vector3.zero;
                float squash = Mathf.Max(0f, 1f - hop * 4f);
                s = new Vector3(1f + 0.1f * squash, 1f - 0.12f * squash, 1f + 0.1f * squash);
            });
            Animate(c, r, r.HandL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, 0.25f, 0f); e = new Vector3(0f, 0f, -140f + 20f * Mathf.Sin(k * TwoPi * 2f)); s = Vector3.one; });
            Animate(c, r, r.HandR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, 0.25f, 0f); e = new Vector3(0f, 0f, 140f - 20f * Mathf.Sin(k * TwoPi * 2f)); s = Vector3.one; });
            Animate(c, r, r.Head, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(-10f, 0f, 6f * Mathf.Sin(k * TwoPi)); s = Vector3.one; });
            Still(c, r, L, r.FootL, r.FootR);
            return c;
        }

        private static AnimationClip Defeat(Rig r)
        {
            var c = NewClip(true);
            const float L = 2f;
            Animate(c, r, r.Body, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, -0.04f, 0f); e = new Vector3(12f, 0f, 0f); s = new Vector3(1.03f, 0.92f + 0.01f * Mathf.Sin(k * TwoPi), 1.03f); });
            Animate(c, r, r.Head, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = Vector3.zero; e = new Vector3(28f, 0f, 5f * Mathf.Sin(k * TwoPi)); s = Vector3.one; });
            Animate(c, r, r.HandL, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, -0.08f, 0f); e = new Vector3(8f, 0f, 8f); s = Vector3.one; });
            Animate(c, r, r.HandR, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            { p = new Vector3(0f, -0.08f, 0f); e = new Vector3(8f, 0f, -8f); s = Vector3.one; });
            Still(c, r, L, r.FootL, r.FootR);
            return c;
        }

        /// <summary>Squash-and-stretch pop when a hider turns back into a person.</summary>
        private static AnimationClip TransformPop(Rig r)
        {
            var c = NewClip(false);
            const float L = 0.35f;
            Animate(c, r, r.Body, L, (float k, out Vector3 p, out Vector3 e, out Vector3 s) =>
            {
                p = Vector3.zero; e = new Vector3(0f, 360f * Mathf.SmoothStep(0, 1, k), 0f);
                float sq = k < 0.4f ? Mathf.Lerp(0.55f, 1.18f, k / 0.4f) : Mathf.Lerp(1.18f, 1f, (k - 0.4f) / 0.6f);
                s = new Vector3(2f - sq, sq, 2f - sq);
            });
            Still(c, r, L, r.Head, r.HandL, r.HandR, r.FootL, r.FootR);
            return c;
        }
    }
}
