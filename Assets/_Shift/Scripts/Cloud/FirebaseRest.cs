using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Shift.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Shift.Cloud
{
    /// <summary>
    /// Where the shared Baniantree account lives. The API key and web client ID are the public web
    /// config of the gopinath-apps Firebase project (the games site serves the same values to every
    /// browser); access is controlled by the Firestore rules, not by these values.
    /// </summary>
    public static class CloudConfig
    {
        public const string ApiKey = "AIzaSyAAfa2HyBS5G2Jduael4xCK-Dx2QNncWms";
        public const string ProjectId = "gopinath-apps";
        /// <summary>OAuth web client of gopinath-apps: Android's Credential Manager returns ID tokens for it.</summary>
        public const string GoogleWebClientId = "649205795156-up7svm7qan80v0ddbi079205287oj6dc.apps.googleusercontent.com";
        public const string Collection = "bt_players";
        /// <summary>Key of SHIFT's entry in the account's per-game map (<c>games.shift</c>).</summary>
        public const string GameKey = "shift";
        public const string EmulatorProjectId = "demo-shift";

        private static string _emulatorHost;

        /// <summary>
        /// Auth (9099) and Firestore (8181) emulator host, e.g. "127.0.0.1". Tests set it; the
        /// SHIFT_FIREBASE_EMULATOR environment variable sets it for a whole Editor session.
        /// </summary>
        public static string EmulatorHost
        {
            get => _emulatorHost ?? Environment.GetEnvironmentVariable("SHIFT_FIREBASE_EMULATOR");
            set => _emulatorHost = string.IsNullOrEmpty(value) ? null : value;
        }

        public static bool UsingEmulator => !string.IsNullOrEmpty(EmulatorHost);

        /// <summary>
        /// Cloud saves run in real builds and against the emulators. The Editor never talks to the
        /// live project on its own (tests, screenshots and play mode stay offline).
        /// </summary>
        public static bool Enabled => UsingEmulator || !Application.isEditor;

        public static string Project => UsingEmulator ? EmulatorProjectId : ProjectId;
        public static string AuthBase => UsingEmulator ? $"http://{EmulatorHost}:9099/identitytoolkit.googleapis.com/v1" : "https://identitytoolkit.googleapis.com/v1";
        public static string TokenBase => UsingEmulator ? $"http://{EmulatorHost}:9099/securetoken.googleapis.com/v1" : "https://securetoken.googleapis.com/v1";
        public static string FirestoreBase => UsingEmulator ? $"http://{EmulatorHost}:8181/v1" : "https://firestore.googleapis.com/v1";
        public static string DocumentsPath => $"projects/{Project}/databases/(default)/documents";
    }

    /// <summary>Outcome of one HTTP call: status 0 means it never reached a server (offline).</summary>
    public readonly struct RestResult
    {
        public readonly long Status;
        public readonly string Body;
        public readonly object Json;
        public RestResult(long status, string body)
        {
            Status = status;
            Body = body ?? string.Empty;
            MiniJson.TryParse(Body, out Json);
        }
        public bool Ok => Status >= 200 && Status < 300;
        public bool Offline => Status == 0;
        public string ErrorStatus => MiniJson.Str(MiniJson.Obj(Json, "error"), "status") ?? string.Empty;
        public string ErrorMessage => MiniJson.Str(MiniJson.Obj(Json, "error"), "message") ?? MiniJson.Str(Json, "errorMessage") ?? (Offline ? "offline" : $"HTTP {Status}");
    }

    /// <summary>Signed-in Firebase user (anonymous guest or Google).</summary>
    public sealed class AuthSession
    {
        public string Uid;
        public string IdToken;
        public string RefreshToken;
        public long ExpiresAtMs;
        public bool IsAnonymous = true;
        public string Email;
        public string DisplayName;

        public bool NeedsRefresh(long nowMs) => string.IsNullOrEmpty(IdToken) || nowMs > ExpiresAtMs - 5 * 60 * 1000;
    }

    /// <summary>Result of linking a Google account to the current guest.</summary>
    public enum LinkOutcome { Linked, SwitchedToExisting, Failed, Offline }

    /// <summary>
    /// Firebase Auth (Identity Toolkit) and Firestore over REST with UnityWebRequest: no Firebase SDK,
    /// so it works the same in the Editor, on Android and in WebGL. Every call is awaited on the main thread.
    /// </summary>
    public sealed class FirebaseRest
    {
        public static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public int TimeoutSeconds { get; set; } = 15;

        // ---------------- auth ----------------

        public async Task<(AuthSession session, RestResult result)> SignUpAnonymous()
        {
            var r = await Send("POST", $"{CloudConfig.AuthBase}/accounts:signUp?key={CloudConfig.ApiKey}", "{\"returnSecureToken\":true}", null);
            return (r.Ok ? SessionFrom(r.Json, anonymous: true) : null, r);
        }

        public async Task<RestResult> Refresh(AuthSession s)
        {
            string form = "grant_type=refresh_token&refresh_token=" + UnityWebRequest.EscapeURL(s.RefreshToken ?? string.Empty);
            var r = await Send("POST", $"{CloudConfig.TokenBase}/token?key={CloudConfig.ApiKey}", form, null, "application/x-www-form-urlencoded");
            if (!r.Ok) return r;
            s.IdToken = MiniJson.Str(r.Json, "id_token");
            s.RefreshToken = MiniJson.Str(r.Json, "refresh_token") ?? s.RefreshToken;
            s.Uid = MiniJson.Str(r.Json, "user_id") ?? s.Uid;
            s.ExpiresAtMs = NowMs + MiniJson.Long(r.Json, "expires_in", 3600) * 1000;
            return r;
        }

        /// <summary>
        /// Signs in with a Google ID token. With <paramref name="linkTo"/> the Google account is linked to
        /// that guest (same uid, progress kept); if the Google account already belongs to another
        /// Firebase user, that user is signed in instead and the caller merges the guest's progress into it.
        /// </summary>
        public async Task<(LinkOutcome outcome, AuthSession session, RestResult result)> SignInWithGoogle(string googleIdToken, AuthSession linkTo)
        {
            var body = new Dictionary<string, object>
            {
                { "postBody", "id_token=" + googleIdToken + "&providerId=google.com" },
                { "requestUri", "http://localhost" },
                { "returnSecureToken", true },
                { "returnIdpCredential", true },
            };
            bool linking = linkTo != null && !string.IsNullOrEmpty(linkTo.IdToken);
            if (linking) body["idToken"] = linkTo.IdToken;
            var r = await Send("POST", $"{CloudConfig.AuthBase}/accounts:signInWithIdp?key={CloudConfig.ApiKey}", MiniJson.Serialize(body), null);
            if (r.Offline) return (LinkOutcome.Offline, null, r);
            string err = MiniJson.Str(r.Json, "errorMessage");
            if (r.Ok && string.IsNullOrEmpty(err) && !string.IsNullOrEmpty(MiniJson.Str(r.Json, "idToken")))
                return (linking ? LinkOutcome.Linked : LinkOutcome.SwitchedToExisting, SessionFrom(r.Json, anonymous: false), r);
            if (linking && (err == "FEDERATED_USER_ID_ALREADY_LINKED" || err == "EMAIL_EXISTS" || r.ErrorMessage.Contains("CREDENTIAL_ALREADY_IN_USE")))
            {
                var again = await SignInWithGoogle(googleIdToken, null);
                return (again.outcome == LinkOutcome.Offline ? LinkOutcome.Offline : again.session != null ? LinkOutcome.SwitchedToExisting : LinkOutcome.Failed, again.session, again.result);
            }
            return (LinkOutcome.Failed, null, r);
        }

        private static AuthSession SessionFrom(object json, bool anonymous) => new AuthSession
        {
            Uid = MiniJson.Str(json, "localId"),
            IdToken = MiniJson.Str(json, "idToken"),
            RefreshToken = MiniJson.Str(json, "refreshToken"),
            ExpiresAtMs = NowMs + MiniJson.Long(json, "expiresIn", 3600) * 1000,
            IsAnonymous = anonymous,
            Email = MiniJson.Str(json, "email"),
            DisplayName = MiniJson.Str(json, "displayName") ?? MiniJson.Str(json, "fullName"),
        };

        // ---------------- Firestore: bt_players/{uid} ----------------

        public static string DocName(string uid) => $"{CloudConfig.DocumentsPath}/{CloudConfig.Collection}/{uid}";

        /// <summary>The player's document: (found, SHIFT's save JSON or null, updateTime for the write precondition).</summary>
        public async Task<(bool found, string save, string updateTime, RestResult result)> LoadPlayer(AuthSession s)
        {
            var r = await Send("GET", $"{CloudConfig.FirestoreBase}/{DocName(s.Uid)}", null, s.IdToken);
            if (r.Status == 404) return (false, null, null, r);
            if (!r.Ok) return (false, null, null, r);
            string updateTime = MiniJson.Str(r.Json, "updateTime");
            var fields = MiniJson.Obj(r.Json, "fields");
            var games = MiniJson.Obj(MiniJson.Obj(MiniJson.Obj(fields, "games"), "mapValue"), "fields");
            var shift = MiniJson.Obj(MiniJson.Obj(games, CloudConfig.GameKey), "mapValue");
            var save = MiniJson.Str(MiniJson.Obj(MiniJson.Obj(shift, "fields"), "save"), "stringValue");
            return (true, save, updateTime, r);
        }

        /// <summary>
        /// Writes SHIFT's entry (<c>games.shift</c>) and nothing else of the shared profile. With an
        /// <paramref name="updateTime"/> the write only succeeds if nobody changed the document since it
        /// was read (FAILED_PRECONDITION otherwise, and the caller re-reads and merges). Without one it
        /// creates the document with the account's default fields, failing if it already exists.
        /// </summary>
        public async Task<RestResult> SavePlayer(AuthSession s, string saveJson, int plays, string updateTime)
        {
            var shiftEntry = new Dictionary<string, object>
            {
                { "mapValue", new Dictionary<string, object> { { "fields", new Dictionary<string, object>
                {
                    { "save", new Dictionary<string, object> { { "stringValue", saveJson } } },
                    { "plays", new Dictionary<string, object> { { "integerValue", Math.Max(0, plays).ToString() } } },
                    { "updatedAt", new Dictionary<string, object> { { "integerValue", NowMs.ToString() } } },
                } } } },
            };
            var games = new Dictionary<string, object>
            {
                { "mapValue", new Dictionary<string, object> { { "fields", new Dictionary<string, object> { { CloudConfig.GameKey, shiftEntry } } } } },
            };
            var fields = new Dictionary<string, object> { { "games", games } };
            var write = new Dictionary<string, object>
            {
                { "update", new Dictionary<string, object> { { "name", DocName(s.Uid) }, { "fields", fields } } },
                { "updateTransforms", new List<object> { new Dictionary<string, object> { { "fieldPath", "updatedAt" }, { "setToServerValue", "REQUEST_TIME" } } } },
            };
            if (string.IsNullOrEmpty(updateTime))
            {
                // New account document: the fields the Baniantree account rules require.
                fields["xp"] = new Dictionary<string, object> { { "integerValue", "0" } };
                fields["coins"] = new Dictionary<string, object> { { "integerValue", "0" } };
                fields["got"] = new Dictionary<string, object> { { "arrayValue", new Dictionary<string, object>() } };
                fields["seen"] = new Dictionary<string, object> { { "arrayValue", new Dictionary<string, object>() } };
                fields["name"] = new Dictionary<string, object> { { "nullValue", null } };
                write["currentDocument"] = new Dictionary<string, object> { { "exists", false } };
            }
            else
            {
                write["updateMask"] = new Dictionary<string, object> { { "fieldPaths", new List<object> { "games." + CloudConfig.GameKey } } };
                write["currentDocument"] = new Dictionary<string, object> { { "updateTime", updateTime } };
            }
            var body = new Dictionary<string, object> { { "writes", new List<object> { write } } };
            return await Send("POST", $"{CloudConfig.FirestoreBase}/{CloudConfig.DocumentsPath}:commit", MiniJson.Serialize(body), s.IdToken);
        }

        /// <summary>True when a write lost a race (someone changed or created the document first).</summary>
        public static bool IsConflict(RestResult r) =>
            r.ErrorStatus == "FAILED_PRECONDITION" || r.ErrorStatus == "ALREADY_EXISTS" || r.Status == 409;

        // ---------------- transport ----------------

        private async Task<RestResult> Send(string method, string url, string body, string bearer, string contentType = "application/json")
        {
            using (var req = new UnityWebRequest(url, method))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                if (body != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                    req.SetRequestHeader("Content-Type", contentType);
                }
                if (!string.IsNullOrEmpty(bearer)) req.SetRequestHeader("Authorization", "Bearer " + bearer);
                req.timeout = TimeoutSeconds;
                var tcs = new TaskCompletionSource<bool>();
                req.SendWebRequest().completed += _ => tcs.TrySetResult(true);
                await tcs.Task;
                if (req.result == UnityWebRequest.Result.ConnectionError) return new RestResult(0, req.error);
                return new RestResult(req.responseCode, req.downloadHandler != null ? req.downloadHandler.text : string.Empty);
            }
        }
    }
}
