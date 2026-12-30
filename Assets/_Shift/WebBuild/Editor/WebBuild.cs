using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Shift.Editor
{
    /// <summary>
    /// Solo browser build into Builds/Web. WebGL defines SHIFT_SOLO, which leaves out everything that needs Photon:
    /// Unity -batchmode -projectPath . -buildTarget WebGL -executeMethod Shift.Editor.WebBuild.Run -logFile Builds/web.log
    /// The build edits ProjectSettings; don't commit those edits.
    /// </summary>
    public static class WebBuild
    {
        public static void Run()
        {
            bool ok = false;
            try
            {
                PlayerSettings.WebGL.template = "PROJECT:Landscape";
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                PlayerSettings.WebGL.decompressionFallback = false; // vercel.json sends the encoding headers
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
                PlayerSettings.WebGL.dataCaching = true;
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
                PlayerSettings.runInBackground = false;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = "Builds/Web",
                    target = BuildTarget.WebGL,
                    targetGroup = BuildTargetGroup.WebGL,
                });
                ok = report.summary.result == BuildResult.Succeeded;
                Debug.Log($"[Web] {report.summary.result}, {report.summary.totalErrors} errors, {report.summary.totalTime}");
            }
            catch (System.Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
