#if UNITY_EDITOR

using System.Reflection;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UMA.Editors.Tests
{
    public sealed class UMAAssetIndexerGeneratorTests
    {
        [Test]
        [Category("GeneratorBootstrap")]
        public void GeneratorPreviewCreationTargetCleanupFollowsActiveScene()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var get = typeof(EditorSceneManager).GetMethod("GetTargetSceneForNewGameObjects", flags);
            var clear = typeof(EditorSceneManager).GetMethod("ClearTargetSceneForNewGameObjects", flags);
            Scene original = SceneManager.GetActiveScene();
            Scene next = default;
            string path = "Assets/__GeneratorCreationTarget_" + System.Guid.NewGuid().ToString("N") + ".unity";
            try
            {
                clear.Invoke(null, null);
                GeneratorInstantiationIgnoresEditorPreviewCreationTarget();
                // Create the disposable scene through Unity serialization. NewScene(Additive)
                // refuses to run while the Test Runner's untitled scene is open.
                typeof(EditorSceneManager).GetMethod("CreateSceneAssetInternal", flags)
                    .Invoke(null, new object[] { path, false });
                next = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                Assert.That(SceneManager.SetActiveScene(next), Is.True);
                Assert.That((Scene)get.Invoke(null, null), Is.EqualTo(next),
                    "Preview cleanup must restore the active-scene fallback, not install an override to the old scene.");
            }
            finally
            {
                clear.Invoke(null, null);
                SceneManager.SetActiveScene(original);
                if (next.IsValid()) EditorSceneManager.CloseScene(next, true);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        [Category("GeneratorBootstrap")]
        public void GeneratorInstantiationIgnoresEditorPreviewCreationTarget()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            MethodInfo get = typeof(EditorSceneManager).GetMethod("GetTargetSceneForNewGameObjects", flags);
            MethodInfo set = typeof(EditorSceneManager).GetMethod("SetTargetSceneForNewGameObjects", flags,
                null, new[] { typeof(Scene) }, null);
            MethodInfo clear = typeof(EditorSceneManager).GetMethod("ClearTargetSceneForNewGameObjects", flags);
            Scene previousTarget = (Scene)get.Invoke(null, null);
            Scene destination = SceneManager.GetActiveScene();
            GameObject source = CreateGeneratorFixture("Generator Creation Target Test");
            Scene preview = EditorSceneManager.NewPreviewScene();
            GameObject clone = null;
            try
            {
                set.Invoke(null, new object[] { preview });
                clone = (GameObject)typeof(UMAAssetIndexer).GetMethod("InstantiateGeneratorInLoadedScene", flags)
                    .Invoke(null, new object[] { source });
                Assert.That(clone, Is.Not.Null);
                Assert.That(clone.scene, Is.EqualTo(destination),
                    "The generator must bypass Unity's implicit preview creation target.");
                clear.Invoke(null, null);
                EditorSceneManager.ClosePreviewScene(preview);
                Assert.That(clone != null && clone.scene.IsValid() && clone.scene.isLoaded, Is.True);
            }
            finally
            {
                clear.Invoke(null, null);
                if (clone != null) Object.DestroyImmediate(clone);
                Object.DestroyImmediate(source);
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
                // The getter falls back to the active scene when no override exists.
                // Setting that fallback would pin subsequent tests to this scene.
                if (previousTarget != destination && previousTarget.IsValid() && previousTarget.isLoaded)
                    set.Invoke(null, new object[] { previousTarget });
            }
        }

        [Test]
        [Category("UMA")]
        [Category("GeneratorBootstrap")]
        [Category("RendererLifecycle")]
        public void InternalGeneratorCleanupRemovesEveryDuplicateImmediately()
        {
            GameObject keeperObject = null;
            GameObject duplicateObject = null;
            GameObject userGeneratorObject = null;
            try
            {
                keeperObject = CreateGeneratorFixture("UMAGeneratorInternal");
                duplicateObject = CreateGeneratorFixture("UMAGeneratorInternal");
                userGeneratorObject = CreateGeneratorFixture("User Generator");

                UMAGenerator keeper = keeperObject.GetComponent<UMAGenerator>();
                UMAGenerator duplicate =
                    duplicateObject.GetComponent<UMAGenerator>();
                UMAGenerator userGenerator =
                    userGeneratorObject.GetComponent<UMAGenerator>();

                MethodInfo cleanup = typeof(UMAAssetIndexer).GetMethod(
                    "DestroyInternalGeneratorCandidates",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.NotNull(cleanup);

                cleanup.Invoke(
                    null,
                    new object[]
                    {
                        new[] { keeper, duplicate, userGenerator },
                        keeper
                    });

                Assert.IsTrue(
                    duplicateObject == null,
                    "A retained internal generator must be destroyed before it can run another Update.");
                Assert.IsFalse(
                    keeperObject == null,
                    "The selected internal generator must remain available.");
                Assert.IsFalse(
                    userGeneratorObject == null,
                    "Explicitly named user generators must not be removed.");
            }
            finally
            {
                if (keeperObject != null)
                {
                    Object.DestroyImmediate(keeperObject);
                }
                if (duplicateObject != null)
                {
                    Object.DestroyImmediate(duplicateObject);
                }
                if (userGeneratorObject != null)
                {
                    Object.DestroyImmediate(userGeneratorObject);
                }
            }
        }

        private static GameObject CreateGeneratorFixture(string objectName)
        {
            var result = new GameObject(objectName);
            result.SetActive(false);
            result.hideFlags = HideFlags.DontSave;
            result.AddComponent<UMAGenerator>();
            return result;
        }

        [Test]
        [Category("UMA")]
        [Category("Package Readiness")]
        public void DictionaryLoadPrefersPackagedAssetOverNullLegacyDuplicate()
        {
            UMAAssetIndexer indexer =
                ScriptableObject.CreateInstance<UMAAssetIndexer>();
            SlotDataAsset packagedSlot =
                ScriptableObject.CreateInstance<SlotDataAsset>();

            try
            {
                AssetItem packagedItem = new AssetItem(
                    typeof(SlotDataAsset),
                    "CapsuleCollider",
                    UMAPathUtility.ResolveInstallAssetPath(
                        "Core/Physics/CapsuleCollider/CapsuleColliderSlot.asset"),
                    packagedSlot);
                AssetItem missingLegacyItem = new AssetItem(
                    typeof(SlotDataAsset),
                    "CapsuleCollider",
                    UMAPathUtility.ResolveUma2ContentPath(
                        "Wearables/Example/AdditionalSlots/" +
                        "CapsuleCollider/U2CapsuleColliderSlot.asset"),
                    null);

                indexer.SerializedItems.Add(packagedItem);
                indexer.SerializedItems.Add(missingLegacyItem);
                indexer.DoInitialDictionaryLoad();

                AssetItem resolvedItem =
                    indexer.GetAssetItem<SlotDataAsset>("CapsuleCollider");
                Assert.That(resolvedItem, Is.SameAs(packagedItem));
                Assert.That(resolvedItem.Item, Is.SameAs(packagedSlot));
            }
            finally
            {
                Object.DestroyImmediate(packagedSlot);
                Object.DestroyImmediate(indexer);
            }
        }

        [Test]
        [Category("UMA")]
        [Category("GeneratorBootstrap")]
        public void UmaDataDestructionDoesNotCreateIndexerOrGenerator()
        {
            FieldInfo indexerInstanceField =
                typeof(UMAAssetIndexer).GetField(
                    "theIndexer",
                    BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo onDestroy = typeof(UMAData).GetMethod(
                "OnDestroy",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(indexerInstanceField);
            Assert.NotNull(onDestroy);

            object originalIndexer = indexerInstanceField.GetValue(null);
            GameObject dataObject = null;
            UMAData data = null;
            try
            {
                indexerInstanceField.SetValue(null, null);
                dataObject =
                    new GameObject("UMAData teardown bootstrap fixture");
                data = dataObject.AddComponent<UMAData>();

                onDestroy.Invoke(data, null);

                Assert.IsNull(
                    UMAAssetIndexer.bareInstance,
                    "UMAData teardown must not load the indexer or create a generator.");
            }
            finally
            {
                if (data != null)
                {
                    // The teardown method was invoked explicitly above.
                    data.staticCharacter = true;
                }
                if (dataObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(dataObject);
                }
                indexerInstanceField.SetValue(null, originalIndexer);
            }
        }

        [TestCase(typeof(UMADefaultMeshCombiner))]
        [Category("UMA")]
        [Category("RendererLifecycle")]
        public void SynchronousCombinerPathsReconcileRestoredRenderers(
            System.Type combinerType)
        {
            GameObject avatarObject = null;
            Mesh orphanMesh = null;
            try
            {
                avatarObject = new GameObject(
                    $"{combinerType.Name} reconciliation fixture");
                UMAData data = avatarObject.AddComponent<UMAData>();
                GameObject globalObject = new GameObject("Global");
                globalObject.transform.SetParent(
                    avatarObject.transform,
                    false);
                data.umaRoot = avatarObject;
                data.skeleton = new UMASkeleton(globalObject.transform);
                data.umaRecipe = new UMAData.UMARecipe
                {
                    slotDataList = System.Array.Empty<SlotData>()
                };
                data.SetRenderers(
                    System.Array.Empty<SkinnedMeshRenderer>());
                data.SetRendererAssets(
                    System.Array.Empty<UMARendererAsset>());

                GameObject orphanObject =
                    new GameObject("Custom Restored Renderer");
                orphanObject.transform.SetParent(
                    avatarObject.transform,
                    false);
                SkinnedMeshRenderer orphanRenderer = orphanObject
                    .AddComponent<SkinnedMeshRenderer>();
                orphanMesh = new Mesh { name = "UMAMesh" };
                orphanRenderer.sharedMesh = orphanMesh;

                Component combiner =
                    avatarObject.AddComponent(combinerType);
                System.Type declaringType =
                    combiner is UMAJobifiedMeshCombiner
                        ? typeof(UMAJobifiedMeshCombiner)
                        : typeof(UMADefaultMeshCombiner);
                MethodInfo ensureSetup = declaringType.GetMethod(
                    "EnsureUMADataSetup",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(ensureSetup);

                ensureSetup.Invoke(combiner, new object[] { data });

                Assert.IsTrue(
                    orphanObject == null,
                    $"{combinerType.Name} must reconcile an untracked generated renderer before allocating or reusing output.");
                Assert.IsTrue(
                    orphanMesh == null,
                    $"{combinerType.Name} must release the orphaned generated mesh as well as its renderer object.");
            }
            finally
            {
                if (orphanMesh != null)
                {
                    Object.DestroyImmediate(orphanMesh);
                }
                if (avatarObject != null)
                {
                    Object.DestroyImmediate(avatarObject);
                }
            }
        }

    }
}

#endif
