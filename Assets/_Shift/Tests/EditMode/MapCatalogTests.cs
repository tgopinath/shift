using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shift.Core;
using UnityEngine;

namespace Shift.Tests
{
    /// <summary>v0.9 maps: the catalog, its scenes and thumbnails, and the vote / rotation rules.</summary>
    public class MapCatalogTests
    {
        [Test]
        public void Catalog_HasFiveMaps_WithUniqueStableIds()
        {
            Assert.GreaterOrEqual(MapCatalog.Count, 5, "Night Bazaar + at least 4 new maps");
            var ids = new HashSet<byte>();
            var scenes = new HashSet<string>();
            foreach (var m in MapCatalog.All)
            {
                Assert.AreNotEqual(0, m.Id, "0 means 'no vote' on the wire");
                Assert.IsTrue(ids.Add(m.Id), $"duplicate id {m.Id}");
                Assert.IsTrue(scenes.Add(m.Scene), $"duplicate scene {m.Scene}");
                Assert.IsNotEmpty(m.DisplayName);
                Assert.IsNotEmpty(m.Blurb);
            }
            Assert.AreEqual(MapCatalog.NightBazaarId, MapCatalog.Default.Id);
            Assert.AreEqual("NightBazaar", MapCatalog.Get(1).Scene, "ID 1 stays the Night Bazaar (protocol)");
        }

        [Test]
        public void EveryMap_HasAScene_InTheBuild_AndAThumbnail()
        {
            var build = new HashSet<string>();
            foreach (var s in UnityEditor.EditorBuildSettings.scenes) if (s.enabled) build.Add(s.path);
            foreach (var m in MapCatalog.All)
            {
                Assert.IsTrue(File.Exists(m.ScenePath), $"{m.Scene}: scene file");
                Assert.IsTrue(build.Contains(m.ScenePath), $"{m.Scene}: in build settings");
                Assert.IsNotNull(Resources.Load<Texture2D>(m.ThumbnailResource), $"{m.Scene}: menu thumbnail");
                Assert.AreSame(m, MapCatalog.ByScene(m.Scene));
            }
        }

        [Test]
        public void BuildOrder_BootstrapFirst_ThenMapsInCatalogOrder()
        {
            var scenes = UnityEditor.EditorBuildSettings.scenes;
            Assert.AreEqual("Assets/_Shift/Scenes/Bootstrap/Bootstrap.unity", scenes[0].path, "title scene stays index 0");
            Assert.AreEqual(MapCatalog.Default.ScenePath, scenes[1].path, "Night Bazaar stays index 1 (NetworkContent.gameSceneBuildIndex)");
            for (int i = 0; i < MapCatalog.Count; i++) Assert.AreEqual(MapCatalog.All[i].ScenePath, scenes[i + 1].path);
        }

        [Test]
        public void Rotation_VisitsEveryMap_AndWraps()
        {
            var seen = new HashSet<byte>();
            byte id = MapCatalog.Default.Id;
            for (int i = 0; i < MapCatalog.Count; i++) { seen.Add(id); id = MapCatalog.Next(id).Id; }
            Assert.AreEqual(MapCatalog.Count, seen.Count);
            Assert.AreEqual(MapCatalog.Default.Id, id, "wraps back to the start");
            Assert.AreEqual(MapCatalog.Default.Id, MapCatalog.Next(200).Id, "unknown id starts the rotation");
        }

        [Test]
        public void Vote_MostVotesWins()
        {
            Assert.AreEqual(3, MapVote.Decide(new byte[] { 3, 3, 2, 0, 5 }, 1, false));
            Assert.AreEqual(4, MapVote.Decide(new byte[] { 4 }, 1, true), "a single vote beats rotation");
        }

        [Test]
        public void Vote_NoVotes_RotatingRoomsMove_FixedRoomsStay()
        {
            Assert.AreEqual(2, MapVote.Decide(new byte[] { 0, 0 }, 1, true));
            Assert.AreEqual(1, MapVote.Decide(new byte[] { 0, 0 }, 1, false));
            Assert.AreEqual(1, MapVote.Decide(null, 5, true), "wraps");
            Assert.AreEqual(MapCatalog.Default.Id, MapVote.Decide(null, 99, false), "unknown current map falls back");
        }

        [Test]
        public void Vote_TiesGoToTheNextMapInRotation_AndIgnoreJunk()
        {
            // 2 and 5 tie; from map 4, the rotation reaches 5 before 2.
            Assert.AreEqual(5, MapVote.Decide(new byte[] { 2, 5 }, 4, false));
            Assert.AreEqual(2, MapVote.Decide(new byte[] { 2, 5 }, 1, false));
            // Junk ids are ignored rather than trusted.
            Assert.AreEqual(1, MapVote.Decide(new byte[] { 77, 200 }, 1, false));
            var counts = new int[MapCatalog.Count];
            MapVote.Count(new byte[] { 2, 2, 5, 77, 0 }, counts);
            Assert.AreEqual(new[] { 0, 2, 0, 0, 1 }, counts);
        }

        [Test]
        public void Selected_PersistsAndFallsBack()
        {
            int saved = PlayerPrefs.GetInt(MapCatalog.SelectedMapKey, 1);
            try
            {
                MapCatalog.Selected = MapCatalog.Get(3);
                Assert.AreEqual(3, MapCatalog.Selected.Id);
                PlayerPrefs.SetInt(MapCatalog.SelectedMapKey, 250);
                Assert.AreEqual(MapCatalog.Default.Id, MapCatalog.Selected.Id, "bad saved value falls back");
            }
            finally { PlayerPrefs.SetInt(MapCatalog.SelectedMapKey, saved); }
        }
    }
}
