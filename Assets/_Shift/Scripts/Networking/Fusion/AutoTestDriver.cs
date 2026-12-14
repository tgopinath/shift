using System;
using System.Collections;
using System.IO;
using System.Text;
using Shift.Match;
using Shift.Players;
using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>
    /// Two-instance network test, driven by command-line arguments (any build):
    ///   -shiftAutoHost CODE  -shiftResult host.json     host a private room and check the client
    ///   -shiftAutoJoin CODE  -shiftResult client.json   join, move, disguise, ready up
    /// Each instance writes a JSON result and quits. Tools/net-test.sh runs both and checks them.
    /// </summary>
    public sealed class AutoTestDriver : MonoBehaviour
    {
        private string _role, _code, _resultPath;
        private readonly StringBuilder _log = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void MaybeStart()
        {
            string host = Arg("-shiftAutoHost"), join = Arg("-shiftAutoJoin");
            if (host == null && join == null) return;
            var go = new GameObject("AutoTestDriver");
            DontDestroyOnLoad(go);
            var d = go.AddComponent<AutoTestDriver>();
            d._role = host != null ? "host" : "client";
            d._code = host ?? join;
            d._resultPath = Arg("-shiftResult") ?? Path.Combine(Application.persistentDataPath, d._role + ".json");
        }

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        private void Start() => StartCoroutine(_role == "host" ? Host() : Client());

        private void Log(string s)
        {
            string line = $"[{Time.realtimeSinceStartup:0.0}s] {s}";
            _log.AppendLine(line);
            Debug.Log("[SHIFT/AutoTest] " + line);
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

        // ---------------- host ----------------

        private IEnumerator Host()
        {
            var net = FusionNetworkService.Instance;
            var task = net.HostPrivateWithCodeAsync(_code, 4);
            yield return Await(task, 60f);
            bool hosted = task.IsCompleted && task.Result.Ok;
            Log($"host started: {hosted} {(task.IsCompleted ? task.Result.Error : "timeout")}");
            if (!hosted) { Finish(false, "{}"); yield break; }

            yield return WaitUntil(() => NetworkPlayer.All.Count >= 2, 120f);
            Log($"players in room: {NetworkPlayer.All.Count}");
            var remote = Find(local: false);
            if (remote == null) { Finish(false, "{\"reason\":\"client never arrived\"}"); yield break; }
            yield return new WaitForSecondsRealtime(1f);
            Vector3 start = remote.transform.position;
            Log($"client {remote.PlayerId} name '{remote.DisplayName}' at {start}");

            yield return WaitUntil(() => remote.DisguiseId == 1 && (remote.transform.position - start).magnitude > 1.5f, 45f);
            float moved = (remote.transform.position - start).magnitude;
            Log($"client moved {moved:0.00} m, disguise {remote.DisguiseId}");

            // Host readies itself; the client readies on its own side.
            net.SetLocalReady(true);
            yield return WaitUntil(() => net.CanStart(out _), 30f);
            bool canStart = net.CanStart(out var why);
            Log($"can start: {canStart} {why}");
            net.StartMatch();
            yield return WaitUntil(() => SessionState.Instance != null && SessionState.Instance.Phase == LobbyPhase.TeamsAssigned, 10f);
            var local = Find(local: true);
            Log($"teams: host={local?.Team} client={remote.Team}");

            // Record now: the client quits once it has seen the teams, which despawns its player here.
            bool ok = moved > 1.5f && remote.DisguiseId == 1 && canStart && local != null && local.Team != Team.None
                      && remote.Team != Team.None && local.Team != remote.Team;
            string detail = $"{{\"players\":{NetworkPlayer.All.Count},\"clientName\":\"{remote.DisplayName}\",\"clientMoved\":{moved:0.00},\"clientDisguise\":{remote.DisguiseId},\"hostTeam\":\"{local?.Team}\",\"clientTeam\":\"{remote.Team}\"}}";

            // Then check the host handles the client leaving: its player is removed from the room.
            yield return WaitUntil(() => NetworkPlayer.All.Count == 1, 30f);
            bool cleanedUp = NetworkPlayer.All.Count == 1;
            Log($"client left, players now {NetworkPlayer.All.Count}");
            Finish(ok && cleanedUp, detail.TrimEnd('}') + $",\"leaveHandled\":{(cleanedUp ? "true" : "false")}}}");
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
            if (!joined) { Finish(false, "{\"reason\":\"could not join\"}"); yield break; }

            yield return WaitUntil(() => Find(local: true) != null && Find(local: false) != null, 60f);
            var me = Find(local: true);
            var host = Find(local: false);
            Log($"spawned: me={me != null} hostVisible={host != null}");
            if (me == null) { Finish(false, "{\"reason\":\"local player never spawned\"}"); yield break; }
            yield return new WaitForSecondsRealtime(2.5f); // let the scene and the host's view settle

            var collector = FusionNetworkService.Instance.Collector;
            Vector3 start = me.transform.position;
            collector.Override = new RawInput { Move = new Vector2(0f, 0.7f) };
            yield return new WaitForSecondsRealtime(2.0f);
            collector.Override = new RawInput();
            yield return new WaitForSecondsRealtime(0.5f);
            float moved = (me.transform.position - start).magnitude;
            collector.Override = new RawInput { Buttons = PlayerButtons.Disguise, RequestedDisguise = 1 };
            yield return new WaitForSecondsRealtime(0.3f);
            collector.Override = new RawInput();
            yield return WaitUntil(() => me.DisguiseId == 1, 5f);
            Log($"moved {moved:0.00} m, disguise {me.DisguiseId}");

            FusionNetworkService.Instance.SetLocalReady(true);
            yield return WaitUntil(() => SessionState.Instance != null && SessionState.Instance.Phase == LobbyPhase.TeamsAssigned, 60f);
            host = Find(local: false);
            Log($"teams: me={me.Team} host={host?.Team}");
            bool ok = moved > 1.5f && me.DisguiseId == 1 && me.Team != Team.None && host != null && host.Team != Team.None && host.Team != me.Team;
            Finish(ok, $"{{\"moved\":{moved:0.00},\"disguise\":{me.DisguiseId},\"myTeam\":\"{me.Team}\",\"hostTeam\":\"{host?.Team}\",\"roomCode\":\"{FusionNetworkService.Instance.RoomCode}\"}}");
        }

        private void Finish(bool ok, string detail)
        {
            string json = $"{{\"role\":\"{_role}\",\"ok\":{(ok ? "true" : "false")},\"detail\":{detail},\"log\":{Quote(_log.ToString())}}}";
            File.WriteAllText(_resultPath, json);
            Debug.Log("[SHIFT/AutoTest] RESULT " + (ok ? "PASS" : "FAIL"));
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
