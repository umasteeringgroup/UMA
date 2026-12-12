using System;
using System.Collections.Generic;
using UnityEditor;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// A set in the Content Doctor's list: the recipes whose slots sit under one folder of the scanned
    /// folder ("UMA Dark Elf armor"), with the sets under it ("Female", "Male").
    /// </summary>
    public sealed class RecipeBuilderSet
    {
        /// <summary>The folder, from the scanned folder down ("UMA Dark Elf armor/Male"). Empty for the root.</summary>
        public string path = string.Empty;
        /// <summary>What the row shows: the folder's name, or several joined ("female / Modular") where a folder holds nothing but one other.</summary>
        public string name = string.Empty;
        public readonly List<RecipeBuilderSet> children = new List<RecipeBuilderSet>();
        /// <summary>The recipes directly in this set, in list order.</summary>
        public readonly List<RecipeBuilderRecipe> recipes = new List<RecipeBuilderRecipe>();

        /// <summary>The recipes of this set and of every set under it.</summary>
        public List<RecipeBuilderRecipe> AllRecipes()
        {
            var all = new List<RecipeBuilderRecipe>();
            Collect(all);
            return all;
        }

        private void Collect(List<RecipeBuilderRecipe> into)
        {
            foreach (RecipeBuilderSet child in children) child.Collect(into);
            into.AddRange(recipes);
        }

        public int Count
        {
            get
            {
                int count = recipes.Count;
                foreach (RecipeBuilderSet child in children) count += child.Count;
                return count;
            }
        }

        /// <summary>This set or one under it with that path, or null.</summary>
        public RecipeBuilderSet Find(string setPath)
        {
            if (path == setPath) return this;
            foreach (RecipeBuilderSet child in children)
            {
                RecipeBuilderSet found = child.Find(setPath);
                if (found != null) return found;
            }
            return null;
        }
    }

    /// <summary>
    /// Sorts the Content Doctor's recipes into sets by folder. Content packs keep each set in a folder of its
    /// own, with the slots and overlays in folders under it (Set/Male/Slots/Boots, Set/Male/Overlay), so the
    /// folder a recipe's slots share, above the first Slots or Overlays folder, is its set.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMARecipeBuilderSets
    {
        // Folders that sort assets by kind, not by set. A recipe's set is the folder above the first of these.
        private static readonly HashSet<string> KindFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "slot", "slots", "overlay", "overlays", "texture", "textures", "material", "materials", "mesh", "meshes",
            "model", "models", "fbx", "generated", "recipe", "recipes",
        };

        /// <summary>True for a folder named after a kind of asset: "Slots", "Overlay", "Overlays 1", "FBX"...</summary>
        public static bool IsKindFolder(string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return false;
            string name = folderName.Trim().TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd(' ', '_', '-');
            return KindFolders.Contains(name);
        }

        /// <summary>
        /// The set folder for assets in these folders, from <paramref name="scanFolder"/> down: the folder they
        /// share, cut off at the first folder named after a kind of asset. Folders outside the scanned folder
        /// do not count. Null when none is inside it; empty when they share the scanned folder only.
        /// </summary>
        public static string SetFolder(IEnumerable<string> assetFolders, string scanFolder)
        {
            string root = Normalize(scanFolder);
            string[] common = null;
            int length = 0;
            if (assetFolders != null)
            {
                foreach (string assetFolder in assetFolders)
                {
                    string folder = Normalize(assetFolder);
                    string relative;
                    if (folder == root) relative = string.Empty;
                    else if (root.Length == 0) relative = folder;
                    else if (folder.StartsWith(root + "/", StringComparison.Ordinal)) relative = folder.Substring(root.Length + 1);
                    else continue;

                    string[] parts = relative.Length == 0 ? new string[0] : relative.Split('/');
                    if (common == null)
                    {
                        common = parts;
                        length = parts.Length;
                        continue;
                    }
                    int same = 0;
                    while (same < length && same < parts.Length && common[same] == parts[same]) same++;
                    length = same;
                }
            }
            if (common == null) return null;
            for (int i = 0; i < length; i++)
            {
                if (IsKindFolder(common[i]))
                {
                    length = i;
                    break;
                }
            }
            return string.Join("/", common, 0, length);
        }

        private static string Normalize(string folder)
        {
            return (folder ?? string.Empty).Replace('\\', '/').Trim().TrimEnd('/');
        }

        /// <summary>
        /// The set folder of a recipe of the plan: by its slots that are in the scanned folder; with none there
        /// (a recipe for slots of another pack), by its own asset. Empty when neither says anything.
        /// </summary>
        public static string SetFolder(RecipeBuilderRecipe recipe, string scanFolder)
        {
            if (recipe == null) return string.Empty;
            var folders = new List<string>();
            foreach (RecipeBuilderSlot slot in recipe.slots)
            {
                string folder = FolderOf(slot != null ? slot.slot : null);
                if (folder != null) folders.Add(folder);
            }
            string set = SetFolder(folders, scanFolder);
            if (set == null)
            {
                string folder = FolderOf(recipe.asset);
                if (folder != null) set = SetFolder(new[] { folder }, scanFolder);
            }
            return set ?? string.Empty;
        }

        private static string FolderOf(UnityEngine.Object asset)
        {
            if (asset == null) return null;
            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path)) return null;
            int cut = path.LastIndexOf('/');
            return cut > 0 ? path.Substring(0, cut) : null;
        }

        /// <summary>The sets of the plan's recipes. The root holds the recipes that are in no set.</summary>
        public static RecipeBuilderSet Build(UMARecipeBuilderPlan plan)
        {
            if (plan == null) return new RecipeBuilderSet();
            var folders = new List<string>();
            foreach (RecipeBuilderRecipe recipe in plan.recipes) folders.Add(SetFolder(recipe, plan.folder));
            return Build(plan.recipes, folders);
        }

        /// <summary>
        /// Sorts recipes into sets by their set folders (<paramref name="setFolders"/> runs parallel to
        /// <paramref name="recipes"/>). A folder with a single recipe is no set: the recipe goes to the set
        /// above. A folder that holds nothing but one other folder is shown as one row with it.
        /// </summary>
        public static RecipeBuilderSet Build(IList<RecipeBuilderRecipe> recipes, IList<string> setFolders)
        {
            var root = new RecipeBuilderSet();
            for (int i = 0; recipes != null && i < recipes.Count; i++)
            {
                RecipeBuilderSet node = root;
                string folder = setFolders != null && i < setFolders.Count ? Normalize(setFolders[i]) : string.Empty;
                if (folder.Length > 0)
                {
                    foreach (string part in folder.Split('/'))
                    {
                        if (part.Length == 0) continue;
                        string path = node.path.Length == 0 ? part : node.path + "/" + part;
                        RecipeBuilderSet child = node.children.Find(c => c.path == path);
                        if (child == null)
                        {
                            child = new RecipeBuilderSet { path = path, name = part };
                            node.children.Add(child);
                        }
                        node = child;
                    }
                }
                node.recipes.Add(recipes[i]);
            }
            var order = new Dictionary<RecipeBuilderRecipe, int>();
            for (int i = 0; recipes != null && i < recipes.Count; i++) order[recipes[i]] = i;
            Tidy(root, order);
            return root;
        }

        private static void Tidy(RecipeBuilderSet node, Dictionary<RecipeBuilderRecipe, int> order)
        {
            for (int i = node.children.Count - 1; i >= 0; i--)
            {
                RecipeBuilderSet child = node.children[i];
                Tidy(child, order);
                if (child.Count <= 1)
                {
                    // One recipe is no set.
                    node.recipes.AddRange(child.AllRecipes());
                    node.children.RemoveAt(i);
                }
                else if (child.recipes.Count == 0 && child.children.Count == 1)
                {
                    RecipeBuilderSet only = child.children[0];
                    only.name = child.name + " / " + only.name;
                    node.children[i] = only;
                }
            }
            node.children.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
            node.recipes.Sort((a, b) => order[a].CompareTo(order[b]));
        }
    }
}
