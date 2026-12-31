package com.baniantree.signin;

import android.app.Activity;
import android.content.Context;
import android.content.SharedPreferences;
import android.os.CancellationSignal;
import androidx.annotation.NonNull;
import androidx.annotation.Nullable;
import androidx.credentials.ClearCredentialStateRequest;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CredentialOption;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.ClearCredentialException;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import androidx.credentials.exceptions.NoCredentialException;
import com.google.android.libraries.identity.googleid.GetGoogleIdOption;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;

/**
 * Google sign-in that asks as little as Google allows.
 *
 *  - {@link #auto}: call when nobody is signed in. Someone who has used this app with Google before (for example
 *    before reinstalling it) is signed in without a tap. A new person sees Google's one-tap account sheet once;
 *    Google requires that first tap. Closing the sheet hides it for a day.
 *  - {@link #ask}: the "Continue with Google" button.
 *  - {@link #signedOut}: call on sign-out, so {@link #auto} doesn't sign the person straight back in.
 *
 * Master copy: android-wrappers/shared/signin.
 */
public final class GoogleSignIn {
    public interface Callback {
        /** A token, or an error, or neither when there is no account to use or the person closed the sheet. Main thread. */
        void done(@Nullable String idToken, @Nullable Exception error);
    }

    private static final String PREFS = "baniantree_signin";
    private static final long DAY = 24 * 3600_000L;

    private GoogleSignIn() {}

    public static void auto(Activity a, String webClientId, @Nullable String nonce, boolean returningOnly, Callback cb) {
        if (prefs(a).getBoolean("signed_out", false)) { cb.done(null, null); return; }
        get(a, option(webClientId, nonce, true), new Callback() {
            @Override public void done(String token, Exception error) {
                boolean nobody = error instanceof NoCredentialException;
                if (!nobody || returningOnly || System.currentTimeMillis() < prefs(a).getLong("later", 0) || a.isFinishing()) {
                    if (token == null && error == null) later(a);
                    cb.done(token, nobody ? null : error);
                    return;
                }
                get(a, option(webClientId, nonce, false), (t, e) -> {
                    if (t == null && e == null) later(a);
                    cb.done(t, e instanceof NoCredentialException ? null : e);
                });
            }
        });
    }

    public static void ask(Activity a, String webClientId, @Nullable String nonce, Callback cb) {
        GetSignInWithGoogleOption.Builder b = new GetSignInWithGoogleOption.Builder(webClientId);
        if (nonce != null) b.setNonce(nonce);
        get(a, b.build(), (token, error) -> {
            if (token != null) prefs(a).edit().clear().apply();
            cb.done(token, error);
        });
    }

    public static void signedOut(Context c) {
        prefs(c).edit().putBoolean("signed_out", true).apply();
        CredentialManager.create(c).clearCredentialStateAsync(new ClearCredentialStateRequest(), new CancellationSignal(), Runnable::run,
            new CredentialManagerCallback<Void, ClearCredentialException>() {
                @Override public void onResult(Void v) {}
                @Override public void onError(@NonNull ClearCredentialException e) {} // the flag above is what matters
            });
    }

    private static CredentialOption option(String webClientId, String nonce, boolean returning) {
        GetGoogleIdOption.Builder b = new GetGoogleIdOption.Builder()
            .setServerClientId(webClientId).setFilterByAuthorizedAccounts(returning).setAutoSelectEnabled(returning);
        if (nonce != null) b.setNonce(nonce);
        return b.build();
    }

    private static void get(Activity a, CredentialOption option, Callback cb) {
        GetCredentialRequest request = new GetCredentialRequest.Builder().addCredentialOption(option).build();
        CredentialManager.create(a).getCredentialAsync(a, request, new CancellationSignal(), a::runOnUiThread,
            new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                @Override public void onResult(GetCredentialResponse r) {
                    Credential c = r.getCredential();
                    String token = null;
                    Exception error = null;
                    try {
                        if (c instanceof CustomCredential && GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(c.getType()))
                            token = GoogleIdTokenCredential.createFrom(c.getData()).getIdToken();
                        else error = new IllegalStateException("Unexpected credential type");
                    } catch (Exception e) {
                        error = e;
                    }
                    cb.done(token, error);
                }
                @Override public void onError(@NonNull GetCredentialException e) {
                    cb.done(null, e instanceof GetCredentialCancellationException ? null : e);
                }
            });
    }

    private static void later(Context c) { prefs(c).edit().putLong("later", System.currentTimeMillis() + DAY).apply(); }
    private static SharedPreferences prefs(Context c) { return c.getSharedPreferences(PREFS, Context.MODE_PRIVATE); }
}
