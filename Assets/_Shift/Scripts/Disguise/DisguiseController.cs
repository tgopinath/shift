using System;
using System.Collections;
using System.Collections.Generic;
using Shift.Audio;
using Shift.Core;
using Shift.Movement;
using Shift.Players;
using Shift.SaveSystem;
using UnityEngine;

namespace Shift.Disguise
{
    /// <summary>
    /// Turns the player into a prop and back. Handles cooldown, space validation, body shape,
    /// facing and rotation, and the swap effect. State is just (CurrentId, facing yaw, cooldown
    /// ready tick), so Phase 3 can mirror it in networked properties set by the host.
    /// </summary>
    [RequireComponent(typeof(PlayerMotor))]
    public sealed class DisguiseController : MonoBehaviour, IPlayerSimulation
    {
        [SerializeField] private DisguiseCatalog catalog;
        [SerializeField] private GameObject humanVisual;
        [SerializeField] private Transform disguiseRoot;
        [SerializeField] private bool requireNavMesh = true;
        [SerializeField] private float aimRange = 14f;
        [SerializeField] private Material puffMaterial;

        private readonly Dictionary<byte, GameObject> _visuals = new Dictionary<byte, GameObject>();
        private PlayerMotor _motor;
        private PlayerRoot _player;
        private TickCooldown _cooldown;
        private ParticleSystem _puff;
        private Coroutine _pop;
        private Color? _tint;

        public int Order => 200;
        public DisguiseCatalog Catalog => catalog;
        public byte CurrentId { get; private set; }
        public bool IsDisguised => CurrentId != 0;
        public DisguiseDefinition Current => catalog != null ? catalog.Get(CurrentId) : null;
        /// <summary>Tick of the last successful change, for the "recent transformation" detection cue.</summary>
        public int LastChangeTick { get; private set; } = int.MinValue / 2;

        /// <summary>
        /// Online: visuals and effects are driven from rendered network state (ApplyPresentation),
        /// not from the simulation, so resimulated ticks don't replay puffs and sounds.
        /// </summary>
        public bool PresentationDriven { get; set; }
        /// <summary>Off during network resimulation so failures aren't announced twice.</summary>
        public bool FeedbackEnabled { get; set; } = true;
        public int CooldownReadyTick => _cooldown.ReadyTick;
        /// <summary>Particle material shared with other runtime effects (taunt sparks).</summary>
        public Material PuffMaterial => puffMaterial;
        /// <summary>Paint-to-blend colour on the worn prop, or null.</summary>
        public Color? Tint => _tint;
        public bool IsPainted => _tint.HasValue;

        public event Action<byte> Changed;
        public event Action<PlacementResult> Failed;

        public int CooldownTicks => _player != null ? Ticks.FromSeconds(catalog.transformCooldownSeconds, _player.Clock.TickRate) : 0;
        public float CooldownProgress01 => _player != null ? _cooldown.Progress01(_player.Clock.Tick, CooldownTicks) : 1f;
        public bool IsCoolingDown => _player != null && !_cooldown.IsReady(_player.Clock.Tick);

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _player = GetComponent<PlayerRoot>();
            if (disguiseRoot == null)
            {
                disguiseRoot = new GameObject("DisguiseVisual").transform;
                disguiseRoot.SetParent(transform, false);
            }
        }

        public void Configure(DisguiseCatalog c, GameObject human, bool navMeshRequired, Material puff = null)
        {
            if (puff != null) puffMaterial = puff;
            catalog = c;
            humanVisual = human;
            requireNavMesh = navMeshRequired;
        }

        public void Simulate(PlayerRoot player, in PlayerInputData input, in ButtonEdges edges, float dt)
        {
            _player = player;
            if (edges.WasPressed(PlayerButtons.Disguise))
            {
                if (input.RequestedDisguise == 0) TryRevert();
                else TryDisguise(input.RequestedDisguise);
            }

            if (IsDisguised)
            {
                float step = catalog.rotateStepDegrees;
                if (edges.WasPressed(PlayerButtons.RotateLeft)) TryRotate(-step);
                if (edges.WasPressed(PlayerButtons.RotateRight)) TryRotate(step);
            }
        }

        public PlacementResult TryDisguise(byte id)
        {
            var def = catalog != null ? catalog.Get(id) : null;
            var result = CanDisguise(def);
            if (result != PlacementResult.Ok) return Fail(result);

            CurrentId = id;
            ApplyBody(def);
            if (!PresentationDriven) ShowVisual(def);
            Committed();
            return PlacementResult.Ok;
        }

        public PlacementResult CanDisguise(DisguiseDefinition def)
        {
            if (def == null) return PlacementResult.UnknownDisguise;
            if (def.id == CurrentId) return PlacementResult.AlreadyThat;
            if (!_cooldown.IsReady(Tick)) return PlacementResult.OnCooldown;
            if (!_motor.IsGrounded && !_motor.Controller.isGrounded) return PlacementResult.Airborne;
            return DisguisePlacement.CheckBox(transform.position, transform.rotation, def.size, requireNavMesh);
        }

        public PlacementResult TryRevert()
        {
            if (!IsDisguised) return PlacementResult.AlreadyThat;
            if (!_cooldown.IsReady(Tick)) return Fail(PlacementResult.OnCooldown);
            var s = _motor.Settings;
            var result = DisguisePlacement.CheckCapsule(transform.position, s.bodyRadius, s.bodyHeight, false);
            if (result != PlacementResult.Ok) return Fail(result);

            CurrentId = 0;
            ApplyBody(null);
            if (!PresentationDriven) ShowVisual(null);
            Committed();
            return PlacementResult.Ok;
        }

        public bool TryRotate(float degrees)
        {
            var def = Current;
            if (def == null) return false;
            var rot = Quaternion.Euler(0f, transform.eulerAngles.y + degrees, 0f);
            if (DisguisePlacement.CheckBox(transform.position, rot, def.size, false) != PlacementResult.Ok)
            {
                Fail(PlacementResult.Blocked);
                return false;
            }
            transform.rotation = rot;
            if (FeedbackEnabled) ProceduralSfx.PlayAt(ProceduralSfx.Click, transform.position, 0.5f);
            return true;
        }

        /// <summary>The disguise ID of the prop the camera is aimed at, or 0.</summary>
        public byte GetAimedPropId()
        {
            if (_player == null || _player.Look == null) return 0;
            var ray = _player.Look.AimRay;
            if (Physics.Raycast(ray, out var hit, aimRange, ShiftLayers.NotPlayerMask, QueryTriggerInteraction.Ignore))
            {
                var prop = hit.collider.GetComponentInParent<DisguiseProp>();
                if (prop != null && catalog.Get(prop.DisguiseId) != null) return prop.DisguiseId;
            }
            return 0;
        }

        private int Tick => _player != null ? _player.Clock.Tick : 0;

        private void Committed()
        {
            _cooldown.ReadyTick = Tick + CooldownTicks;
            LastChangeTick = Tick;
            if (!PresentationDriven)
            {
                SetTint(null); // a new disguise starts unpainted
                PlayEffect();
                ControlSettings.Buzz();
            }
            Changed?.Invoke(CurrentId);
        }

        private PlacementResult Fail(PlacementResult r)
        {
            if (FeedbackEnabled)
            {
                ProceduralSfx.PlayAt(ProceduralSfx.Error, transform.position, 0.35f);
                _player?.Say(DisguisePlacement.Message(r));
            }
            Failed?.Invoke(r);
            return r;
        }

        /// <summary>Body shape, speed and facing rule for a disguise (null = human). No checks, no effects.</summary>
        private void ApplyBody(DisguiseDefinition def)
        {
            if (def == null)
            {
                _motor.ResetBodyShape();
                _motor.SpeedMultiplier = 1f;
                _motor.CanJump = true;
                _motor.FaceMoveDirection = true;
                return;
            }
            MovementMath.CapsuleForBox(def.size, out float r, out float h);
            _motor.SetBodyShape(r, h);
            _motor.SpeedMultiplier = def.moveSpeedMultiplier;
            _motor.CanJump = def.canJump;
            _motor.FaceMoveDirection = false;
        }

        /// <summary>
        /// Loads authoritative state (from the network) before a simulation step. Changes the body
        /// immediately when the ID differs; visuals follow in <see cref="ApplyPresentation"/>.
        /// </summary>
        public void SetState(byte id, int cooldownReadyTick)
        {
            _cooldown.ReadyTick = cooldownReadyTick;
            if (id == CurrentId) return;
            CurrentId = id;
            ApplyBody(catalog != null ? catalog.Get(id) : null);
        }

        /// <summary>Shows the disguise for a rendered state; plays the swap effect when asked (a real change, not the first frame).</summary>
        public void ApplyPresentation(byte id, bool playEffect, bool localPlayer)
        {
            var def = catalog != null ? catalog.Get(id) : null;
            ShowVisual(def);
            if (!playEffect) return;
            PlayEffect();
            if (localPlayer) ControlSettings.Buzz();
        }

        private void ShowVisual(DisguiseDefinition def)
        {
            var steps = GetComponent<FootstepAudio>();
            if (steps != null) steps.Disguised = def != null;
            bool wasHidden = humanVisual != null && !humanVisual.activeSelf;
            if (humanVisual != null) humanVisual.SetActive(def == null);
            if (def == null && wasHidden && humanVisual != null)
                humanVisual.GetComponent<CharacterAnimator>()?.PlayTransform();
            foreach (var kv in _visuals) kv.Value.SetActive(def != null && kv.Key == def.id);
            if (def == null) return;

            if (!_visuals.TryGetValue(def.id, out var vis) || vis == null)
            {
                vis = Instantiate(def.prefab, disguiseRoot, false);
                vis.name = "Worn_" + def.displayName;
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.identity;
                StripForWearing(vis);
                _visuals[def.id] = vis;
            }
            vis.SetActive(true);
            DisguisePaint.ApplyTint(vis, _tint, PaintStrength);
            if (_pop != null) StopCoroutine(_pop);
            _pop = StartCoroutine(Pop(vis.transform));
        }

        /// <summary>Paints the worn prop (null removes the paint). Kept across visual swaps until changed.</summary>
        public void SetTint(Color? tint)
        {
            _tint = tint;
            if (CurrentId != 0 && _visuals.TryGetValue(CurrentId, out var vis) && vis != null)
                DisguisePaint.ApplyTint(vis, _tint, PaintStrength);
        }

        /// <summary>How strongly paint replaces the prop's colours (Match.PaintRules.Strength).</summary>
        public const float PaintStrength = 0.8f;

        /// <summary>Worn visuals must not collide with the wearer or be copyable themselves.</summary>
        private static void StripForWearing(GameObject vis)
        {
            foreach (var c in vis.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var p in vis.GetComponentsInChildren<DisguiseProp>(true)) Destroy(p);
            foreach (var t in vis.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ShiftLayers.Player;
        }

        private static IEnumerator Pop(Transform t)
        {
            const float dur = 0.28f;
            for (float e = 0f; e < dur; e += Time.deltaTime)
            {
                float x = e / dur;
                float s = x < 0.6f ? Mathf.Lerp(0.15f, 1.12f, x / 0.6f) : Mathf.Lerp(1.12f, 1f, (x - 0.6f) / 0.4f);
                t.localScale = Vector3.one * s;
                yield return null;
            }
            t.localScale = Vector3.one;
        }

        private void PlayEffect()
        {
            ProceduralSfx.PlayAt(ProceduralSfx.Poof, transform.position, 0.8f);
            if (_puff == null) _puff = CreatePuff(transform, puffMaterial);
            _puff.transform.position = transform.position + Vector3.up * 0.5f;
            _puff.Emit(28);
        }

        private static ParticleSystem CreatePuff(Transform owner, Material material)
        {
            var go = new GameObject("TransformPuff");
            go.transform.SetParent(owner, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.55f, 0.9f), new Color(0.75f, 0.6f, 1f, 0.8f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.15f;
            main.maxParticles = 64;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.4f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            return ps;
        }
    }
}
