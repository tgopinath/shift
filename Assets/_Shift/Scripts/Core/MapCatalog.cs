using System.Collections.Generic;
using UnityEngine;

namespace Shift.Core
{
    /// <summary>One playable map: its scene and how the menus show it.</summary>
    public sealed class MapInfo
    {
        /// <summary>Stable network ID (never reuse or renumber: it is sent over the network and saved).</summary>
        public readonly byte Id;
        /// <summary>Scene name; the scene lives at <see cref="ScenePath"/>.</summary>
        public readonly string Scene;
        public readonly string DisplayName;
        public readonly string Blurb;
        /// <summary>Accent colour for menu cards when the thumbnail is missing.</summary>
        public readonly Color Accent;

        public MapInfo(byte id, string scene, string displayName, string blurb, Color accent)
        {
            Id = id;
            Scene = scene;
            DisplayName = displayName;
            Blurb = blurb;
            Accent = accent;
        }

        public string ScenePath => $"Assets/_Shift/Scenes/{Scene}/{Scene}.unity";
        /// <summary>Resources path of the menu thumbnail (rendered by SHIFT ▸ Build Maps).</summary>
        public string ThumbnailResource => "MapThumbs/" + Scene;
    }

    /// <summary>
    /// Every map in the game, in rotation order. IDs are part of the online protocol (map votes and
    /// the room's current map), so they are fixed; new maps get new IDs at the end.
    /// </summary>
    public static class MapCatalog
    {
        public const byte NightBazaarId = 1;
        public const string SelectedMapKey = "shift.map.selected";

        private static readonly MapInfo[] Maps =
        {
            new MapInfo(1, "NightBazaar", "Night Bazaar",
                "A lantern-lit night market that rearranges itself every minute. Stalls, storage room, rooftop, escape gate.",
                new Color(0.95f, 0.55f, 0.2f)),
            new MapInfo(2, "TempleCourtyard", "Temple Courtyard",
                "Pillared halls round a stepped water tank at dusk. Flower carts, a lamp store, the gopuram terrace.",
                new Color(0.95f, 0.72f, 0.3f)),
            new MapInfo(3, "RailwayStation", "Railway Station",
                "Two night platforms, a parked train to duck through, a ticket office and a footbridge over the line.",
                new Color(0.35f, 0.7f, 0.85f)),
            new MapInfo(4, "BeachBoardwalk", "Beach Boardwalk",
                "Sunset sand, beach huts, upturned boats, snack carts and a lifeguard tower with a view of everything.",
                new Color(0.98f, 0.5f, 0.42f)),
            new MapInfo(5, "SchoolYard", "School Yard",
                "An evening school: classroom blocks, a staff room, bike sheds, the stage and a playground climbing frame.",
                new Color(0.45f, 0.8f, 0.45f)),
        };

        public static IReadOnlyList<MapInfo> All => Maps;
        public static int Count => Maps.Length;
        public static MapInfo Default => Maps[0];

        public static MapInfo Get(byte id)
        {
            foreach (var m in Maps) if (m.Id == id) return m;
            return null;
        }

        public static MapInfo ByScene(string sceneName)
        {
            foreach (var m in Maps) if (m.Scene == sceneName) return m;
            return null;
        }

        public static bool IsValid(byte id) => Get(id) != null;

        /// <summary>The map after <paramref name="current"/> in rotation order (wraps; unknown IDs start the rotation).</summary>
        public static MapInfo Next(byte current)
        {
            for (int i = 0; i < Maps.Length; i++)
                if (Maps[i].Id == current) return Maps[(i + 1) % Maps.Length];
            return Maps[0];
        }

        /// <summary>A map picked from the seed (quick-match hosts start on a random map).</summary>
        public static MapInfo FromSeed(uint seed) => Maps[(int)(seed % (uint)Maps.Length)];

        /// <summary>The player's last picked map (menu map picker); falls back to the Night Bazaar.</summary>
        public static MapInfo Selected
        {
            get
            {
                var m = Get((byte)Mathf.Clamp(PlayerPrefs.GetInt(SelectedMapKey, NightBazaarId), 0, 255));
                return m ?? Default;
            }
            set => PlayerPrefs.SetInt(SelectedMapKey, value != null ? value.Id : NightBazaarId);
        }
    }

    /// <summary>
    /// Map voting and rotation for online rooms. Pure rules, shared by the host (who decides) and the
    /// lobby UI (which previews the result). A vote of 0 means "no vote".
    /// </summary>
    public static class MapVote
    {
        /// <summary>
        /// The map the room plays next. Most votes wins; ties go to the tied map that comes first after
        /// the current one in rotation order (so a tie never keeps the room stuck on one map). With no
        /// votes, a rotating room moves to the next map and a fixed room stays.
        /// </summary>
        public static byte Decide(IReadOnlyList<byte> votes, byte current, bool rotate)
        {
            int n = MapCatalog.Count;
            var counts = new int[n];
            int total = 0;
            if (votes != null)
                foreach (byte v in votes)
                {
                    int i = IndexOf(v);
                    if (i < 0) continue;
                    counts[i]++;
                    total++;
                }
            if (total == 0) return rotate ? MapCatalog.Next(current).Id : (MapCatalog.IsValid(current) ? current : MapCatalog.Default.Id);

            int start = IndexOf(current);
            int best = -1, bestCount = 0;
            for (int k = 1; k <= n; k++)
            {
                int i = ((start < 0 ? -1 : start) + k + n) % n;
                if (counts[i] > bestCount) { bestCount = counts[i]; best = i; }
            }
            return MapCatalog.All[best].Id;
        }

        /// <summary>Votes per map, in catalog order.</summary>
        public static void Count(IReadOnlyList<byte> votes, int[] into)
        {
            for (int i = 0; i < into.Length; i++) into[i] = 0;
            if (votes == null) return;
            foreach (byte v in votes)
            {
                int i = IndexOf(v);
                if (i >= 0 && i < into.Length) into[i]++;
            }
        }

        private static int IndexOf(byte id)
        {
            var all = MapCatalog.All;
            for (int i = 0; i < all.Count; i++) if (all[i].Id == id) return i;
            return -1;
        }
    }
}
