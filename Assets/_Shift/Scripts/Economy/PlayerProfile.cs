using System;
using System.Collections.Generic;

namespace Shift.Economy
{
    /// <summary>Persistent player data (brief §13). Stored locally until the PlayFab backend is connected.</summary>
    [Serializable]
    public sealed class PlayerProfile
    {
        public string PlayerId;
        public string DisplayName;
        public int Level = 1;
        public int XpIntoLevel;
        public int TotalXp;
        public int Coins;
        public int MatchesPlayed;
        public int MatchesWon;
        public int HidersCaptured;
        public int Survivals;
        public int Escapes;
        public int ObjectivesCompleted;
        public int Taunts;
        public List<byte> Owned = new List<byte> { CosmeticCatalog.DefaultColor, 2, CosmeticCatalog.DefaultHat };
        public byte EquippedColor = CosmeticCatalog.DefaultColor;
        public byte EquippedHat = CosmeticCatalog.DefaultHat;
        /// <summary>Match IDs already rewarded (last 32), so a repeated grant can't pay twice.</summary>
        public List<string> RecentMatches = new List<string>();

        public bool Owns(byte id) => Owned.Contains(id);

        /// <summary>Applies a host-granted reward once per match. Returns levels gained, or −1 if already applied.</summary>
        public int Apply(string matchId, in MatchPerformance perf, in Reward reward)
        {
            if (!string.IsNullOrEmpty(matchId))
            {
                if (RecentMatches.Contains(matchId)) return -1;
                RecentMatches.Add(matchId);
                if (RecentMatches.Count > 32) RecentMatches.RemoveAt(0);
            }
            MatchesPlayed++;
            if (perf.Won) MatchesWon++;
            HidersCaptured += Math.Max(0, perf.Captures);
            if (perf.Team == Shift.Match.Team.Hider && !perf.Captured) Survivals++;
            if (perf.Escaped) Escapes++;
            ObjectivesCompleted += Math.Max(0, perf.Objectives);
            Taunts += Math.Max(0, perf.Taunts);
            Coins += Math.Max(0, reward.Coins);
            TotalXp += Math.Max(0, reward.Xp);
            return Levels.AddXp(ref Level, ref XpIntoLevel, reward.Xp);
        }

        public enum BuyResult { Ok, AlreadyOwned, NotEnoughCoins, LevelTooLow, Unknown, FestivalGift }

        public BuyResult Buy(byte id)
        {
            if (!CosmeticCatalog.TryGet(id, out var c)) return BuyResult.Unknown;
            if (Owns(id)) return BuyResult.AlreadyOwned;
            if (c.IsFestivalGift) return BuyResult.FestivalGift;
            if (Level < c.MinLevel) return BuyResult.LevelTooLow;
            if (Coins < c.Price) return BuyResult.NotEnoughCoins;
            Coins -= c.Price;
            Owned.Add(id);
            return BuyResult.Ok;
        }

        /// <summary>Adds the festival's gift if it isn't owned yet. The caller checks the festival is on today.</summary>
        public bool ClaimFestivalGift(Shift.Core.Festival festival)
        {
            if (!CosmeticCatalog.TryGetFestivalGift(festival, out var c) || Owns(c.Id)) return false;
            Owned.Add(c.Id);
            return true;
        }

        public bool Equip(byte id)
        {
            if (!Owns(id) || !CosmeticCatalog.TryGet(id, out var c)) return false;
            if (c.Slot == CosmeticSlot.Color) EquippedColor = id; else EquippedHat = id;
            return true;
        }

        public float WinRate => MatchesPlayed == 0 ? 0f : MatchesWon / (float)MatchesPlayed;
    }
}
