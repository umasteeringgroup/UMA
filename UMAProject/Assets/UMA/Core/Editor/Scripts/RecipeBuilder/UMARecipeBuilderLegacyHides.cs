using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// The Mesh Hide Assets that stand in for the body slots of one UMA 2 race on one race that replaces it, as
    /// they are in the project: the assets named <c>Legacy{UMA 2 race}_{UMA 2 slot}_{slot of the new race}</c>.
    /// </summary>
    public sealed class RecipeBuilderHideSet
    {
        public string legacyRace;
        public string newRace;

        /// <summary>The project paths of the hides, sorted.</summary>
        public readonly List<string> paths = new List<string>();

        /// <summary>
        /// The folder the set is in: all its hides are in its <c>MeshHides/{UMA 2 race}</c> folder, where
        /// <see cref="UMARecipeBuilderLegacyHides.Create"/> updates them in place. Null for an empty set, and
        /// for one whose hides are in several folders or were moved out of such a folder.
        /// </summary>
        public string root;

        /// <summary>Why the set cannot be looked up or made (a race has no base recipe, for example), or null.</summary>
        public string problem;

        public bool Exists
        {
            get { return paths.Count > 0; }
        }
    }

    /// <summary>
    /// Finds and makes the Mesh Hide Assets a UMA 2 wardrobe recipe needs on the race that replaces its own: for
    /// each body slot of the UMA 2 race, the triangles of the new race's body that cover the same part of the
    /// body. They are worked out by <see cref="UMALegacyContentConverter.CreateHides"/>; the Content Doctor then
    /// adds them to the recipes that hide those slots (<see cref="UMARecipeBuilderPlan.MeshHidesToAdd"/>).
    /// </summary>
    public static class UMARecipeBuilderLegacyHides
    {
        /// <summary>
        /// The hides the project has for a pair of races. They are found by name anywhere in the project.
        /// </summary>
        /// <param name="meshHidePaths">The project's legacy hides (<see cref="UMALegacyRecipeLibraryHook.FindMeshHidePaths"/>), when the caller has them.</param>
        public static RecipeBuilderHideSet Find(RaceData legacyRace, RaceData newRace, IList<string> meshHidePaths = null)
        {
            var set = new RecipeBuilderHideSet
            {
                legacyRace = legacyRace != null ? legacyRace.raceName : null,
                newRace = newRace != null ? newRace.raceName : null,
            };
            if (legacyRace == null || newRace == null)
            {
                set.problem = "Both races must be in the Global Library.";
                return set;
            }
            List<string> legacySlots = UMALegacyContentConverter.GetBaseSlotNames(legacyRace, false);
            List<string> targetSlots = UMALegacyContentConverter.GetBaseSlotNames(newRace, false);
            if (legacySlots.Count == 0 || targetSlots.Count == 0)
            {
                set.problem = (legacySlots.Count == 0 ? legacyRace.raceName : newRace.raceName) + " has no base recipe with slots.";
                return set;
            }

            // File name -> the folder a hide of that name is in when it is where Create puts it.
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (string legacySlot in legacySlots)
            {
                foreach (string targetSlot in targetSlots)
                {
                    names.Add(Path.GetFileName(UMALegacyContentConverter.GetHidePath("Assets", legacyRace, legacySlot, targetSlot)));
                }
            }
            string folderEnd = FolderOf("Assets", legacyRace).Substring("Assets".Length); // "/MeshHides/<race>"

            bool sameRoot = true;
            foreach (string path in meshHidePaths ?? UMALegacyRecipeLibraryHook.FindMeshHidePaths())
            {
                if (string.IsNullOrEmpty(path) || !names.Contains(Path.GetFileName(path))) continue;
                set.paths.Add(path);
                string folder = Path.GetDirectoryName(path).Replace('\\', '/');
                string root = folder.EndsWith(folderEnd, StringComparison.Ordinal) ? folder.Substring(0, folder.Length - folderEnd.Length) : null;
                if (root == null || (set.root != null && set.root != root)) sameRoot = false;
                else set.root = root;
            }
            set.paths.Sort(StringComparer.Ordinal);
            if (!sameRoot) set.root = null;
            return set;
        }

        /// <summary>The folder the hides of a UMA 2 race are written to, for a set kept in <paramref name="root"/>.</summary>
        public static string FolderOf(string root, RaceData legacyRace)
        {
            string any = UMALegacyContentConverter.GetHidePath(root, legacyRace, "a", "b");
            return Path.GetDirectoryName(any).Replace('\\', '/');
        }

        /// <summary>
        /// Makes the hides for a pair of races in <c>{root}/MeshHides/{UMA 2 race}</c>, or works them out again
        /// when they are there already. A hide whose Locked box is ticked is left as it is. Each hide is saved on
        /// its own; the project's other unsaved assets are not written. Nothing is added to any recipe.
        /// </summary>
        /// <param name="root">A project folder: the content folder, or the <see cref="RecipeBuilderHideSet.root"/> of an existing set.</param>
        /// <param name="smoothingPasses">Passes of the filter that removes single stray triangles along the seams.</param>
        /// <returns>What was created and updated, with the converter's warnings.</returns>
        public static UMALegacyContentConversionResult Create(RaceData legacyRace, RaceData newRace, string root, int smoothingPasses = 3)
        {
            var result = new UMALegacyContentConversionResult();
            if (legacyRace == null || newRace == null)
            {
                result.Warnings.Add("Both races must be in the Global Library.");
                return result;
            }
            root = (root ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            if (root != "Assets" && !root.StartsWith("Assets/", StringComparison.Ordinal))
            {
                result.Warnings.Add("The mesh hides must be saved in a folder inside Assets.");
                return result;
            }

            var mapping = new UMALegacyRaceMapping { legacyRace = legacyRace, newRace = newRace };
            UMALegacyContentConverter.ApplyDefaults(mapping);
            var settings = new UMALegacyContentConversionSettings { contentFolder = root, smoothingPasses = Mathf.Clamp(smoothingPasses, 0, 10) };
            settings.mappings.Add(mapping);
            result.Lines.Add("== " + legacyRace.raceName + " -> " + newRace.raceName);

            // Made here, so the converter does not create it with AssetDatabase.CreateFolder, which would also
            // save the project's other unsaved assets.
            UMARecipeBuilderPlan.EnsureFolder(FolderOf(root, legacyRace));
            try
            {
                UMALegacyContentConverter.CreateHides(settings, mapping, result);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            return result;
        }
    }
}
