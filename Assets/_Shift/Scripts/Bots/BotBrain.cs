using System.Collections.Generic;
using Shift.Core;
using Shift.Disguise;
using Shift.Match;
using Shift.Players;
using UnityEngine;
using UnityEngine.AI;

namespace Shift.Bots
{
    /// <summary>A bot's "camera": it moves in world space, so yaw stays 0 and it never looks around.</summary>
    public sealed class BotLook : IPlayerLook
    {
        public Transform Body;
        public float Yaw => 0f;
        public float Pitch => 0f;
        public void ApplyLookDelta(Vector2 deltaDegrees) { }
        public Ray AimRay => Body != null ? new Ray(Body.position + Vector3.up * 1.5f, Body.forward) : new Ray(Vector3.zero, Vector3.forward);
    }

    /// <summary>
    /// AI for a solo-match bot. It drives the same <see cref="PlayerRoot"/> systems as a person (it is
    /// just another input source), walks the baked NavMesh with <see cref="NavMesh.CalculatePath"/>,
    /// and asks the solo match for anything the rules decide (catching, taunts, paint, abilities).
    /// Hiders run to a prop, copy it next to it, sometimes paint and taunt, and break for the gate when
    /// it opens. Seekers patrol likely hiding spots, chase anyone they see moving, follow taunts and
    /// scan pings, and grab at props that look off (sometimes wrongly). Thinking runs five times a
    /// second; paths are recomputed only when the goal changes or the bot gets stuck.
    /// </summary>
    public sealed class BotBrain : IPlayerInputSource
    {
        private enum Mode { Idle, GoHide, Hidden, Relocate, Escape, Patrol, Investigate, Chase }

        private readonly SoloMatch _m;
        private SoloActor _a;
        private readonly NavMeshPath _path = new NavMeshPath();
        private readonly Vector3[] _corners = new Vector3[32];
        private readonly List<Vector3> _leads = new List<Vector3>();
        private int _cornerCount, _corner;
        private bool _moving, _run;
        private float _arrive = 0.45f;
        private Vector3 _goal;
        private Mode _mode;
        private byte _hideId, _requested;
        private int _disguiseTries;
        private bool _pressDisguise, _pressJump, _pressInteract;
        private float _nextThink, _modeUntil, _hiddenSince, _nextTauntRoll, _nextChaseRepath;
        private float _stuckSince;
        private Vector3 _stuckPos;
        private int _stuckCount;
        private bool _painted, _willEscape, _escaping;
        private float _escapeAt = -1f;
        private SoloActor _chase;
        private float _nextShelterRoll, _shelterJudgeAt = -1f, _nextShoveRoll;
        private bool _judgingShelter;

        public BotLook Look { get; } = new BotLook();
        public Vector3 Goal => _goal;
        public bool HasGoal => _mode == Mode.GoHide || _mode == Mode.Hidden || _mode == Mode.Relocate;

        public BotBrain(SoloMatch match)
        {
            _m = match;
            _m.TauntHeard += OnTaunt;
            _m.ShelterHeard += OnShelterHeard;
        }

        public void Bind(SoloActor actor)
        {
            _a = actor;
            Look.Body = actor.Root.transform;
        }

        public void ResetForRound()
        {
            _mode = Mode.Idle;
            _moving = _run = false;
            _leads.Clear();
            _chase = null;
            _painted = _escaping = false;
            _disguiseTries = 0;
            _pressDisguise = _pressJump = _pressInteract = false;
            _willEscape = Roll(0.75f);
            _escapeAt = -1f;
            _stuckCount = 0;
            _judgingShelter = false;
            _shelterJudgeAt = -1f;
            _nextShelterRoll = _nextShoveRoll = 0f;
            _nextThink = Time.time + Range(0.1f, 0.6f);
        }

        // ---------------- input ----------------

        public RawInput Read()
        {
            var raw = new RawInput();
            if (_a == null || _a.IsOut) return raw;
            if (_pressDisguise) { raw.Buttons |= PlayerButtons.Disguise; raw.RequestedDisguise = _requested; _pressDisguise = false; }
            if (_pressJump) { raw.Buttons |= PlayerButtons.Jump; _pressJump = false; }
            if (_pressInteract) { raw.Buttons |= PlayerButtons.Interact; _pressInteract = false; }
            if (_moving)
            {
                raw.Move = Steer();
                if (_run) raw.Buttons |= PlayerButtons.Run;
            }
            return raw;
        }

        private Vector2 Steer()
        {
            Vector3 pos = _a.Position;
            while (_corner < _cornerCount)
            {
                Vector3 d = _corners[_corner] - pos;
                d.y = 0f;
                float reach = _corner == _cornerCount - 1 ? _arrive : 0.35f;
                if (d.magnitude > reach) break;
                _corner++;
            }
            if (_corner >= _cornerCount) { _moving = false; return Vector2.zero; }
            Vector3 dir = _corners[_corner] - pos;
            dir.y = 0f;
            dir.Normalize();
            float speed = _run ? 1f : 0.65f;
            return new Vector2(dir.x, dir.z) * speed;
        }

        private bool GoTo(Vector3 target, bool run, float arrive = 0.45f)
        {
            _run = run;
            _arrive = arrive;
            _goal = target;
            Vector3 from = _a.Position;
            if (NavMesh.SamplePosition(from, out var me, 1.5f, NavMesh.AllAreas)) from = me.position;
            if (NavMesh.SamplePosition(target, out var hit, 2f, NavMesh.AllAreas)) target = hit.position;
            if (!NavMesh.CalculatePath(from, target, NavMesh.AllAreas, _path) || _path.status == NavMeshPathStatus.PathInvalid)
            {
                _moving = false;
                return false;
            }
            _cornerCount = _path.GetCornersNonAlloc(_corners);
            _corner = _cornerCount > 1 ? 1 : 0;
            _moving = _cornerCount > 0;
            _stuckSince = Time.time;
            _stuckPos = _a.Position;
            return _moving;
        }

        private void Stop() => _moving = false;

        // ---------------- thinking ----------------

        public void Think(int tick)
        {
            if (_a != null && _a.Team == Team.Hider) JudgeShelter(); // also after being caught: that's a failed shelter
            if (_a == null || _a.IsOut || Time.time < _nextThink) return;
            _nextThink = Time.time + 0.2f + Range(0f, 0.05f);
            var phase = _m.Phase;
            if (_a.Team == Team.Hider) ThinkHider(phase, tick);
            else if (_a.Team == Team.Seeker) ThinkSeeker(phase, tick);
            CheckStuck();
        }

        private void ThinkHider(MatchPhase phase, int tick)
        {
            if (phase == MatchPhase.Results || phase == MatchPhase.NotStarted) { Stop(); return; }
            if ((phase == MatchPhase.Hunting || phase == MatchPhase.Escape) && MaybeBuildShelter(tick)) return;

            if (phase == MatchPhase.Escape && _willEscape)
            {
                if (_escapeAt < 0f) _escapeAt = Time.time + Range(0f, 12f);
                if (Time.time >= _escapeAt)
                {
                    HeadForGate();
                    return;
                }
            }

            switch (_mode)
            {
                case Mode.Idle:
                    ChooseHideSpot(null, phase == MatchPhase.Hiding);
                    break;
                case Mode.GoHide:
                    if (_moving) break;
                    if (_a.IsDisguised) { _mode = Mode.Hidden; _hiddenSince = Time.time; break; }
                    if (Time.time < _modeUntil) break;
                    if (_disguiseTries < 4)
                    {
                        _requested = _disguiseTries == 0 ? _hideId : RandomDisguiseId();
                        _pressDisguise = true;
                        _disguiseTries++;
                        _modeUntil = Time.time + 0.7f;
                    }
                    else ChooseHideSpot(null, phase == MatchPhase.Hiding);
                    break;
                case Mode.Relocate:
                    if (_moving) break;
                    _mode = Mode.Hidden;
                    _hiddenSince = Time.time;
                    _painted = false;
                    break;
                case Mode.Hidden:
                    if (!_a.IsDisguised) { _mode = Mode.GoHide; _disguiseTries = 0; _modeUntil = 0f; break; }
                    if (!_painted && Time.time > _hiddenSince + 1.5f)
                    {
                        _painted = true;
                        if (Roll(0.6f)) _m.TryPaint(_a);
                    }
                    if (phase != MatchPhase.Hunting && phase != MatchPhase.Escape) break;
                    var seeker = NearestSeeker(out float d);
                    if (seeker != null && d < 2.2f && Roll(0.2f))
                    {
                        ChooseHideSpot(seeker.Position, false); // nervous: slide away, still disguised
                        _mode = Mode.Relocate;
                        break;
                    }
                    if (Time.time >= _nextTauntRoll)
                    {
                        _nextTauntRoll = Time.time + 6f;
                        if (d > 12f && Roll(0.15f)) _m.TryTaunt(_a);
                    }
                    break;
            }
        }

        // ---------------- shelters (hider) ----------------

        /// <summary>
        /// Builds a wall between this hider and a seeker who can see them and is closing in. A disguised,
        /// unnoticed hider doesn't (the wall would give it away); an exposed or running one does.
        /// </summary>
        private bool MaybeBuildShelter(int tick)
        {
            if (Time.time < _nextShelterRoll || _a.SheltersUsed >= ShelterRules.ChargesPerMatch || tick < _a.ShelterReadyTick) return false;
            _nextShelterRoll = Time.time + 0.6f;
            var seeker = NearestSeeker(out float d);
            if (seeker == null || d > 10f || d < 1.6f) return false;
            Vector3 eye = seeker.Position + Vector3.up * 1.5f;
            if (!SoloMatch.HasLineOfSight(eye, _a.Position + Vector3.up * 0.6f)) return false;
            bool exposed = !_a.IsDisguised || _a.IsMoving || _escaping;
            float chance = exposed ? 0.7f : 0.12f;
            if (!Roll(UsageLearner.Shelters.Chance(chance))) return false;
            Vector3 to = seeker.Position - _a.Position;
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            // Straight at the seeker if there's room, else a little to either side (still in the way).
            if (!_m.TryBuildShelter(_a, yaw) && !_m.TryBuildShelter(_a, yaw - 40f) && !_m.TryBuildShelter(_a, yaw + 40f)) return false;
            _judgingShelter = true;
            _shelterJudgeAt = Time.time + ShelterRules.DurationSeconds;
            if (!_escaping && _a.IsDisguised) { ChooseHideSpot(seeker.Position, true); _mode = Mode.Relocate; } // slip away behind it
            return true;
        }

        /// <summary>Called when this bot is caught or escapes (it stops thinking): settles a pending shelter.</summary>
        internal void OnOut() => JudgeShelter();

        /// <summary>A shelter worked if this hider was still free when it came down.</summary>
        private void JudgeShelter()
        {
            if (!_judgingShelter) return;
            bool knocked = _a.Shelter == null || !_a.Shelter.IsStanding;
            if (Time.time < _shelterJudgeAt && !knocked && !_a.IsOut) return;
            bool survived = !_a.IsOut && Time.time >= _shelterJudgeAt - 0.25f;
            UsageLearner.Shelters.Record(survived);
            _judgingShelter = false;
        }

        private void HeadForGate()
        {
            var gate = _m.Gate;
            if (gate == null || gate.Zone == null) return;
            if (!_escaping)
            {
                _escaping = true;
                if (_a.IsDisguised) { _requested = 0; _pressDisguise = true; } // turn back to run
            }
            if (!_moving)
            {
                var zone = gate.Zone;
                GoTo(zone.transform.TransformPoint(zone.center), !_a.IsDisguised, 0.3f);
            }
        }

        private void ThinkSeeker(MatchPhase phase, int tick)
        {
            if (phase != MatchPhase.Hunting && phase != MatchPhase.Escape) { Stop(); return; }

            if (tick >= _a.AbilityReadyTick && Roll(0.08f)) _m.UseAbility(_a);
            if (MaybeShove(tick)) return;

            Vector3 eye = _a.Position + Vector3.up * 1.5f;
            int memory = Ticks.FromSeconds(SoloMatch.SuspicionMemory, SoloMatch.TickRate);
            SoloActor spotted = null;
            float bestScore = 0f;
            foreach (var h in _m.Actors)
            {
                if (!h.IsActiveHider) continue;
                float d = Flat(h.Position - _a.Position);
                if (d > 16f) continue;
                if (!SoloMatch.HasLineOfSight(eye, h.Position + Vector3.up * 0.6f)) continue;
                float score = 0f;
                if (!h.IsDisguised && d < 14f) score = 100f - d;
                else if (h.IsDisguised && h.IsMoving && d < 10f) score = 50f - d;
                else if (h.IsDisguised && d < SoloMatch.CaptureRange - 0.2f)
                {
                    // Still props right next to the seeker: grab if it looks off.
                    float p = 0.07f;
                    if (h.SuspiciousWithin(tick, memory)) p += 0.25f;
                    if (h.Disguise.IsPainted) p *= 0.6f;
                    if (Roll(p)) { _m.BotGrab(_a, h, h.Position); return; }
                }
                if (score > bestScore) { bestScore = score; spotted = h; }
            }

            if (spotted != null)
            {
                _chase = spotted;
                _mode = Mode.Chase;
                if (Flat(spotted.Position - _a.Position) <= SoloMatch.CaptureRange - 0.4f) { _m.BotGrab(_a, spotted, spotted.Position); return; }
                if (!_moving || Time.time >= _nextChaseRepath)
                {
                    _nextChaseRepath = Time.time + 0.5f;
                    GoTo(spotted.Position, true, 0.3f);
                }
                return;
            }
            if (_mode == Mode.Chase)
            {
                // Lost sight: check where they were last.
                if (_chase != null && !_chase.IsOut) AddLead(_chase.Position);
                _chase = null;
                _mode = Mode.Patrol;
                Stop();
            }

            // Wrong guesses now and then: grabbing a real prop wastes the catch.
            if (Roll(0.012f))
            {
                foreach (var p in _m.Props)
                {
                    if (p == null || !p.gameObject.activeInHierarchy) continue;
                    if (Flat(p.transform.position - _a.Position) < 2.4f) { _m.BotGrab(_a, null, p.transform.position); break; }
                }
            }

            if (_moving) return;
            if (_leads.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < _leads.Count; i++)
                    if ((_leads[i] - _a.Position).sqrMagnitude < (_leads[best] - _a.Position).sqrMagnitude) best = i;
                var lead = _leads[best];
                _leads.RemoveAt(best);
                _mode = Mode.Investigate;
                if (GoTo(lead, true, 1.2f)) return;
            }

            _mode = Mode.Patrol;
            var gate = _m.Gate;
            if (phase == MatchPhase.Escape && gate != null && Roll(0.5f))
            {
                GoTo(gate.transform.position + new Vector3(Range(-4f, 4f), 0f, -Range(2f, 7f)), Roll(0.5f), 0.8f);
                return;
            }
            if (_m.Props.Count > 0 && Roll(0.65f))
            {
                var p = _m.Props[_m.Random.Next(_m.Props.Count)];
                if (p != null) { GoTo(p.transform.position + Ring(1.6f), Roll(0.3f), 0.8f); return; }
            }
            if (RandomNavPoint(out var pt)) GoTo(pt, Roll(0.3f), 0.8f);
        }

        // ---------------- shoves (seeker) ----------------

        /// <summary>
        /// Shoves a shelter down when it's in reach (always worth it: it's hiding someone), or a still prop
        /// that has been acting suspiciously (a hider slides, a real prop doesn't). How keen the bot is
        /// on the second depends on how often shoves have paid off.
        /// </summary>
        private bool MaybeShove(int tick)
        {
            if (Time.time < _nextShoveRoll || tick < _a.ShoveReadyTick) return false;
            _nextShoveRoll = Time.time + 0.4f;
            foreach (var s in Shelter.Active)
            {
                if (s == null || !s.IsStanding) continue;
                Vector3 to = s.Center - _a.Position;
                to.y = 0f;
                if (to.magnitude > ShoveRules.Range + 0.6f) continue;
                float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                bool landed = _m.TryShove(_a, yaw);
                UsageLearner.Shoves.Record(landed);
                return true;
            }
            int memory = Ticks.FromSeconds(SoloMatch.SuspicionMemory, SoloMatch.TickRate);
            foreach (var h in _m.Actors)
            {
                if (!h.IsActiveHider || !h.IsDisguised || h.IsMoving) continue;
                Vector3 to = h.Position - _a.Position;
                to.y = 0f;
                if (to.magnitude > ShoveRules.Range - 0.3f || to.magnitude < 0.5f) continue;
                if (!h.SuspiciousWithin(tick, memory * 2)) continue;
                if (!Roll(UsageLearner.Shoves.Chance(0.35f))) continue;
                float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                bool landed = _m.TryShove(_a, yaw);
                UsageLearner.Shoves.Record(landed);
                if (landed) { _chase = h; _mode = Mode.Chase; GoTo(h.Position, true, 0.3f); }
                return true;
            }
            return false;
        }

        private void OnShelterHeard(Vector3 at)
        {
            if (_a == null || _a.Team != Team.Seeker || _a.IsOut) return;
            if (Flat(at - _a.Position) > 24f) return;
            AddLead(at);
            if (_mode != Mode.Chase) Stop();
        }

        // ---------------- helpers ----------------

        private void ChooseHideSpot(Vector3? awayFrom, bool run)
        {
            var catalog = _a.Disguise != null ? _a.Disguise.Catalog : null;
            var props = _m.Props;
            for (int attempt = 0; attempt < 14 && props.Count > 0; attempt++)
            {
                var p = props[_m.Random.Next(props.Count)];
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                var def = catalog != null ? catalog.Get(p.DisguiseId) : null;
                if (def == null) continue;
                Vector3 at = p.transform.position;
                if (awayFrom.HasValue && Flat(at - awayFrom.Value) < 6f) continue;
                if (TakenByAnother(at)) continue;
                Vector3 spot = at + Ring(0.9f + Mathf.Max(def.size.x, def.size.z) * 0.6f);
                if (!NavMesh.SamplePosition(spot, out var hit, 1f, NavMesh.AllAreas)) continue;
                if (!GoTo(hit.position, run, 0.35f)) continue;
                _hideId = def.id;
                _mode = Mode.GoHide;
                _disguiseTries = 0;
                _modeUntil = 0f;
                return;
            }
            if (RandomNavPoint(out var pt) && GoTo(pt, run, 0.35f))
            {
                _hideId = RandomDisguiseId();
                _mode = Mode.GoHide;
                _disguiseTries = 0;
            }
        }

        private bool TakenByAnother(Vector3 spot)
        {
            foreach (var other in _m.Actors)
            {
                if (other == _a || other.Brain == null || other.Team != Team.Hider || !other.Brain.HasGoal) continue;
                if (Flat(other.Brain.Goal - spot) < 2.5f) return true;
            }
            return false;
        }

        private byte RandomDisguiseId()
        {
            var catalog = _a.Disguise != null ? _a.Disguise.Catalog : null;
            if (catalog == null || catalog.disguises.Count == 0) return 1;
            var def = catalog.disguises[_m.Random.Next(catalog.disguises.Count)];
            return def != null ? def.id : (byte)1;
        }

        private SoloActor NearestSeeker(out float distance)
        {
            SoloActor best = null;
            distance = float.MaxValue;
            foreach (var s in _m.Actors)
            {
                if (!s.IsActiveSeeker) continue;
                float d = Flat(s.Position - _a.Position);
                if (d < distance) { distance = d; best = s; }
            }
            return best;
        }

        private void CheckStuck()
        {
            if (!_moving) { _stuckSince = Time.time; _stuckPos = _a.Position; return; }
            if (Time.time - _stuckSince < 1.5f) return;
            bool stuck = Flat(_a.Position - _stuckPos) < 0.3f;
            _stuckSince = Time.time;
            _stuckPos = _a.Position;
            if (!stuck) { _stuckCount = 0; return; }
            _stuckCount++;
            var interactor = _a.Root.GetComponent<Interactor>();
            if (interactor != null && interactor.Current != null) _pressInteract = true; // probably a closed door
            else _pressJump = true;
            if (_stuckCount >= 3)
            {
                _stuckCount = 0;
                Stop();
                if (_mode == Mode.GoHide || _mode == Mode.Relocate) ChooseHideSpot(null, false);
            }
            else GoTo(_goal, _run, _arrive);
        }

        internal void OnScan(Vector3[] pings, int count)
        {
            for (int i = 0; i < count; i++) AddLead(pings[i]);
            if (count > 0) Stop(); // re-plan towards the nearest ping
        }

        private void OnTaunt(Vector3 at)
        {
            if (_a == null || _a.Team != Team.Seeker || _a.IsOut) return;
            if (Flat(at - _a.Position) > Shift.Match.TauntRules.SoundRange) return;
            AddLead(at);
            if (_mode != Mode.Chase) Stop();
        }

        private void AddLead(Vector3 p)
        {
            if (_leads.Count >= 6) _leads.RemoveAt(0);
            _leads.Add(p);
        }

        private bool RandomNavPoint(out Vector3 point)
        {
            for (int i = 0; i < 6; i++)
            {
                var guess = new Vector3(Range(-20f, 20f), 0.5f, Range(-20f, 20f));
                if (NavMesh.SamplePosition(guess, out var hit, 4f, NavMesh.AllAreas)) { point = hit.position; return true; }
            }
            point = _a.Position;
            return false;
        }

        private Vector3 Ring(float radius)
        {
            float a = Range(0f, Mathf.PI * 2f);
            return new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
        }

        private static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }

        private bool Roll(float p) => _m.Random.NextDouble() < p;
        private float Range(float a, float b) => a + (float)_m.Random.NextDouble() * (b - a);
    }
}
