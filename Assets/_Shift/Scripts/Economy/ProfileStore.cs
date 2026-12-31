using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Shift.Economy
{
    /// <summary>
    /// Saves the profile as JSON with an HMAC so casual edits are rejected, using atomic writes and a
    /// backup copy. This deters tampering but is not a trusted store: real progression moves to PlayFab
    /// (server-side grants) when a title ID is configured.
    /// </summary>
    public sealed class ProfileStore
    {
        [Serializable]
        private sealed class Envelope { public int version = 1; public string json; public string mac; }

        private readonly string _path;
        private readonly byte[] _key;

        public ProfileStore(string directory, string deviceSecret)
        {
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "profile.json");
            _key = Encoding.UTF8.GetBytes("shift-profile-v1:" + deviceSecret);
        }

        public string FilePath => _path;

        public PlayerProfile LoadOrCreate(string defaultName)
        {
            var p = TryLoad(_path) ?? TryLoad(_path + ".bak");
            if (p != null) return p;
            return new PlayerProfile { PlayerId = Guid.NewGuid().ToString("N"), DisplayName = defaultName };
        }

        /// <summary>
        /// Atomic save: write a uniquely named temp file, keep a backup, swap it in. Returns false (and
        /// logs) instead of throwing, so a full disk or a locked file never breaks gameplay code.
        /// </summary>
        public bool Save(PlayerProfile profile)
        {
            string tmp = $"{_path}.{Guid.NewGuid():N}.tmp";
            try
            {
                string json = JsonUtility.ToJson(profile);
                var env = new Envelope { json = json, mac = Mac(json) };
                File.WriteAllText(tmp, JsonUtility.ToJson(env));
                if (File.Exists(_path)) File.Copy(_path, _path + ".bak", true);
                File.Copy(tmp, _path, true);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SHIFT] Couldn't save profile: {e.Message}");
                return false;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ }
            }
        }

        private PlayerProfile TryLoad(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var env = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
                if (env == null || string.IsNullOrEmpty(env.json) || env.mac != Mac(env.json))
                {
                    Debug.LogWarning($"[SHIFT] Profile at {path} failed its integrity check; ignoring it.");
                    return null;
                }
                var p = JsonUtility.FromJson<PlayerProfile>(env.json);
                if (p == null) return null;
                p.EnsureStarterItems();
                p.UnlockEarned();
                return p;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SHIFT] Couldn't read profile {path}: {e.Message}");
                return null;
            }
        }

        private string Mac(string json)
        {
            using var h = new HMACSHA256(_key);
            return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(json)));
        }
    }

    /// <summary>Progression API the UI and network layer use. Local now; PlayFab adapter later.</summary>
    public interface IProgressionService
    {
        PlayerProfile Profile { get; }
        event Action Changed;
        /// <summary>Applies a reward the host granted for a match (once per match ID).</summary>
        int ApplyGrant(string matchId, MatchPerformance perf, Reward reward);
        PlayerProfile.BuyResult Buy(byte cosmeticId);
        bool Equip(byte cosmeticId);
        void Rename(string name);
        /// <summary>Gives today's festival gift (once). False if no festival is on or it's already owned.</summary>
        bool ClaimFestivalGift();
        bool IsTrustedBackend { get; }
        /// <summary>Takes a save merged with the cloud copy (see <see cref="CloudSave.Merge"/>). True if anything changed.</summary>
        bool ApplyCloud(CloudSaveData merged);
    }

    public sealed class LocalProgressionService : IProgressionService
    {
        private readonly ProfileStore _store;

        public PlayerProfile Profile { get; }
        public bool IsTrustedBackend => false;
        public event Action Changed;

        public LocalProgressionService(ProfileStore store, string defaultName)
        {
            _store = store;
            Profile = store.LoadOrCreate(defaultName);
        }

        public int ApplyGrant(string matchId, MatchPerformance perf, Reward reward)
        {
            int ups = Profile.Apply(matchId, perf, reward);
            if (ups >= 0) Commit();
            return ups;
        }

        public PlayerProfile.BuyResult Buy(byte id)
        {
            var r = Profile.Buy(id);
            if (r == PlayerProfile.BuyResult.Ok) { Profile.Equip(id); Profile.EquipChangedAt = Now; Commit(); }
            return r;
        }

        public bool Equip(byte id)
        {
            bool ok = Profile.Equip(id);
            if (ok) { Profile.EquipChangedAt = Now; Commit(); }
            return ok;
        }

        public bool ApplyCloud(CloudSaveData merged)
        {
            if (!CloudSave.ApplyTo(Profile, merged)) return false;
            if (!string.IsNullOrEmpty(Profile.DisplayName)) Shift.SaveSystem.LocalProfile.DisplayName = Profile.DisplayName;
            _store.Save(Profile);
            Changed?.Invoke();
            return true;
        }

        private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public bool ClaimFestivalGift()
        {
            var f = Shift.Core.SeasonalTheme.Today;
            if (f == Shift.Core.Festival.None || !Profile.ClaimFestivalGift(f)) return false;
            if (CosmeticCatalog.TryGetFestivalGift(f, out var c)) { Profile.Equip(c.Id); Profile.EquipChangedAt = Now; }
            Commit();
            return true;
        }

        public void Rename(string name)
        {
            Profile.DisplayName = Shift.SaveSystem.LocalProfile.Sanitize(name);
            Shift.SaveSystem.LocalProfile.DisplayName = Profile.DisplayName;
            Profile.NameChangedAt = Now;
            Commit();
        }

        private void Commit()
        {
            Profile.ChangedAt = Now;
            _store.Save(Profile);
            Changed?.Invoke();
        }
    }

    /// <summary>Players you've met, ranked by wins (local until a global leaderboard backend exists).</summary>
    [Serializable]
    public sealed class LocalLeaderboard
    {
        [Serializable]
        public sealed class Entry { public string Name; public int Matches; public int Wins; public int Captures; public int Escapes; }

        public List<Entry> Entries = new List<Entry>();

        public void Record(string name, bool won, int captures, bool escaped)
        {
            if (string.IsNullOrEmpty(name)) return;
            var e = Entries.Find(x => x.Name == name);
            if (e == null) { e = new Entry { Name = name }; Entries.Add(e); }
            e.Matches++;
            if (won) e.Wins++;
            e.Captures += captures;
            if (escaped) e.Escapes++;
            Entries.Sort((a, b) => b.Wins != a.Wins ? b.Wins.CompareTo(a.Wins) : b.Captures + b.Escapes - (a.Captures + a.Escapes));
            if (Entries.Count > 50) Entries.RemoveRange(50, Entries.Count - 50);
        }

        private const string Key = "shift.leaderboard.local";
        public static LocalLeaderboard Load() => JsonUtility.FromJson<LocalLeaderboard>(PlayerPrefs.GetString(Key, "{}")) ?? new LocalLeaderboard();
        public void Save() { PlayerPrefs.SetString(Key, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }
    }

    /// <summary>Creates and registers the progression service at startup.</summary>
    public static class ProgressionBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            if (Shift.Core.Services.TryGet<IProgressionService>(out _)) return;
            var store = new ProfileStore(Application.persistentDataPath, SystemInfo.deviceUniqueIdentifier);
            var svc = new LocalProgressionService(store, Shift.SaveSystem.LocalProfile.DisplayName);
            Shift.Core.Services.Register<IProgressionService>(svc);
        }
    }
}
