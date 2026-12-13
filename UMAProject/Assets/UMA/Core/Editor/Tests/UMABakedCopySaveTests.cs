#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Saving the Global Library leaves out the race-baked slot copies ("&lt;slot&gt;_baked_&lt;race&gt;")
    /// that character builds add in memory, and keeps them in memory, so built characters keep working
    /// and the next build finds them.
    /// </summary>
    /// <remarks>
    /// The tests never write the library asset. They capture what a save would write with
    /// EditorJsonUtility (the same serialized fields), add and remove their own items in memory only, and
    /// check that the file on disk is byte-identical afterwards and that the library was not marked as
    /// changed.
    /// </remarks>
    public sealed class UMABakedCopySaveTests
    {
        private const string SourceName = "UMABakedCopySaveTests_Source";

        private readonly List<Object> objects = new List<Object>();
        private UMAAssetIndexer indexer;
        private string indexerPath;
        private byte[] fileBefore;
        private int dirtyCount;

        [Serializable]
        private sealed class WrittenItem
        {
            public string _Name;
            public string _Guid;
            public string _Path;
            public int Index;
        }

        [Serializable]
        private sealed class WrittenLibrary
        {
            public List<WrittenItem> SerializedItems;
        }

        [Serializable]
        private sealed class WrittenWrapper
        {
            public WrittenLibrary MonoBehaviour;
        }

        [SetUp]
        public void SetUp()
        {
            indexer = UMAAssetIndexer.Instance;
            Assume.That(indexer, Is.Not.Null, "No Global Library.");
            indexerPath = AssetDatabase.GetAssetPath(indexer);
            Assume.That(File.Exists(indexerPath), Is.True, "Global Library asset not found at " + indexerPath);
            fileBefore = File.ReadAllBytes(indexerPath);
            dirtyCount = EditorUtility.GetDirtyCount(indexer);
        }

        [TearDown]
        public void TearDown()
        {
            if (indexer != null)
            {
                // Copies a failed test left taken out, then whatever items it left behind.
                PutBackAfterProjectSave();
                Dictionary<string, AssetItem> slots = indexer.GetAssetDictionary(typeof(SlotDataAsset));
                var mine = slots.Keys.Where(n => n.StartsWith(SourceName, StringComparison.Ordinal)).ToList();
                MethodInfo remove = typeof(UMAAssetIndexer).GetMethod("RemoveInMemoryItem", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (string name in mine)
                {
                    AssetItem item = slots[name];
                    slots.Remove(name);
                    remove.Invoke(indexer, new object[] { item });
                }
                for (int i = indexer.SerializedItems.Count - 1; i >= 0; i--)
                {
                    AssetItem item = indexer.SerializedItems[i];
                    if (item != null && item._Name != null && item._Name.StartsWith(SourceName, StringComparison.Ordinal))
                    {
                        remove.Invoke(indexer, new object[] { item });
                    }
                }
            }
            foreach (Object o in objects)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            objects.Clear();
            if (indexerPath != null)
            {
                Assert.That(File.ReadAllBytes(indexerPath).SequenceEqual(fileBefore), Is.True, "The Global Library file is byte-identical.");
            }
        }

        // ---------------------------------------------------------------- helpers

        private SlotDataAsset NewSlot(string slotName, string bakedFrom = null)
        {
            var slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            slot.name = slotName;
            typeof(SlotDataAsset).GetMethod("SetSlotName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(slot, new object[] { slotName });
            if (bakedFrom != null)
            {
                slot.isBaked = true;
                typeof(SlotDataAsset).GetField("_sourceSlotName", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(slot, bakedFrom);
            }
            objects.Add(slot);
            return slot;
        }

        /// <summary>A race-baked copy added to the library the way a character build adds it.</summary>
        private SlotDataAsset AddBakedCopy(string source, string race)
        {
            SlotDataAsset copy = NewSlot(source + "_baked_" + race, source);
            indexer.ProcessNewItem(copy, false, false);
            Assert.That(indexer.HasAsset<SlotDataAsset>(copy.slotName), Is.True);
            return copy;
        }

        private AssetItem ItemOf(string name) => indexer.GetAssetDictionary(typeof(SlotDataAsset))[name];

        private bool InItemList(AssetItem item) => indexer.SerializedItems.Any(ai => ReferenceEquals(ai, item));

        /// <summary>The item list a save of the library would write now.</summary>
        private List<WrittenItem> WrittenNow()
        {
            string json = EditorJsonUtility.ToJson(indexer);
            WrittenLibrary library = JsonUtility.FromJson<WrittenWrapper>(json)?.MonoBehaviour;
            if (library == null || library.SerializedItems == null)
            {
                library = JsonUtility.FromJson<WrittenLibrary>(json);
            }
            Assert.That(library?.SerializedItems, Is.Not.Null, "The library's item list could not be read from its JSON.");
            return library.SerializedItems;
        }

        private static void InvokeSaveHook(params string[] paths)
        {
            Type hook = typeof(UMAAssetIndexer).Assembly.GetType("UMA.UMAAssetIndexerSaveProcessor");
            Assert.That(hook, Is.Not.Null, "UMAAssetIndexerSaveProcessor not found.");
            hook.GetMethod("OnWillSaveAssets", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { paths });
        }

        /// <summary>What the next Editor update does after a project save took copies out.</summary>
        private void PutBackAfterProjectSave()
        {
            typeof(UMAAssetIndexer).GetMethod("PutBackAfterProjectSave", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(indexer, null);
        }

        private bool PutBackIsQueued()
        {
            EditorApplication.CallbackFunction update = EditorApplication.update;
            return update != null && update.GetInvocationList()
                .Any(d => ReferenceEquals(d.Target, indexer) && d.Method.Name == "PutBackAfterProjectSave");
        }

        private void AssertItemListIntact()
        {
            for (int i = 0; i < indexer.SerializedItems.Count; i++)
            {
                AssetItem item = indexer.SerializedItems[i];
                if (item != null && item.Index != i)
                {
                    Assert.Fail("Item " + i + " (" + item._Name + ") says it is at " + item.Index + ".");
                }
            }
            Assert.That(EditorUtility.GetDirtyCount(indexer), Is.EqualTo(dirtyCount), "The library was not marked as changed.");
        }

        private static void AssertNoCopiesWritten(List<WrittenItem> written)
        {
            for (int i = 0; i < written.Count; i++)
            {
                WrittenItem w = written[i];
                if (string.IsNullOrEmpty(w._Name)) continue;
                Assert.That(w._Name.StartsWith(SourceName, StringComparison.Ordinal), Is.False, "Test copy written: " + w._Name);
                bool pathless = string.IsNullOrEmpty(w._Guid) && string.IsNullOrEmpty(w._Path);
                Assert.That(pathless && w._Name.Contains("_baked_"), Is.False, "In-memory baked copy written: " + w._Name);
                Assert.That(w.Index, Is.EqualTo(i), "Written item " + w._Name + " is numbered by its place.");
            }
        }

        // ---------------------------------------------------------------- tests

        [Test]
        public void LibraryIsWrittenWithoutInMemoryBakedCopies()
        {
            SlotDataAsset live = AddBakedCopy(SourceName, "RaceA");
            SlotDataAsset released = AddBakedCopy(SourceName, "RaceB");
            AssetItem liveItem = ItemOf(live.slotName);
            AssetItem releasedItem = ItemOf(released.slotName);
            releasedItem.FreeReference();
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(liveItem), Is.True);
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(releasedItem), Is.True, "A released copy is still known by its name.");

            // What a save writes: every item that is not an in-memory copy, in the same order.
            List<string> expected = indexer.SerializedItems
                .Where(ai => ai != null && !UMAAssetIndexer.IsInMemoryBakedCopy(ai))
                .Select(ai => ai._Name).ToList();
            List<WrittenItem> written = null;
            bool foundWhileWriting = false;
            indexer.WriteWithoutInMemoryBakedCopies(() =>
            {
                written = WrittenNow();
                foundWhileWriting = indexer.HasAsset<SlotDataAsset>(live.slotName);
            });

            Assert.That(written, Is.Not.Null);
            AssertNoCopiesWritten(written);
            Assert.That(written.Where(w => !string.IsNullOrEmpty(w._Name)).Select(w => w._Name).ToList(), Is.EqualTo(expected),
                "Every other item is written, in order.");
            Assert.That(foundWhileWriting, Is.True, "Lookups find the copy while the library is written.");

            // The copies stay in memory.
            Assert.That(InItemList(liveItem) && InItemList(releasedItem), Is.True, "The copies are back in the item list.");
            Assert.That(ReferenceEquals(ItemOf(live.slotName), liveItem), Is.True);
            Assert.That(ReferenceEquals(ItemOf(released.slotName), releasedItem), Is.True);
            Assert.That(liveItem._SerializedItem, Is.SameAs(live), "The live copy still holds its slot.");
            Assert.That(live != null, Is.True, "The copy is not destroyed: built characters still wear it.");
            AssertItemListIntact();
        }

        [Test]
        public void ProjectSaveLeavesCopiesOutUntilTheNextEditorUpdate()
        {
            SlotDataAsset kept = AddBakedCopy(SourceName, "RaceA");
            SlotDataAsset dropped = AddBakedCopy(SourceName + "Other", "RaceA");
            AssetItem keptItem = ItemOf(kept.slotName);
            AssetItem droppedItem = ItemOf(dropped.slotName);

            InvokeSaveHook("Assets/SomethingElse.asset");
            Assert.That(InItemList(keptItem), Is.True, "A save without the library leaves the list alone.");
            Assert.That(PutBackIsQueued(), Is.False);

            InvokeSaveHook("Assets/SomethingElse.asset", indexerPath);
            Assert.That(InItemList(keptItem) || InItemList(droppedItem), Is.False, "The copies are out while Unity writes the library.");
            Assert.That(PutBackIsQueued(), Is.True, "They go back on the next Editor update.");
            AssertNoCopiesWritten(WrittenNow());
            Assert.That(indexer.HasAsset<SlotDataAsset>(kept.slotName), Is.True, "Lookups still find the copy.");
            AssertItemListIntact();

            // Before that update: one copy is dropped (its slot changed) and a build bakes a new one.
            Assert.That(indexer.DropBakedCopies(NewSlot(SourceName + "Other")), Is.EqualTo(1));
            SlotDataAsset baked = AddBakedCopy(SourceName, "RaceB");

            PutBackAfterProjectSave();
            Assert.That(PutBackIsQueued(), Is.False);
            Assert.That(InItemList(keptItem), Is.True, "The kept copy is back.");
            Assert.That(InItemList(droppedItem), Is.False, "The dropped copy stays out.");
            Assert.That(indexer.HasAsset<SlotDataAsset>(dropped.slotName), Is.False);
            Assert.That(InItemList(ItemOf(baked.slotName)), Is.True, "The copy baked meanwhile stays.");
            Assert.That(ReferenceEquals(ItemOf(kept.slotName), keptItem), Is.True);
            AssertItemListIntact();
        }

        [Test]
        public void OnlyInMemoryBakedCopiesAreLeftOut()
        {
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(null), Is.False);

            AssetItem asset = indexer.SerializedItems.FirstOrDefault(ai => ai != null && ai._Type == typeof(SlotDataAsset) && !string.IsNullOrEmpty(ai._Guid));
            Assume.That(asset, Is.Not.Null, "The library has no slot assets.");
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(asset), Is.False, "A slot asset in the project.");

            SlotDataAsset plain = NewSlot(SourceName + "_Plain");
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(new AssetItem(typeof(SlotDataAsset), plain)), Is.False,
                "An in-memory slot that was not baked.");

            SlotDataAsset copy = NewSlot(SourceName + "_baked_RaceA", SourceName);
            var withGuid = new AssetItem(typeof(SlotDataAsset), copy) { _Guid = "0123456789abcdef0123456789abcdef" };
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(withGuid), Is.False, "An item with a GUID belongs to an asset.");

            var releasedWithPath = new AssetItem(typeof(SlotDataAsset), copy) { _Path = "Assets/Baked/" + copy.slotName + ".asset" };
            releasedWithPath.FreeReference();
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(releasedWithPath), Is.False, "A released item with a path belongs to an asset.");

            var released = new AssetItem(typeof(SlotDataAsset), copy);
            released.FreeReference();
            Assert.That(UMAAssetIndexer.IsInMemoryBakedCopy(released), Is.True, "A released in-memory copy.");
        }
    }
}
#endif
