using Shift.Core;
using UnityEngine;

namespace Shift.Movement
{
    /// <summary>
    /// Drives the character's Animator from how the body actually moves (works for the local player,
    /// remote players and offline), plus one-shot actions (grab, transform) and end-of-match poses.
    /// Also tints the character per player.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAnimator : MonoBehaviour
    {
        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int GroundedId = Animator.StringToHash("Grounded");
        public static readonly int VerticalId = Animator.StringToHash("VerticalSpeed");
        public static readonly int CaptureId = Animator.StringToHash("Capture");
        public static readonly int TransformId = Animator.StringToHash("Transform");
        public static readonly int VictoryId = Animator.StringToHash("Victory");
        public static readonly int DefeatId = Animator.StringToHash("Defeat");

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Renderer[] tintRenderers = System.Array.Empty<Renderer>();

        private Animator _animator;
        private Transform _mover;
        private Vector3 _last;
        private float _speed, _vertical;
        private MaterialPropertyBlock _mpb;

        public float Speed => _speed;
        public bool Grounded { get; private set; } = true;

        public void Configure(Renderer[] tint) => tintRenderers = tint;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _mover = transform.parent != null ? transform.parent : transform;
            _last = _mover.position;
        }

        private void OnEnable()
        {
            if (_mover != null) _last = _mover.position;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || _animator == null || !_animator.isActiveAndEnabled) return;
            Vector3 p = _mover.position;
            Vector3 d = p - _last;
            _last = p;
            if (d.sqrMagnitude > 25f) d = Vector3.zero; // teleport

            float flat = new Vector2(d.x, d.z).magnitude / dt;
            _speed = Mathf.Lerp(_speed, flat, 1f - Mathf.Exp(-12f * dt));
            _vertical = Mathf.Lerp(_vertical, d.y / dt, 1f - Mathf.Exp(-15f * dt));
            Grounded = Physics.Raycast(p + Vector3.up * 0.2f, Vector3.down, 0.38f, ShiftLayers.GroundMask, QueryTriggerInteraction.Ignore);

            _animator.SetFloat(SpeedId, _speed);
            _animator.SetFloat(VerticalId, _vertical);
            _animator.SetBool(GroundedId, Grounded);
        }

        public void PlayCapture() { if (_animator != null) _animator.SetTrigger(CaptureId); }
        public void PlayTransform() { if (_animator != null && _animator.isActiveAndEnabled) _animator.SetTrigger(TransformId); }

        /// <summary>1 = victory pose, -1 = defeat pose, 0 = normal.</summary>
        public void SetOutcome(int outcome)
        {
            if (_animator == null) return;
            _animator.SetBool(VictoryId, outcome > 0);
            _animator.SetBool(DefeatId, outcome < 0);
        }

        public void SetColor(Color c)
        {
            _mpb ??= new MaterialPropertyBlock();
            foreach (var r in tintRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, c);
                r.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Eight distinct, friendly body colours; players get one by ID.</summary>
        public static readonly Color[] Palette =
        {
            new Color(0.2f, 0.75f, 0.78f), new Color(0.95f, 0.45f, 0.55f), new Color(0.55f, 0.45f, 0.95f), new Color(0.98f, 0.75f, 0.25f),
            new Color(0.35f, 0.8f, 0.4f), new Color(0.95f, 0.55f, 0.2f), new Color(0.3f, 0.55f, 0.95f), new Color(0.85f, 0.4f, 0.85f),
        };
    }
}
