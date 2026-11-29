using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Covers the avatar's "Don't Save Generated Objects" option: the generated Root,
    /// renderers and Animator avatar are flagged so that a prefab or scene save leaves
    /// them out, and a prefab instance is only unpacked when its asset holds them.
    /// </summary>
    public sealed class DynamicCharacterAvatarDontSaveGeneratedTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> resources = new List<Object>();
        private Scene scene;
        private DynamicCharacterAvatar avatar;
        private GameObject root;
        private SkinnedMeshRenderer generated;
        private string folder;

        [SetUp]
        public void SetUp()
        {
            scene = EditorSceneManager.NewPreviewScene();
            var go = new GameObject("Dont save generated test");
            SceneManager.MoveGameObjectToScene(go, scene);
            avatar = go.AddComponent<DynamicCharacterAvatar>();
            avatar.editorTimeGeneration = false;
            avatar.enabled = false;

            // The shape a build leaves behind: a Root with bones and a generated renderer.
            root = new GameObject("Root");
            root.transform.SetParent(avatar.transform, false);
            var global = new GameObject("Global");
            global.transform.SetParent(root.transform, false);
            var hips = new GameObject("Hips");
            hips.transform.SetParent(global.transform, false);
            generated = Renderer("UMARenderer", "UMAMesh");
            generated.gameObject.AddComponent<UMAGeneratedRenderer>();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(scene);
            foreach (var resource in resources)
                if (resource != null) Object.DestroyImmediate(resource);
            resources.Clear();
            if (!string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder))
                AssetDatabase.DeleteAsset(folder);
            folder = null;
        }

        [Test]
        public void OptionOffLeavesGeneratedObjectsSaveable()
        {
            avatar.dontSaveGeneratedObjects = false;
            avatar.RefreshGeneratedObjectSaveFlags();

            Assert.That(root.hideFlags, Is.EqualTo(HideFlags.None));
            Assert.That(generated.gameObject.hideFlags, Is.EqualTo(HideFlags.None));
            Assert.That(avatar.GeneratedObjectsAreExcludedFromSave(), Is.False);
        }

        [Test]
        public void OptionOnFlagsRootAndGeneratedRenderersOnly()
        {
            var authored = Renderer("Custom hair", "Authored mesh");
            var ignored = Renderer("UMARenderer 2", "UMAMesh 2");
            ignored.gameObject.AddComponent<UMAGeneratedRenderer>();
            ignored.gameObject.tag = UMASettings.GetIgnoreTag();

            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();

            Assert.That(root.hideFlags, Is.EqualTo(HideFlags.DontSaveInEditor));
            Assert.That(generated.gameObject.hideFlags, Is.EqualTo(HideFlags.DontSaveInEditor));
            Assert.That(authored.gameObject.hideFlags, Is.EqualTo(HideFlags.None), "An authored renderer is still saved.");
            Assert.That(ignored.gameObject.hideFlags, Is.EqualTo(HideFlags.None), "A renderer with the ignore tag is still saved.");
            Assert.That(avatar.gameObject.hideFlags, Is.EqualTo(HideFlags.None), "The avatar itself is still saved.");
            Assert.That(avatar.GeneratedObjectsAreExcludedFromSave(), Is.True);
        }

        [Test]
        public void TurningOptionOffClearsOnlyTheSaveFlag()
        {
            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();
            root.hideFlags |= HideFlags.NotEditable;

            avatar.dontSaveGeneratedObjects = false;
            avatar.RefreshGeneratedObjectSaveFlags();

            Assert.That(root.hideFlags, Is.EqualTo(HideFlags.NotEditable), "Other hide flags are left alone.");
            Assert.That(generated.gameObject.hideFlags, Is.EqualTo(HideFlags.None));
            Assert.That(avatar.GeneratedObjectsAreExcludedFromSave(), Is.False);
        }

        [Test]
        public void ExcludedFromSaveIsFalseWhileAnObjectIsUnflagged()
        {
            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();
            var late = Renderer("UMARenderer 3", "UMAMesh 3");
            late.gameObject.AddComponent<UMAGeneratedRenderer>();

            Assert.That(avatar.GeneratedObjectsAreExcludedFromSave(), Is.False,
                "A generated renderer without the flag would be written by a save.");

            avatar.RefreshGeneratedObjectSaveFlags();
            Assert.That(avatar.GeneratedObjectsAreExcludedFromSave(), Is.True);
        }

        [Test]
        public void GeneratedAnimatorAvatarFollowsTheOption()
        {
            var animator = avatar.gameObject.AddComponent<Animator>();
            var generatedAvatar = AvatarBuilder.BuildGenericAvatar(avatar.gameObject, "");
            resources.Add(generatedAvatar);
            animator.avatar = generatedAvatar;

            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();
            Assert.That(generatedAvatar.hideFlags & HideFlags.DontSaveInEditor, Is.EqualTo(HideFlags.DontSaveInEditor));
            Assert.That(avatar.GeneratedObjectsAreExcludedFromSave(), Is.True);

            avatar.dontSaveGeneratedObjects = false;
            avatar.RefreshGeneratedObjectSaveFlags();
            Assert.That(generatedAvatar.hideFlags & HideFlags.DontSaveInEditor, Is.EqualTo(HideFlags.None));
        }

        [Test]
        public void SavedPrefabOmitsGeneratedObjectsWhenOptionIsOn()
        {
            var authored = Renderer("Custom hair", "Authored mesh");
            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(avatar.gameObject, PrefabPath("On"));

            Assert.That(prefab.transform.Find("Root") == null, Is.True, "Root must not be in the prefab.");
            Assert.That(prefab.transform.Find("UMARenderer") == null, Is.True, "The generated renderer must not be in the prefab.");
            Assert.That(prefab.transform.Find(authored.name) != null, Is.True, "Authored children stay in the prefab.");
            Assert.That(prefab.GetComponent<DynamicCharacterAvatar>().dontSaveGeneratedObjects, Is.True);
            Assert.That(root != null && generated != null, Is.True, "Saving leaves the scene objects in place.");
        }

        [Test]
        public void SavedPrefabKeepsGeneratedObjectsWhenOptionIsOff()
        {
            avatar.dontSaveGeneratedObjects = false;
            avatar.RefreshGeneratedObjectSaveFlags();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(avatar.gameObject, PrefabPath("Off"));

            Assert.That(prefab.transform.Find("Root/Global/Hips") != null, Is.True);
            Assert.That(prefab.transform.Find("UMARenderer") != null, Is.True);
        }

        [Test]
        public void PrefabInstanceWithoutSavedOutputIsNotUnpacked()
        {
            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();
            PrefabUtility.SaveAsPrefabAssetAndConnect(avatar.gameObject, PrefabPath("OnConnected"), InteractionMode.AutomatedAction);

            Assert.That(PrefabUtility.IsPartOfPrefabInstance(avatar.gameObject), Is.True);
            Assert.That(PrefabUtility.IsPartOfPrefabInstance(root), Is.False, "Root belongs to the instance only.");
            Assert.That(PrefabUtility.GetAddedGameObjects(avatar.gameObject).Count, Is.Zero,
                "Flagged objects are not listed as overrides.");
            Assert.That(PrefabBlocksGeneration(), Is.False);

            UnpackPrefabIfItBlocksGeneration();

            Assert.That(PrefabUtility.IsPartOfPrefabInstance(avatar.gameObject), Is.True, "Still a prefab instance.");

            // What a rebuild does: the old output can be destroyed without unpacking.
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(generated.gameObject);
            Assert.That(avatar.transform.Find("Root") == null, Is.True);
            Assert.That(PrefabUtility.IsPartOfPrefabInstance(avatar.gameObject), Is.True);
        }

        [Test]
        public void ApplyingOverridesKeepsGeneratedObjectsOutOfThePrefab()
        {
            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();
            string path = PrefabPath("OnApplied");
            PrefabUtility.SaveAsPrefabAssetAndConnect(avatar.gameObject, path, InteractionMode.AutomatedAction);
            avatar.showPlaceholder = !avatar.showPlaceholder;
            PrefabUtility.RecordPrefabInstancePropertyModifications(avatar);

            PrefabUtility.ApplyPrefabInstance(avatar.gameObject, InteractionMode.AutomatedAction);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab.transform.childCount, Is.Zero);
            Assert.That(prefab.GetComponent<DynamicCharacterAvatar>().showPlaceholder, Is.EqualTo(avatar.showPlaceholder));
        }

        [Test]
        public void PrefabInstanceHoldingSavedOutputIsUnpacked()
        {
            avatar.dontSaveGeneratedObjects = false;
            avatar.RefreshGeneratedObjectSaveFlags();
            PrefabUtility.SaveAsPrefabAssetAndConnect(avatar.gameObject, PrefabPath("OffConnected"), InteractionMode.AutomatedAction);

            Assert.That(PrefabUtility.IsPartOfPrefabInstance(root), Is.True);
            Assert.That(PrefabBlocksGeneration(), Is.True);

            UnpackPrefabIfItBlocksGeneration();

            Assert.That(PrefabUtility.IsPartOfPrefabInstance(avatar.gameObject), Is.False, "Unpacked, as before.");
        }

        [Test]
        public void PrefabInstanceHoldingSavedOutputStaysPackedWhenUnpackIsOff()
        {
            avatar.dontSaveGeneratedObjects = false;
            avatar.UnpackPrefabOnBuild = false;
            avatar.RefreshGeneratedObjectSaveFlags();
            PrefabUtility.SaveAsPrefabAssetAndConnect(avatar.gameObject, PrefabPath("OffNoUnpack"), InteractionMode.AutomatedAction);

            UnpackPrefabIfItBlocksGeneration();

            Assert.That(PrefabUtility.IsPartOfPrefabInstance(avatar.gameObject), Is.True);
        }

        [Test]
        public void ObjectsFromThePrefabAssetAreNeverFlagged()
        {
            // An older prefab saved with its bones: turning the option on must not hide
            // objects the asset owns, or they would silently drop out of overrides.
            avatar.dontSaveGeneratedObjects = false;
            avatar.RefreshGeneratedObjectSaveFlags();
            PrefabUtility.SaveAsPrefabAssetAndConnect(avatar.gameObject, PrefabPath("Old"), InteractionMode.AutomatedAction);

            avatar.dontSaveGeneratedObjects = true;
            avatar.RefreshGeneratedObjectSaveFlags();

            Assert.That(root.hideFlags, Is.EqualTo(HideFlags.None));
            Assert.That(generated.gameObject.hideFlags, Is.EqualTo(HideFlags.None));
            Assert.That(avatar.GeneratedObjectsAreExcludedFromSave(), Is.False);
        }

        private bool PrefabBlocksGeneration()
        {
            return (bool)typeof(DynamicCharacterAvatar).GetMethod("PrefabBlocksGeneration", PrivateInstance)
                .Invoke(avatar, null);
        }

        private void UnpackPrefabIfItBlocksGeneration()
        {
            typeof(DynamicCharacterAvatar).GetMethod("UnpackPrefabIfItBlocksGeneration", PrivateInstance)
                .Invoke(avatar, null);
        }

        private string PrefabPath(string name)
        {
            if (string.IsNullOrEmpty(folder))
            {
                string folderName = "__UMADontSaveGeneratedTests_" + GUID.Generate();
                AssetDatabase.CreateFolder("Assets", folderName);
                folder = "Assets/" + folderName;
            }
            return folder + "/" + name + ".prefab";
        }

        private SkinnedMeshRenderer Renderer(string objectName, string meshName)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(avatar.transform, false);
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            var mesh = new Mesh { name = meshName };
            resources.Add(mesh);
            renderer.sharedMesh = mesh;
            return renderer;
        }
    }
}
