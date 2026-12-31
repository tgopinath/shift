using System.Collections.Generic;
using Fusion;
using Shift.Abilities;
using Shift.Core;
using Shift.Detection;
using Shift.Maps;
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
    /// Role rules (seekers frozen while hiders hide, only hiders disguise, only seekers capture),
    /// capture, abilities and escape are decided on the host only.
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

        // Match
        [Networked] public NetworkBool Captured { get; set; }
        [Networked] public NetworkBool Escaped { get; set; }
        [Networked] public byte Captures { get; set; }
        [Networked] public int AbilityReadyTick { get; set; }
        [Networked] public int CaptureReadyTick { get; set; }
        [Networked] public AbilityKind HiderLoadout { get; set; }
        [Networked] public AbilityKind SeekerLoadout { get; set; }
        [Networked] public int FrozenUntilTick { get; set; }
        [Networked] public int BoostUntilTick { get; set; }
        [Networked] public byte ColorId { get; set; }
        [Networked] public byte HatId { get; set; }
        [Networked] public int TauntReadyTick { get; set; }
        [Networked] public int PaintReadyTick { get; set; }
        /// <summary>Paint-to-blend colour on the worn prop (PaintRules.Pack), 0 = none.</summary>
        [Networked] public int PaintRgb { get; set; }
        /// <summary>The map this player votes to play next (MapCatalog ID, 0 = no vote). Protocol "maps1".</summary>
        [Networked] public byte MapVote { get; set; }
        // Protocol "shelter1": trail and emote cosmetics, shelters and shoves.
        [Networked] public byte TrailId { get; set; }
        [Networked] public byte EmoteId { get; set; }
        [Networked] public int ShelterReadyTick { get; set; }
        [Networked] public byte SheltersUsed { get; set; }
        /// <summary>The standing shelter: changes number each build (0 = never built), props packed by <see cref="ShelterRules.PackProps"/>.</summary>
        [Networked] public byte ShelterSerial { get; set; }
        [Networked] public int ShelterProps { get; set; }
        [Networked] public Vector3 ShelterCenter { get; set; }
        [Networked] public float ShelterYaw { get; set; }
        [Networked] public int ShelterExpireTick { get; set; }
        [Networked] public NetworkBool ShelterKnocked { get; set; }
        [Networked] public int ShoveReadyTick { get; set; }
        [Networked] public int ShoveImmuneUntilTick { get; set; }

        /// <summary>Host-only tally of shrines this player lit this match (reward input, not replicated).</summary>
        public int ObjectivesThisMatch { get; set; }
        /// <summary>Host-only tally of taunts this match (reward input, not replicated).</summary>
        public int TauntsThisMatch { get; set; }
        /// <summary>Host-only tally of shoves this seeker landed this match (play unlocks).</summary>
        public int ShovesThisMatch { get; set; }
        private Shelter _shelter;
        private int _renderedShelter;
        private static readonly int[] PickedProps = new int[ShelterRules.MaxProps];
        private static readonly List<DisguiseProp> ShelterPieces = new List<DisguiseProp>();
        private float _lastChatTime = -100f; // host-only rate limit
        private int _renderedPaint = -1;

        // Simulation state (rolled back during prediction)
        [Networked] private ushort PrevButtons { get; set; }
        [Networked] private Vector3 HorizontalVelocity { get; set; }
        [Networked] private float VerticalVelocity { get; set; }
        [Networked] private float TimeSinceGrounded { get; set; }
        /// <summary>Knock-back from a shove (decays in the motor; rolled back with the rest).</summary>
        [Networked] private Vector3 PushVelocity { get; set; }
        [Networked] public byte DisguiseId { get; private set; }
        [Networked] private int DisguiseReadyTick { get; set; }

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly List<ScanCandidate> Candidates = new List<ScanCandidate>();
        private static readonly Vector3[] Pings = new Vector3[EchoScan.MaxPings];

        private PlayerRoot _root;
        private PlayerMotor _motor;
        private DisguiseController _disguise;
        private Interactor _interactor;
        private CharacterController _cc;
        private GameObject _humanVisual, _disguiseVisual;
        private int _renderedDisguise = -1;
        private bool _renderedOut;
        private CharacterAnimator _character;
        private int _renderedOutcome;
        private Shift.Economy.CosmeticApplier _cosmetics;
        private int _renderedLook = -1;

        public PlayerRoot Root => _root;
        /// <summary>Camera yaw from the latest simulated input (host: aims the Decoy).</summary>
        public float LastInputYaw { get; private set; }
        public int PlayerId => Object != null ? Object.InputAuthority.PlayerId : -1;
        public bool IsLocal => Object != null && Object.HasInputAuthority;
        public bool IsOut => Captured || Escaped;
        public bool IsActiveHider => Team == Team.Hider && !IsOut;
        public bool IsMovingNow => _motor != null && _motor.IsMoving;
        public bool IsFrozen => Runner != null && (int)Runner.Tick < FrozenUntilTick;
        public AbilityKind Loadout(Team team) => team == Team.Seeker ? SeekerLoadout : HiderLoadout;

        private void Awake()
        {
            _root = GetComponent<PlayerRoot>();
            _motor = GetComponent<PlayerMotor>();
            _disguise = GetComponent<DisguiseController>();
            _interactor = GetComponent<Interactor>();
            _cc = GetComponent<CharacterController>();
            var h = transform.Find("HumanVisual");
            var d = transform.Find("DisguiseVisual");
            _humanVisual = h != null ? h.gameObject : null;
            _character = h != null ? h.GetComponent<CharacterAnimator>() : null;
            _disguiseVisual = d != null ? d.gameObject : null;
        }

        public override void Spawned()
        {
            _root.StepInUpdate = false;
            _root.InputEnabled = false;
            _root.SetClock(new RunnerClock(Runner));
            _disguise.PresentationDriven = true;
            // Interactions run in the simulation; doors and shrines change only when the host
            // accepts the request (MapNet.Authority = SessionState), so predicting clients can't desync them.
            // A generic name: object names must not hint at who is who.
            name = "NetworkPlayer";

            _cosmetics = GetComponent<Shift.Economy.CosmeticApplier>() ?? gameObject.AddComponent<Shift.Economy.CosmeticApplier>();

            All.Add(this);
            All.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            ListChanged?.Invoke();

            if (Object.HasInputAuthority)
            {
                RPC_SetName(LocalProfile.DisplayName);
                if (Services.TryGet<Shift.Economy.IProgressionService>(out var prog))
                    RPC_SetCosmetics(prog.Profile.EquippedColor, prog.Profile.EquippedHat, prog.Profile.EquippedTrail, prog.Profile.EquippedEmote);
                LocalSpawned?.Invoke(this);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_shelter != null) { _shelter.Collapse(false); _shelter = null; }
            All.Remove(this);
            ListChanged?.Invoke();
        }

        // ---------------- simulation ----------------

        public override void FixedUpdateNetwork()
        {
            if (!GetInput(out NetInput input)) return;

            var session = SessionState.Instance;
            MatchPhase phase = session != null ? session.Match : MatchPhase.NotStarted;
            bool inMatch = session != null && session.InMatch;

            if (IsOut)
            {
                PrevButtons = input.Buttons;
                return;
            }

            var pi = ApplyRoleRules(input.ToPlayerInput(), phase, inMatch);
            if (inMatch && IsFrozen)
            {
                pi.Move = Vector2.zero;
                pi.Buttons &= ~(PlayerButtons.Jump | PlayerButtons.Disguise | PlayerButtons.Ability | PlayerButtons.Interact);
            }
            _motor.BonusMultiplier = inMatch && (int)Runner.Tick < BoostUntilTick ? 1.6f : 1f;

            _motor.SetState(new PlayerMotor.State
            {
                HorizontalVelocity = HorizontalVelocity,
                VerticalVelocity = VerticalVelocity,
                TimeSinceGrounded = TimeSinceGrounded,
                Push = PushVelocity,
            });
            _disguise.SetState(DisguiseId, DisguiseReadyTick);
            _disguise.FeedbackEnabled = Runner.IsForward && Object.HasInputAuthority;

            byte disguiseBefore = DisguiseId;
            var edges = ButtonEdges.From((PlayerButtons)PrevButtons, pi.Buttons);
            _root.StepWithInput(pi, edges, Runner.DeltaTime);

            var s = _motor.GetState();
            HorizontalVelocity = s.HorizontalVelocity;
            VerticalVelocity = s.VerticalVelocity;
            TimeSinceGrounded = s.TimeSinceGrounded;
            PushVelocity = s.Push;
            DisguiseId = _disguise.CurrentId;
            DisguiseReadyTick = _disguise.CooldownReadyTick;
            PrevButtons = (ushort)pi.Buttons;

            LastInputYaw = pi.Yaw;
            // Paint belongs to one disguise: changing or dropping the disguise washes it off.
            if (Object.HasStateAuthority && PaintRgb != 0 && (DisguiseId == 0 || DisguiseId != disguiseBefore)) PaintRgb = 0;
            if (Object.HasStateAuthority && Runner.IsForward && inMatch)
                HostMatchActions(session, phase, pi, edges, disguiseBefore != DisguiseId);
        }

        /// <summary>Input allowed for this player's role in this phase. The host decides; clients predict the same.</summary>
        public PlayerInputData ApplyRoleRules(PlayerInputData pi, MatchPhase phase, bool inMatch)
        {
            if (!inMatch) return Strip(pi, PlayerButtons.Capture | PlayerButtons.Ability);
            if (Team == Team.Seeker)
            {
                if (phase == MatchPhase.Hiding)
                {
                    pi.Move = Vector2.zero;
                    pi.Buttons = PlayerButtons.None;
                    pi.RequestedDisguise = 0;
                    return pi;
                }
                pi = Strip(pi, PlayerButtons.Disguise | PlayerButtons.RotateLeft | PlayerButtons.RotateRight);
                pi.RequestedDisguise = 0;
                return pi;
            }
            return Strip(pi, PlayerButtons.Capture);
        }

        private static PlayerInputData Strip(PlayerInputData pi, PlayerButtons b)
        {
            pi.Buttons &= ~b;
            return pi;
        }

        // ---------------- host-only match actions ----------------

        private void HostMatchActions(SessionState session, MatchPhase phase, in PlayerInputData pi, in ButtonEdges edges, bool transformed)
        {
            var set = AbilitySetOrDefault();
            int tick = Runner.Tick;

            if (Team == Team.Hider)
            {
                var cue = SuspicionTracker.Evaluate(_motor.IsRunning, _motor.JumpedThisStep, _motor.IsMoving, _disguise.IsDisguised, transformed,
                    _interactor != null && _interactor.UsedThisStep);
                var director = MapEventDirector.Instance;
                if (director != null && director.InRestrictedZone(transform.position)) cue |= SuspicionCue.RestrictedZone;
                session.Suspicion.Report(PlayerId, cue, tick);

                if (phase == MatchPhase.Escape && session.Gate != null && session.Gate.Contains(transform.position))
                {
                    Escaped = true;
                    Debug.Log($"[SHIFT] {DisplayName} escaped");
                }
            }

            if (Team == Team.Seeker && edges.WasPressed(PlayerButtons.Capture) && tick >= CaptureReadyTick)
                HostTryCapture(pi, set, tick);

            if (edges.WasPressed(PlayerButtons.Ability) && tick >= AbilityReadyTick)
            {
                var ability = set != null ? set.For(Team, Loadout(Team)) : null;
                if (ability != null) HostUseAbility(session, ability, set, tick);
            }
        }

        private void HostTryCapture(in PlayerInputData pi, AbilitySet set, int tick)
        {
            float range = set != null ? set.captureRange : 3f;
            float radius = set != null ? set.captureRadius : 0.35f;
            // Aim along the seeker's crosshair, but start the cast just behind their head so a wall
            // behind the player (where a third-person camera would clip) can't block the grab.
            var ray = AimMath.CameraRay(transform.position, pi.Yaw, pi.Pitch);
            Vector3 head = transform.position + Vector3.up * 1.5f;
            float t0 = Mathf.Max(0f, Vector3.Dot(head - ray.origin, ray.direction) - 0.6f);
            ray.origin = ray.GetPoint(t0);
            float maxDist = range + 2.5f;
            int mask = (1 << ShiftLayers.Player) | ShiftLayers.SolidMask;
            int n = Physics.SphereCastNonAlloc(ray, radius, Hits, maxDist, mask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(Hits, 0, n, HitDistance.Instance);

            NetworkPlayer target = null;
            DecoyProp decoyHit = null;
            Vector3 point = default;
            for (int i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.collider == null || h.collider.gameObject == gameObject) continue; // own body
                if (h.distance <= 0f && h.point == Vector3.zero) continue;              // started inside
                var decoy = h.collider.GetComponentInParent<DecoyProp>();
                if (decoy != null)
                {
                    if (CaptureRules.InReach(transform.position, h.point, range)) { decoyHit = decoy; }
                    break;
                }
                var p = h.collider.GetComponentInParent<NetworkPlayer>();
                if (p == null) break;            // world geometry first: blocked
                if (p.IsOut) continue;           // not physically present
                target = p;
                point = h.point;
                break;
            }

            Vector3 eye = transform.position + Vector3.up * 1.5f;
            bool hit = target != null && target.IsActiveHider
                       && CaptureRules.InReach(transform.position, point, range)
                       && !SmokeCloud.Blocks(eye, point);

            if (decoyHit != null)
            {
                decoyHit.HostPop();
                SendNotice("It was a decoy!", decoyHit.transform.position);
            }
            float cd = hit ? (set != null ? set.captureHitCooldownSeconds : 0.5f) : (set != null ? set.captureMissCooldownSeconds : 1.5f);
            CaptureReadyTick = tick + Ticks.FromSeconds(cd, Runner.TickRate);
            if (!hit)
            {
                if (decoyHit != null) return;
                if (Object.HasInputAuthority) ShowCaptureMissed();
                else RPC_CaptureMissed();
                return;
            }

            target.Captured = true;
            if (Captures < byte.MaxValue) Captures++;
            RPC_Captured(target.Object.InputAuthority.PlayerId, target.transform.position);
            Debug.Log($"[SHIFT] {DisplayName} captured {target.DisplayName}");
        }

        private void HostUseAbility(SessionState session, AbilityDefinition ability, AbilitySet set, int tick)
        {
            AbilityReadyTick = tick + Ticks.FromSeconds(ability.cooldownSeconds, Runner.TickRate);
            switch (ability.kind)
            {
                case AbilityKind.EchoScanner:
                {
                    int memory = Ticks.FromSeconds(set != null ? set.suspicionMemorySeconds : 4f, Runner.TickRate);
                    Candidates.Clear();
                    foreach (var p in All)
                    {
                        if (p == null || p.Team != Team.Hider) continue;
                        Candidates.Add(new ScanCandidate
                        {
                            PlayerId = p.PlayerId,
                            Position = p.transform.position,
                            Active = !p.IsOut,
                            Suspicious = session.Suspicion.IsSuspicious(p.PlayerId, tick, memory),
                        });
                    }
                    foreach (var d in DecoyProp.Active)
                        if (d != null) Candidates.Add(new ScanCandidate { PlayerId = -1, Position = d.transform.position, Active = true, Suspicious = d.IsMoving });
                    int count = EchoScan.Select(transform.position, ability.radius, Candidates, ability.fuzz, (uint)(tick * 7919 + PlayerId), Pings);
                    RPC_ScanPulse(transform.position, ability.radius);
                    // The host's own player is its own input authority: deliver directly, not via RPC.
                    if (Object.HasInputAuthority) ShowScanPings(count, Pings, ability.durationSeconds);
                    else RPC_ScanPings(count, Pings[0], Pings[1], Pings[2], Pings[3], Pings[4], Pings[5], ability.durationSeconds);
                    Debug.Log($"[SHIFT] {DisplayName} scanned: {count} ping(s)");
                    break;
                }
                case AbilityKind.SpeedBoost:
                    BoostUntilTick = tick + Ticks.FromSeconds(ability.durationSeconds, Runner.TickRate);
                    session.Suspicion.Report(PlayerId, SuspicionCue.Running, tick);
                    break;
                case AbilityKind.Decoy:
                {
                    var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
                    if (content == null || content.decoyPrefab == null) break;
                    float yaw = transform.eulerAngles.y;
                    Vector3 dir = Quaternion.Euler(0f, LastInputYaw, 0f) * Vector3.forward;
                    Vector3 start = transform.position + dir * 0.9f;
                    byte disguise = DisguiseId;
                    int expire = tick + Ticks.FromSeconds(ability.durationSeconds, Runner.TickRate);
                    Runner.Spawn(content.decoyPrefab, start, Quaternion.identity, null, (runner, obj) =>
                    {
                        var dp = obj.GetComponent<DecoyProp>();
                        dp.DisguiseId = disguise;
                        dp.Start = start;
                        dp.Direction = dir;
                        dp.Yaw = yaw;
                        dp.StartTick = tick;
                        dp.ExpireTick = expire;
                    });
                    break;
                }
                case AbilityKind.FreezeTrap:
                case AbilityKind.MotionDetector:
                {
                    var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
                    if (content == null || content.devicePrefab == null) break;
                    Vector3 at = transform.position;
                    var kind = ability.kind;
                    var owner = Object.InputAuthority;
                    float radius = ability.radius, effect = ability.durationSeconds;
                    int armed = tick + Ticks.FromSeconds(1f, Runner.TickRate);
                    int expire = tick + Ticks.FromSeconds(kind == AbilityKind.FreezeTrap ? 40f : 45f, Runner.TickRate);
                    Runner.Spawn(content.devicePrefab, at, Quaternion.identity, null, (runner, obj) =>
                    {
                        var dev = obj.GetComponent<PlacedDevice>();
                        dev.Kind = kind;
                        dev.Owner = owner;
                        dev.Position = at;
                        dev.Radius = radius;
                        dev.EffectSeconds = effect;
                        dev.ArmedTick = armed;
                        dev.ExpireTick = expire;
                    });
                    break;
                }
                case AbilityKind.SmokeBomb:
                {
                    var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
                    if (content == null || content.smokePrefab == null) break;
                    Vector3 at = transform.position;
                    float radius = ability.radius;
                    int expire = tick + Ticks.FromSeconds(ability.durationSeconds, Runner.TickRate);
                    Runner.Spawn(content.smokePrefab, at, Quaternion.identity, null, (runner, obj) =>
                    {
                        var cloud = obj.GetComponent<SmokeCloud>();
                        cloud.Center = at;
                        cloud.Radius = radius;
                        cloud.ExpireTick = expire;
                    });
                    break;
                }
            }
        }

        private static AbilitySet AbilitySetOrDefault()
        {
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            return content != null ? content.abilities : null;
        }

        // ---------------- host resets ----------------

        public void HostResetForMatch(Team team, Vector3 position, Quaternion rotation)
        {
            Team = team;
            Captured = false;
            Escaped = false;
            Captures = 0;
            AbilityReadyTick = 0;
            CaptureReadyTick = 0;
            FrozenUntilTick = 0;
            BoostUntilTick = 0;
            ObjectivesThisMatch = 0;
            TauntsThisMatch = 0;
            TauntReadyTick = 0;
            PaintReadyTick = 0;
            PaintRgb = 0;
            ShelterReadyTick = 0;
            SheltersUsed = 0;
            ShelterExpireTick = 0;
            ShelterKnocked = false;
            ShoveReadyTick = 0;
            ShoveImmuneUntilTick = 0;
            ShovesThisMatch = 0;
            PushVelocity = Vector3.zero;
            DisguiseId = 0;
            DisguiseReadyTick = 0;
            HostTeleport(position, rotation);
        }

        public void HostResetForLobby(Vector3 position, Quaternion rotation)
        {
            HostResetForMatch(Team.None, position, rotation);
            Ready = false;
            MapVote = 0; // a fresh vote after every match
        }

        /// <summary>Host only: moves the player without simulation (spawn, match start).</summary>
        public void HostTeleport(Vector3 position, Quaternion rotation)
        {
            var ncc = GetComponent<NetworkCharacterController>();
            if (ncc != null) ncc.Teleport(position, rotation);
            else _motor.Teleport(position, rotation);
            HorizontalVelocity = Vector3.zero;
            VerticalVelocity = 0f;
        }

        // ---------------- presentation ----------------

        public override void Render()
        {
            int look = (TrailId << 16) | (ColorId << 8) | HatId;
            if (look != _renderedLook && _cosmetics != null)
            {
                _cosmetics.Apply(ColorId == 0 ? (byte)(1 + Mathf.Abs(PlayerId) % 2) : ColorId, HatId, TrailId == 0 ? Shift.Economy.CosmeticCatalog.DefaultTrail : TrailId);
                _renderedLook = look;
            }
            SyncShelter();

            // End-of-match poses: winners celebrate, losers slump.
            var session = SessionState.Instance;
            int outcome = 0;
            if (session != null && session.Match == MatchPhase.Results && Team != Team.None)
                outcome = (session.Outcome == MatchOutcome.HidersWin) == (Team == Team.Hider) ? 1 : -1;
            if (outcome != _renderedOutcome && _character != null) { _character.SetOutcome(outcome); _renderedOutcome = outcome; }

            bool outNow = IsOut;
            if (outNow != _renderedOut)
            {
                // Captured or escaped players leave the field: no body, no collisions.
                if (_humanVisual != null) _humanVisual.SetActive(!outNow && DisguiseId == 0);
                if (_disguiseVisual != null) _disguiseVisual.SetActive(!outNow);
                if (_cc != null) _cc.enabled = !outNow;
                _renderedOut = outNow;
                if (outNow) _renderedDisguise = -1;
            }
            if (outNow) return;

            if (_renderedDisguise != DisguiseId)
            {
                bool firstFrame = _renderedDisguise < 0;
                if (!Object.HasStateAuthority && !Object.HasInputAuthority) _disguise.SetState(DisguiseId, DisguiseReadyTick);
                _disguise.ApplyPresentation(DisguiseId, playEffect: !firstFrame, localPlayer: Object.HasInputAuthority);
                _renderedDisguise = DisguiseId;
                _renderedPaint = -1;
            }

            int paint = DisguiseId == 0 ? 0 : PaintRgb;
            if (paint != _renderedPaint)
            {
                _disguise.SetTint(PaintRules.TryUnpack(paint, out var r, out var g, out var b) ? DisguisePaint.Unpack(r, g, b) : (Color?)null);
                _renderedPaint = paint;
            }
        }

        // ---------------- RPCs ----------------

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetName(string displayName)
        {
            DisplayName = LocalProfile.Sanitize(displayName);
            ListChanged?.Invoke();
        }

        /// <summary>Lobby only: vote for the next map (0 clears). The host checks the ID.</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_VoteMap(byte mapId)
        {
            var session = SessionState.Instance;
            if (session != null && session.Phase != LobbyPhase.Lobby) return;
            if (mapId != 0 && !Shift.Core.MapCatalog.IsValid(mapId)) return;
            MapVote = mapId;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetReady(NetworkBool ready)
        {
            var session = SessionState.Instance;
            if (session != null && session.Phase != LobbyPhase.Lobby) return; // not during a match
            Ready = ready;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetCosmetics(byte color, byte hat, byte trail, byte emote)
        {
            // Sanitised on the host: an unknown ID becomes the default instead of breaking other players' view.
            ColorId = Shift.Economy.CosmeticCatalog.Sanitize(color, Shift.Economy.CosmeticSlot.Color);
            HatId = Shift.Economy.CosmeticCatalog.Sanitize(hat, Shift.Economy.CosmeticSlot.Hat);
            TrailId = Shift.Economy.CosmeticCatalog.Sanitize(trail, Shift.Economy.CosmeticSlot.Trail);
            EmoteId = Shift.Economy.CosmeticCatalog.Sanitize(emote, Shift.Economy.CosmeticSlot.Emote);
        }

        /// <summary>The equipped emote's line, or null for the classic phrases.</summary>
        public string EmoteLine => Shift.Economy.CosmeticCatalog.TryGet(EmoteId, out var e) && !string.IsNullOrEmpty(e.Line) ? e.Line : null;

        /// <summary>Host: delivers this player's match reward (computed by the host from its own state).</summary>
        public void HostSendReward(string matchId, Shift.Economy.MatchPerformance perf, Shift.Economy.Reward reward)
        {
            int extras = PackExtras(perf.Taunts, perf.Shelters, perf.Shoves);
            if (Object.HasInputAuthority) ReceiveReward(matchId, perf.Team, perf.Won, perf.Captured, perf.Escaped, perf.Captures, perf.Objectives, extras, reward.Xp, reward.Coins);
            else RPC_Reward(matchId, perf.Team, perf.Won, perf.Captured, perf.Escaped, perf.Captures, perf.Objectives, extras, reward.Xp, reward.Coins);
        }

        /// <summary>Taunts, shelters and shoves for the play-unlock stats, a byte each.</summary>
        private static int PackExtras(int taunts, int shelters, int shoves) =>
            Mathf.Clamp(taunts, 0, 255) | (Mathf.Clamp(shelters, 0, 255) << 8) | (Mathf.Clamp(shoves, 0, 255) << 16);

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        private void RPC_Reward(string matchId, Team team, NetworkBool won, NetworkBool captured, NetworkBool escaped, int captures, int objectives, int extras, int xp, int coins) =>
            ReceiveReward(matchId, team, won, captured, escaped, captures, objectives, extras, xp, coins);

        private void ReceiveReward(string matchId, Team team, bool won, bool captured, bool escaped, int captures, int objectives, int extras, int xp, int coins)
        {
            var perf = new Shift.Economy.MatchPerformance
            {
                Team = team, Won = won, Captured = captured, Escaped = escaped, Captures = captures, Objectives = objectives,
                Taunts = extras & 0xFF, Shelters = (extras >> 8) & 0xFF, Shoves = (extras >> 16) & 0xFF,
            };
            var reward = new Shift.Economy.Reward { Xp = xp, Coins = coins };
            LastReward = reward;
            RewardsReceived++;
            int ups = -1;
            try
            {
                if (Services.TryGet<Shift.Economy.IProgressionService>(out var prog))
                {
                    ups = prog.ApplyGrant(matchId, perf, reward);
                    foreach (var id in prog.Profile.LastUnlocked)
                        if (Shift.Economy.CosmeticCatalog.TryGet(id, out var unlocked)) _root.Say($"Unlocked {unlocked.Name}!");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SHIFT] Reward received but not stored: {e.Message}");
            }
            LastRewardLevelUps = Mathf.Max(0, ups);

            // Everyone in this match goes on the local leaderboard (informational).
            var board = Shift.Economy.LocalLeaderboard.Load();
            var session = SessionState.Instance;
            foreach (var p in All)
            {
                if (p == null || p.Team == Team.None || session == null) continue;
                bool pWon = session.Outcome == MatchOutcome.HidersWin ? p.Team == Team.Hider : session.Outcome == MatchOutcome.SeekersWin && p.Team == Team.Seeker;
                board.Record(p.DisplayName.ToString(), pWon, p.Captures, p.Escaped);
            }
            board.Save();
        }

        public Shift.Economy.Reward LastReward { get; private set; }
        public int LastRewardLevelUps { get; private set; }
        /// <summary>Rewards this (local) player has received; used by tests.</summary>
        public int RewardsReceived { get; private set; }

        // ---------------- taunt, paint, quick chat ----------------

        /// <summary>Asks the host to taunt. The host checks role, phase and cooldown, then everyone sees and hears it.</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_RequestTaunt(byte emote)
        {
            var session = SessionState.Instance;
            int tick = Runner.Tick;
            if (session == null || !TauntRules.CanTaunt(Team, session.Match, IsOut) || tick < TauntReadyTick) return;
            TauntReadyTick = tick + Ticks.FromSeconds(TauntRules.CooldownSeconds, Runner.TickRate);
            TauntsThisMatch++;
            session.Suspicion.Report(PlayerId, SuspicionCue.Interacted, tick); // scanners pick it up too
            RPC_TauntShow((byte)(emote % TauntRules.EmoteCount), transform.position, TauntsThisMatch);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_TauntShow(byte emote, Vector3 at, int count)
        {
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            TauntEffect.Play(at, EmoteLine ?? TauntRules.Emote(emote), TauntRules.RevealSeconds, TauntRules.SoundRange, content != null ? content.fxMaterial : null);
            if (Object.HasInputAuthority)
                _root.Say(count <= TauntRules.MaxRewardedPerMatch ? $"Taunt! +{Shift.Economy.RewardRules.TauntXp} XP" : "Taunt! (no more points this match)");
            TauntsSeen++;
        }

        /// <summary>Taunts this peer has seen played (tests).</summary>
        public static int TauntsSeen { get; private set; }

        /// <summary>Asks the host to paint this player's disguise with the colour of the ground under them.</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_RequestPaint()
        {
            var session = SessionState.Instance;
            int tick = Runner.Tick;
            if (session == null || !PaintRules.CanPaint(Team, session.Match, IsOut, DisguiseId != 0) || tick < PaintReadyTick) return;
            if (!DisguisePaint.TrySample(transform.position, out var color)) return;
            DisguisePaint.Pack(color, out var r, out var g, out var b);
            PaintRgb = PaintRules.Pack(r, g, b);
            PaintReadyTick = tick + Ticks.FromSeconds(PaintRules.CooldownSeconds, Runner.TickRate);
        }

        // ---------------- shelters and shoves ----------------

        /// <summary>
        /// Asks the host for a shelter. The host checks role, phase, charges and cooldown, picks the
        /// props (same registry order on every peer), checks there's room, and replicates the result;
        /// every peer then builds the same wall from those props (<see cref="SyncShelter"/>).
        /// </summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_RequestShelter()
        {
            var session = SessionState.Instance;
            int tick = Runner.Tick;
            if (session == null || !ShelterRules.CanBuild(Team, session.Match, IsOut, SheltersUsed) || tick < ShelterReadyTick) return;
            if (ShelterSerial != 0 && tick < ShelterExpireTick) return; // the last one is still up
            PropRegistry.Snapshot(out var positions, out var free);
            int n = ShelterRules.PickProps(transform.position, positions, free, PickedProps);
            if (n == 0) { SendNotice("Not enough props nearby to build with", transform.position); return; }
            ShelterPieces.Clear();
            for (int i = 0; i < n; i++) ShelterPieces.Add(PropRegistry.Get(PickedProps[i]));
            float yaw = LastInputYaw;
            if (!Shelter.TryPlace(transform.position, yaw, ShelterPieces, gameObject, out var center)) { SendNotice("No room for a shelter here", transform.position); return; }

            ShelterProps = ShelterRules.PackProps(PickedProps, n);
            ShelterCenter = center;
            ShelterYaw = yaw;
            ShelterExpireTick = tick + Ticks.FromSeconds(ShelterRules.DurationSeconds, Runner.TickRate);
            ShelterKnocked = false;
            ShelterSerial = (byte)(ShelterSerial == 255 ? 1 : ShelterSerial + 1);
            SheltersUsed++;
            ShelterReadyTick = tick + Ticks.FromSeconds(ShelterRules.CooldownSeconds, Runner.TickRate);
            session.Suspicion.Report(PlayerId, SuspicionCue.Interacted, tick); // building is loud
            SyncShelter(); // the host's own copy goes up now, so its capture checks see it this tick
        }

        /// <summary>Builds or takes down this player's wall to match the networked state (every peer, every frame).</summary>
        private void SyncShelter()
        {
            if (Runner == null) return;
            bool standing = ShelterSerial != 0 && (int)Runner.Tick < ShelterExpireTick && !IsOut;
            if (_shelter != null && (!standing || _renderedShelter != ShelterSerial))
            {
                _shelter.Collapse(knocked: ShelterKnocked);
                _shelter = null;
            }
            if (!standing || _shelter != null) return;
            int[] idx = new int[ShelterRules.MaxProps];
            int n = ShelterRules.UnpackProps(ShelterProps, idx);
            var props = new List<DisguiseProp>(n);
            for (int i = 0; i < n; i++) { var p = PropRegistry.Get(idx[i]); if (p != null) props.Add(p); }
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            _shelter = Shelter.Build(ShelterCenter, ShelterYaw, props, _disguise != null ? _disguise.Catalog : null, 0f, PlayerId, content != null ? content.fxMaterial : null);
            _renderedShelter = ShelterSerial;
        }

        /// <summary>
        /// Asks the host to shove. The host checks role, phase and cooldown, then knocks back every
        /// active hider in the cone it can see (not through walls), knocks down shelters there and
        /// pops decoys. Everyone sees and hears it.
        /// </summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_RequestShove()
        {
            var session = SessionState.Instance;
            int tick = Runner.Tick;
            if (session == null || !ShoveRules.CanShove(Team, session.Match, IsOut) || tick < ShoveReadyTick) return;
            ShoveReadyTick = tick + Ticks.FromSeconds(ShoveRules.CooldownSeconds, Runner.TickRate);
            float yaw = LastInputYaw;
            Vector3 me = transform.position, eye = me + Vector3.up * 1.2f;
            int landed = 0;
            int sight = (1 << ShiftLayers.Environment) | 1;
            foreach (var p in All)
            {
                if (p == null || p == this || !p.IsActiveHider || tick < p.ShoveImmuneUntilTick) continue;
                Vector3 at = p.transform.position;
                if (!ShoveRules.InCone(me, yaw, at)) continue;
                if (Physics.Linecast(eye, at + Vector3.up * 0.5f, sight, QueryTriggerInteraction.Ignore)) continue;
                p.PushVelocity = ShoveRules.Knockback(me, yaw, at);
                p.ShoveImmuneUntilTick = tick + Ticks.FromSeconds(ShoveRules.ImmunitySeconds, Runner.TickRate);
                session.Suspicion.Report(p.PlayerId, SuspicionCue.Running, tick);
                p.SendNotice("Shoved!", at);
                landed++;
            }
            foreach (var p in All)
            {
                if (p == null || p.ShelterSerial == 0 || tick >= p.ShelterExpireTick) continue;
                if (!ShoveRules.InCone(me, yaw, p.ShelterCenter, ShoveRules.Range + ShelterRules.WallWidth * 0.5f)) continue;
                p.ShelterKnocked = true;
                p.ShelterExpireTick = tick;
                p.SyncShelter();
                landed++;
            }
            foreach (var d in DecoyProp.Active.ToArray())
                if (d != null && ShoveRules.InCone(me, yaw, d.transform.position)) { d.HostPop(); landed++; }
            if (landed > 0) ShovesThisMatch++;
            RPC_ShoveShow(me, yaw, landed > 0);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ShoveShow(Vector3 at, float yaw, NetworkBool landed)
        {
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            if (_character != null) _character.PlayCapture();
            ShoveFx.Play(at, yaw, landed, content != null ? content.fxMaterial : null, EmoteLine);
            if (Object.HasInputAuthority && !landed) _root.Say("Shoved the air");
        }

        /// <summary>Quick chat: only a preset ID travels, never text. The host checks it and the rate, then relays it.</summary>
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_Chat(byte messageId)
        {
            if (!QuickChat.IsValid(messageId)) return;
            float now = Time.unscaledTime;
            if (now - _lastChatTime < QuickChat.MinIntervalSeconds) return;
            _lastChatTime = now;
            RPC_ChatShow(messageId);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ChatShow(byte messageId)
        {
            if (QuickChat.IsValid(messageId)) ChatShown?.Invoke(this, messageId);
        }

        /// <summary>Raised on every peer for each relayed quick-chat message (sender, message ID).</summary>
        public static event System.Action<NetworkPlayer, byte> ChatShown;

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetLoadout(Team team, AbilityKind kind)
        {
            var session = SessionState.Instance;
            if (session != null && session.Phase != LobbyPhase.Lobby) return; // pick in the lobby only
            if (team == Team.Seeker) SeekerLoadout = kind;
            else if (team == Team.Hider) HiderLoadout = kind;
        }

        /// <summary>Host: a short message (and optional ping) to this player only.</summary>
        public void SendNotice(string message, Vector3 where)
        {
            if (Object.HasInputAuthority) ShowNotice(message, where);
            else RPC_Notice(message, where);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        private void RPC_Notice(string message, Vector3 where) => ShowNotice(message, where);

        private void ShowNotice(string message, Vector3 where)
        {
            _root.Say(message);
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            Fx.Ping(where, 1.5f, content != null ? content.fxMaterial : null);
            NoticesReceived++;
        }

        /// <summary>Notices received (decoy, trap, sensor); used by tests.</summary>
        public int NoticesReceived { get; private set; }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_Frozen(float seconds)
        {
            Shift.Audio.ProceduralSfx.PlayAt(Shift.Audio.ProceduralSfx.Error, transform.position, 0.8f);
            if (Object.HasInputAuthority) _root.Say($"Frozen for {seconds:0} s!");
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Captured(int targetPlayerId, Vector3 where)
        {
            if (_character != null) _character.PlayCapture();
            Shift.Audio.ProceduralSfx.PlayAt(Shift.Audio.ProceduralSfx.Thud, where, 1f);
            Shift.Audio.ProceduralSfx.PlayAt(Shift.Audio.ProceduralSfx.Chime, where, 0.6f);
            CaptureMade?.Invoke(this, targetPlayerId);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        private void RPC_CaptureMissed() => ShowCaptureMissed();

        private void ShowCaptureMissed()
        {
            if (_character != null) _character.PlayCapture();
            Shift.Audio.ProceduralSfx.PlayAt(Shift.Audio.ProceduralSfx.Error, transform.position, 0.5f);
            _root.Say("Nothing there");
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ScanPulse(Vector3 origin, float radius)
        {
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            Fx.ScanPulse(origin, radius, content != null ? content.fxMaterial : null);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        private void RPC_ScanPings(int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 p4, Vector3 p5, float seconds) =>
            ShowScanPings(count, new[] { p0, p1, p2, p3, p4, p5 }, seconds);

        private void ShowScanPings(int count, Vector3[] pts, float seconds)
        {
            var content = Resources.Load<NetworkContent>(NetworkContent.ResourcePath);
            var mat = content != null ? content.fxMaterial : null;
            for (int i = 0; i < count && i < pts.Length; i++) Fx.Ping(pts[i], seconds, mat);
            _root.Say(count == 0 ? "Scan: no movement nearby" : $"Scan: {count} suspicious {(count == 1 ? "spot" : "spots")}");
            LastScanPings = count;
        }

        /// <summary>Raised on every peer when this seeker captures someone (seeker, captured player ID).</summary>
        public static event System.Action<NetworkPlayer, int> CaptureMade;

        /// <summary>Pings received by this (local) seeker's last scan; used by tests.</summary>
        public int LastScanPings { get; private set; } = -1;

        private sealed class HitDistance : IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new HitDistance();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
