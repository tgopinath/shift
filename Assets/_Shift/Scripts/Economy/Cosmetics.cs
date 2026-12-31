using System.Collections.Generic;
using Shift.Core;
using UnityEngine;

namespace Shift.Economy
{
    /// <summary>Where a cosmetic goes. Stable values (saved in profiles and the cloud save).</summary>
    public enum CosmeticSlot : byte { Color = 0, Hat = 1, Trail = 2, Emote = 3 }

    /// <summary>The play statistic a play-unlocked cosmetic counts (see <see cref="Cosmetic.Stat"/>).</summary>
    public enum UnlockStat : byte { None = 0, Matches, Wins, Captures, Survivals, Escapes, Objectives, Taunts, Shelters, Shoves }

    [System.Serializable]
    public struct Cosmetic
    {
        public byte Id;
        public CosmeticSlot Slot;
        public string Name;
        public int Price;   // 0 = owned from the start (unless a festival gift or earned by play)
        public Color Color; // body colour, hat colour, trail colour or emote bubble colour
        /// <summary>Secondary colour (trails fade to it, hats use it for details).</summary>
        public Color Accent;
        public int MinLevel;
        /// <summary>Festival gift: never sold, claimed free while the festival is on (None = a shop item).</summary>
        public Festival Festival;
        /// <summary>Earned by play: unlocks when <see cref="Stat"/> reaches <see cref="Target"/>; never sold.</summary>
        public UnlockStat Stat;
        public int Target;
        /// <summary>Emotes: the line shown over the player when they taunt or land a shove.</summary>
        public string Line;

        public bool IsFestivalGift => Festival != Festival.None;
        public bool IsPlayUnlock => Stat != UnlockStat.None && Target > 0;
        /// <summary>Owned by everyone from the start.</summary>
        public bool IsStarter => Price == 0 && !IsFestivalGift && !IsPlayUnlock;
        /// <summary>Bought with coins in the shop.</summary>
        public bool IsShopItem => Price > 0 && !IsFestivalGift && !IsPlayUnlock;
    }

    /// <summary>Unlockable looks. IDs are stable (stored in profiles, the cloud save and sent over the network).</summary>
    public static class CosmeticCatalog
    {
        public static readonly Cosmetic[] All =
        {
            // Body colours
            new Cosmetic { Id = 1, Slot = CosmeticSlot.Color, Name = "Lagoon", Price = 0, Color = new Color(0.2f, 0.75f, 0.78f) },
            new Cosmetic { Id = 2, Slot = CosmeticSlot.Color, Name = "Rose", Price = 0, Color = new Color(0.95f, 0.45f, 0.55f) },
            new Cosmetic { Id = 3, Slot = CosmeticSlot.Color, Name = "Grape", Price = 60, Color = new Color(0.55f, 0.45f, 0.95f) },
            new Cosmetic { Id = 4, Slot = CosmeticSlot.Color, Name = "Mango", Price = 60, Color = new Color(0.98f, 0.75f, 0.25f) },
            new Cosmetic { Id = 5, Slot = CosmeticSlot.Color, Name = "Lime", Price = 80, Color = new Color(0.35f, 0.8f, 0.4f) },
            new Cosmetic { Id = 6, Slot = CosmeticSlot.Color, Name = "Ember", Price = 120, Color = new Color(0.95f, 0.4f, 0.15f), MinLevel = 3 },
            new Cosmetic { Id = 7, Slot = CosmeticSlot.Color, Name = "Midnight", Price = 150, Color = new Color(0.2f, 0.25f, 0.55f), MinLevel = 5 },
            new Cosmetic { Id = 8, Slot = CosmeticSlot.Color, Name = "Gold", Price = 400, Color = new Color(1f, 0.82f, 0.3f), MinLevel = 10 },
            new Cosmetic { Id = 9, Slot = CosmeticSlot.Color, Name = "Turmeric", Price = 0, Color = new Color(0.96f, 0.68f, 0.12f), Festival = Festival.Pongal },
            new Cosmetic { Id = 10, Slot = CosmeticSlot.Color, Name = "Indigo dye", Color = new Color(0.27f, 0.3f, 0.72f), Stat = UnlockStat.Matches, Target = 30 },
            new Cosmetic { Id = 11, Slot = CosmeticSlot.Color, Name = "Jade", Color = new Color(0.16f, 0.62f, 0.5f), Stat = UnlockStat.Survivals, Target = 15 },

            // Hats
            new Cosmetic { Id = 20, Slot = CosmeticSlot.Hat, Name = "No hat", Price = 0, Color = Color.clear },
            new Cosmetic { Id = 21, Slot = CosmeticSlot.Hat, Name = "Party cone", Price = 50, Color = new Color(1f, 0.4f, 0.6f) },
            new Cosmetic { Id = 22, Slot = CosmeticSlot.Hat, Name = "Chef hat", Price = 100, Color = new Color(0.97f, 0.97f, 0.97f), MinLevel = 2 },
            new Cosmetic { Id = 23, Slot = CosmeticSlot.Hat, Name = "Lantern crown", Price = 250, Color = new Color(1f, 0.7f, 0.25f), MinLevel = 6 },
            new Cosmetic { Id = 24, Slot = CosmeticSlot.Hat, Name = "Diya halo", Price = 0, Color = new Color(1f, 0.62f, 0.18f), Festival = Festival.Diwali },
            new Cosmetic { Id = 25, Slot = CosmeticSlot.Hat, Name = "Paper boat", Color = new Color(0.95f, 0.93f, 0.86f), Accent = new Color(0.3f, 0.45f, 0.75f), Stat = UnlockStat.Matches, Target = 5 },
            new Cosmetic { Id = 26, Slot = CosmeticSlot.Hat, Name = "Marigold ring", Color = new Color(1f, 0.6f, 0.08f), Accent = new Color(0.25f, 0.55f, 0.2f), Stat = UnlockStat.Survivals, Target = 5 },
            new Cosmetic { Id = 27, Slot = CosmeticSlot.Hat, Name = "Station cap", Color = new Color(0.16f, 0.2f, 0.4f), Accent = new Color(0.95f, 0.78f, 0.3f), Stat = UnlockStat.Captures, Target = 10 },
            new Cosmetic { Id = 28, Slot = CosmeticSlot.Hat, Name = "Tiffin stack", Color = new Color(0.78f, 0.8f, 0.84f), Accent = new Color(0.45f, 0.47f, 0.52f), Stat = UnlockStat.Escapes, Target = 3 },
            new Cosmetic { Id = 29, Slot = CosmeticSlot.Hat, Name = "Kite topper", Color = new Color(0.95f, 0.25f, 0.45f), Accent = new Color(0.3f, 0.75f, 0.9f), Stat = UnlockStat.Wins, Target = 10 },

            // Trails (a ribbon behind you while you move)
            new Cosmetic { Id = 30, Slot = CosmeticSlot.Trail, Name = "No trail", Price = 0, Color = Color.clear },
            new Cosmetic { Id = 31, Slot = CosmeticSlot.Trail, Name = "Chalk dust", Color = new Color(0.95f, 0.95f, 0.92f, 0.8f), Accent = new Color(0.8f, 0.85f, 1f, 0f), Stat = UnlockStat.Matches, Target = 3 },
            new Cosmetic { Id = 32, Slot = CosmeticSlot.Trail, Name = "Marigold petals", Color = new Color(1f, 0.62f, 0.1f, 0.9f), Accent = new Color(1f, 0.3f, 0.1f, 0f), Stat = UnlockStat.Survivals, Target = 8 },
            new Cosmetic { Id = 33, Slot = CosmeticSlot.Trail, Name = "Rangoli sparks", Color = new Color(0.95f, 0.3f, 0.6f, 0.9f), Accent = new Color(0.3f, 0.8f, 0.9f, 0f), Stat = UnlockStat.Objectives, Target = 10 },
            new Cosmetic { Id = 34, Slot = CosmeticSlot.Trail, Name = "Steam puffs", Color = new Color(0.85f, 0.88f, 0.92f, 0.7f), Accent = new Color(0.6f, 0.62f, 0.7f, 0f), Stat = UnlockStat.Captures, Target = 20 },
            new Cosmetic { Id = 35, Slot = CosmeticSlot.Trail, Name = "Confetti", Color = new Color(1f, 0.82f, 0.25f, 0.95f), Accent = new Color(0.55f, 0.45f, 0.95f, 0f), Stat = UnlockStat.Wins, Target = 25 },

            // Emotes (the line over your head when you taunt or land a shove)
            new Cosmetic { Id = 50, Slot = CosmeticSlot.Emote, Name = "Classic", Price = 0, Color = new Color(1f, 0.71f, 0.28f) },
            new Cosmetic { Id = 51, Slot = CosmeticSlot.Emote, Name = "Cycle bell", Color = new Color(0.35f, 0.75f, 0.95f), Stat = UnlockStat.Taunts, Target = 10, Line = "Ring ring!" },
            new Cosmetic { Id = 52, Slot = CosmeticSlot.Emote, Name = "Train whistle", Color = new Color(0.9f, 0.35f, 0.25f), Stat = UnlockStat.Taunts, Target = 30, Line = "Choo choo!" },
            new Cosmetic { Id = 53, Slot = CosmeticSlot.Emote, Name = "Cuckoo", Color = new Color(0.45f, 0.8f, 0.4f), Stat = UnlockStat.Escapes, Target = 5, Line = "Koo-koo!" },
            new Cosmetic { Id = 54, Slot = CosmeticSlot.Emote, Name = "Fort", Color = new Color(0.8f, 0.6f, 0.35f), Stat = UnlockStat.Shelters, Target = 10, Line = "Can't see me!" },
            new Cosmetic { Id = 55, Slot = CosmeticSlot.Emote, Name = "Coming through", Color = new Color(1f, 0.48f, 0.24f), Stat = UnlockStat.Shoves, Target = 10, Line = "Make way!" },
        };

        public const byte DefaultColor = 1;
        public const byte DefaultHat = 20;
        public const byte DefaultTrail = 30;
        public const byte DefaultEmote = 50;

        public static byte DefaultFor(CosmeticSlot slot)
        {
            switch (slot)
            {
                case CosmeticSlot.Hat: return DefaultHat;
                case CosmeticSlot.Trail: return DefaultTrail;
                case CosmeticSlot.Emote: return DefaultEmote;
                default: return DefaultColor;
            }
        }

        public static bool TryGet(byte id, out Cosmetic c)
        {
            foreach (var x in All) if (x.Id == id) { c = x; return true; }
            c = default;
            return false;
        }

        /// <summary>The gift for a festival (false if it has none).</summary>
        public static bool TryGetFestivalGift(Festival f, out Cosmetic c)
        {
            foreach (var x in All) if (x.Festival == f && f != Festival.None) { c = x; return true; }
            c = default;
            return false;
        }

        public static IEnumerable<Cosmetic> InSlot(CosmeticSlot slot)
        {
            foreach (var x in All) if (x.Slot == slot) yield return x;
        }

        /// <summary>Unknown or wrong-slot IDs fall back to the default, so a bad value can't break anyone's view.</summary>
        public static byte Sanitize(byte id, CosmeticSlot slot) =>
            TryGet(id, out var c) && c.Slot == slot ? id : DefaultFor(slot);

        /// <summary>Coins spent on the shop items in an owned set (gifts and play unlocks are free).</summary>
        public static int SpentOn(IEnumerable<byte> owned)
        {
            int sum = 0;
            var seen = new HashSet<byte>();
            foreach (var id in owned)
                if (seen.Add(id) && TryGet(id, out var c) && c.IsShopItem) sum += c.Price;
            return sum;
        }

        public static string StatLabel(UnlockStat stat, int target)
        {
            switch (stat)
            {
                case UnlockStat.Matches: return $"Play {target} matches";
                case UnlockStat.Wins: return $"Win {target} matches";
                case UnlockStat.Captures: return $"Catch {target} hiders";
                case UnlockStat.Survivals: return $"Survive {target} hunts";
                case UnlockStat.Escapes: return $"Escape {target} times";
                case UnlockStat.Objectives: return $"Light {target} shrines";
                case UnlockStat.Taunts: return $"Taunt {target} times";
                case UnlockStat.Shelters: return $"Build {target} shelters";
                case UnlockStat.Shoves: return $"Land {target} shoves";
                default: return string.Empty;
            }
        }
    }
}
