using System;
using System.Collections.Concurrent;
using UnityEngine;

namespace Shift.Cloud
{
    /// <summary>
    /// Google sign-in on Android through the shared Baniantree component (Credential Manager, master copy
    /// in android-wrappers/shared/signin, here in Plugins/Android/BaniantreeSignIn.androidlib). It returns
    /// a Google ID token for the gopinath-apps web client, which Firebase Auth exchanges for the account.
    /// Works only when the app's package name and signing SHA-1 are registered in the Firebase project.
    /// Elsewhere (Editor, WebGL, iOS) it is unavailable and the menus say so.
    /// </summary>
    public static class GoogleSignInBridge
    {
        private static readonly ConcurrentQueue<Action> MainThread = new ConcurrentQueue<Action>();

        public static bool Available =>
#if UNITY_ANDROID && !UNITY_EDITOR
            true;
#else
            false;
#endif

        /// <summary>Runs callbacks the Java side queued (call from Update on the main thread).</summary>
        public static void Pump()
        {
            while (MainThread.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>The "Link Google" button: shows Google's account sheet.</summary>
        public static void Ask(Action<string, string> done) => Call("ask", done);

        /// <summary>At start: someone who used Google here before is signed in without a tap; nobody new is prompted.</summary>
        public static void AutoReturning(Action<string, string> done) => Call("autoReturning", done);

        public static void SignedOut()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass("com.baniantree.signin.UnityBridge"))
                    bridge.CallStatic("signedOut", Activity());
            }
            catch (Exception e) { Debug.LogWarning("[SHIFT] Google sign-out: " + e.Message); }
#endif
        }

        private static void Call(string method, Action<string, string> done)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass("com.baniantree.signin.UnityBridge"))
                    bridge.CallStatic(method, Activity(), CloudConfig.GoogleWebClientId, new TokenCallback(done));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHIFT] Google sign-in unavailable: " + e.Message);
                done(null, e.Message);
            }
#else
            done(null, null);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject Activity()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                return player.GetStatic<AndroidJavaObject>("currentActivity");
        }

        /// <summary>Java calls this on its UI thread; the result is handed to Unity's main thread.</summary>
        [UnityEngine.Scripting.Preserve]
        private sealed class TokenCallback : AndroidJavaProxy
        {
            private readonly Action<string, string> _done;
            public TokenCallback(Action<string, string> done) : base("com.baniantree.signin.UnityBridge$TokenCallback") { _done = done; }
            [UnityEngine.Scripting.Preserve] // called from Java by name: keep it through IL2CPP stripping
            public void done(string idToken, string error) => MainThread.Enqueue(() => _done(idToken, error));
        }
#endif
    }
}
