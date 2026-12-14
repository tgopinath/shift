using System.Collections.Generic;
using Fusion;
using Shift.Disguise;
using Shift.Match;
using Shift.Movement;
using Shift.Players;
using Shift.SaveSystem;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Network side of a player. The host is the state authority and runs the same PlayerRoot
    /// systems as offline, from the client's input; the owning client predicts its own player.
    /// Motor, disguise and button state are networked so prediction can roll back and replay.
    /// </summary>
    [RequireComponent(typeof(PlayerRoot))]
    public sealed class NetworkPlayer : NetworkBehaviour
    {
        public static readonly List<NetworkPlayer> All = new List<NetworkPlayer>();
        public static event System.Action<NetworkPlayer> LocalSpawned;
        public static event System.Action ListChanged;

        // Lobby
        [Networked] public NetworkString<_16> DisplayName { get; set; }
        [Networked] public NetworkBool Ready { get; set; }
        [Networked] public Team Team { get; set; }
        [Networked] public byte TimesSeeker { get; set; }

        // Simulation state (rolled back during prediction)
        [Networked] private ushort PrevButtons { get; set; }
        [Networked] private Vector3 HorizontalVelocity { get; set; }
        [Networked] private float VerticalVelocity { get; set; }
        [Networked] private float TimeSinceGrounded { get; set; }
        [Networked] public byte DisguiseId { get; private set; }
        [Networked] private int DisguiseReadyTick { get; set; }

        private PlayerRoot _root;
        private PlayerMotor _motor;
        private DisguiseController _disguise;
        private Interactor _interactor;
        private int _renderedDisguise = -1;

        public PlayerRoot Root => _root;
        public int PlayerId => Object != null ? Object.InputAuthority.PlayerId : -1;
        public bool IsLocal => Object != null && Object.HasInputAuthority;

        private void Awake()
        {
            _root = GetComponent<PlayerRoot>();
            _motor = GetComponent<PlayerMotor>();
            _disguise = GetComponent<DisguiseController>();
            _interactor = GetComponent<Interactor>();
        }

        public override void Spawned()
        {
            _root.StepInUpdate = false;
            _root.InputEnabled = false;
            _root.SetClock(new RunnerClock(Runner));
            _disguise.PresentationDriven = true;
            // Doors and shrines are not networked until Phase 4/5, so interaction stays offline-only.
            if (_interactor != null) _interactor.enabled = false;
            name = $"NetworkPlayer_{Object.InputAuthority.PlayerId}";

            All.Add(this);
            All.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            ListChanged?.Invoke();

            if (Object.HasInputAuthority)
            {
                RPC_SetName(LocalProfile.DisplayName);
                LocalSpawned?.Invoke(this);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            All.Remove(this);
            ListChanged?.Invoke();
        }

        public override void FixedUpdateNetwork()
        {
            if (!GetInput(out NetInput input)) return;

            // Load the networked state into the plain C# systems…
            _motor.SetState(new PlayerMotor.State
            {
                HorizontalVelocity = HorizontalVelocity,
                VerticalVelocity = VerticalVelocity,
                TimeSinceGrounded = TimeSinceGrounded,
            });
            _disguise.SetState(DisguiseId, DisguiseReadyTick);
            _disguise.FeedbackEnabled = Runner.IsForward && Object.HasInputAuthority;

            // …run exactly what the offline game runs…
            var edges = ButtonEdges.From((PlayerButtons)PrevButtons, (PlayerButtons)input.Buttons);
            _root.StepWithInput(input.ToPlayerInput(), edges, Runner.DeltaTime);

            // …and store the result back.
            var s = _motor.GetState();
            HorizontalVelocity = s.HorizontalVelocity;
            VerticalVelocity = s.VerticalVelocity;
            TimeSinceGrounded = s.TimeSinceGrounded;
            DisguiseId = _disguise.CurrentId;
            DisguiseReadyTick = _disguise.CooldownReadyTick;
            PrevButtons = input.Buttons;
        }

        public override void Render()
        {
            if (_renderedDisguise == DisguiseId) return;
            bool firstFrame = _renderedDisguise < 0;
            // Proxies don't simulate, so their body shape follows the rendered state too.
            if (!Object.HasStateAuthority && !Object.HasInputAuthority) _disguise.SetState(DisguiseId, DisguiseReadyTick);
            _disguise.ApplyPresentation(DisguiseId, playEffect: !firstFrame, localPlayer: Object.HasInputAuthority);
            _renderedDisguise = DisguiseId;
        }

        /// <summary>Host only: moves the player without simulation (spawn, lobby reset).</summary>
        public void HostTeleport(Vector3 position, Quaternion rotation)
        {
            var ncc = GetComponent<NetworkCharacterController>();
            if (ncc != null) ncc.Teleport(position, rotation);
            else _motor.Teleport(position, rotation);
            HorizontalVelocity = Vector3.zero;
            VerticalVelocity = 0f;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetName(string displayName)
        {
            DisplayName = LocalProfile.Sanitize(displayName);
            ListChanged?.Invoke();
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetReady(NetworkBool ready)
        {
            var session = SessionState.Instance;
            if (session != null && session.Phase != LobbyPhase.Lobby) return; // can't un-ready mid-assignment
            Ready = ready;
        }
    }
}
