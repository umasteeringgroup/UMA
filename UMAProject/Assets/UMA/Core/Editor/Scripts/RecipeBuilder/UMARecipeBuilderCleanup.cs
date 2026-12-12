using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>What a file found by <see cref="UMARecipeBuilderCleanup.Find"/> is.</summary>
    internal enum RecipeBuilderCleanupKind
    {
        /// <summary>A prefab next to a slot that holds only a SkinnedMeshRenderer (and its bones).</summary>
        SkinnedPrefab,
        /// <summary>A mesh saved as its own asset next to a slot.</summary>
        MeshCopy,
        /// <summary>A whole-character recipe in a folder named Generated that holds nothing else.</summary>
        GeneratedRecipe,
    }

    /// <summary>One file the Cleanup dialog lists.</summary>
    [Serializable]
    internal sealed class RecipeBuilderCleanupItem
    {
        public string path;
        public RecipeBuilderCleanupKind kind;
        /// <summary>An asset outside the list that uses this file, or null.</summary>
        public string usedBy;
        /// <summary>Other files in the list that use this one (the skinned prefab that uses a mesh copy).</summary>
        public List<string> usedByListed = new List<string>();
        public bool inGlobalLibrary;
        /// <summary>Ticked in the dialog. Starts ticked unless something still uses the file.</summary>
        public bool selected;

        /// <summary>Nothing outside the list uses it.</summary>
        public bool Unused => usedBy == null && !inGlobalLibrary;

        public string KindText
        {
            get
            {
                switch (kind)
                {
                    case RecipeBuilderCleanupKind.SkinnedPrefab: return "Skinned prefab left by an old Slot Builder";
                    case RecipeBuilderCleanupKind.MeshCopy: return "Mesh copy left by an old Slot Builder";
                    default: return "Saved character in a Generated folder";
                }
            }
        }
    }

    /// <summary>What <see cref="UMARecipeBuilderCleanup.Delete"/> did.</summary>
    internal sealed class RecipeBuilderCleanupResult
    {
        public readonly List<string> Deleted = new List<string>();
        public readonly List<string> Failed = new List<string>();
        /// <summary>Selected files that were kept because an unselected file in the list uses them.</summary>
        public readonly List<string> Kept = new List<string>();
        public readonly List<string> Folders = new List<string>();

        public string Summary()
        {
            string text = Deleted.Count + (Deleted.Count == 1 ? " file" : " files") + " moved to the trash";
            if (Folders.Count > 0) text += ", " + Folders.Count + " empty Generated " + (Folders.Count == 1 ? "folder" : "folders");
            if (Kept.Count > 0) text += ", " + Kept.Count + " kept because a file you kept uses them";
            if (Failed.Count > 0) text += ", " + Failed.Count + " could not be deleted";
            return text + ".";
        }
    }

    /// <summary>
    /// Finds the files a folder of older content carries that UMA does not need, and deletes the ones chosen.
    /// Only three kinds are found, and only where they are clearly left over:
    /// <list type="bullet">
    /// <item>a prefab in a folder that has a slot, holding nothing but Transforms and SkinnedMeshRenderers
    /// (old Slot Builders saved one next to each slot, named <c>{slot}_Skinned</c>);</item>
    /// <item>a mesh saved as its own <c>.asset</c> in a folder that has a slot (the mesh of that prefab);</item>
    /// <item>whole-character recipes (recipe type Standard) in a subfolder named <c>Generated</c> that holds
    /// nothing else.</item>
    /// </list>
    /// A slot does not use any of them: its mesh is stored in the slot itself. Every other asset in the project is
    /// checked for references, so a file a scene, prefab or other asset still uses is listed but not ticked.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal static class UMARecipeBuilderCleanup
    {
        public const string GeneratedFolderName = "Generated";

        /// <summary>Tests turn this off, so their temporary files are deleted outright instead of filling the trash.</summary>
        internal static bool UseTrash = true;

        // File types that cannot refer to other assets; skipped when looking for users.
        private static readonly HashSet<string> NoReferenceExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".shader", ".hlsl", ".cginc", ".compute", ".dll", ".png", ".jpg", ".jpeg", ".tga", ".psd", ".tif", ".tiff",
            ".exr", ".hdr", ".bmp", ".gif", ".fbx", ".obj", ".blend", ".dae", ".wav", ".mp3", ".ogg", ".aif", ".aiff",
            ".txt", ".md", ".json", ".xml", ".csv", ".bytes", ".ttf", ".otf", ".pdf", ".zip", ".asmdef", ".asmref",
        };

        /// <summary>
        /// Lists the leftover files in <paramref name="folder"/> and its subfolders, in path order.
        /// Returns null when the reference check was cancelled.
        /// </summary>
        /// <param name="folder">A project folder, for example the one the Content Doctor scanned.</param>
        /// <param name="referenceSearch">The assets to check for references; null checks the whole project (with a progress bar).</param>
        public static List<RecipeBuilderCleanupItem> Find(string folder, IEnumerable<string> referenceSearch = null)
        {
            var items = new List<RecipeBuilderCleanupItem>();
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder)) return items;
            folder = folder.TrimEnd('/');

            var filesByFolder = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) continue;
                string dir = ParentFolder(path);
                if (!filesByFolder.TryGetValue(dir, out List<string> files)) filesByFolder[dir] = files = new List<string>();
                if (!files.Contains(path)) files.Add(path);
            }

            foreach (KeyValuePair<string, List<string>> entry in filesByFolder)
            {
                if (HasSlot(entry.Value))
                {
                    foreach (string path in entry.Value)
                    {
                        if (IsSkinnedPrefab(path)) items.Add(new RecipeBuilderCleanupItem { path = path, kind = RecipeBuilderCleanupKind.SkinnedPrefab });
                        else if (IsMeshCopy(path)) items.Add(new RecipeBuilderCleanupItem { path = path, kind = RecipeBuilderCleanupKind.MeshCopy });
                    }
                }
                if (entry.Key != folder && IsGeneratedFolder(entry.Key, entry.Value))
                {
                    foreach (string path in entry.Value)
                    {
                        items.Add(new RecipeBuilderCleanupItem { path = path, kind = RecipeBuilderCleanupKind.GeneratedRecipe, inGlobalLibrary = InGlobalLibrary(path) });
                    }
                }
            }
            items.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            if (items.Count == 0) return items;

            if (!FindUsers(items, referenceSearch)) return null;
            var byPath = new Dictionary<string, RecipeBuilderCleanupItem>(StringComparer.Ordinal);
            foreach (RecipeBuilderCleanupItem item in items)
            {
                item.selected = item.Unused;
                byPath[item.path] = item;
            }
            // A mesh copy whose prefab stays (something uses the prefab) stays too.
            foreach (RecipeBuilderCleanupItem item in items)
            {
                if (item.usedByListed.Exists(user => !byPath[user].Unused)) item.selected = false;
            }
            return items;
        }

        /// <summary>
        /// Moves the selected files to the trash (the Recycle Bin on Windows), and then each Generated folder
        /// left empty. A selected file that an unselected file in the list still uses is kept.
        /// </summary>
        public static RecipeBuilderCleanupResult Delete(IList<RecipeBuilderCleanupItem> items)
        {
            var result = new RecipeBuilderCleanupResult();
            var selected = new HashSet<string>(StringComparer.Ordinal);
            foreach (RecipeBuilderCleanupItem item in items)
            {
                if (item.selected) selected.Add(item.path);
            }

            var paths = new List<string>();
            foreach (RecipeBuilderCleanupItem item in items)
            {
                if (!item.selected) continue;
                if (item.usedByListed.Exists(user => !selected.Contains(user))) result.Kept.Add(item.path);
                else paths.Add(item.path);
            }
            if (paths.Count == 0) return result;

            var failed = new List<string>();
            if (UseTrash) AssetDatabase.MoveAssetsToTrash(paths.ToArray(), failed);
            else AssetDatabase.DeleteAssets(paths.ToArray(), failed);
            var failedSet = new HashSet<string>(failed, StringComparer.Ordinal);
            var generatedFolders = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in paths)
            {
                if (failedSet.Contains(path) || File.Exists(path))
                {
                    result.Failed.Add(path);
                    continue;
                }
                result.Deleted.Add(path);
                string dir = ParentFolder(path);
                if (IsGeneratedName(dir)) generatedFolders.Add(dir);
            }

            foreach (string dir in generatedFolders)
            {
                if (!AssetDatabase.IsValidFolder(dir) || !IsEmptyFolder(dir)) continue;
                if (UseTrash ? AssetDatabase.MoveAssetToTrash(dir) : AssetDatabase.DeleteAsset(dir)) result.Folders.Add(dir);
            }
            return result;
        }

        private static bool HasSlot(List<string> files)
        {
            foreach (string path in files)
            {
                Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (type != null && typeof(SlotDataAsset).IsAssignableFrom(type)) return true;
            }
            return false;
        }

        internal static bool IsSkinnedPrefab(string path)
        {
            if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return false;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return false;
            bool hasRenderer = false;
            foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
            {
                // A missing script could be anything: leave the prefab alone.
                if (component == null) return false;
                if (component is SkinnedMeshRenderer) hasRenderer = true;
                else if (component.GetType() != typeof(Transform)) return false;
            }
            return hasRenderer;
        }

        internal static bool IsMeshCopy(string path)
        {
            return path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(Mesh);
        }

        private static bool IsGeneratedName(string dir)
        {
            return string.Equals(Path.GetFileName(dir), GeneratedFolderName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A folder named Generated with only whole-character recipes in it: no other file, no subfolder.</summary>
        internal static bool IsGeneratedFolder(string dir, List<string> assetFiles)
        {
            if (!IsGeneratedName(dir) || assetFiles.Count == 0) return false;
            if (Directory.Exists(dir))
            {
                if (Directory.GetDirectories(dir).Length > 0) return false;
                foreach (string file in Directory.GetFiles(dir))
                {
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!assetFiles.Contains(file.Replace('\\', '/'))) return false;
                }
            }
            foreach (string path in assetFiles)
            {
                if (!IsCharacterRecipe(path)) return false;
            }
            return true;
        }

        private static bool IsCharacterRecipe(string path)
        {
            if (AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(UMATextRecipe)) return false;
            var recipe = AssetDatabase.LoadAssetAtPath<UMATextRecipe>(path);
            return recipe != null && recipe.recipeType == "Standard";
        }

        private static bool InGlobalLibrary(string path)
        {
            var recipe = AssetDatabase.LoadAssetAtPath<UMATextRecipe>(path);
            UMAAssetIndexer library = UMAAssetIndexer.Instance;
            if (recipe == null || library == null) return false;
            try
            {
                AssetItem item = library.GetAssetItemForObject(recipe);
                return item != null && (item._Path == path || item._Guid == AssetDatabase.AssetPathToGUID(path));
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
        }

        private static bool IsEmptyFolder(string dir)
        {
            if (!Directory.Exists(dir)) return false;
            if (Directory.GetDirectories(dir).Length > 0) return false;
            foreach (string file in Directory.GetFiles(dir))
            {
                if (!file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        /// <summary>Fills <see cref="RecipeBuilderCleanupItem.usedBy"/> and <see cref="RecipeBuilderCleanupItem.usedByListed"/>. False when cancelled.</summary>
        private static bool FindUsers(List<RecipeBuilderCleanupItem> items, IEnumerable<string> referenceSearch)
        {
            var byPath = new Dictionary<string, RecipeBuilderCleanupItem>(StringComparer.Ordinal);
            foreach (RecipeBuilderCleanupItem item in items) byPath[item.path] = item;

            // Files in the list that use each other (a prefab and its mesh) are deleted together.
            foreach (RecipeBuilderCleanupItem item in items)
            {
                foreach (string dependency in AssetDatabase.GetDependencies(item.path, false))
                {
                    if (dependency != item.path && byPath.TryGetValue(dependency, out RecipeBuilderCleanupItem used)) used.usedByListed.Add(item.path);
                }
            }

            bool showProgress = referenceSearch == null;
            IList<string> search = referenceSearch != null ? new List<string>(referenceSearch) : AssetDatabase.GetAllAssetPaths();
            try
            {
                for (int i = 0; i < search.Count; i++)
                {
                    string path = search[i];
                    if (showProgress && i % 250 == 0 &&
                        EditorUtility.DisplayCancelableProgressBar("Cleanup", "Checking which assets use these files...", (float)i / search.Count))
                    {
                        return false;
                    }
                    if (byPath.ContainsKey(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                    if (NoReferenceExtensions.Contains(Path.GetExtension(path)) || AssetDatabase.IsValidFolder(path)) continue;
                    foreach (string dependency in AssetDatabase.GetDependencies(path, false))
                    {
                        if (byPath.TryGetValue(dependency, out RecipeBuilderCleanupItem used) && used.usedBy == null) used.usedBy = path;
                    }
                }
            }
            finally
            {
                if (showProgress) EditorUtility.ClearProgressBar();
            }
            return true;
        }

        private static string ParentFolder(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash > 0 ? path.Substring(0, slash) : path;
        }
    }
}
