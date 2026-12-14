using System;
using Shift.Audio;
using Shift.Players;
using UnityEngine;

namespace Shift.Maps
{
    /// <summary>
    /// Hold Interact for a few seconds to activate. Prototype of the hider objective (decision D3
    /// is still open), used here as a lantern shrine that lights up. Once active it stays active.
    /// </summary>
    public sealed class HoldStation : MonoBehaviour, IInteractable
    {
        [SerializeField] private string displayName = "Lantern shrine";
        [SerializeField] private float holdSeconds = 3f;
        [SerializeField] private Renderer glowRenderer;
        [SerializeField] private Color litColor = new Color(1f, 0.7f, 0.2f);
        [SerializeField] private Light glowLight;

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock _mpb;

        public bool IsActive { get; private set; }
        public int Index { get; set; } = -1;
        public string Prompt => IsActive ? displayName + " (lit)" : "Hold to light " + displayName.ToLowerInvariant();
        public InteractionKind Kind => InteractionKind.Hold;
        public float HoldSeconds => holdSeconds;

        public event Action<HoldStation> Activated;

        public void Configure(string name, float seconds, Renderer glow, Light light)
        {
            displayName = name;
            holdSeconds = seconds;
            glowRenderer = glow;
            glowLight = light;
            ApplyVisual();
        }

        private void Awake() => ApplyVisual();

        public bool CanInteract(PlayerRoot player, out string reason)
        {
            reason = IsActive ? "Already lit" : null;
            return !IsActive;
        }

        public void Interact(PlayerRoot player)
        {
            if (IsActive) return;
            if (MapNet.Authority != null && Index >= 0) { MapNet.Authority.RequestShrine(Index, player); return; }
            SetActive(true);
        }

        /// <summary>Applies the lit state (offline directly, online from the networked mask).</summary>
        public void SetActive(bool active)
        {
            if (active == IsActive) return;
            IsActive = active;
            ApplyVisual();
            if (!active) return;
            ProceduralSfx.PlayAt(ProceduralSfx.Chime, transform.position, 0.9f);
            Activated?.Invoke(this);
        }

        private void ApplyVisual()
        {
            if (glowLight != null) glowLight.enabled = IsActive;
            if (glowRenderer == null) return;
            _mpb ??= new MaterialPropertyBlock();
            glowRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(EmissionColor, IsActive ? litColor * 3f : Color.black);
            glowRenderer.SetPropertyBlock(_mpb);
        }
    }
}
