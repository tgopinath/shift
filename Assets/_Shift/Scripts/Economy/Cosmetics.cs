using System.Collections.Generic;
using Shift.Core;
using UnityEngine;

namespace Shift.Economy
{
    public enum CosmeticSlot : byte { Color = 0, Hat = 1 }

    [System.Serializable]
    public struct Cosmetic
    {
        public byte Id;
        public CosmeticSlot Slot;
        public string Name;
        public int Price;   // 0 = owned from the start
        public Color Color; // body colour, or hat colour
        public int MinLevel;
        /// <summary>Festival gift: never sold, claimed free while the festival is on (None = a shop item).</summary>
        public Festival Festival;
        public bool IsFestivalGift => Festival != Festival.None;
    }

    /// <summary>Unlockable looks. IDs are stable (stored in profiles and sent over the network).</summary>
    public static class CosmeticCatalog
    {
        public static readonly Cosmetic[] All =
        {
            new Cosmetic { Id = 1, Slot = CosmeticSlot.Color, Name = "Lagoon", Price = 0, Color = new Color(0.2f, 0.75f, 0.78f) },
            new Cosmetic { Id = 2, Slot = CosmeticSlot.Color, Name = "Rose", Price = 0, Color = new Color(0.95f, 0.45f, 0.55f) },
            new Cosmetic { Id = 3, Slot = CosmeticSlot.Color, Name = "Grape", Price = 60, Color = new Color(0.55f, 0.45f, 0.95f) },
            new Cosmetic { Id = 4, Slot = CosmeticSlot.Color, Name = "Mango", Price = 60, Color = new Color(0.98f, 0.75f, 0.25f) },
            new Cosmetic { Id = 5, Slot = CosmeticSlot.Color, Name = "Lime", Price = 80, Color = new Color(0.35f, 0.8f, 0.4f) },
            new Cosmetic { Id = 6, Slot = CosmeticSlot.Color, Name = "Ember", Price = 120, Color = new Color(0.95f, 0.4f, 0.15f), MinLevel = 3 },
            new Cosmetic { Id = 7, Slot = CosmeticSlot.Color, Name = "Midnight", Price = 150, Color = new Color(0.2f, 0.25f, 0.55f), MinLevel = 5 },
            new Cosmetic { Id = 8, Slot = CosmeticSlot.Color, Name = "Gold", Price = 400, Color = new Color(1f, 0.82f, 0.3f), MinLevel = 10 },
            new Cosmetic { Id = 9, Slot = CosmeticSlot.Color, Name = "Turmeric", Price = 0, Color = new Color(0.96f, 0.68f, 0.12f), Festival = Festival.Pongal },
            new Cosmetic { Id = 20, Slot = CosmeticSlot.Hat, Name = "No hat", Price = 0, Color = Color.clear },
            new Cosmetic { Id = 21, Slot = CosmeticSlot.Hat, Name = "Party cone", Price = 50, Color = new Color(1f, 0.4f, 0.6f) },
            new Cosmetic { Id = 22, Slot = CosmeticSlot.Hat, Name = "Chef hat", Price = 100, Color = new Color(0.97f, 0.97f, 0.97f), MinLevel = 2 },
            new Cosmetic { Id = 23, Slot = CosmeticSlot.Hat, Name = "Lantern crown", Price = 250, Color = new Color(1f, 0.7f, 0.25f), MinLevel = 6 },
            new Cosmetic { Id = 24, Slot = CosmeticSlot.Hat, Name = "Diya halo", Price = 0, Color = new Color(1f, 0.62f, 0.18f), Festival = Festival.Diwali },
        };

        public const byte DefaultColor = 1;
        public const byte DefaultHat = 20;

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
            TryGet(id, out var c) && c.Slot == slot ? id : (slot == CosmeticSlot.Color ? DefaultColor : DefaultHat);
    }
}
