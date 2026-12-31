using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shift.Economy
{
    /// <summary>
    /// What SHIFT keeps in the shared Baniantree account (Firestore <c>bt_players/{uid}</c>, field
    /// <c>games.shift.save</c>, a JSON string). Everything in it can be merged without losing
    /// progress made on another device: counters only grow, owned items are a set, and the
    /// loadout and name carry the time they were chosen.
    /// </summary>
    [Serializable]
    public sealed class CloudSaveData
    {
        public const int Version = 1;
        /// <summary>The website keeps game saves up to 8 KB; ours stays far below that.</summary>
        public const int MaxBytes = 8 * 1024;

        public int v = Version;
        public string name;
        public long nameAt;
        public int xp;
        public int earned;   // coins ever earned
        public int matches, wins, captures, survivals, escapes, objectives, taunts, shelters, shoves;
        public List<int> owned = new List<int>();
        public int color, hat, trail, emote;
        public long equipAt;
        public long at;

        public string ToJson() => JsonUtility.ToJson(this);

        public static CloudSaveData FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var d = JsonUtility.FromJson<CloudSaveData>(json);
                if (d == null || d.v < 1) return null;
                d.owned ??= new List<int>();
                return d;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>Profile ↔ cloud save, and the conflict-free merge between two saves.</summary>
    public static class CloudSave
    {
        public static CloudSaveData FromProfile(PlayerProfile p)
        {
            var owned = new List<int>();
            foreach (var id in p.Owned) if (!owned.Contains(id)) owned.Add(id);
            owned.Sort();
            return new CloudSaveData
            {
                name = p.DisplayName,
                nameAt = p.NameChangedAt,
                xp = Math.Max(0, p.TotalXp),
                earned = Math.Max(p.CoinsEarned, p.Coins + CosmeticCatalog.SpentOn(p.Owned)),
                matches = p.MatchesPlayed, wins = p.MatchesWon, captures = p.HidersCaptured, survivals = p.Survivals,
                escapes = p.Escapes, objectives = p.ObjectivesCompleted, taunts = p.Taunts, shelters = p.SheltersBuilt, shoves = p.ShovesLanded,
                owned = owned,
                color = p.EquippedColor, hat = p.EquippedHat, trail = p.EquippedTrail, emote = p.EquippedEmote,
                equipAt = p.EquipChangedAt,
                at = p.ChangedAt,
            };
        }

        /// <summary>
        /// Combines two saves without losing anything either side earned: every counter (XP, coins
        /// earned, match stats) takes the larger value, owned items are the union, and the loadout
        /// and name come from whichever side chose them last (a tie is settled by content, the same way
        /// on every device). Commutative, idempotent and associative, so devices always converge.
        /// </summary>
        public static CloudSaveData Merge(CloudSaveData a, CloudSaveData b)
        {
            if (a == null) return Copy(b);
            if (b == null) return Copy(a);
            var owned = new List<int>();
            foreach (var id in a.owned) if (!owned.Contains(id)) owned.Add(id);
            foreach (var id in b.owned) if (!owned.Contains(id)) owned.Add(id);
            owned.Sort();
            // Newest choice wins; a tie is broken by content, so every device picks the same side.
            var loadout = b.equipAt != a.equipAt ? (b.equipAt > a.equipAt ? b : a) : (LoadoutKey(b) > LoadoutKey(a) ? b : a);
            var named = b.nameAt != a.nameAt ? (b.nameAt > a.nameAt ? b : a)
                : string.IsNullOrEmpty(a.name) ? b : string.IsNullOrEmpty(b.name) ? a : string.CompareOrdinal(b.name, a.name) < 0 ? b : a;
            return new CloudSaveData
            {
                name = named.name,
                nameAt = Math.Max(a.nameAt, b.nameAt),
                xp = Math.Max(a.xp, b.xp),
                earned = Math.Max(a.earned, b.earned),
                matches = Math.Max(a.matches, b.matches),
                wins = Math.Max(a.wins, b.wins),
                captures = Math.Max(a.captures, b.captures),
                survivals = Math.Max(a.survivals, b.survivals),
                escapes = Math.Max(a.escapes, b.escapes),
                objectives = Math.Max(a.objectives, b.objectives),
                taunts = Math.Max(a.taunts, b.taunts),
                shelters = Math.Max(a.shelters, b.shelters),
                shoves = Math.Max(a.shoves, b.shoves),
                owned = owned,
                color = loadout.color, hat = loadout.hat, trail = loadout.trail, emote = loadout.emote,
                equipAt = Math.Max(a.equipAt, b.equipAt),
                at = Math.Max(a.at, b.at),
            };
        }

        private static long LoadoutKey(CloudSaveData d) => ((long)(d.color & 0xFF) << 24) | ((long)(d.hat & 0xFF) << 16) | ((long)(d.trail & 0xFF) << 8) | (long)(d.emote & 0xFF);

        /// <summary>True when the two saves hold the same progress (nothing to upload or apply).</summary>
        public static bool SameProgress(CloudSaveData a, CloudSaveData b)
        {
            if (a == null || b == null) return a == b;
            if (a.xp != b.xp || a.earned != b.earned || a.matches != b.matches || a.wins != b.wins || a.captures != b.captures
                || a.survivals != b.survivals || a.escapes != b.escapes || a.objectives != b.objectives || a.taunts != b.taunts
                || a.shelters != b.shelters || a.shoves != b.shoves) return false;
            if (a.color != b.color || a.hat != b.hat || a.trail != b.trail || a.emote != b.emote || a.equipAt != b.equipAt) return false;
            if (a.name != b.name || a.nameAt != b.nameAt) return false;
            if (a.owned.Count != b.owned.Count) return false;
            for (int i = 0; i < a.owned.Count; i++) if (!b.owned.Contains(a.owned[i])) return false;
            return true;
        }

        /// <summary>Writes a (merged) save into the local profile. Returns true if anything changed.</summary>
        public static bool ApplyTo(PlayerProfile p, CloudSaveData d)
        {
            if (d == null) return false;
            var before = FromProfile(p);

            if (!string.IsNullOrEmpty(d.name)) p.DisplayName = d.name;
            p.NameChangedAt = d.nameAt;
            p.TotalXp = Math.Max(0, d.xp);
            Levels.FromTotalXp(p.TotalXp, out p.Level, out p.XpIntoLevel);
            p.MatchesPlayed = d.matches; p.MatchesWon = d.wins; p.HidersCaptured = d.captures; p.Survivals = d.survivals;
            p.Escapes = d.escapes; p.ObjectivesCompleted = d.objectives; p.Taunts = d.taunts; p.SheltersBuilt = d.shelters; p.ShovesLanded = d.shoves;

            foreach (var id in d.owned)
                if (id > 0 && id < 256 && CosmeticCatalog.TryGet((byte)id, out _) && !p.Owns((byte)id)) p.Owned.Add((byte)id);
            p.EnsureStarterItems();
            p.UnlockEarned();

            p.CoinsEarned = Math.Max(0, d.earned);
            p.Coins = Math.Max(0, p.CoinsEarned - CosmeticCatalog.SpentOn(p.Owned));

            p.EquippedColor = OwnedOr(p, d.color, CosmeticSlot.Color);
            p.EquippedHat = OwnedOr(p, d.hat, CosmeticSlot.Hat);
            p.EquippedTrail = OwnedOr(p, d.trail, CosmeticSlot.Trail);
            p.EquippedEmote = OwnedOr(p, d.emote, CosmeticSlot.Emote);
            p.EquipChangedAt = d.equipAt;
            p.ChangedAt = Math.Max(p.ChangedAt, d.at);

            return !SameProgress(before, FromProfile(p));
        }

        private static byte OwnedOr(PlayerProfile p, int id, CosmeticSlot slot)
        {
            byte b = id > 0 && id < 256 ? (byte)id : (byte)0;
            b = CosmeticCatalog.Sanitize(b, slot);
            return p.Owns(b) ? b : CosmeticCatalog.DefaultFor(slot);
        }

        private static CloudSaveData Copy(CloudSaveData d) => d == null ? null : CloudSaveData.FromJson(d.ToJson());
    }
}
