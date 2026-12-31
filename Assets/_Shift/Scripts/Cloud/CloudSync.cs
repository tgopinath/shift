using System;
using System.Threading.Tasks;
using Shift.Core;
using Shift.Economy;
using UnityEngine;

namespace Shift.Cloud
{
    public enum CloudStatus { Disabled, SigningIn, Syncing, Synced, Offline, Error }

    /// <summary>What the menus show and ask for. Registered in <see cref="Services"/> when cloud saves are on.</summary>
    public interface ICloudSync
    {
        CloudStatus Status { get; }
        /// <summary>One line for the UI, e.g. "Saved to cloud · guest · just now".</summary>
        string StatusText { get; }
        bool SignedIn { get; }
        bool IsGuest { get; }
        string AccountLabel { get; }
        /// <summary>Google sign-in is only on Android (Credential Manager); elsewhere the button explains that.</summary>
        bool CanLinkGoogle { get; }
        DateTime? LastSyncedUtc { get; }
        event Action Changed;
        void SyncNow();
        void LinkGoogle();
        void SignOut();
    }

    /// <summary>
    /// Offline-first cloud save for the profile (owned cosmetics, loadout, XP, coins, stats).
    ///
    /// The profile on the phone is always the working copy; the game never waits for the network.
    /// After a change (debounced) or at start, the service reads the account document, merges the
    /// cloud copy with the local one (<see cref="CloudSave.Merge"/>: counters by max, owned items by
    /// union, newest loadout), applies the result locally and writes it back only if the cloud copy
    /// was behind. Writes carry the document's update time as a precondition, so two devices saving
    /// at once can't overwrite each other: the loser re-reads, merges again and retries. When offline
    /// the change stays pending (also across restarts) and is retried with back-off.
    ///
    /// Sign-in: a silent guest (Firebase anonymous auth) from the first launch, the same account type
    /// the games site uses; "Link Google" upgrades it on Android. The account is the shared Baniantree
    /// one (bt_players/{uid}); SHIFT only writes its own entry, games.shift.
    /// </summary>
    public sealed class CloudSync : MonoBehaviour, ICloudSync
    {
        private const string KeyUid = "shift.cloud.uid", KeyRefresh = "shift.cloud.refresh", KeyGuest = "shift.cloud.guest",
            KeyEmail = "shift.cloud.email", KeyName = "shift.cloud.name", KeyPending = "shift.cloud.pending", KeyLast = "shift.cloud.last",
            KeyProject = "shift.cloud.project";
        public const float DebounceSeconds = 4f;
        public const int MaxConflictRetries = 5;

        private readonly FirebaseRest _rest = new FirebaseRest();
        private IProgressionService _progress;
        private AuthSession _session;
        private bool _busy, _applying, _again;
        private float _syncAt = -1f;
        private float _backoff = 15f;
        private string _detail = string.Empty;

        public static CloudSync Instance { get; private set; }
        public CloudStatus Status { get; private set; } = CloudStatus.Disabled;
        public DateTime? LastSyncedUtc { get; private set; }
        public bool SignedIn => _session != null && !string.IsNullOrEmpty(_session.Uid);
        public bool IsGuest => _session == null || _session.IsAnonymous;
        public string Uid => _session?.Uid;
        public bool Pending => PlayerPrefs.GetInt(KeyPending, 0) == 1;
        public int SyncCount { get; private set; }
        public string LastError { get; private set; } = string.Empty;
        public event Action Changed;

        public string AccountLabel =>
            !SignedIn ? "Not signed in" : IsGuest ? "Guest" : !string.IsNullOrEmpty(_session.DisplayName) ? _session.DisplayName : !string.IsNullOrEmpty(_session.Email) ? _session.Email : "Google";

        public bool CanLinkGoogle => IsGuest && GoogleSignInBridge.Available;

        public string StatusText
        {
            get
            {
                string who = SignedIn ? (IsGuest ? "guest" : "Google · " + AccountLabel) : string.Empty;
                switch (Status)
                {
                    case CloudStatus.Disabled: return "Cloud save off: progress is kept on this device";
                    case CloudStatus.SigningIn: return "Signing in…";
                    case CloudStatus.Syncing: return "Syncing…";
                    case CloudStatus.Synced: return $"Saved to cloud · {who} · {Ago(LastSyncedUtc)}";
                    case CloudStatus.Offline: return "Offline: saved on this device, will sync";
                    default: return "Cloud save paused: " + _detail;
                }
            }
        }

        // ---------------- startup ----------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!CloudConfig.Enabled || Instance != null) return;
            Create();
        }

        /// <summary>Creates and registers the service (startup, or tests against the emulator).</summary>
        public static CloudSync Create()
        {
            var go = new GameObject("CloudSync");
            DontDestroyOnLoad(go);
            return go.AddComponent<CloudSync>();
        }

        private void Awake()
        {
            Instance = this;
            Services.Register<ICloudSync>(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_progress != null) _progress.Changed -= OnLocalChange;
            Services.Unregister<ICloudSync>();
        }

        private void Start()
        {
            if (!Services.TryGet(out _progress)) { Set(CloudStatus.Error, "no profile"); return; }
            _progress.Changed += OnLocalChange;
            LoadSession();
            if (long.TryParse(PlayerPrefs.GetString(KeyLast, ""), out var last) && last > 0)
                LastSyncedUtc = DateTimeOffset.FromUnixTimeMilliseconds(last).UtcDateTime;
            if (!CloudConfig.Enabled) { Set(CloudStatus.Disabled); return; }
            SyncNow();
            if (IsGuest && GoogleSignInBridge.Available) GoogleSignInBridge.AutoReturning(OnGoogleToken);
        }

        private void Update()
        {
            GoogleSignInBridge.Pump();
            if (_syncAt >= 0f && Time.unscaledTime >= _syncAt && !_busy)
            {
                _syncAt = -1f;
                _ = SyncAsync();
            }
        }

        private void OnApplicationFocus(bool focus)
        {
            if (focus && CloudConfig.Enabled && (Pending || Status == CloudStatus.Offline)) Schedule(0.5f);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && Pending && !_busy) _ = SyncAsync(); // best effort before the OS suspends us
        }

        private void OnLocalChange()
        {
            if (_applying) return;
            PlayerPrefs.SetInt(KeyPending, 1);
            Schedule(DebounceSeconds);
        }

        private void Schedule(float seconds)
        {
            float at = Time.unscaledTime + seconds;
            if (_syncAt < 0f || at < _syncAt) _syncAt = at;
            if (_busy) _again = true;
        }

        // ---------------- ICloudSync ----------------

        public void SyncNow()
        {
            if (!CloudConfig.Enabled) return;
            if (_busy) { _again = true; return; }
            _syncAt = -1f;
            _ = SyncAsync();
        }

        public void LinkGoogle()
        {
            if (!GoogleSignInBridge.Available) { Set(Status, string.Empty); return; }
            GoogleSignInBridge.Ask(OnGoogleToken);
        }

        public void SignOut()
        {
            if (IsGuest) return;
            GoogleSignInBridge.SignedOut();
            _session = null;
            SaveSession();
            PlayerPrefs.SetInt(KeyPending, 1); // the next guest gets this device's progress
            SyncNow();
        }

        private void OnGoogleToken(string idToken, string error)
        {
            if (!string.IsNullOrEmpty(idToken)) _ = LinkAsync(idToken);
            else if (!string.IsNullOrEmpty(error)) Set(Status == CloudStatus.Disabled ? CloudStatus.Disabled : CloudStatus.Error, "Google sign-in failed");
        }

        // ---------------- the sync ----------------

        /// <summary>Signs in if needed, then merges and saves. Safe to call repeatedly; one runs at a time.</summary>
        public async Task<bool> SyncAsync()
        {
            if (_busy) { _again = true; return false; }
            _busy = true;
            try
            {
                bool ok;
                do
                {
                    _again = false;
                    ok = await SyncOnce();
                } while (_again && ok);
                return ok;
            }
            finally
            {
                _busy = false;
            }
        }

        private async Task<bool> SyncOnce()
        {
            if (_progress == null && !Services.TryGet(out _progress)) return false;
            if (!await EnsureSession()) return false;

            Set(CloudStatus.Syncing);
            var outcome = await MergeWithCloud(_rest, _session, _progress, on => _applying = on);
            switch (outcome.Kind)
            {
                case MergeResult.Synced: Done(); return true;
                case MergeResult.TooLarge: Set(CloudStatus.Error, "save too large"); return false;
                case MergeResult.Busy: Set(CloudStatus.Error, "busy, will retry"); Schedule(_backoff); return false;
                default: return Fail(outcome.Result);
            }
        }

        public enum MergeResult { Synced, Failed, TooLarge, Busy }

        public readonly struct MergeOutcome
        {
            public readonly MergeResult Kind;
            public readonly RestResult Result;
            /// <summary>True if this call wrote the cloud copy (false when it was already up to date).</summary>
            public readonly bool Wrote;
            public readonly int Attempts;
            public MergeOutcome(MergeResult kind, RestResult result, bool wrote, int attempts) { Kind = kind; Result = result; Wrote = wrote; Attempts = attempts; }
        }

        /// <summary>
        /// One read-merge-write round for a signed-in account: read the document, merge the cloud save
        /// with the local profile, apply the merge locally, and write it back if the cloud was behind,
        /// with the read's update time as a precondition. A lost race re-reads and merges again.
        /// Static and service-free so two "devices" can be tested against the emulator side by side.
        /// </summary>
        public static async Task<MergeOutcome> MergeWithCloud(FirebaseRest rest, AuthSession session, IProgressionService progress, Action<bool> applying = null)
        {
            RestResult last = default;
            for (int attempt = 1; attempt <= MaxConflictRetries; attempt++)
            {
                var load = await rest.LoadPlayer(session);
                if (!load.found && load.result.Status != 404) return new MergeOutcome(MergeResult.Failed, load.result, false, attempt);

                var local = CloudSave.FromProfile(progress.Profile);
                var remote = CloudSaveData.FromJson(load.save);
                var merged = CloudSave.Merge(local, remote);

                applying?.Invoke(true);
                try { progress.ApplyCloud(merged); }
                finally { applying?.Invoke(false); }

                if (load.found && CloudSave.SameProgress(merged, remote)) return new MergeOutcome(MergeResult.Synced, load.result, false, attempt);

                string json = merged.ToJson();
                if (json.Length > CloudSaveData.MaxBytes) return new MergeOutcome(MergeResult.TooLarge, load.result, false, attempt);
                var write = await rest.SavePlayer(session, json, merged.matches, load.found ? load.updateTime : null);
                if (write.Ok) return new MergeOutcome(MergeResult.Synced, write, true, attempt);
                last = write;
                if (!FirebaseRest.IsConflict(write)) return new MergeOutcome(MergeResult.Failed, write, false, attempt);
                // Someone else wrote first: read, merge, try again.
            }
            return new MergeOutcome(MergeResult.Busy, last, false, MaxConflictRetries);
        }

        private async Task<bool> EnsureSession()
        {
            if (_session == null || string.IsNullOrEmpty(_session.RefreshToken))
            {
                Set(CloudStatus.SigningIn);
                var (s, r) = await _rest.SignUpAnonymous();
                if (s == null) return Fail(r);
                _session = s;
                SaveSession();
                return true;
            }
            if (_session.NeedsRefresh(FirebaseRest.NowMs))
            {
                var r = await _rest.Refresh(_session);
                if (!r.Ok)
                {
                    if (r.Offline) return Fail(r);
                    // The account is gone or the token was revoked: start a fresh guest; local progress is merged into it.
                    _session = null;
                    SaveSession();
                    return await EnsureSession();
                }
                SaveSession();
            }
            return true;
        }

        private async Task LinkAsync(string googleIdToken)
        {
            while (_busy) await Task.Yield();
            _busy = true;
            try
            {
                if (!await EnsureSession()) return;
                Set(CloudStatus.SigningIn);
                var (outcome, session, result) = await _rest.SignInWithGoogle(googleIdToken, _session);
                if (session == null) { Fail(result); return; }
                _session = session;
                SaveSession();
                // Linked: same document. Switched: the Google account's document gets this device's progress merged in.
                PlayerPrefs.SetInt(KeyPending, 1);
                Debug.Log($"[SHIFT] Cloud: Google account {(outcome == LinkOutcome.Linked ? "linked to this guest" : "already had a profile; merging")}");
            }
            finally
            {
                _busy = false;
            }
            await SyncAsync();
        }

        /// <summary>Tests: sign in with a Google ID token (the Auth emulator accepts unsigned ones).</summary>
        public Task LinkWithTokenForTests(string googleIdToken) => LinkAsync(googleIdToken);

        private void Done()
        {
            PlayerPrefs.SetInt(KeyPending, 0);
            LastSyncedUtc = DateTime.UtcNow;
            PlayerPrefs.SetString(KeyLast, FirebaseRest.NowMs.ToString());
            PlayerPrefs.Save();
            _backoff = 15f;
            SyncCount++;
            Set(CloudStatus.Synced);
        }

        private bool Fail(RestResult r)
        {
            LastError = r.ErrorMessage;
            if (r.Offline || r.Status >= 500)
            {
                Set(CloudStatus.Offline);
                Schedule(_backoff);
                _backoff = Mathf.Min(_backoff * 2f, 300f);
            }
            else
            {
                Set(CloudStatus.Error, r.Status == 403 ? "not allowed" : "server said " + r.Status);
                Schedule(Mathf.Max(_backoff, 60f));
                _backoff = Mathf.Min(_backoff * 2f, 600f);
                Debug.LogWarning($"[SHIFT] Cloud save failed: {r.Status} {r.ErrorStatus}");
            }
            return false;
        }

        private void Set(CloudStatus s, string detail = "")
        {
            Status = s;
            _detail = detail;
            Changed?.Invoke();
        }

        // ---------------- session storage ----------------

        private void LoadSession()
        {
            // A session belongs to one project: emulator sessions never leak into the live game, or back.
            if (PlayerPrefs.GetString(KeyProject, "") != CloudConfig.Project) { _session = null; return; }
            string uid = PlayerPrefs.GetString(KeyUid, ""), refresh = PlayerPrefs.GetString(KeyRefresh, "");
            if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(refresh)) { _session = null; return; }
            _session = new AuthSession
            {
                Uid = uid, RefreshToken = refresh, IsAnonymous = PlayerPrefs.GetInt(KeyGuest, 1) == 1,
                Email = PlayerPrefs.GetString(KeyEmail, ""), DisplayName = PlayerPrefs.GetString(KeyName, ""),
            };
        }

        private void SaveSession()
        {
            if (_session == null)
            {
                foreach (var k in new[] { KeyUid, KeyRefresh, KeyGuest, KeyEmail, KeyName, KeyProject }) PlayerPrefs.DeleteKey(k);
            }
            else
            {
                PlayerPrefs.SetString(KeyProject, CloudConfig.Project);
                PlayerPrefs.SetString(KeyUid, _session.Uid ?? "");
                PlayerPrefs.SetString(KeyRefresh, _session.RefreshToken ?? "");
                PlayerPrefs.SetInt(KeyGuest, _session.IsAnonymous ? 1 : 0);
                PlayerPrefs.SetString(KeyEmail, _session.Email ?? "");
                PlayerPrefs.SetString(KeyName, _session.DisplayName ?? "");
            }
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Tests: forget the stored account so the next sync starts a new guest.</summary>
        public static void ClearStoredSession()
        {
            foreach (var k in new[] { KeyUid, KeyRefresh, KeyGuest, KeyEmail, KeyName, KeyProject, KeyPending, KeyLast }) PlayerPrefs.DeleteKey(k);
        }

        private static string Ago(DateTime? t)
        {
            if (!t.HasValue) return "not yet";
            var s = (DateTime.UtcNow - t.Value).TotalSeconds;
            if (s < 60) return "just now";
            if (s < 3600) return $"{(int)(s / 60)} min ago";
            if (s < 86400) return $"{(int)(s / 3600)} h ago";
            return t.Value.ToLocalTime().ToString("d MMM");
        }
    }
}
