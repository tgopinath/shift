using System;
using System.Text;
using Shift.Core;

namespace Shift.Networking
{
    /// <summary>
    /// Six-character private room codes. The alphabet leaves out look-alike characters
    /// (0/O, 1/I/L) so codes read aloud or typed on a phone are hard to get wrong.
    /// </summary>
    public static class RoomCode
    {
        public const int Length = 6;
        public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        public static string Generate(ref DeterministicRandom rng)
        {
            var sb = new StringBuilder(Length);
            for (int i = 0; i < Length; i++) sb.Append(Alphabet[rng.Range(0, Alphabet.Length)]);
            return sb.ToString();
        }

        public static string Generate() 
        {
            var rng = new DeterministicRandom((uint)Environment.TickCount ^ (uint)Guid.NewGuid().GetHashCode());
            return Generate(ref rng);
        }

        /// <summary>Upper-cases and drops spaces and dashes, e.g. " ab3-k9q " → "AB3K9Q".</summary>
        public static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (c == ' ' || c == '-' || c == '\t') continue;
                sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }

        public static bool IsValid(string code)
        {
            if (code == null || code.Length != Length) return false;
            foreach (char c in code) if (Alphabet.IndexOf(c) < 0) return false;
            return true;
        }

        /// <summary>Photon session name for a private room. Public rooms use random names.</summary>
        public static string ToSessionName(string code) => "shift-" + code;
    }
}
