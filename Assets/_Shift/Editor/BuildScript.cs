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

        /// <summary>Non-development APK for direct download (sideloading). Signed with Unity's debug key until an upload key exists.</summary>
        [MenuItem("SHIFT/Build/Android Release APK")]
        public static void BuildAndroidReleaseApk() => BuildAndroid(development: false);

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

        /// <summary>
        /// Release Android App Bundle for Google Play. Signs with the upload key from SHIFT_KEYSTORE_PATH,
        /// SHIFT_KEYSTORE_PASS, SHIFT_KEY_ALIAS and SHIFT_KEY_PASS; without them it falls back to the debug
        /// key and says so in the file name (Play would reject that build).
        /// </summary>
        [MenuItem("SHIFT/Build/Android Release AAB")]
        public static void BuildAndroidReleaseAab()
        {
            ShiftProjectSetup.ApplyPlayerSettings();
            EditorUserBuildSettings.buildAppBundle = true;
            PlayerSettings.Android.splitApplicationBinary = false;
            string ks = System.Environment.GetEnvironmentVariable("SHIFT_KEYSTORE_PATH");
            bool signed = !string.IsNullOrEmpty(ks) && File.Exists(ks);
            PlayerSettings.Android.useCustomKeystore = signed;
            if (signed)
            {
                PlayerSettings.Android.keystoreName = ks;
                PlayerSettings.Android.keystorePass = System.Environment.GetEnvironmentVariable("SHIFT_KEYSTORE_PASS");
                PlayerSettings.Android.keyaliasName = System.Environment.GetEnvironmentVariable("SHIFT_KEY_ALIAS");
                PlayerSettings.Android.keyaliasPass = System.Environment.GetEnvironmentVariable("SHIFT_KEY_PASS");
            }
            else Debug.LogWarning("[SHIFT] No upload key in SHIFT_KEYSTORE_* environment variables: signing with the DEBUG key. Google Play will reject this AAB.");

            string name = $"SHIFT-{PlayerSettings.bundleVersion}{(signed ? "" : "-unsigned-debugkey")}.aab";
            string path = Path.Combine(ProjectRoot, "Builds", "Android", name);
            try
            {
                Run(new BuildPlayerOptions { scenes = Scenes(), locationPathName = path, target = BuildTarget.Android, options = BuildOptions.None });
            }
            finally
            {
                // Don't leave passwords in ProjectSettings (they would be committed).
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystorePass = string.Empty;
                PlayerSettings.Android.keyaliasPass = string.Empty;
                PlayerSettings.Android.keystoreName = string.Empty;
                PlayerSettings.Android.keyaliasName = string.Empty;
                EditorUserBuildSettings.buildAppBundle = false;
                AssetDatabase.SaveAssets();
            }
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
