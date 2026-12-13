using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UMA.CharacterSystem;
using UMA.Editors.RecipeBuilder;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The Content Doctor's cleanup: which files of a folder count as leftovers, which stay unticked because
    /// something uses them, what Delete removes, and the Cleanup dialog. Everything is made in a temporary folder;
    /// the reference check only looks inside it.
    /// </summary>
    public sealed class UMARecipeBuilderCleanupTests
    {
        private string tempFolder;
        private UnityEngine.SceneManagement.Scene scene;

        [SetUp]
        public void SetUp()
        {
            UMARecipeBuilderCleanup.UseTrash = false;
            tempFolder = "Assets/__UMARecipeBuilderCleanupTests_" + System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(tempFolder));
            scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            UMARecipeBuilderCleanup.UseTrash = true;
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            if (!string.IsNullOrEmpty(tempFolder) && AssetDatabase.IsValidFolder(tempFolder)) AssetDatabase.DeleteAsset(tempFolder);
            tempFolder = null;
        }

        private string Folder(string relative)
        {
            string path = tempFolder;
            foreach (string part in relative.Split('/'))
            {
                if (!AssetDatabase.IsValidFolder(path + "/" + part)) AssetDatabase.CreateFolder(path, part);
                path += "/" + part;
            }
            return path;
        }

        private static string Save(Object asset, string path)
        {
            AssetDatabase.CreateAsset(asset, path);
            return path;
        }

        private static string Slot(string folder, string name)
        {
            var slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            slot.name = name;
            // Never registered in the Global Library, however the test is run.
            slot.NoAutoAdd = true;
            return Save(slot, folder + "/" + name + ".asset");
        }

        private static Mesh MeshCopy(string folder, string name)
        {
            var mesh = new Mesh { name = name, vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
            Save(mesh, folder + "/" + name + ".asset");
            return AssetDatabase.LoadAssetAtPath<Mesh>(folder + "/" + name + ".asset");
        }

        private static string CharacterRecipe(string folder, string name, string type = "Standard")
        {
            var recipe = ScriptableObject.CreateInstance<UMATextRecipe>();
            recipe.name = name;
            recipe.recipeType = type;
            return Save(recipe, folder + "/" + name + ".asset");
        }

        // A prefab like the old Slot Builders saved: a root, a bone and a SkinnedMeshRenderer on a child.
        private string SkinnedPrefab(string folder, string name, Mesh mesh, bool meshRenderer = false)
        {
            var root = new GameObject(name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var bone = new GameObject("Root");
            bone.transform.SetParent(root.transform, false);
            var child = new GameObject("Mesh");
            child.transform.SetParent(root.transform, false);
            if (meshRenderer)
            {
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                child.AddComponent<MeshRenderer>();
            }
            else
            {
                var renderer = child.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = new[] { bone.transform };
                renderer.rootBone = bone.transform;
            }
            string path = folder + "/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return path;
        }

        // A prefab variant of another prefab: an asset outside the list that uses it.
        private string VariantOf(string prefabPath, string folder, string name)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath), scene);
            string path = folder + "/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(instance, path);
            Object.DestroyImmediate(instance);
            return path;
        }

        private List<string> AllInTemp()
        {
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { tempFolder })) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            return paths;
        }

        private List<RecipeBuilderCleanupItem> Find()
        {
            return UMARecipeBuilderCleanup.Find(tempFolder, AllInTemp());
        }

        private static RecipeBuilderCleanupItem Item(List<RecipeBuilderCleanupItem> items, string path)
        {
            RecipeBuilderCleanupItem item = items.Find(i => i.path == path);
            Assert.IsNotNull(item, path + " should be listed");
            return item;
        }

        [Test]
        public void FindsSkinnedPrefabsAndMeshCopiesNextToSlotsAndGeneratedCharacters()
        {
            string slotFolder = Folder("Male/Slot/RBTest Boot");
            string slot = Slot(slotFolder, "RBTest Boot_Slot");
            Mesh mesh = MeshCopy(slotFolder, "Boot_Mod");
            string skinned = SkinnedPrefab(slotFolder, "RBTest Boot_Skinned", mesh);
            string meshRendererPrefab = SkinnedPrefab(slotFolder, "RBTest Boot Display", MeshCopy(Folder("Meshes"), "RBTest Display Mesh"), true);
            Mesh looseMesh = MeshCopy(Folder("NoSlot"), "RBTest Loose Mesh");
            string noSlotMesh = AssetDatabase.GetAssetPath(looseMesh);
            string noSlotPrefab = SkinnedPrefab(Folder("NoSlot"), "RBTest Loose_Skinned", looseMesh);

            string generated = Folder("Male/Generated");
            string character1 = CharacterRecipe(generated, "RBTest Generated 1");
            string character2 = CharacterRecipe(generated, "RBTest Generated 2");
            string mixed = Folder("Female/Generated");
            string mixedCharacter = CharacterRecipe(mixed, "RBTest Mixed Character");
            CharacterRecipe(mixed, "RBTest Mixed Wardrobe", "Wardrobe");
            string notGenerated = CharacterRecipe(Folder("Female/Saved"), "RBTest Saved Character");

            List<RecipeBuilderCleanupItem> items = Find();
            var paths = items.ConvertAll(i => i.path);

            Assert.AreEqual(RecipeBuilderCleanupKind.SkinnedPrefab, Item(items, skinned).kind);
            Assert.AreEqual(RecipeBuilderCleanupKind.MeshCopy, Item(items, AssetDatabase.GetAssetPath(mesh)).kind);
            Assert.AreEqual(RecipeBuilderCleanupKind.GeneratedRecipe, Item(items, character1).kind);
            Assert.AreEqual(RecipeBuilderCleanupKind.GeneratedRecipe, Item(items, character2).kind);
            CollectionAssert.DoesNotContain(paths, slot, "the slot itself stays");
            CollectionAssert.DoesNotContain(paths, meshRendererPrefab, "a prefab with other components than skinned renderers is not a leftover");
            CollectionAssert.DoesNotContain(paths, noSlotMesh, "a mesh in a folder without a slot is not a leftover");
            CollectionAssert.DoesNotContain(paths, noSlotPrefab, "a prefab in a folder without a slot is not a leftover");
            CollectionAssert.DoesNotContain(paths, mixedCharacter, "a Generated folder that also holds a wardrobe recipe is left alone");
            CollectionAssert.DoesNotContain(paths, notGenerated, "a character recipe outside a Generated folder is left alone");
            Assert.AreEqual(4, items.Count);
            Assert.IsTrue(items.TrueForAll(i => i.selected), "nothing else uses them, so all start ticked");
            Assert.AreEqual(new[] { skinned }, Item(items, AssetDatabase.GetAssetPath(mesh)).usedByListed.ToArray(), "the prefab in the list uses the mesh");
        }

        [Test]
        public void FilesStillInUseAreListedButNotTicked()
        {
            string slotFolder = Folder("Slot/RBTest Glove");
            Slot(slotFolder, "RBTest Glove_Slot");
            Mesh mesh = MeshCopy(slotFolder, "Glove_mod");
            string skinned = SkinnedPrefab(slotFolder, "RBTest Glove_Skinned", mesh);
            string user = VariantOf(skinned, Folder("Scenes"), "RBTest Uses The Glove");
            Mesh sharedMesh = MeshCopy(slotFolder, "Glove_shared");
            string meshUser = SkinnedPrefab(Folder("Props"), "RBTest Prop", sharedMesh);

            List<RecipeBuilderCleanupItem> items = Find();

            RecipeBuilderCleanupItem prefab = Item(items, skinned);
            Assert.AreEqual(user, prefab.usedBy);
            Assert.IsFalse(prefab.selected);
            RecipeBuilderCleanupItem prefabMesh = Item(items, AssetDatabase.GetAssetPath(mesh));
            Assert.IsNull(prefabMesh.usedBy, "only the prefab in the list uses it");
            Assert.IsFalse(prefabMesh.selected, "its prefab is kept, so the mesh it shows is kept too");
            RecipeBuilderCleanupItem shared = Item(items, AssetDatabase.GetAssetPath(sharedMesh));
            Assert.AreEqual(meshUser, shared.usedBy);
            Assert.IsFalse(shared.selected);
        }

        [Test]
        public void DeleteRemovesTickedFilesAndEmptyGeneratedFoldersButKeepsAMeshAKeptPrefabUses()
        {
            string slotFolder = Folder("Slot/RBTest Helmet");
            string slot = Slot(slotFolder, "RBTest Helmet_Slot");
            Mesh mesh = MeshCopy(slotFolder, "Helmet_mod");
            string meshPath = AssetDatabase.GetAssetPath(mesh);
            string skinned = SkinnedPrefab(slotFolder, "RBTest Helmet_Skinned", mesh);
            string generated = Folder("Generated");
            string character = CharacterRecipe(generated, "RBTest Generated Helmet");

            List<RecipeBuilderCleanupItem> items = Find();
            Item(items, skinned).selected = false;
            RecipeBuilderCleanupResult result = UMARecipeBuilderCleanup.Delete(items);

            CollectionAssert.AreEquivalent(new[] { character }, result.Deleted);
            CollectionAssert.AreEquivalent(new[] { meshPath }, result.Kept, "the unticked prefab still shows this mesh");
            CollectionAssert.AreEquivalent(new[] { generated }, result.Folders);
            Assert.IsFalse(File.Exists(character));
            Assert.IsFalse(AssetDatabase.IsValidFolder(generated), "the emptied Generated folder goes too");
            Assert.IsTrue(File.Exists(meshPath));
            Assert.IsTrue(File.Exists(skinned));
            Assert.IsTrue(File.Exists(slot));

            items = Find();
            Assert.AreEqual(2, items.Count);
            result = UMARecipeBuilderCleanup.Delete(items);
            CollectionAssert.AreEquivalent(new[] { skinned, meshPath }, result.Deleted, "the prefab and its mesh go together");
            Assert.IsTrue(File.Exists(slot), "the slot stays");
            Assert.AreEqual(0, Find().Count);
        }

        [Test]
        public void TheCleanupDialogListsEachFileWithACheckboxAndDeletesTheTickedOnes()
        {
            string slotFolder = Folder("Slot/RBTest Shield");
            Slot(slotFolder, "RBTest Shield_Slot");
            Mesh mesh = MeshCopy(slotFolder, "Shield_mod");
            string meshPath = AssetDatabase.GetAssetPath(mesh);
            string skinned = SkinnedPrefab(slotFolder, "RBTest Shield_Skinned", mesh);
            string character = CharacterRecipe(Folder("Generated"), "RBTest Generated Shield");

            var window = ScriptableObject.CreateInstance<UMARecipeBuilderCleanupWindow>();
            try
            {
                window.Set(tempFolder, Find());
                window.CreateGUI();
                Assert.AreEqual("Cleanup", window.titleContent.text);

                var toggles = new List<Toggle>();
                window.rootVisualElement.Query<Toggle>(className: "rb-cleanup-toggle").ForEach(toggles.Add);
                Assert.AreEqual(3, toggles.Count, "one checkbox per file");
                Assert.IsTrue(toggles.TrueForAll(t => t.value), "checked by default");
                var buttons = new List<string>();
                window.rootVisualElement.Query<Button>().ForEach(b => buttons.Add(b.text));
                CollectionAssert.IsSubsetOf(new[] { "Delete selected files", "Close" }, buttons);
                Assert.IsNotNull(window.rootVisualElement.Q<ScrollView>(className: "rb-cleanup-list"), "the list scrolls");

                // Untick the character recipe: only the prefab and its mesh go.
                foreach (RecipeBuilderCleanupItem item in window.Items)
                {
                    if (item.path == character) item.selected = false;
                }
                RecipeBuilderCleanupResult result = window.DeleteSelected();

                CollectionAssert.AreEquivalent(new[] { skinned, meshPath }, result.Deleted);
                Assert.AreEqual(1, window.Items.Count, "deleted files leave the list");
                Assert.AreEqual(character, window.Items[0].path);
                Assert.IsTrue(File.Exists(character));
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void TheCleanupOptionIsRememberedWithTheOtherSettings()
        {
            UMARecipeBuilderSettings.Scope = "CleanupTests_";
            try
            {
                var plan = new UMARecipeBuilderPlan();
                Assert.IsTrue(plan.cleanupFiles, "on by default");
                plan.cleanupFiles = false;
                UMARecipeBuilderSettings.Save(plan);
                var loaded = new UMARecipeBuilderPlan();
                UMARecipeBuilderSettings.Load(loaded, out _, out _);
                Assert.IsFalse(loaded.cleanupFiles);
            }
            finally
            {
                UMARecipeBuilderSettings.Clear();
                UMARecipeBuilderSettings.Scope = string.Empty;
            }
        }
    }
}
