using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Shift.Core
{
    /// <summary>
    /// On-device error reporting (brief §15) until Firebase Crashlytics is configured: keeps the last
    /// log lines in memory and, on an unhandled exception, writes a report with device details to
    /// persistent storage (last 5 kept). A Crashlytics adapter can forward the same reports later.
    /// </summary>
    public static class Diagnostics
    {
        public const int KeptReports = 5;
        private const int Breadcrumbs = 60;
        private static readonly Queue<string> Recent = new Queue<string>();
        private static string _dir;
        private static float _lastReportTime = -999f;

        public static string ReportDirectory => _dir ??= Path.Combine(Application.persistentDataPath, "reports");
        public static int ReportsWritten { get; private set; }

        /// <summary>Forwarding hook for a crash backend (e.g. Crashlytics) once it's added.</summary>
        public static event Action<string, string> ExceptionCaptured;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            Application.logMessageReceivedThreaded -= OnLog;
            Application.logMessageReceivedThreaded += OnLog;
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            lock (Recent)
            {
                Recent.Enqueue($"[{DateTime.UtcNow:HH:mm:ss}] {type}: {message}");
                while (Recent.Count > Breadcrumbs) Recent.Dequeue();
            }
            if (type == LogType.Exception) Capture(message, stack);
        }

        /// <summary>Writes a report now. Rate-limited to one every 10 s so a loop can't fill storage.</summary>
        public static string Capture(string message, string stack)
        {
            float now = Time.realtimeSinceStartup;
            if (now - _lastReportTime < 10f) return null;
            _lastReportTime = now;
            try
            {
                Directory.CreateDirectory(ReportDirectory);
                var sb = new StringBuilder();
                sb.AppendLine($"SHIFT {Application.version} on {Application.platform}");
                sb.AppendLine($"Device: {SystemInfo.deviceModel} | {SystemInfo.operatingSystem} | {SystemInfo.systemMemorySize} MB RAM | {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})");
                sb.AppendLine($"Time: {DateTime.UtcNow:O} | Online: {SessionMode.IsOnline}");
                sb.AppendLine().AppendLine("Exception: " + message).AppendLine(stack);
                sb.AppendLine().AppendLine("Recent log:");
                lock (Recent) foreach (var l in Recent) sb.AppendLine(l);
                string path = Path.Combine(ReportDirectory, $"report-{DateTime.UtcNow:yyyyMMdd-HHmmss}.txt");
                File.WriteAllText(path, sb.ToString());
                Prune();
                ReportsWritten++;
                ExceptionCaptured?.Invoke(message, stack);
                return path;
            }
            catch
            {
                return null; // never let reporting crash the game
            }
        }

        private static void Prune()
        {
            var files = Directory.GetFiles(ReportDirectory, "report-*.txt");
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length - KeptReports; i++) File.Delete(files[i]);
        }

        /// <summary>Lets tests reset the rate limit.</summary>
        public static void ResetRateLimit() => _lastReportTime = -999f;
    }
}
