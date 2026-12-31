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
        public int SheltersBuilt;
        public int ShovesLanded;
        /// <summary>Every coin ever earned (only grows). Coins = earned − spent on owned shop items, which lets two devices merge.</summary>
        public int CoinsEarned;
        public List<byte> Owned = new List<byte> { CosmeticCatalog.DefaultColor, 2, CosmeticCatalog.DefaultHat, CosmeticCatalog.DefaultTrail, CosmeticCatalog.DefaultEmote };
        public byte EquippedColor = CosmeticCatalog.DefaultColor;
        public byte EquippedHat = CosmeticCatalog.DefaultHat;
        public byte EquippedTrail = CosmeticCatalog.DefaultTrail;
        public byte EquippedEmote = CosmeticCatalog.DefaultEmote;
        /// <summary>When the loadout or name last changed (Unix ms): the newer one wins when two devices merge.</summary>
        public long EquipChangedAt;
        public long NameChangedAt;
        /// <summary>Unix ms of the last change of any kind (cloud sync bookkeeping).</summary>
        public long ChangedAt;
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
            SheltersBuilt += Math.Max(0, perf.Shelters);
            ShovesLanded += Math.Max(0, perf.Shoves);
            Coins += Math.Max(0, reward.Coins);
            CoinsEarned += Math.Max(0, reward.Coins);
            TotalXp += Math.Max(0, reward.Xp);
            int ups = Levels.AddXp(ref Level, ref XpIntoLevel, reward.Xp);
            LastUnlocked = UnlockEarned();
            return ups;
        }

        /// <summary>Cosmetics unlocked by the last <see cref="Apply"/> (for a "new!" toast). Not saved.</summary>
        [NonSerialized] public List<byte> LastUnlocked = new List<byte>();

        /// <summary>How far this player is on a play statistic.</summary>
        public int StatValue(UnlockStat stat)
        {
            switch (stat)
            {
                case UnlockStat.Matches: return MatchesPlayed;
                case UnlockStat.Wins: return MatchesWon;
                case UnlockStat.Captures: return HidersCaptured;
                case UnlockStat.Survivals: return Survivals;
                case UnlockStat.Escapes: return Escapes;
                case UnlockStat.Objectives: return ObjectivesCompleted;
                case UnlockStat.Taunts: return Taunts;
                case UnlockStat.Shelters: return SheltersBuilt;
                case UnlockStat.Shoves: return ShovesLanded;
                default: return 0;
            }
        }

        /// <summary>Adds every play-unlocked cosmetic whose target is reached. Returns the new ones.</summary>
        public List<byte> UnlockEarned()
        {
            var added = new List<byte>();
            foreach (var c in CosmeticCatalog.All)
                if (c.IsPlayUnlock && !Owns(c.Id) && StatValue(c.Stat) >= c.Target) { Owned.Add(c.Id); added.Add(c.Id); }
            return added;
        }

        public enum BuyResult { Ok, AlreadyOwned, NotEnoughCoins, LevelTooLow, Unknown, FestivalGift, EarnedByPlay }

        public BuyResult Buy(byte id)
        {
            if (!CosmeticCatalog.TryGet(id, out var c)) return BuyResult.Unknown;
            if (Owns(id)) return BuyResult.AlreadyOwned;
            if (c.IsFestivalGift) return BuyResult.FestivalGift;
            if (c.IsPlayUnlock) return BuyResult.EarnedByPlay;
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
            switch (c.Slot)
            {
                case CosmeticSlot.Color: EquippedColor = id; break;
                case CosmeticSlot.Hat: EquippedHat = id; break;
                case CosmeticSlot.Trail: EquippedTrail = id; break;
                case CosmeticSlot.Emote: EquippedEmote = id; break;
            }
            return true;
        }

        public bool IsEquipped(byte id) => EquippedColor == id || EquippedHat == id || EquippedTrail == id || EquippedEmote == id;

        /// <summary>Starter items every profile owns; also repairs fields an older save didn't have.</summary>
        public void EnsureStarterItems()
        {
            Owned ??= new List<byte>();
            RecentMatches ??= new List<string>();
            foreach (var c in CosmeticCatalog.All) if (c.IsStarter && !Owns(c.Id)) Owned.Add(c.Id);
            if (EquippedTrail == 0) EquippedTrail = CosmeticCatalog.DefaultTrail;
            if (EquippedEmote == 0) EquippedEmote = CosmeticCatalog.DefaultEmote;
            if (Level < 1) Level = 1;
            // Saves from before v0.10 have no CoinsEarned: rebuild it from the balance and purchases.
            int floor = Coins + CosmeticCatalog.SpentOn(Owned);
            if (CoinsEarned < floor) CoinsEarned = floor;
        }

        public float WinRate => MatchesPlayed == 0 ? 0f : MatchesWon / (float)MatchesPlayed;
    }
}
