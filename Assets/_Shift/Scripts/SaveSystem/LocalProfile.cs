using UnityEngine;

namespace Shift.SaveSystem
{
    /// <summary>Local display name until accounts arrive (Phase 6, PlayFab).</summary>
    public static class LocalProfile
    {
        private const string KeyName = "shift.profile.name";
        public const int MaxNameLength = 16;

        public static string DisplayName
        {
            get
            {
                var n = PlayerPrefs.GetString(KeyName, string.Empty);
                if (string.IsNullOrWhiteSpace(n))
                {
                    n = "Player" + Random.Range(1000, 10000);
                    PlayerPrefs.SetString(KeyName, n);
                }
                return n;
            }
            set => PlayerPrefs.SetString(KeyName, Sanitize(value));
        }

        /// <summary>Printable characters only, trimmed, at most 16.</summary>
        public static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Player";
            var chars = new System.Text.StringBuilder(MaxNameLength);
            foreach (char c in name.Trim())
            {
                if (chars.Length >= MaxNameLength) break;
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-') chars.Append(c);
            }
            return chars.Length == 0 ? "Player" : chars.ToString();
        }
    }
}
