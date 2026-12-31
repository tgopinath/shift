using System;
using System.Collections;
using System.Collections.Generic;
using Shift.Audio;
using Shift.Core;
using Shift.Detection;
using Shift.Disguise;
using Shift.Economy;
using Shift.Maps;
using Shift.Match;
using Shift.Movement;
using Shift.Networking;
using Shift.Players;
using Shift.SaveSystem;
using UnityEngine;
using UnityEngine.AI;

namespace Shift.Bots
{
    /// <summary>
    /// A full match on one device: the player plus AI hiders and seekers, with the same rules as
    /// online play (the shared <see cref="MatchPhaseMachine"/>, <see cref="WinEvaluator"/>, team
    /// allocator, map event schedule, capture reach and rewards). It is the offline stand-in for the
    /// host: it implements the HUD's <see cref="IMatchView"/> and <see cref="IMatchActions"/>, owns the
    /// map state (<see cref="IMapAuthority"/>) and steps the bots' brains. Rounds repeat until the
    /// player leaves.
    /// </summary>
    public sealed class SoloMatch : MonoBehaviour, IMatchView, IMatchActions, IMapAuthority
    {
        public const int TickRate = LocalSimulationClock.DefaultTickRate;
        public const int MaxBots = 9;

        // Offline abilities: the scanner for seekers, a sprint for hiders.
        public const string SeekerAbility = "Echo Scanner";
        public const string HiderAbility = "Speed Boost";
        public const float ScanCooldown = 15f, ScanRadius = 10f, ScanFuzz = 1.5f, ScanSeconds = 3f, SuspicionMemory = 4f;
        public const float BoostCooldown = 20f, BoostSeconds = 3f, BoostFactor = 1.6f;
        public const float CaptureRange = 3f, CaptureRadius = 0.35f, CaptureHitCooldown = 0.5f, CaptureMissCooldown = 1.5f;

        private static readonly string[] BotNames = { "Arun", "Meena", "Kavi", "Priya", "Ravi", "Divya", "Sanjay", "Lakshmi", "Vijay" };
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly List<ScanCandidate> Candidates = new List<ScanCandidate>();
        private static readonly Vector3[] Pings = new Vector3[EchoScan.MaxPings];

        private readonly List<SoloActor> _actors = new List<SoloActor>();
        private readonly List<DisguiseProp> _props = new List<DisguiseProp>();
        private MatchRules _rules;
        private MatchPhaseMachine _machine;
        private MapEventSchedule _schedule;
        private int _eventsFired;
        private uint _seed;
        private int _round;
        private bool _rewarded;
        private string _lastReward = string.Empty;
        private SoloActor _local;
        private SoloActor _spectating;
        private EscapeGate _gate;
        private MapEventDirector _director;
        private ThirdPersonCamera _camera;
        private Material _fxMaterial;
        private RoleInputFilter _filter;
        private bool _captureQueued, _abilityQueued;
        private System.Random _rng;
        private int _shrineMask;

        public static SoloMatch Instance { get; private set; }
        /// <summary>Tests: stop the bots thinking (they keep their bodies and the rules still apply).</summary>
        public bool BotsPaused { get; set; }
        /// <summary>Phase lengths for the next solo match (tests); null = the normal solo rules.</summary>
        public static MatchRules RulesOverride { get; set; }
        public IReadOnlyList<SoloActor> Actors => _actors;
        public IReadOnlyList<DisguiseProp> Props => _props;
        public SoloActor Local => _local;
        public EscapeGate Gate => _gate;
        public MatchRules Rules => _rules;
        public int Tick => Mathf.FloorToInt(Time.timeSinceLevelLoad * TickRate);
        public MatchPhase Phase => _machine != null ? _machine.Phase : MatchPhase.NotStarted;
        public System.Random Random => _rng;
        /// <summary>Raised when a hider taunts (bots hear it): position.</summary>
        public event Action<Vector3> TauntHeard;
        /// <summary>Raised when a shelter goes up (it's loud): where.</summary>
        public event Action<Vector3> ShelterHeard;
        /// <summary>Shelters built and shoves landed in this solo session, by bots and the player (tests).</summary>
        public int SheltersBuiltTotal { get; private set; }
        public int ShovesLandedTotal { get; private set; }
        public int ShovesTriedTotal { get; private set; }
        /// <summary>Why the last shelter request was refused (tests and debugging).</summary>
        public string LastShelterRefusal { get; private set; } = string.Empty;
        /// <summary>Shelter attempts by anyone (tests).</summary>
        public int ShelterAttempts { get; private set; }
        public event Action<ChatLine> ChatReceived;

        private void Awake()
        {
            Instance = this;
            _rng = new System.Random(Environment.TickCount);
            _rules = new MatchRules
            {
                HidingSeconds = 35f, HuntingSeconds = 180f, EscapeSeconds = 40f, ResultsSeconds = 8f,
                MapEventIntervalSeconds = 45f, MapEventWarningSeconds = 5f,
            };
            if (RulesOverride != null) _rules = RulesOverride;
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-shiftFastMatch") >= 0)
                _rules = new MatchRules { HidingSeconds = 4f, HuntingSeconds = 25f, EscapeSeconds = 12f, ResultsSeconds = 4f, MapEventIntervalSeconds = 10f, MapEventWarningSeconds = 2f };
        }

        /// <summary>Replaces the phase lengths (tests). Takes effect from the next round.</summary>
        public void SetRules(MatchRules rules) => _rules = rules ?? _rules;

        private void Start() => StartCoroutine(Setup());

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (ReferenceEquals(LocalMatch.View, this)) LocalMatch.View = null;
            if (ReferenceEquals(LocalMatch.Actions, this)) LocalMatch.Actions = null;
            if (ReferenceEquals(MapNet.Authority, this)) MapNet.Authority = null;
            if (_director != null)
            {
                _director.ExternallyDriven = false;
                _director.EventStarted -= OnMapEvent;
                _director.GeometrySettled -= FreeTrapped;
            }
        }

        // ---------------- setup ----------------

        private IEnumerator Setup()
        {
            yield return null; // after every Start(): the HUD has bound its input to the player by now

            PlayerRoot player = null;
            foreach (var r in FindObjectsByType<PlayerRoot>(FindObjectsInactive.Exclude))
                if (r.GetComponent<OfflineOnly>() != null) { player = r; break; }
            if (player == null) player = FindAnyObjectByType<PlayerRoot>();
            if (player == null) { Debug.LogWarning("[SHIFT] Solo match: no player in the scene."); Destroy(gameObject); yield break; }

            _gate = FindAnyObjectByType<EscapeGate>();
            _director = MapEventDirector.Instance;
            _camera = FindAnyObjectByType<ThirdPersonCamera>();
            _props.AddRange(FindObjectsByType<DisguiseProp>(FindObjectsInactive.Exclude));
            if (_director != null)
            {
                _director.ExternallyDriven = true;
                _director.EventStarted += OnMapEvent;
                _director.GeometrySettled += FreeTrapped;
            }
            MapNet.Authority = this;

            _local = MakeActor(player, LocalProfile.DisplayName, true, null);
            if (Services.TryGet<IProgressionService>(out var prog) && CosmeticCatalog.TryGet(prog.Profile.EquippedEmote, out var emote))
                _local.EmoteLine = emote.Line;
            _fxMaterial = _local.Disguise != null ? _local.Disguise.PuffMaterial : null;
            _filter = new RoleInputFilter(player.InputSource, this);
            player.SetInputSource(_filter);

            int bots = Mathf.Clamp(SessionMode.SoloBots, 1, MaxBots);
            int nameOffset = _rng.Next(BotNames.Length);
            for (int i = 0; i < bots; i++)
            {
                var go = Instantiate(player.gameObject);
                go.name = "Bot";
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    if (t != null && t.name == "Hat" && t != go.transform) Destroy(t.gameObject); // the player's hat came along
                var root = go.GetComponent<PlayerRoot>();
                var brain = new BotBrain(this);
                var actor = MakeActor(root, BotNames[(nameOffset + i) % BotNames.Length], false, brain);
                brain.Bind(actor);
                root.SetInputSource(brain);
                root.SetLook(brain.Look);
                root.InputEnabled = true;
                var cos = go.GetComponent<CosmeticApplier>() ?? go.AddComponent<CosmeticApplier>();
                cos.Apply((byte)(1 + (i + nameOffset) % 8), (byte)(20 + _rng.Next(4)), _rng.NextDouble() < 0.4 ? (byte)(31 + _rng.Next(5)) : CosmeticCatalog.DefaultTrail);
                if (_rng.NextDouble() < 0.4 && CosmeticCatalog.TryGet((byte)(51 + _rng.Next(5)), out var botEmote)) actor.EmoteLine = botEmote.Line;
            }

            LocalMatch.View = this;
            LocalMatch.Actions = this;
            StartRound();
        }

        private SoloActor MakeActor(PlayerRoot root, string name, bool local, BotBrain brain)
        {
            var human = root.transform.Find("HumanVisual");
            var a = new SoloActor
            {
                Name = name,
                IsLocal = local,
                Root = root,
                Motor = root.GetComponent<PlayerMotor>(),
                Disguise = root.GetComponent<DisguiseController>(),
                Body = root.GetComponent<CharacterController>(),
                Animator = human != null ? human.GetComponent<CharacterAnimator>() : root.GetComponentInChildren<CharacterAnimator>(true),
                Brain = brain,
            };
            _actors.Add(a);
            return a;
        }

        // ---------------- rounds ----------------

        private void StartRound()
        {
            _round++;
            _seed = unchecked((uint)Environment.TickCount * 2654435761u) ^ (uint)_round;
            var history = new int[_actors.Count];
            for (int i = 0; i < _actors.Count; i++) history[i] = _actors[i].TimesSeeker;
            var teams = TeamAllocator.Assign(history, _rules.SeekerBands, _seed);
            HonourRolePreference(teams);

            int tick = Tick;
            for (int i = 0; i < _actors.Count; i++)
            {
                var a = _actors[i];
                a.Team = teams[i];
                if (a.Team == Team.Seeker) a.TimesSeeker++;
                a.Captured = a.Escaped = false;
                a.Captures = a.Taunts = a.Objectives = 0;
                a.TauntReadyTick = a.PaintReadyTick = a.AbilityReadyTick = a.CaptureReadyTick = 0;
                a.ShelterReadyTick = a.ShoveReadyTick = a.ShoveImmuneUntilTick = 0;
                a.SheltersUsed = a.Shoves = 0;
                a.Shelter = null;
                a.BoostUntil = 0f;
                a.LastSuspiciousTick = int.MinValue / 2;
                SpawnPose(i, out var pos, out var rot);
                ReturnToField(a);
                a.Motor.Teleport(pos, rot);
                a.Disguise.SetState(0, 0);
                a.Disguise.ApplyPresentation(0, false, false);
                a.Disguise.SetTint(null);
                a.LastDisguiseId = 0;
                if (a.Animator != null) a.Animator.SetOutcome(0);
                a.Brain?.ResetForRound();
            }

            _shrineMask = 0;
            Shelter.CollapseAll();
            if (_director != null)
            {
                _director.ResetAll();
                for (int i = 0; i < _director.Shrines.Count; i++) if (_director.Shrines[i] != null) _director.Shrines[i].SetActive(false);
            }
            if (_gate != null) _gate.SetOpen(false, silent: true);
            if (_camera != null) _camera.SetTarget(_local.Root.transform);
            _spectating = null;
            _rewarded = false;
            _lastReward = string.Empty;
            _schedule = null;
            _eventsFired = 0;
            _machine = new MatchPhaseMachine(_rules, TickRate);
            _machine.Start(tick);
            Debug.Log($"[SHIFT] Solo round {_round}: {_actors.Count} players, you are a {_local.Team}");
        }

        private void HonourRolePreference(Team[] teams)
        {
            var want = SessionMode.SoloRole == 1 ? Team.Hider : SessionMode.SoloRole == 2 ? Team.Seeker : Team.None;
            int me = _actors.IndexOf(_local);
            if (want == Team.None || me < 0 || teams[me] == want) return;
            for (int i = 0; i < teams.Length; i++)
                if (i != me && teams[i] == want) { teams[i] = teams[me]; teams[me] = want; return; }
        }

        /// <summary>Players line up in rows of four at the spawn point (the same layout as online).</summary>
        public static void SpawnPose(int index, out Vector3 position, out Quaternion rotation)
        {
            var spawn = GameObject.Find("SpawnPoint");
            Vector3 origin = spawn != null ? spawn.transform.position : Vector3.zero;
            rotation = spawn != null ? spawn.transform.rotation : Quaternion.identity;
            int col = index % 4, row = index / 4;
            position = origin + rotation * new Vector3((col - 1.5f) * 1.4f, 0.05f, -row * 1.6f);
        }

        // ---------------- simulation ----------------

        private void Update()
        {
            if (_machine == null) return;
            int tick = Tick;
            var phase = _machine.Phase;
            bool live = phase == MatchPhase.Hiding || phase == MatchPhase.Hunting || phase == MatchPhase.Escape;

            foreach (var a in _actors)
            {
                if (a.IsOut || a.Root == null) continue;
                a.Motor.BonusMultiplier = Time.time < a.BoostUntil ? BoostFactor : 1f;
                if (!live || a.Team != Team.Hider) continue;

                bool transformed = a.Disguise.CurrentId != a.LastDisguiseId;
                a.LastDisguiseId = a.Disguise.CurrentId;
                var cue = SuspicionTracker.Evaluate(a.Motor.IsRunning, a.Motor.JumpedThisStep, a.Motor.IsMoving, a.Disguise.IsDisguised, transformed, false);
                if (_director != null && _director.InRestrictedZone(a.Position)) cue |= SuspicionCue.RestrictedZone;
                if (Time.time < a.BoostUntil) cue |= SuspicionCue.Running;
                if (cue != SuspicionCue.None) { a.LastSuspiciousTick = tick; a.LastSuspiciousPosition = a.Position; }

                if (phase == MatchPhase.Escape && _gate != null && _gate.Contains(a.Position)) Escape(a);
            }

            if (_captureQueued) { _captureQueued = false; LocalCapture(tick); }
            if (_abilityQueued) { _abilityQueued = false; UseAbility(_local); }

            var before = phase;
            _machine.Tick(tick, Count());
            if (_machine.Phase != before) OnPhaseChanged(_machine.Phase);
            RunMapEvents(tick);
            if (!BotsPaused) foreach (var a in _actors) if (a.Brain != null && !a.IsOut) a.Brain.Think(tick);

            if (_machine.Phase == MatchPhase.Results && !_rewarded) GrantReward();
            if (_machine.IsResultsOver(tick)) StartRound();
        }

        private MatchStatus Count()
        {
            var s = new MatchStatus();
            foreach (var a in _actors)
            {
                if (a.Team == Team.Seeker) s.SeekersConnected++;
                else if (a.Team == Team.Hider)
                {
                    s.HidersAtStart++;
                    if (a.Escaped) s.HidersEscaped++;
                    else if (a.Captured) s.HidersCaptured++;
                    else s.HidersRemaining++;
                }
            }
            return s;
        }

        private void OnPhaseChanged(MatchPhase phase)
        {
            if (phase == MatchPhase.Escape && _gate != null) _gate.SetOpen(true);
            if (phase != MatchPhase.Results) return;
            foreach (var a in _actors)
            {
                if (a.Animator == null || a.IsOut) continue;
                a.Animator.SetOutcome(Won(a) ? 1 : -1);
            }
            foreach (var a in _actors)
                if (a.Brain != null && _rng.NextDouble() < 0.35) StartCoroutine(BotSays(a, _rng.NextDouble() < 0.5 ? (byte)2 : (byte)101, 0.6f + (float)_rng.NextDouble() * 2f));
        }

        private bool Won(SoloActor a) =>
            _machine.Outcome == MatchOutcome.HidersWin ? a.Team == Team.Hider : _machine.Outcome == MatchOutcome.SeekersWin && a.Team == Team.Seeker;

        private void RunMapEvents(int tick)
        {
            var phase = Phase;
            if (_director == null || _machine.HuntingStartTick < 0 || (phase != MatchPhase.Hunting && phase != MatchPhase.Escape)) return;
            _schedule ??= MapEventSchedule.FromRules(_rules, _machine.HuntingStartTick, TickRate);
            while (_schedule.TryGetDue(tick, _eventsFired - 1, out int index)) _eventsFired = index + 1;
            _director.ApplyUpTo(_eventsFired, _seed, instantIfBehind: true);
        }

        private void OnMapEvent(int index, MapEventKind kind)
        {
            if (kind != MapEventKind.DoorShift || _director == null) return;
            foreach (var d in _director.Doors)
            {
                if (d == null) continue;
                if (d.IsOpen && d.SwingBlocked()) continue; // never shut someone in
                d.SetOpen(!d.IsOpen);
            }
        }

        /// <summary>After stalls move, anyone left inside geometry goes to the nearest walkable spot.</summary>
        private void FreeTrapped()
        {
            foreach (var a in _actors)
            {
                if (a.IsOut || a.Body == null || !a.Body.enabled) continue;
                Vector3 pos = a.Position;
                float r = a.Body.radius;
                Vector3 p0 = pos + Vector3.up * (r + 0.05f), p1 = pos + Vector3.up * Mathf.Max(r + 0.05f, a.Body.height - r);
                if (!Physics.CheckCapsule(p0, p1, r * 0.9f, ShiftLayers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                if (NavMesh.SamplePosition(pos, out var hit, 4f, NavMesh.AllAreas)) a.Motor.Teleport(hit.position + Vector3.up * 0.05f, a.Root.transform.rotation);
            }
        }

        private void GrantReward()
        {
            _rewarded = true;
            _lastReward = string.Empty;
            var perf = new MatchPerformance
            {
                Team = _local.Team, Won = Won(_local), Captured = _local.Captured, Escaped = _local.Escaped,
                Captures = _local.Captures, Objectives = _local.Objectives, Taunts = _local.Taunts,
                Shelters = _local.SheltersUsed, Shoves = _local.Shoves,
            };
            var reward = RewardRules.For(perf);
            int ups = -1;
            try
            {
                if (Services.TryGet<IProgressionService>(out var prog))
                {
                    ups = prog.ApplyGrant($"solo:{Guid.NewGuid():N}", perf, reward);
                    foreach (var id in prog.Profile.LastUnlocked)
                        if (CosmeticCatalog.TryGet(id, out var unlocked)) _lastReward += $"   ·   Unlocked {unlocked.Name}!";
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SHIFT] Solo reward not stored: {e.Message}");
            }
            _lastReward = reward + (ups > 0 ? "   ·   Level up!" : string.Empty) + _lastReward;
        }

        // ---------------- capture ----------------

        internal void QueueCapture() => _captureQueued = true;
        internal void QueueAbility() => _abilityQueued = true;

        private bool CanCatch(SoloActor seeker, int tick) =>
            seeker != null && seeker.IsActiveSeeker && tick >= seeker.CaptureReadyTick
            && (Phase == MatchPhase.Hunting || Phase == MatchPhase.Escape);

        /// <summary>The player grabs along the crosshair, with the same reach and line rules as the online host.</summary>
        private void LocalCapture(int tick)
        {
            if (!CanCatch(_local, tick)) return;
            var look = _local.Root.Look;
            var ray = look != null ? look.AimRay : AimMath.CameraRay(_local.Position, _local.Root.LastInput.Yaw, _local.Root.LastInput.Pitch);
            Vector3 head = _local.Position + Vector3.up * 1.5f;
            float t0 = Mathf.Max(0f, Vector3.Dot(head - ray.origin, ray.direction) - 0.6f);
            ray.origin = ray.GetPoint(t0);
            int mask = (1 << ShiftLayers.Player) | ShiftLayers.SolidMask;
            int n = Physics.SphereCastNonAlloc(ray, CaptureRadius, Hits, CaptureRange + 2.5f, mask, QueryTriggerInteraction.Ignore);
            Array.Sort(Hits, 0, n, HitDistance.Instance);

            SoloActor target = null;
            Vector3 point = default;
            for (int i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.collider == null || h.collider.gameObject == _local.Root.gameObject) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue;
                var root = h.collider.GetComponentInParent<PlayerRoot>();
                var a = root != null ? Find(root) : null;
                if (a == null) break; // world geometry first: blocked
                if (a.IsOut) continue;
                target = a;
                point = h.point;
                break;
            }
            bool hit = target != null && target.IsActiveHider && CaptureRules.InReach(_local.Position, point, CaptureRange);
            if (_local.Animator != null) _local.Animator.PlayCapture();
            _local.CaptureReadyTick = tick + Ticks.FromSeconds(hit ? CaptureHitCooldown : CaptureMissCooldown, TickRate);
            if (hit) Capture(_local, target);
            else
            {
                ProceduralSfx.PlayAt(ProceduralSfx.Error, _local.Position, 0.5f);
                _local.Root.Say("Nothing there");
            }
        }

        /// <summary>A bot grabs at a hider (or at a plain prop when target is null: a wrong guess).</summary>
        public bool BotGrab(SoloActor seeker, SoloActor target, Vector3 at)
        {
            int tick = Tick;
            if (!CanCatch(seeker, tick)) return false;
            if (seeker.Animator != null) seeker.Animator.PlayCapture();
            Vector3 aim = target != null ? target.Position : at;
            bool hit = target != null && target.IsActiveHider && CaptureRules.InReach(seeker.Position, aim, CaptureRange)
                       && HasLineOfSight(seeker.Position + Vector3.up * 1.5f, aim + Vector3.up * 0.5f);
            seeker.CaptureReadyTick = tick + Ticks.FromSeconds(hit ? CaptureHitCooldown : CaptureMissCooldown, TickRate);
            if (hit) Capture(seeker, target);
            else ProceduralSfx.PlayAt(ProceduralSfx.Error, seeker.Position, 0.4f);
            return hit;
        }

        public static bool HasLineOfSight(Vector3 from, Vector3 to) =>
            !Physics.Linecast(from, to, (1 << ShiftLayers.Environment) | (1 << 0), QueryTriggerInteraction.Ignore);

        private void Capture(SoloActor seeker, SoloActor target)
        {
            target.Captured = true;
            seeker.Captures++;
            target.Brain?.OnOut();
            ProceduralSfx.PlayAt(ProceduralSfx.Thud, target.Position, 1f);
            ProceduralSfx.PlayAt(ProceduralSfx.Chime, target.Position, 0.6f);
            RemoveFromField(target);
            if (seeker.IsLocal) _local.Root.Say($"Caught {target.Name}!");
            else if (target.IsLocal) _local.Root.Say($"{seeker.Name} caught you!");
            else _local.Root.Say($"{seeker.Name} caught {target.Name}");
        }

        private void Escape(SoloActor a)
        {
            a.Escaped = true;
            RemoveFromField(a);
            _local.Root.Say(a.IsLocal ? "You escaped!" : $"{a.Name} escaped!");
        }

        /// <summary>Caught and escaped players leave the field: no body, no collisions.</summary>
        private void RemoveFromField(SoloActor a)
        {
            if (!a.IsLocal)
            {
                a.Root.gameObject.SetActive(false);
                if (_spectating == a) SpectateNext();
                return;
            }
            SetVisible(a, false);
            a.Root.StepInUpdate = false; // no body to move while spectating
            SpectateNext();
        }

        private void ReturnToField(SoloActor a)
        {
            if (!a.Root.gameObject.activeSelf) a.Root.gameObject.SetActive(true);
            SetVisible(a, true);
            a.Root.StepInUpdate = true;
        }

        private static void SetVisible(SoloActor a, bool visible)
        {
            var human = a.Root.transform.Find("HumanVisual");
            var worn = a.Root.transform.Find("DisguiseVisual");
            if (human != null) human.gameObject.SetActive(visible && !a.IsDisguised);
            if (worn != null) worn.gameObject.SetActive(visible);
            if (a.Body != null) a.Body.enabled = visible;
        }

        private SoloActor Find(PlayerRoot root)
        {
            foreach (var a in _actors) if (a.Root == root) return a;
            return null;
        }

        // ---------------- abilities ----------------

        internal void UseAbility(SoloActor a)
        {
            int tick = Tick;
            var phase = Phase;
            if (a == null || a.IsOut || tick < a.AbilityReadyTick) return;
            if (phase != MatchPhase.Hiding && phase != MatchPhase.Hunting && phase != MatchPhase.Escape) return;
            if (a.Team == Team.Seeker)
            {
                if (phase == MatchPhase.Hiding) return;
                a.AbilityReadyTick = tick + Ticks.FromSeconds(ScanCooldown, TickRate);
                int count = Scan(a, tick);
                Fx.ScanPulse(a.Position, ScanRadius, _fxMaterial);
                if (a.IsLocal)
                {
                    for (int i = 0; i < count; i++) Fx.Ping(Pings[i], ScanSeconds, _fxMaterial);
                    a.Root.Say(count == 0 ? "Scan: no movement nearby" : $"Scan: {count} suspicious {(count == 1 ? "spot" : "spots")}");
                }
                else a.Brain?.OnScan(Pings, count);
            }
            else if (a.Team == Team.Hider)
            {
                a.AbilityReadyTick = tick + Ticks.FromSeconds(BoostCooldown, TickRate);
                a.BoostUntil = Time.time + BoostSeconds;
            }
        }

        private int Scan(SoloActor seeker, int tick)
        {
            int memory = Ticks.FromSeconds(SuspicionMemory, TickRate);
            Candidates.Clear();
            for (int i = 0; i < _actors.Count; i++)
            {
                var p = _actors[i];
                if (p.Team != Team.Hider) continue;
                Candidates.Add(new ScanCandidate { PlayerId = i, Position = p.Position, Active = !p.IsOut, Suspicious = p.SuspiciousWithin(tick, memory) });
            }
            return EchoScan.Select(seeker.Position, ScanRadius, Candidates, ScanFuzz, (uint)(tick * 7919) ^ _seed, Pings);
        }

        // ---------------- taunt / paint (IMatchActions) ----------------

        public bool CanTaunt => _local != null && TauntRules.CanTaunt(_local.Team, Phase, _local.IsOut);
        public float TauntReady01 => Ready01(_local?.TauntReadyTick ?? 0, TauntRules.CooldownSeconds);
        public bool CanPaint => _local != null && PaintRules.CanPaint(_local.Team, Phase, _local.IsOut, _local.IsDisguised);
        public float PaintReady01 => Ready01(_local?.PaintReadyTick ?? 0, PaintRules.CooldownSeconds);

        public void Taunt() => TryTaunt(_local);
        public void Paint() => TryPaint(_local);

        private float Ready01(int readyTick, float seconds)
        {
            int left = readyTick - Tick;
            if (left <= 0) return 1f;
            return Mathf.Clamp01(1f - left / (seconds * TickRate));
        }

        internal bool TryTaunt(SoloActor a)
        {
            int tick = Tick;
            if (a == null || !TauntRules.CanTaunt(a.Team, Phase, a.IsOut)) return false;
            if (tick < a.TauntReadyTick) { if (a.IsLocal) a.Root.Say("Taunt is cooling down"); return false; }
            a.TauntReadyTick = tick + Ticks.FromSeconds(TauntRules.CooldownSeconds, TickRate);
            a.Taunts++;
            a.LastSuspiciousTick = tick;
            a.LastSuspiciousPosition = a.Position;
            string line = !string.IsNullOrEmpty(a.EmoteLine) ? a.EmoteLine : TauntRules.Emote((byte)_rng.Next(TauntRules.EmoteCount));
            TauntEffect.Play(a.Position, line, TauntRules.RevealSeconds, TauntRules.SoundRange, _fxMaterial);
            if (a.IsLocal)
                a.Root.Say(a.Taunts <= TauntRules.MaxRewardedPerMatch ? $"Taunt! +{RewardRules.TauntXp} XP" : "Taunt! (no more points this match)");
            TauntHeard?.Invoke(a.Position);
            return true;
        }

        internal bool TryPaint(SoloActor a)
        {
            int tick = Tick;
            if (a == null || !PaintRules.CanPaint(a.Team, Phase, a.IsOut, a.IsDisguised)) return false;
            if (tick < a.PaintReadyTick) { if (a.IsLocal) a.Root.Say("Paint is cooling down"); return false; }
            if (!DisguisePaint.TrySample(a.Position, out var color)) { if (a.IsLocal) a.Root.Say("Nothing to sample here"); return false; }
            a.PaintReadyTick = tick + Ticks.FromSeconds(PaintRules.CooldownSeconds, TickRate);
            a.Disguise.SetTint(color);
            ProceduralSfx.PlayAt(ProceduralSfx.Scrape, a.Position, 0.5f, 1.4f, 8f);
            if (a.IsLocal) a.Root.Say("Painted to match the ground");
            return true;
        }

        // ---------------- shelters and shoves (IMatchActions) ----------------

        public bool CanBuildShelter => _local != null && ShelterRules.CanBuild(_local.Team, Phase, _local.IsOut, _local.SheltersUsed);
        public int ShelterCharges => _local != null ? ShelterRules.ChargesLeft(_local.SheltersUsed) : 0;
        public float ShelterReady01 => Ready01(_local?.ShelterReadyTick ?? 0, ShelterRules.CooldownSeconds);
        public bool CanShove => _local != null && ShoveRules.CanShove(_local.Team, Phase, _local.IsOut);
        public float ShoveReady01 => Ready01(_local?.ShoveReadyTick ?? 0, ShoveRules.CooldownSeconds);

        public void BuildShelter() => TryBuildShelter(_local, AimYaw(_local));
        public void Shove() => TryShove(_local, AimYaw(_local));

        /// <summary>The player faces where the camera looks; bots face where their body points.</summary>
        public float AimYaw(SoloActor a)
        {
            if (a == null) return 0f;
            if (a.IsLocal && a.Root.Look != null && !(a.Root.Look is BotLook)) return a.Root.Look.Yaw;
            return a.Root.transform.eulerAngles.y;
        }

        private static readonly int[] Picked = new int[ShelterRules.MaxProps];
        private static readonly List<DisguiseProp> Chosen = new List<DisguiseProp>();

        /// <summary>A hider stacks nearby props into a wall facing <paramref name="yaw"/>. Same rules as the online host.</summary>
        public bool TryBuildShelter(SoloActor a, float yaw)
        {
            int tick = Tick;
            ShelterAttempts++;
            if (a == null || !ShelterRules.CanBuild(a.Team, Phase, a.IsOut, a.SheltersUsed)) { LastShelterRefusal = "rules"; return false; }
            if (tick < a.ShelterReadyTick) { LastShelterRefusal = "cooldown"; if (a.IsLocal) a.Root.Say("Shelter is cooling down"); return false; }
            if (a.Shelter != null && a.Shelter.IsStanding) { LastShelterRefusal = "standing"; if (a.IsLocal) a.Root.Say("Your shelter is still up"); return false; }
            PropRegistry.Snapshot(out var positions, out var free);
            int n = ShelterRules.PickProps(a.Position, positions, free, Picked);
            if (n == 0) { LastShelterRefusal = "no props"; if (a.IsLocal) a.Root.Say("Not enough props nearby to build with"); return false; }
            Chosen.Clear();
            for (int i = 0; i < n; i++) Chosen.Add(PropRegistry.Get(Picked[i]));
            if (!Shelter.TryPlace(a.Position, yaw, Chosen, a.Root.gameObject, out var center)) { LastShelterRefusal = "no room"; if (a.IsLocal) a.Root.Say("No room for a shelter here"); return false; }

            a.Shelter = Shelter.Build(center, yaw, Chosen, a.Disguise != null ? a.Disguise.Catalog : null, ShelterRules.DurationSeconds, _actors.IndexOf(a), _fxMaterial);
            a.SheltersUsed++;
            a.ShelterReadyTick = tick + Ticks.FromSeconds(ShelterRules.CooldownSeconds, TickRate);
            a.LastSuspiciousTick = tick; // building is loud: scanners and bots pick it up
            a.LastSuspiciousPosition = a.Position;
            SheltersBuiltTotal++;
            if (a.IsLocal) a.Root.Say($"Shelter up! {ShelterRules.ChargesLeft(a.SheltersUsed)} left");
            ShelterHeard?.Invoke(center);
            return true;
        }

        /// <summary>A seeker shoves what's right in front: hiders get knocked back, shelters fall down.</summary>
        public bool TryShove(SoloActor seeker, float yaw)
        {
            int tick = Tick;
            if (seeker == null || !ShoveRules.CanShove(seeker.Team, Phase, seeker.IsOut)) return false;
            if (tick < seeker.ShoveReadyTick) { if (seeker.IsLocal) seeker.Root.Say("Shove is cooling down"); return false; }
            seeker.ShoveReadyTick = tick + Ticks.FromSeconds(ShoveRules.CooldownSeconds, TickRate);
            ShovesTriedTotal++;
            if (seeker.Animator != null) seeker.Animator.PlayCapture();

            int landed = 0;
            Vector3 eye = seeker.Position + Vector3.up * 1.2f;
            foreach (var h in _actors)
            {
                if (h == seeker || !h.IsActiveHider || tick < h.ShoveImmuneUntilTick) continue;
                if (!ShoveRules.InCone(seeker.Position, yaw, h.Position)) continue;
                if (!HasLineOfSight(eye, h.Position + Vector3.up * 0.5f)) continue; // not through walls (or shelters)
                h.Motor.AddPush(ShoveRules.Knockback(seeker.Position, yaw, h.Position));
                h.ShoveImmuneUntilTick = tick + Ticks.FromSeconds(ShoveRules.ImmunitySeconds, TickRate);
                h.LastSuspiciousTick = tick;
                h.LastSuspiciousPosition = h.Position;
                if (h.IsLocal) h.Root.Say("Shoved!");
                landed++;
            }
            for (int i = Shelter.Active.Count - 1; i >= 0; i--)
            {
                var s = Shelter.Active[i];
                if (s == null || !s.IsStanding) continue;
                if (!ShoveRules.InCone(seeker.Position, yaw, s.Center, ShoveRules.Range + ShelterRules.WallWidth * 0.5f)) continue;
                s.Collapse(knocked: true);
                landed++;
            }
            if (landed > 0) { seeker.Shoves++; ShovesLandedTotal++; }
            ShoveFx.Play(seeker.Position, yaw, landed > 0, _fxMaterial, seeker.EmoteLine);
            if (seeker.IsLocal && landed == 0) seeker.Root.Say("Shoved the air");
            return landed > 0;
        }

        // ---------------- quick chat ----------------

        public void SendChat(byte messageId)
        {
            if (!QuickChat.IsValid(messageId) || _local == null) return;
            Raise(_local, messageId);
            // Bots answer the friendly ones now and then.
            byte reply = messageId == 1 ? (byte)1 : messageId == 8 ? (byte)1 : messageId == 2 || messageId == 101 ? (byte)101 : (byte)0;
            if (reply == 0) return;
            foreach (var a in _actors)
                if (a.Brain != null && _rng.NextDouble() < 0.4) { StartCoroutine(BotSays(a, reply, 0.8f + (float)_rng.NextDouble() * 1.5f)); break; }
        }

        private IEnumerator BotSays(SoloActor a, byte id, float delay)
        {
            yield return new WaitForSeconds(delay);
            Raise(a, id);
        }

        private void Raise(SoloActor a, byte id) =>
            ChatReceived?.Invoke(new ChatLine { Sender = a.Name, MessageId = id, SenderTeam = a.Team, IsLocal = a.IsLocal });

        // ---------------- map authority ----------------

        public void RequestDoor(int doorIndex, bool open)
        {
            if (_director == null || doorIndex < 0 || doorIndex >= _director.Doors.Count) return;
            var d = _director.Doors[doorIndex];
            if (d == null || (!open && d.SwingBlocked())) return;
            d.SetOpen(open);
        }

        public void RequestShrine(int shrineIndex, PlayerRoot by)
        {
            if (_director == null || shrineIndex < 0 || shrineIndex >= _director.Shrines.Count || shrineIndex > 30) return;
            if ((_shrineMask & (1 << shrineIndex)) != 0) return;
            _shrineMask |= 1 << shrineIndex;
            var shrine = _director.Shrines[shrineIndex];
            if (shrine != null) shrine.SetActive(true);
            var a = by != null ? Find(by) : null;
            if (a != null && a.IsActiveHider && Phase != MatchPhase.Results) a.Objectives++;
        }

        // ---------------- IMatchView ----------------

        public bool InMatch => _machine != null && _machine.Phase != MatchPhase.NotStarted;
        public float SecondsLeft => _machine != null ? _machine.RemainingSeconds(Tick) : 0f;
        public MatchOutcome Outcome => _machine != null ? _machine.Outcome : MatchOutcome.Undecided;
        public OutcomeReason Reason => _machine != null ? _machine.Reason : OutcomeReason.None;
        public Team LocalTeam => _local?.Team ?? Team.None;
        public bool LocalCaptured => _local != null && _local.Captured;
        public bool LocalEscaped => _local != null && _local.Escaped;
        public int HidersLeft => Count().HidersRemaining;
        public int HidersTotal => Count().HidersAtStart;
        public string AbilityName => LocalTeam == Team.Seeker ? SeekerAbility : LocalTeam == Team.Hider ? HiderAbility : string.Empty;
        public float AbilityReady01 => Ready01(_local?.AbilityReadyTick ?? 0, LocalTeam == Team.Seeker ? ScanCooldown : BoostCooldown);
        public float CaptureReady01 => Ready01(_local?.CaptureReadyTick ?? 0, CaptureMissCooldown);
        public string SpectatingName => _spectating != null ? _spectating.Name : string.Empty;
        public bool LocalInRestrictedZone => _local != null && !_local.IsOut && _director != null && _director.InRestrictedZone(_local.Position);
        public int ShrinesLit { get { int n = 0, m = _shrineMask; while (m != 0) { n += m & 1; m >>= 1; } return n; } }
        public int ShrinesTotal => _director != null ? _director.Shrines.Count : 0;
        public string LastRewardText => _lastReward;

        public float MapWarningSeconds
        {
            get
            {
                if (_schedule == null) return -1f;
                return _schedule.IsWarning(Tick, _eventsFired - 1, out _, out int ticks) ? ticks / (float)TickRate : -1f;
            }
        }

        /// <summary>Spectators follow seekers only, the same as online.</summary>
        public void SpectateNext()
        {
            SoloActor first = null, next = null;
            bool passed = _spectating == null;
            foreach (var a in _actors)
            {
                if (a.Team != Team.Seeker || a.IsOut) continue;
                if (first == null) first = a;
                if (passed && next == null && a != _spectating) next = a;
                if (a == _spectating) passed = true;
            }
            _spectating = next ?? first;
            if (_camera != null && _local != null && _local.IsOut && _spectating != null) _camera.SetTarget(_spectating.Root.transform);
        }

        public void GetResults(List<ResultRow> into)
        {
            into.Clear();
            foreach (var a in _actors)
                into.Add(new ResultRow { Name = a.Name, Team = a.Team, Captured = a.Captured, Escaped = a.Escaped, Captures = a.Captures, IsLocal = a.IsLocal });
        }

        private sealed class HitDistance : IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new HitDistance();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
