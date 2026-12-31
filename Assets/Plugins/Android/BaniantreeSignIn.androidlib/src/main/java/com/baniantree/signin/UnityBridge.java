package com.baniantree.signin;

import android.app.Activity;

/**
 * Unity entry points for {@link GoogleSignIn}. Unity passes an AndroidJavaProxy for {@link TokenCallback};
 * the result arrives on the UI thread and Unity hands it to its main thread.
 */
public final class UnityBridge {
    public interface TokenCallback {
        /** idToken, or an error message, or neither when nobody signed in. */
        void done(String idToken, String error);
    }

    private UnityBridge() {}

    /** "Link Google" button: shows Google's account sheet. */
    public static void ask(final Activity a, final String webClientId, final TokenCallback cb) {
        a.runOnUiThread(() -> GoogleSignIn.ask(a, webClientId, null, (token, error) -> cb.done(token, message(error))));
    }

    /** At start: returning Google users are signed in without a tap; new people are never prompted. */
    public static void autoReturning(final Activity a, final String webClientId, final TokenCallback cb) {
        a.runOnUiThread(() -> GoogleSignIn.auto(a, webClientId, null, true, (token, error) -> cb.done(token, message(error))));
    }

    public static void signedOut(final Activity a) {
        GoogleSignIn.signedOut(a);
    }

    private static String message(Exception e) {
        return e == null ? null : e.getClass().getSimpleName();
    }
}
