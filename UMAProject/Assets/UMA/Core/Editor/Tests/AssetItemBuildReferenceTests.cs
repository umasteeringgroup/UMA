using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    public sealed class AssetItemBuildReferenceTests
    {
        private string assetFolder;
        private SlotDataAsset slot;
        private UMAAssetIndexer indexer;

        [SetUp]
        public void SetUp()
        {
            assetFolder = "Assets/__UMAAssetItemBuildTests_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", assetFolder.Substring("Assets/".Length));
            slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            slot.name = "BuildReferenceSlot";
            AssetDatabase.CreateAsset(slot, assetFolder + "/Slot.asset");
            indexer = ScriptableObject.CreateInstance<UMAAssetIndexer>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(indexer);
            AssetDatabase.DeleteAsset(assetFolder);
        }

        [TestCase(false)]
        public void BuildReferencesSkipNullAndEmptyRecordsAndRetainValidAssets(bool addReferences)
        {
            var valid = CreateSlotItem();
            var addressable = CreateSlotItem();
            addressable.IsAddressable = true;
            addressable._SerializedItem = slot;
            var ignored = CreateSlotItem();
            ignored.Ignore = true;
            ignored._SerializedItem = slot;
            var empty = new AssetItem(null, null, null, null);
            indexer.SerializedItems.Add(empty);
            indexer.SerializedItems.Add(null);
            indexer.SerializedItems.Add(valid);
            indexer.SerializedItems.Add(addressable);
            indexer.SerializedItems.Add(ignored);

            if (addReferences) indexer.AddReferences();
            else indexer.UpdateReferences();

            Assert.That(valid._SerializedItem, Is.SameAs(slot));
            Assert.That(addressable._SerializedItem, Is.Null);
            Assert.That(ignored._SerializedItem, Is.Null);
            Assert.That(indexer.SerializedItems.Count, Is.EqualTo(5), "Preparing a build must preserve index positions.");
            Assert.That(indexer.SerializedItems[2], Is.SameAs(valid));
        }

        [TestCase(false)]
        public void ReferenceCleanupSkipsNullRecordsAndReleasesRemainingAssets(bool removeReferences)
        {
            var valid = CreateSlotItem();
            valid._SerializedItem = slot;
            valid.ReferenceCount = 2;
            var kept = CreateSlotItem();
            kept._SerializedItem = slot;
            kept.ReferenceCount = 3;
            kept.IsAlwaysLoaded = true;
            var empty = new AssetItem(null, null, null, null);
            indexer.SerializedItems.Add(valid);
            indexer.SerializedItems.Add(null);
            indexer.SerializedItems.Add(empty);
            indexer.SerializedItems.Add(kept);

            if (removeReferences) indexer.RemoveReferences();
            else indexer.ClearReferences();

            Assert.That(valid._SerializedItem, Is.Null);
            Assert.That(valid.ReferenceCount, Is.Zero);
            Assert.That(kept._SerializedItem, Is.Null);
            Assert.That(kept.ReferenceCount, Is.Zero);
            Assert.That(kept.IsAlwaysLoaded, Is.True);
            CollectionAssert.AreEqual(
                new AssetItem[] { valid, null, empty, kept },
                indexer.SerializedItems,
                "Releasing references must preserve index entries and positions.");
        }

        [Test]
        public void PreprocessBuildHandlesDeserializedIndex()
        {
            indexer.SerializedItems.Add(null);
            indexer.SerializedItems.Add(new AssetItem(null, null, null, null));
            indexer.SerializedItems.Add(CreateSlotItem());
            var reloaded = Object.Instantiate(indexer);
            var singleton = typeof(UMAAssetIndexer).GetField("theIndexer", BindingFlags.Static | BindingFlags.NonPublic);
            var previousIndexer = singleton.GetValue(null);
            try
            {
                singleton.SetValue(null, reloaded);

                new BuildPreprocessor().OnPreprocessBuild(null);

                Assert.That(reloaded.SerializedItems[2]._SerializedItem, Is.SameAs(slot));
                Assert.That(reloaded.SerializedItems[2]._Type, Is.EqualTo(typeof(SlotDataAsset)));
            }
            finally
            {
                singleton.SetValue(null, previousIndexer);
                Object.DestroyImmediate(reloaded);
            }
        }

        [Test]
        public void StoredLookupTypeIsPreservedWhenObjectHasDerivedType()
        {
            var controller = new AnimatorOverrideController();
            string typeName = nameof(RuntimeAnimatorController);
            bool hadLookup = UMAAssetIndexer.TypeFromString.TryGetValue(typeName, out var previousType);
            try
            {
                UMAAssetIndexer.TypeFromString[typeName] = typeof(RuntimeAnimatorController);
                var item = new AssetItem(typeof(RuntimeAnimatorController), "Controller", "", controller);
                ClearCachedType(item);
                Assert.That(item._Type, Is.EqualTo(typeof(RuntimeAnimatorController)));
            }
            finally
            {
                if (hadLookup) UMAAssetIndexer.TypeFromString[typeName] = previousType;
                else UMAAssetIndexer.TypeFromString.Remove(typeName);
                Object.DestroyImmediate(controller);
            }
        }

        private AssetItem CreateSlotItem()
        {
            return new AssetItem(typeof(SlotDataAsset), slot.name, AssetDatabase.GetAssetPath(slot), null);
        }

        private static void ClearCachedType(AssetItem item)
        {
            typeof(AssetItem).GetField("_TheType", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(item, null);
        }
    }
}
