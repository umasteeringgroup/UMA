#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class UMASlotProcessingUtilExistingSlotTests
    {
        private string testFolder;

        [SetUp]
        public void SetUp()
        {
            string folderName = "__UMAExistingSlotLookupTests_" + Guid.NewGuid().ToString("N");
            testFolder = "Assets/" + folderName;
            AssetDatabase.CreateFolder("Assets", folderName);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(testFolder))
            {
                AssetDatabase.DeleteAsset(testFolder);
            }
        }

        [Test]
        public void ExistingSlotLookupFindsNonUdimSlotAliasOutsideIntendedFolder()
        {
            const string slotName = "UMA_ExistingSlotLookup_Test";
            string existingPath = testFolder + "/StoredSomewhereElse.asset";

            SlotDataAsset existing = ScriptableObject.CreateInstance<SlotDataAsset>();
            existing.PrepareForAssetPath(existingPath, slotName + "_slot");
            AssetDatabase.CreateAsset(existing, existingPath);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssets();

            Type lookupType = typeof(UMASlotProcessingUtil).GetNestedType(
                "ExistingSlotAssetLookup",
                BindingFlags.NonPublic);
            Assert.NotNull(lookupType);

            object lookup = Activator.CreateInstance(lookupType, true);
            MethodInfo findMethod = lookupType.GetMethod(
                "Find",
                BindingFlags.Instance | BindingFlags.Public);
            Assert.NotNull(findMethod);

            var found = findMethod.Invoke(
                lookup,
                new object[]
                {
                    slotName,
                    "Assets/AnUnrelatedDestination/" + slotName + "_slot.asset"
                }) as SlotDataAsset;

            Assert.AreSame(existing, found);
            Assert.AreEqual(existingPath, AssetDatabase.GetAssetPath(found));

            var result = new UMASlotProcessingUtil.SlotBuildResult();
            result.AddSlotWrite(found, true);

            Assert.IsTrue(result.SlotWasReplaced[found]);
            Assert.AreEqual(existingPath, result.SlotWrittenPath[found]);
        }

        [Test]
        public void PersistentSlotObjectNameMatchesFilenameWithoutChangingLogicalSlotName()
        {
            const string logicalName = "UMA30_Body_UDIM1004";
            string path = testFolder + "/" + logicalName + "_slot.asset";
            SlotDataAsset slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            slot.name = logicalName;

            slot.PrepareForAssetPath(path, logicalName);
            AssetDatabase.CreateAsset(slot, path);
            AssetDatabase.SaveAssets();

            SlotDataAsset reloaded = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(path);
            Assert.That(reloaded, Is.Not.Null);
            Assert.That(reloaded.name, Is.EqualTo(logicalName + "_slot"));
            Assert.That(reloaded.slotName, Is.EqualTo(logicalName));
            Assert.That(reloaded.sourceSlot, Is.EqualTo(logicalName));

            // Rebuilding the same slot must not undo Unity's main-object repair.
            reloaded.PrepareForAssetPath(path, logicalName);
            Assert.That(reloaded.name, Is.EqualTo(logicalName + "_slot"));
            Assert.That(reloaded.slotName, Is.EqualTo(logicalName));
        }
    }

    public sealed class UMASlotProcessingUtilUdimMetadataTests
    {
        private string testFolder;
        private GameObject sourceObject;
        private SkinnedMeshRenderer sourceRenderer;

        [SetUp]
        public void SetUp()
        {
            string folderName =
                "__UMAUdimMetadataTests_" + Guid.NewGuid().ToString("N");
            testFolder = "Assets/" + folderName;
            AssetDatabase.CreateFolder("Assets", folderName);

            var sourceMesh = new Mesh { name = "UDIM Source Mesh" };
            AssetDatabase.CreateAsset(sourceMesh, testFolder + "/SourceMesh.asset");

            sourceObject = new GameObject("UDIM Source Renderer");
            sourceRenderer = sourceObject.AddComponent<SkinnedMeshRenderer>();
            sourceRenderer.sharedMesh = sourceMesh;
        }

        [TearDown]
        public void TearDown()
        {
            if (sourceObject != null)
            {
                UnityEngine.Object.DestroyImmediate(sourceObject);
            }
            if (!string.IsNullOrEmpty(testFolder))
            {
                AssetDatabase.DeleteAsset(testFolder);
            }
        }

        [Test]
        public void UdimSeamKeysIncludeDuplicatedVerticesSharedAcrossTiles()
        {
            var tileMembershipByOriginalVertex = new Dictionary<int, HashSet<(int u, int v)>>
            {
                { 0, new HashSet<(int u, int v)> { (0, 0) } },
                { 1, new HashSet<(int u, int v)> { (1, 0) } }
            };

            MethodInfo buildSeamKeys = GetMetadataMethod("BuildUdimSeamKeys");
            var seamKeys = buildSeamKeys.Invoke(
                null,
                new object[]
                {
                    new[] { Vector3.zero, Vector3.zero },
                    tileMembershipByOriginalVertex
                }) as Dictionary<int, int>;

            Assert.NotNull(seamKeys);
            Assert.That(seamKeys[0], Is.EqualTo(0));
            Assert.That(seamKeys[1], Is.EqualTo(0));
        }

        private static MethodInfo GetMetadataMethod(string methodName)
        {
            MethodInfo method = typeof(UMASlotProcessingUtil).GetMethod(
                methodName,
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(method, "Missing metadata helper " + methodName + ".");
            return method;
        }
    }
}

#endif
