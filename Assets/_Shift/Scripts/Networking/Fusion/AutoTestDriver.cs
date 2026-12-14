using System;
using System.Collections;
using System.IO;
using System.Text;
using Shift.Match;
using Shift.Movement;
using Shift.Players;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Two-instance network test, driven by command-line arguments (any build):
    ///   -shiftAutoHost CODE -shiftFastMatch -shiftResult host.json
    ///   -shiftAutoJoin CODE -shiftResult client.json
    /// Lobby: join, move, disguise, ready. Match 1 (host is the seeker): the seeker is frozen while
    /// hiding, scans, then catches the disguised hider → seekers win. Match 2: the hider runs to the
    /// gate and escapes when it opens → hiders win. Each instance writes a JSON result and quits.
    /// </summary>
    public sealed class AutoTestDriver : MonoBehaviour
    {
        private string _role, _code, _resultPath;
        private int _expected;
        private readonly StringBuilder _log = new StringBuilder();
        private readonly StringBuilder _detail = new StringBuilder();
        private bool _ok = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void MaybeStart()
        {
            string host = Arg("-shiftAutoHost"), join = Arg("-shiftAutoJoin"), scaleHost = Arg("-shiftScaleHost"), bot = Arg("-shiftBot");
            if (host == null && join == null && scaleHost == null && bot == null) return;
            var go = new GameObject("AutoTestDriver");
            DontDestroyOnLoad(go);
            var d = go.AddComponent<AutoTestDriver>();
            d._role = host != null ? "host" : join != null ? "client" : scaleHost != null ? "scalehost" : "bot";
            d._code = host ?? join ?? scaleHost ?? bot;
            int.TryParse(Arg("-shiftPlayers") ?? "6", out d._expected);
            d._resultPath = Arg("-shiftResult") ?? Path.Combine(Application.persistentDataPath, d._role + ".json");
        }

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        private void Start()
        {
            switch (_role)
            {
                case "host": StartCoroutine(Host()); break;
                case "client": StartCoroutine(Client()); break;
                case "scalehost": StartCoroutine(ScaleHost()); break;
                default: StartCoroutine(Bot()); break;
            }
        }

        // ---------------- scale test: host + bots ----------------

        private IEnumerator ScaleHost()
        {
            var net = FusionNetworkService.Instance;
            var task = net.HostPrivateWithCodeAsync(_code, Mathf.Max(_expected, 2));
            yield return Await(task, 60f);
            Check("hosted", task.IsCompleted && task.Result.Ok);
            if (!task.IsCompleted || !task.Result.Ok) { Finish(); yield break; }

            yield return WaitUntil(() => NetworkPlayer.All.Count >= _expected, 240f);
            Check("allPlayersJoined", NetworkPlayer.All.Count >= _expected, $"{NetworkPlayer.All.Count}/{_expected}");
            net.SetLocalReady(true);
            yield return WaitUntil(() => net.CanStart(out _), 60f);
            Check("allReady", net.CanStart(out var why), why);
            net.StartMatch();
            yield return WaitUntil(() => Phase == MatchPhase.Hiding, 5f);
            int players = NetworkPlayer.All.Count, seekers = 0, hiders = 0;
            foreach (var p in NetworkPlayer.All) { if (p.Team == Team.Seeker) seekers++; else if (p.Team == Team.Hider) hiders++; }
            int expectedSeekers = TeamAllocator.SeekerCount(players, net.Rules.SeekerBands);
            Check("teamsByBand", seekers == expectedSeekers && hiders == players - seekers, $"{players} players: {seekers} seekers, {hiders} hiders");

            float start = Time.realtimeSinceStartup;
            yield return WaitUntil(() => Phase == MatchPhase.Results, 90f);
            Check("matchFinished", Phase == MatchPhase.Results, $"{SessionState.Instance.Outcome} / {SessionState.Instance.Reason} after {Time.realtimeSinceStartup - start:0}s");
            var me = Find(local: true);
            yield return WaitUntil(() => me.RewardsReceived >= 1, 5f);
            Check("hostRewarded", me.RewardsReceived >= 1, me.LastReward.ToString());
            Check("mapEventsFired", SessionState.Instance.MapEventsFired >= 1, $"{SessionState.Instance.MapEventsFired}");
            yield return WaitUntil(() => Phase == MatchPhase.NotStarted, 10f);
            Check("backToLobby", Phase == MatchPhase.NotStarted);
            Log($"fps on host: {1f / Time.smoothDeltaTime:0}");
            yield return new WaitForSecondsRealtime(4f); // let bots record the end
            Finish();
        }

        private IEnumerator Bot()
        {
            var net = FusionNetworkService.Instance;
            bool joined = false;
            float giveUp = Time.realtimeSinceStartup + 180f;
            while (!joined && Time.realtimeSinceStartup < giveUp)
            {
                var task = net.JoinByCodeAsync(_code);
                yield return Await(task, 60f);
                joined = task.IsCompleted && task.Result.Ok;
                if (!joined) yield return new WaitForSecondsRealtime(2f + UnityEngine.Random.value * 3f);
            }
            Check("joined", joined);
            if (!joined) { Finish(); yield break; }
            yield return WaitUntil(() => Find(local: true) != null, 60f);
            var me = Find(local: true);
            Check("spawned", me != null);
            if (me == null) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(2f);
            net.SetLocalReady(true);

            yield return WaitUntil(() => Phase == MatchPhase.Hiding, 240f);
            Check("matchStarted", Phase == MatchPhase.Hiding, $"team {me.Team}");
            Check("sawAllPlayers", NetworkPlayer.All.Count >= _expected, $"{NetworkPlayer.All.Count}/{_expected}");
            if (me.Team == Team.Hider) yield return Press(PlayerButtons.Disguise, (byte)UnityEngine.Random.Range(1, 11));

            // Wander about until the match ends: random direction every 1.5 s, the odd jump or catch.
            var rng = new System.Random(System.Diagnostics.Process.GetCurrentProcess().Id);
            while (Phase != MatchPhase.Results && Phase != MatchPhase.NotStarted)
            {
                if (me.IsOut) { Collector.Override = new RawInput(); yield return new WaitForSecondsRealtime(0.5f); continue; }
                float yaw = (float)rng.NextDouble() * 360f;
                Collector.AimOverride = new Vector2(yaw, 10f);
                var b = PlayerButtons.None;
                if (rng.NextDouble() < 0.2) b |= PlayerButtons.Jump;
                if (me.Team == Team.Seeker && rng.NextDouble() < 0.5) b |= PlayerButtons.Capture;
                Collector.Override = new RawInput { Move = new Vector2(0f, rng.NextDouble() < 0.7 ? 0.8f : 0f), Buttons = b };
                yield return new WaitForSecondsRealtime(1.5f);
            }
            Collector.Override = new RawInput();
            Check("sawResults", Phase == MatchPhase.Results || Phase == MatchPhase.NotStarted);
            yield return WaitUntil(() => me.RewardsReceived >= 1, 8f);
            Check("rewarded", me.RewardsReceived >= 1, me.LastReward.ToString());
            Finish();
        }

        private void Log(string s)
        {
            string line = $"[{Time.realtimeSinceStartup:0.0}s] {s}";
            _log.AppendLine(line);
            Debug.Log("[SHIFT/AutoTest] " + line);
        }

        private void Check(string name, bool pass, string value = null)
        {
            if (!pass) _ok = false;
            if (_detail.Length > 0) _detail.Append(',');
            _detail.Append('"').Append(name).Append("\":").Append(pass ? "true" : "false");
            Log($"CHECK {name}: {(pass ? "pass" : "FAIL")}{(value != null ? " (" + value + ")" : "")}");
        }

        private static IEnumerator Await(System.Threading.Tasks.Task task, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!task.IsCompleted && Time.realtimeSinceStartup < end) yield return null;
        }

        private static IEnumerator WaitUntil(Func<bool> cond, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!cond() && Time.realtimeSinceStartup < end) yield return null;
        }

        private static NetworkPlayer Find(bool local)
        {
            foreach (var p in NetworkPlayer.All)
                if (p != null && p.Object != null && p.Object.IsValid && p.IsLocal == local) return p;
            return null;
        }

        private static MatchPhase Phase => SessionState.Instance != null ? SessionState.Instance.Match : MatchPhase.NotStarted;
        private static LocalInputCollector Collector => FusionNetworkService.Instance.Collector;

        private static IEnumerator Press(PlayerButtons b, byte disguise = 0)
        {
            Collector.Override = new RawInput { Buttons = b, RequestedDisguise = disguise };
            yield return new WaitForSecondsRealtime(0.25f);
            Collector.Override = new RawInput();
            yield return new WaitForSecondsRealtime(0.15f);
        }

        // ---------------- host ----------------

        private IEnumerator Host()
        {
            var net = FusionNetworkService.Instance;
            var task = net.HostPrivateWithCodeAsync(_code, 4);
            yield return Await(task, 60f);
            bool hosted = task.IsCompleted && task.Result.Ok;
            Check("hosted", hosted);
            if (!hosted) { Finish(); yield break; }

            yield return WaitUntil(() => NetworkPlayer.All.Count >= 2, 120f);
            var remote = Find(local: false);
            var me = Find(local: true);
            Check("clientArrived", remote != null && me != null);
            if (remote == null || me == null) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1f);
            Vector3 start = remote.transform.position;

            yield return WaitUntil(() => remote.DisguiseId == 1 && (remote.transform.position - start).magnitude > 1.5f, 45f);
            float moved = (remote.transform.position - start).magnitude;
            Check("lobbySync", moved > 1.5f && remote.DisguiseId == 1, $"moved {moved:0.00} m, disguise {remote.DisguiseId}");

            // Host opens the storage door; the client checks it sees it open.
            SessionState.Instance.RequestDoor(0, true);
            yield return new WaitForSecondsRealtime(0.5f);
            Check("hostDoorOpen", Shift.Maps.MapEventDirector.Instance != null && Shift.Maps.MapEventDirector.Instance.Doors[0].IsOpen);

            // ---- Match 1: host seeks and catches ----
            net.SetLocalReady(true);
            yield return WaitUntil(() => net.CanStart(out _), 30f);
            Check("canStart", net.CanStart(out var why), why);
            net.StartMatch(me.PlayerId);
            yield return WaitUntil(() => Phase == MatchPhase.Hiding, 5f);
            Check("match1Hiding", Phase == MatchPhase.Hiding && me.Team == Team.Seeker && remote.Team == Team.Hider);

            // Seeker frozen while hiders hide.
            Vector3 frozenAt = me.transform.position;
            Collector.Override = new RawInput { Move = new Vector2(0f, 1f) };
            yield return new WaitForSecondsRealtime(1.5f);
            Collector.Override = new RawInput();
            Check("seekerFrozenWhileHiding", (me.transform.position - frozenAt).magnitude < 0.05f);
            Check("hiderDecoySpawned", DecoyProp.Active.Count > 0, $"loadout {remote.HiderLoadout}");
            yield return WaitUntil(() => Phase == MatchPhase.Hunting, 10f);
            Check("huntingStarted", Phase == MatchPhase.Hunting);

            // Seekers can't disguise.
            yield return Press(PlayerButtons.Disguise, 3);
            Check("seekerCannotDisguise", me.DisguiseId == 0);

            // Echo scan near the hider while it shuffles about in disguise (suspicious).
            yield return new WaitForSecondsRealtime(0.6f);
            me.HostTeleport(remote.transform.position + new Vector3(0f, 0.05f, -5f), Quaternion.identity);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Press(PlayerButtons.Ability);
            yield return WaitUntil(() => me.LastScanPings >= 0, 5f);
            Check("echoScanRevealsMovingHider", me.LastScanPings >= 1, $"{me.LastScanPings} pings");

            // Catch: stand 2 m behind the hider, aim at it, press CATCH until it lands (wrong guesses lock out 1.5 s).
            Vector3 target = remote.transform.position;
            me.HostTeleport(target + new Vector3(0f, 0.05f, -2f), Quaternion.identity);
            yield return new WaitForSecondsRealtime(0.5f);
            Vector2 aim = SolveAim(me.transform.position, target + Vector3.up * 0.5f);
            Collector.AimOverride = aim;
            for (int i = 0; i < 6 && !remote.Captured; i++)
            {
                yield return Press(PlayerButtons.Capture);
                yield return WaitUntil(() => remote.Captured, 1.7f);
            }
            Collector.AimOverride = null;
            Check("caughtHider", remote.Captured, $"aim yaw {aim.x:0.0} pitch {aim.y:0.0}");
            yield return WaitUntil(() => Phase == MatchPhase.Results, 5f);
            var s = SessionState.Instance;
            Check("match1SeekersWin", s.Outcome == MatchOutcome.SeekersWin && s.Reason == OutcomeReason.AllHidersCaptured, $"{s.Outcome} {s.Reason}");
            Check("seekerCaptureCount", me.Captures == 1);
            yield return WaitUntil(() => me.RewardsReceived >= 1, 3f);
            Check("hostRewardGranted", me.RewardsReceived >= 1 && me.LastReward.Xp == 50 + 60 + 75 && me.LastReward.Coins == 10 + 5 + 15, me.LastReward.ToString());
            yield return WaitUntil(() => Phase == MatchPhase.NotStarted, 10f);
            Check("backToLobby1", Phase == MatchPhase.NotStarted && !remote.Captured && remote.Team == Team.None);

            // ---- Match 2: hider escapes ----
            yield return new WaitForSecondsRealtime(1f);
            net.SetLocalReady(true);
            yield return WaitUntil(() => net.CanStart(out _), 30f);
            net.StartMatch(me.PlayerId);
            yield return WaitUntil(() => SmokeCloud.Active.Count > 0, 10f);
            Check("hiderSmokeBombSpawned", SmokeCloud.Active.Count > 0);
            yield return WaitUntil(() => Phase == MatchPhase.Escape, 45f);
            Check("mapEventsFired", SessionState.Instance.MapEventsFired >= 2, $"{SessionState.Instance.MapEventsFired} events");
            Check("escapePhase", Phase == MatchPhase.Escape && SessionState.Instance.Gate != null && SessionState.Instance.Gate.IsOpen);
            yield return WaitUntil(() => remote.Escaped || Phase == MatchPhase.Results, 20f);
            Check("hiderEscaped", remote.Escaped);
            yield return WaitUntil(() => Phase == MatchPhase.Results, 5f);
            Check("match2HidersWin", s.Outcome == MatchOutcome.HidersWin && s.Reason == OutcomeReason.HiderEscaped, $"{s.Outcome} {s.Reason}");
            yield return WaitUntil(() => Phase == MatchPhase.NotStarted, 10f);
            Check("backToLobby2", Phase == MatchPhase.NotStarted);

            // Then the client leaves: its player is removed.
            yield return WaitUntil(() => NetworkPlayer.All.Count == 1, 40f);
            Check("leaveHandled", NetworkPlayer.All.Count == 1);
            Finish();
        }

        /// <summary>Yaw/pitch whose third-person camera ray passes closest to the target point.</summary>
        private static Vector2 SolveAim(Vector3 player, Vector3 target)
        {
            float bestYaw = 0f, bestPitch = 0f, best = float.MaxValue;
            float baseYaw = Mathf.Atan2(target.x - player.x, target.z - player.z) * Mathf.Rad2Deg;
            for (float yaw = baseYaw - 25f; yaw <= baseYaw + 25f; yaw += 0.5f)
            for (float pitch = -10f; pitch <= 45f; pitch += 0.5f)
            {
                var ray = AimMath.CameraRay(player, yaw, pitch);
                float d = Vector3.Cross(ray.direction, target - ray.origin).magnitude;
                if (Vector3.Dot(target - ray.origin, ray.direction) > 0f && d < best) { best = d; bestYaw = yaw; bestPitch = pitch; }
            }
            return new Vector2(bestYaw, bestPitch);
        }

        // ---------------- client ----------------

        private IEnumerator Client()
        {
            var net = FusionNetworkService.Instance;
            bool joined = false;
            float giveUp = Time.realtimeSinceStartup + 120f;
            while (!joined && Time.realtimeSinceStartup < giveUp)
            {
                var task = net.JoinByCodeAsync(_code);
                yield return Await(task, 60f);
                joined = task.IsCompleted && task.Result.Ok;
                Log($"join attempt: {joined} {(task.IsCompleted ? task.Result.Error : "timeout")}");
                if (!joined) yield return new WaitForSecondsRealtime(3f);
            }
            Check("joined", joined);
            if (!joined) { Finish(); yield break; }

            yield return WaitUntil(() => Find(local: true) != null && Find(local: false) != null, 60f);
            var me = Find(local: true);
            Check("spawned", me != null);
            if (me == null) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(2.5f);
            Collector.AimOverride = new Vector2(0f, 10f); // face north, deterministic

            // Lobby: move and disguise.
            Vector3 start = me.transform.position;
            Collector.Override = new RawInput { Move = new Vector2(0f, 0.7f) };
            yield return new WaitForSecondsRealtime(2.0f);
            Collector.Override = new RawInput();
            yield return new WaitForSecondsRealtime(0.5f);
            float moved = (me.transform.position - start).magnitude;
            yield return Press(PlayerButtons.Disguise, 1);
            yield return WaitUntil(() => me.DisguiseId == 1, 5f);
            Check("lobbyMoveAndDisguise", moved > 1.5f && me.DisguiseId == 1, $"moved {moved:0.00} m");

            yield return WaitUntil(() => Shift.Maps.MapEventDirector.Instance != null && Shift.Maps.MapEventDirector.Instance.Doors[0].IsOpen, 20f);
            Check("sawHostOpenDoor", Shift.Maps.MapEventDirector.Instance.Doors[0].IsOpen);

            // Pick Decoy as the hider ability (Smoke → Decoy).
            FusionNetworkService.Instance.CycleLocalAbility(Team.Hider);
            yield return WaitUntil(() => me.HiderLoadout == Shift.Abilities.AbilityKind.Decoy, 5f);
            Check("loadoutDecoy", me.HiderLoadout == Shift.Abilities.AbilityKind.Decoy);

            // ---- Match 1: hide as a barrel and stay still ----
            net.SetLocalReady(true);
            yield return WaitUntil(() => Phase == MatchPhase.Hiding, 60f);
            Check("match1HiderRole", me.Team == Team.Hider);
            yield return Press(PlayerButtons.Ability); // decoy
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Press(PlayerButtons.Disguise, 1); // disguises reset at match start
            yield return WaitUntil(() => me.DisguiseId == 1, 3f);
            Check("hiderDisguisedInMatch", me.DisguiseId == 1);
            yield return WaitUntil(() => Phase == MatchPhase.Hunting, 10f);
            Collector.Override = new RawInput { Move = new Vector2(0.6f, 0f) }; // shuffle sideways in disguise
            yield return new WaitForSecondsRealtime(1.2f);
            Collector.Override = new RawInput();
            yield return WaitUntil(() => me.Captured || Phase == MatchPhase.Results, 40f);
            Check("sawSelfCaught", me.Captured);
            yield return WaitUntil(() => Phase == MatchPhase.Results, 5f);
            Check("sawSeekersWin", SessionState.Instance.Outcome == MatchOutcome.SeekersWin);
            yield return WaitUntil(() => me.RewardsReceived >= 1, 5f);
            Check("clientRewardMatch1", me.RewardsReceived >= 1 && me.LastReward.Xp == 50 && me.LastReward.Coins == 10, me.LastReward.ToString());
            yield return WaitUntil(() => Phase == MatchPhase.NotStarted, 10f);
            Check("revivedInLobby", !me.Captured && me.Team == Team.None);

            // Back to Smoke Bomb for match 2 (Decoy → Speed Boost → Smoke Bomb).
            FusionNetworkService.Instance.CycleLocalAbility(Team.Hider);
            yield return WaitUntil(() => me.HiderLoadout == Shift.Abilities.AbilityKind.SpeedBoost, 5f);
            FusionNetworkService.Instance.CycleLocalAbility(Team.Hider);
            yield return WaitUntil(() => me.HiderLoadout == Shift.Abilities.AbilityKind.SmokeBomb, 5f);
            Check("loadoutBackToSmoke", me.HiderLoadout == Shift.Abilities.AbilityKind.SmokeBomb);

            // ---- Match 2: run to the gate and escape when it opens ----
            net.SetLocalReady(true);
            yield return WaitUntil(() => Phase == MatchPhase.Hiding, 30f);
            yield return Press(PlayerButtons.Ability); // smoke bomb
            Collector.Override = new RawInput { Move = new Vector2(0f, 1f) }; // run north up the street
            yield return WaitUntil(() => Phase == MatchPhase.Escape, 45f);
            var director = Shift.Maps.MapEventDirector.Instance;
            yield return new WaitForSecondsRealtime(0.3f);
            Check("mapEventsAppliedOnClient", director != null && director.Applied == SessionState.Instance.MapEventsFired && director.Applied >= 2,
                director != null ? $"{director.Applied} applied / {SessionState.Instance.MapEventsFired} fired" : "no director");
            yield return WaitUntil(() => me.Escaped || Phase == MatchPhase.Results, 15f);
            Collector.Override = new RawInput();
            Check("escaped", me.Escaped, $"z {me.transform.position.z:0.0}");
            yield return WaitUntil(() => Phase == MatchPhase.Results, 5f);
            Check("sawHidersWin", SessionState.Instance.Outcome == MatchOutcome.HidersWin);
            yield return WaitUntil(() => me.RewardsReceived >= 2, 5f);
            Check("clientRewardMatch2", me.RewardsReceived >= 2 && me.LastReward.Xp == 50 + 100 + 150 + 75 && me.LastReward.Coins == 10 + 10 + 15, me.LastReward.ToString());
            yield return WaitUntil(() => Phase == MatchPhase.NotStarted, 10f);
            Finish();
        }

        private void Finish()
        {
            string json = $"{{\"role\":\"{_role}\",\"ok\":{(_ok ? "true" : "false")},\"detail\":{{{_detail}}},\"log\":{Quote(_log.ToString())}}}";
            File.WriteAllText(_resultPath, json);
            Debug.Log("[SHIFT/AutoTest] RESULT " + (_ok ? "PASS" : "FAIL"));
            StartCoroutine(Quit());
        }

        private static IEnumerator Quit()
        {
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(0);
        }

        private static string Quote(string s) =>
            "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") + "\"";
    }
}
