using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UMA.Editors.RecipeBuilder;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The Content Doctor's mesh hides for a UMA 2 race on the race that replaces it
    /// (<see cref="UMARecipeBuilderLegacyHides"/>), on the real human races: the set that ships in
    /// <c>Assets/UMA/UMA2/Races/MeshHides</c> is found as one set, and a new set is made in a temporary folder with
    /// the same hides. The shipped hides are never written.
    /// </summary>
    public sealed class UMA2RecipeBuilderLegacyHidesTests
    {
        const string ShippedRoot = "Assets/UMA/UMA2/Races";

        string tempFolder;
        RaceData legacyRace;
        RaceData newRace;

        [SetUp]
        public void SetUp()
        {
            Dictionary<string, RaceData> map = UMALegacyRecipeLibraryHook.GetRaceMap();
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null || !map.TryGetValue("HumanMale", out newRace) || newRace == null || !indexer.HasAsset<RaceData>("HumanMale"))
            {
                Assert.Ignore("HumanMale and a UMA 3 race with a Legacy Rig baked from it are not in the Global Library.");
            }
            legacyRace = new UMARecipeBuilderLibraryRaces().Find("HumanMale");
            Assert.IsNotNull(legacyRace);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(tempFolder) && AssetDatabase.IsValidFolder(tempFolder))
            {
                AssetDatabase.DeleteAsset(tempFolder);
            }
            tempFolder = null;
        }

        static List<string> FileNames(IEnumerable<string> paths)
        {
            var names = new List<string>();
            foreach (string path in paths) names.Add(Path.GetFileName(path));
            names.Sort(System.StringComparer.Ordinal);
            return names;
        }

        [Test]
        public void TheShippedHidesAreFoundAsOneSet()
        {
            RecipeBuilderHideSet set = UMARecipeBuilderLegacyHides.Find(legacyRace, newRace);
            if (!AssetDatabase.IsValidFolder(ShippedRoot + "/" + UMALegacyContentConverter.HideFolderName + "/HumanMale"))
            {
                Assert.Ignore("The shipped mesh hides are not installed.");
            }
            Assert.IsNull(set.problem, set.problem);
            Assert.IsTrue(set.Exists);
            Assert.AreEqual("HumanMale", set.legacyRace);
            Assert.AreEqual(newRace.raceName, set.newRace);
            Assert.AreEqual(ShippedRoot, set.root, "all of them are in one MeshHides/HumanMale folder: " + string.Join(", ", set.paths));
            string folder = UMARecipeBuilderLegacyHides.FolderOf(ShippedRoot, legacyRace);
            foreach (string path in set.paths)
            {
                StringAssert.StartsWith(folder + "/LegacyHumanMale_", path);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<MeshHideAsset>(path), path);
            }
            // The recipes find the same hides: every hide for a hidden torso is in the set.
            foreach (MeshHideAsset hide in UMALegacyRecipeLibraryHook.FindHides("HumanMale", "MaleTorso"))
            {
                CollectionAssert.Contains(set.paths, AssetDatabase.GetAssetPath(hide));
            }

            // No set without both races.
            Assert.IsNotNull(UMARecipeBuilderLegacyHides.Find(legacyRace, null).problem);
            Assert.IsFalse(UMARecipeBuilderLegacyHides.Find(null, newRace).Exists);
        }

        [Test]
        public void ARaceBuiltFromTheSameBodySlotsSharesTheSet()
        {
            // A hide is named after the UMA 2 race and the body slot it hides, not after the race that wears it:
            // for a second race with those body slots the same assets are found. The window therefore works a
            // shared set out again on the first pair only.
            RaceData other = new UMARecipeBuilderLibraryRaces().Find("Human Female 3.0");
            RecipeBuilderHideSet own = UMARecipeBuilderLegacyHides.Find(legacyRace, newRace);
            if (other == null || other == newRace || !own.Exists)
            {
                Assert.Ignore("Human Female 3.0 or the shipped mesh hides are not installed.");
            }
            List<string> ownSlots = UMALegacyContentConverter.GetBaseSlotNames(newRace, true);
            if (!UMALegacyContentConverter.GetBaseSlotNames(other, true).Exists(ownSlots.Contains))
            {
                Assert.Ignore(other.raceName + " and " + newRace.raceName + " have no body slot in common.");
            }
            RecipeBuilderHideSet shared = UMARecipeBuilderLegacyHides.Find(legacyRace, other);
            Assert.IsNull(shared.problem, shared.problem);
            Assert.AreEqual(other.raceName, shared.newRace);
            Assert.IsTrue(shared.paths.Exists(own.paths.Contains), "the two races have hides in common");
            CollectionAssert.IsSubsetOf(shared.paths, own.paths);
        }

        [Test]
        public void ANewSetIsMadeInTheContentFolderAndUpdatedInPlace()
        {
            RecipeBuilderHideSet shipped = UMARecipeBuilderLegacyHides.Find(legacyRace, newRace);
            var shippedBytes = new Dictionary<string, byte[]>();
            foreach (string path in shipped.paths) shippedBytes[path] = File.ReadAllBytes(path);

            tempFolder = "Assets/__UMA2RecipeBuilderHides_" + System.Guid.NewGuid().ToString("N");
            UMALegacyContentConversionResult result = UMARecipeBuilderLegacyHides.Create(legacyRace, newRace, tempFolder);
            Assert.Greater(result.CreatedHides.Count, 0, string.Join(" | ", result.Warnings));
            Assert.AreEqual(0, result.UpdatedHides.Count);
            string folder = UMARecipeBuilderLegacyHides.FolderOf(tempFolder, legacyRace);
            Assert.AreEqual(tempFolder + "/" + UMALegacyContentConverter.HideFolderName + "/HumanMale", folder);
            var made = new List<string>();
            foreach (MeshHideAsset hide in result.CreatedHides)
            {
                string path = AssetDatabase.GetAssetPath(hide);
                StringAssert.StartsWith(folder + "/", path);
                Assert.IsFalse(EditorUtility.IsDirty(hide), "each hide is saved: " + path);
                Assert.IsTrue(File.Exists(path), path);
                made.Add(path);
            }
            if (shipped.Exists)
            {
                CollectionAssert.AreEqual(FileNames(shipped.paths), FileNames(made), "the same hides as the shipped set");
            }

            // Both sets are found now; as they are in two folders, they cannot be updated as one.
            RecipeBuilderHideSet both = UMARecipeBuilderLegacyHides.Find(legacyRace, newRace);
            Assert.AreEqual(shipped.paths.Count + made.Count, both.paths.Count);
            if (shipped.Exists) Assert.IsNull(both.root);
            else Assert.AreEqual(tempFolder, both.root);

            // Again in the same folder: the same assets are updated, none is added. A locked one is left alone.
            MeshHideAsset locked = result.CreatedHides[0];
            locked.autoGenerationLocked = true;
            result = UMARecipeBuilderLegacyHides.Create(legacyRace, newRace, tempFolder);
            Assert.AreEqual(0, result.CreatedHides.Count);
            Assert.AreEqual(made.Count - 1, result.UpdatedHides.Count);
            CollectionAssert.DoesNotContain(result.UpdatedHides, locked);
            Assert.AreEqual(made.Count, AssetDatabase.FindAssets("t:MeshHideAsset", new[] { tempFolder }).Length);

            // The shipped hides were not written.
            foreach (KeyValuePair<string, byte[]> pair in shippedBytes)
            {
                CollectionAssert.AreEqual(pair.Value, File.ReadAllBytes(pair.Key), pair.Key + " was changed");
            }

            // A folder outside Assets is refused.
            result = UMARecipeBuilderLegacyHides.Create(legacyRace, newRace, "Library/Hides");
            Assert.AreEqual(0, result.CreatedHides.Count);
            Assert.AreEqual(1, result.Warnings.Count);
        }
    }
}
