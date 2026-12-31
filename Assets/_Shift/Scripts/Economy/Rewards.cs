using System;
using Shift.Match;

namespace Shift.Economy
{
    /// <summary>What one player did in a match: the input to rewards. Built by the host, never by the player.</summary>
    [Serializable]
    public struct MatchPerformance
    {
        public Team Team;
        public bool Won;
        public bool Captured;
        public bool Escaped;
        public int Captures;
        public int Objectives;
        /// <summary>Taunts this hider played (only the first few earn points).</summary>
        public int Taunts;
        /// <summary>Shelters this hider built (counts towards play unlocks; no XP).</summary>
        public int Shelters;
        /// <summary>Shoves this seeker landed on a hider or a shelter (counts towards play unlocks; no XP).</summary>
        public int Shoves;
    }

    [Serializable]
    public struct Reward
    {
        public int Xp;
        public int Coins;
        public override string ToString() => $"+{Xp} XP, +{Coins} coins";
    }

    /// <summary>Reward rules (brief §13): XP for taking part, more for surviving, bonus for objectives and taunts; coins for finishing.</summary>
    public static class RewardRules
    {
        public const int ParticipationXp = 50;
        public const int SurvivalXp = 100;
        public const int EscapeXp = 150;
        public const int CaptureXp = 60;
        public const int ObjectiveXp = 40;
        public const int WinXp = 75;
        public const int TauntXp = 20;

        public const int CompletionCoins = 10;
        public const int CaptureCoins = 5;
        public const int EscapeCoins = 10;
        public const int WinCoins = 15;
        public const int TauntCoins = 2;

        public static Reward For(in MatchPerformance p)
        {
            int xp = ParticipationXp, coins = CompletionCoins;
            if (p.Team == Team.Hider)
            {
                if (!p.Captured) xp += SurvivalXp;
                if (p.Escaped) { xp += EscapeXp; coins += EscapeCoins; }
                xp += ObjectiveXp * Math.Max(0, p.Objectives);
                int taunts = Math.Min(Math.Max(0, p.Taunts), TauntRules.MaxRewardedPerMatch);
                xp += TauntXp * taunts;
                coins += TauntCoins * taunts;
            }
            else if (p.Team == Team.Seeker)
            {
                xp += CaptureXp * Math.Max(0, p.Captures);
                coins += CaptureCoins * Math.Max(0, p.Captures);
            }
            if (p.Won) { xp += WinXp; coins += WinCoins; }
            return new Reward { Xp = xp, Coins = coins };
        }
    }

    /// <summary>Level curve: level n → n+1 needs 200 + 100·(n−1) XP.</summary>
    public static class Levels
    {
        public const int MaxLevel = 99;

        public static int XpToNext(int level) => level >= MaxLevel ? int.MaxValue : 200 + 100 * (Math.Max(1, level) - 1);

        /// <summary>The level and progress a total XP amount gives (cloud merge recomputes from the total).</summary>
        public static void FromTotalXp(int total, out int level, out int xpIntoLevel)
        {
            level = 1;
            xpIntoLevel = 0;
            AddXp(ref level, ref xpIntoLevel, Math.Max(0, total));
        }

        /// <summary>Adds XP and returns how many levels were gained.</summary>
        public static int AddXp(ref int level, ref int xpIntoLevel, int gained)
        {
            if (level < 1) level = 1;
            int ups = 0;
            xpIntoLevel += Math.Max(0, gained);
            while (level < MaxLevel && xpIntoLevel >= XpToNext(level))
            {
                xpIntoLevel -= XpToNext(level);
                level++;
                ups++;
            }
            return ups;
        }
    }
}
