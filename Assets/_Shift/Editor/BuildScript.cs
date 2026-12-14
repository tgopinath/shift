using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Shift.Editor
{
    /// <summary>Batch-mode builds. See Tools/unity.sh.</summary>
    public static class BuildScript
    {
        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        [MenuItem("SHIFT/Build/Android Development APK")]
        public static void BuildAndroidDevApk() => BuildAndroid(development: true);

        [MenuItem("SHIFT/Build/macOS Standalone (multiplayer testing)")]
        public static void BuildMac()
        {
            string path = Path.Combine(ProjectRoot, "Builds", "Mac", "SHIFT.app");
            Run(new BuildPlayerOptions
            {
                scenes = Scenes(),
                locationPathName = path,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.Development,
            });
        }

        public static void BuildAndroid(bool development)
        {
            ShiftProjectSetup.ApplyPlayerSettings();
            EditorUserBuildSettings.buildAppBundle = false;
            string suffix = development ? "-dev" : string.Empty;
            string path = Path.Combine(ProjectRoot, "Builds", "Android", $"SHIFT-{PlayerSettings.bundleVersion}{suffix}.apk");
            Run(new BuildPlayerOptions
            {
                scenes = Scenes(),
                locationPathName = path,
                target = BuildTarget.Android,
                options = development ? BuildOptions.Development : BuildOptions.None,
            });
        }

        private static string[] Scenes()
        {
            var list = Array.ConvertAll(EditorBuildSettings.scenes, s => s.path);
            if (list.Length == 0) throw new InvalidOperationException("No scenes in Build Settings. Run SHIFT ▸ Setup Project first.");
            return list;
        }

        private static void Run(BuildPlayerOptions options)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(options.locationPathName));
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[SHIFT] Build {s.result}: {s.outputPath} ({s.totalSize / (1024f * 1024f):0.0} MB, {s.totalErrors} errors, {s.totalTime})");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
