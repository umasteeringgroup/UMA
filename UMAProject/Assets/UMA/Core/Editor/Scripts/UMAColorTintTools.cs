using System;
using System.Collections.Generic;
using System.Text;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Tools for shared colors that carry both a multiplier and shader parameters.
    /// <para>A shared color applies both: its multiplier tints the overlay's texture and its parameters are set on the
    /// material. A color made for a shader that is colored by a parameter (a hair shader's _BaseColor) usually left
    /// its multiplier white, so overlays that can only be colored by the multiplier, such as brows, stubble or hair
    /// painted into the skin texture, stayed untinted. Giving the color a multiplier fixes those, and materials that
    /// take the color from the parameter skip the multiplier
    /// (<see cref="UMAMaterial.parametersReplaceColorMultiplier"/>), so nothing is tinted twice.</para>
    /// <para><see cref="FillTable"/> and <see cref="FillSceneAvatars"/> give existing colors their multiplier;
    /// <see cref="FindTintProblems"/> lists overlays that are left untinted, or tinted twice.</para>
    /// </summary>
    public static class UMAColorTintTools
    {
        public enum TintProblemKind
        {
            /// <summary>The color has a white multiplier and the material's shader has none of its color parameters.</summary>
            Untinted,
            /// <summary>The color has a multiplier and a color parameter the shader uses, and the material applies both.</summary>
            TintedTwice
        }

        public sealed class TintProblem
        {
            public TintProblemKind Kind;
            public string ColorName;
            /// <summary>The color tables with a color that causes the problem.</summary>
            public readonly SortedSet<string> Tables = new SortedSet<string>(StringComparer.Ordinal);
            public UMAMaterial Material;
            public readonly SortedSet<string> Overlays = new SortedSet<string>(StringComparer.Ordinal);
        }

        /// <summary>
        /// Gives every color of the table that only sets shader parameters a multiplier as well
        /// (<see cref="OverlayColorData.FillMultiplierFromDisplayColor"/>). The table is marked changed, not saved.
        /// </summary>
        /// <returns>How many colors were changed.</returns>
        public static int FillTable(SharedColorTable table)
        {
            if (table == null || table.colors == null) return 0;
            int count = 0;
            foreach (OverlayColorData color in table.colors)
            {
                if (color == null || !color.HasWhiteMultiplier || !color.HasColorParameters) continue;
                if (count == 0) Undo.RecordObject(table, "Fill Color Multipliers");
                if (color.FillMultiplierFromDisplayColor()) count++;
            }
            if (count > 0) EditorUtility.SetDirty(table);
            return count;
        }

        /// <summary>
        /// Does the same for the color named <paramref name="colorName"/> on the avatars of the open scenes, which keep
        /// their own copy of each color. The avatars are marked changed, not saved, and are not rebuilt.
        /// </summary>
        /// <returns>The avatars that were changed.</returns>
        public static List<DynamicCharacterAvatar> FillSceneAvatars(string colorName)
        {
            var changed = new List<DynamicCharacterAvatar>();
            if (string.IsNullOrEmpty(colorName)) return changed;
            foreach (DynamicCharacterAvatar avatar in UMAObjectUtility.FindObjectsByType<DynamicCharacterAvatar>(FindObjectsInactive.Include))
            {
                if (avatar == null || EditorUtility.IsPersistent(avatar) || avatar.characterColors == null) continue;
                bool any = false;
                foreach (DynamicCharacterAvatar.ColorValue color in avatar.characterColors.Colors)
                {
                    if (color == null || color.name != colorName || !color.HasWhiteMultiplier || !color.HasColorParameters) continue;
                    if (!any) Undo.RecordObject(avatar, "Fill Color Multipliers");
                    any |= color.FillMultiplierFromDisplayColor();
                }
                if (!any) continue;
                EditorUtility.SetDirty(avatar);
                changed.Add(avatar);
            }
            return changed;
        }

        /// <summary>
        /// Checks the project's recipes against its color tables: for each overlay that uses a table's shared color,
        /// whether any color of that table would leave it untinted or tint it twice on the material it is built with.
        /// </summary>
        public static List<TintProblem> FindTintProblems(Func<string, float, bool> progress = null)
        {
            var tables = new Dictionary<string, List<SharedColorTable>>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:SharedColorTable"))
            {
                var table = AssetDatabase.LoadAssetAtPath<SharedColorTable>(AssetDatabase.GUIDToAssetPath(guid));
                if (table == null || table.colors == null || string.IsNullOrEmpty(table.sharedColorName)) continue;
                bool hasParameters = false;
                foreach (OverlayColorData color in table.colors) hasParameters |= color != null && color.HasColorParameters;
                if (!hasParameters) continue;
                AddTable(tables, table.sharedColorName, table);
                if (table.AlsoAppliesTo != null)
                    foreach (string other in table.AlsoAppliesTo) AddTable(tables, other, table);
            }

            var problems = new Dictionary<string, TintProblem>(StringComparer.Ordinal);
            string[] recipes = AssetDatabase.FindAssets("t:UMATextRecipe");
            for (int r = 0; r < recipes.Length && tables.Count > 0; r++)
            {
                string path = AssetDatabase.GUIDToAssetPath(recipes[r]);
                if (progress != null && progress(path, (float)r / recipes.Length)) break;
                var recipe = AssetDatabase.LoadAssetAtPath<UMATextRecipe>(path);
                if (recipe == null || string.IsNullOrEmpty(recipe.recipeString)) continue;
                UMAData.UMARecipe cached;
                try { cached = recipe.GetCachedRecipe(); }
                catch (Exception) { continue; } // a recipe that does not load is another check's business
                if (cached == null || cached.slotDataList == null) continue;
                foreach (SlotData slot in cached.slotDataList)
                {
                    if (slot == null) continue;
                    foreach (OverlayData overlay in slot.GetOverlayList())
                    {
                        if (overlay == null || overlay.asset == null || overlay.colorData == null || string.IsNullOrEmpty(overlay.colorData.name)) continue;
                        if (!tables.TryGetValue(overlay.colorData.name, out List<SharedColorTable> used)) continue;
                        // A placeholder has no mesh of its own: its overlay is built with the overlay's material.
                        UMAMaterial material = slot.isPlaceholderSlot || slot.asset == null ? overlay.asset.material : slot.material;
                        if (material == null || material.material == null) continue;
                        foreach (SharedColorTable table in used)
                            foreach (OverlayColorData color in table.colors)
                                if (color != null && TryClassify(color, material, out TintProblemKind kind))
                                    Record(problems, kind, overlay.colorData.name, table, material, overlay.overlayName);
                    }
                }
            }
            var list = new List<TintProblem>(problems.Values);
            list.Sort((a, b) => string.CompareOrdinal(a.Kind + a.Material.name + a.ColorName, b.Kind + b.Material.name + b.ColorName));
            return list;
        }

        /// <summary>
        /// What <paramref name="color"/> does wrong on <paramref name="material"/>, if anything. A color without color
        /// parameters is an ordinary multiplier color and is never a problem.
        /// </summary>
        public static bool TryClassify(OverlayColorData color, UMAMaterial material, out TintProblemKind kind)
        {
            kind = TintProblemKind.Untinted;
            if (color == null || material == null || material.material == null || !color.HasColorParameters) return false;
            bool shaderUsesParameter = false;
            foreach (UMAProperty property in color.PropertyBlock.shaderProperties)
                shaderUsesParameter |= property is UMAColorProperty && !string.IsNullOrEmpty(property.name) && material.material.HasProperty(property.name);
            if (color.HasWhiteMultiplier)
            {
                return !shaderUsesParameter; // nothing colors it
            }
            kind = TintProblemKind.TintedTwice;
            return shaderUsesParameter && !material.parametersReplaceColorMultiplier;
        }

        public static string Describe(List<TintProblem> problems)
        {
            if (problems == null || problems.Count == 0) return "No color tint problems found.";
            var text = new StringBuilder();
            foreach (TintProblem problem in problems)
            {
                text.Append(problem.Kind == TintProblemKind.Untinted
                    ? "Not tinted: color '" + problem.ColorName + "' (" + string.Join(", ", problem.Tables) + ") only sets shader parameters that material '" + problem.Material.name +
                      "' does not have, and its multiplier is white. Give the table's colors a multiplier."
                    : "Tinted twice: color '" + problem.ColorName + "' (" + string.Join(", ", problem.Tables) + ") has a multiplier and a color parameter that material '" + problem.Material.name +
                      "' uses. Turn on Parameters Replace Color Multiplier on that material.");
                text.Append("\n    Overlays: ").Append(string.Join(", ", problem.Overlays)).Append('\n');
            }
            return text.ToString();
        }

        static void AddTable(Dictionary<string, List<SharedColorTable>> tables, string colorName, SharedColorTable table)
        {
            if (string.IsNullOrEmpty(colorName)) return;
            if (!tables.TryGetValue(colorName, out List<SharedColorTable> list)) tables.Add(colorName, list = new List<SharedColorTable>());
            if (!list.Contains(table)) list.Add(table);
        }

        static void Record(Dictionary<string, TintProblem> problems, TintProblemKind kind, string colorName, SharedColorTable table, UMAMaterial material, string overlay)
        {
            string key = kind + "|" + colorName + "|" + material.name;
            if (!problems.TryGetValue(key, out TintProblem problem))
                problems.Add(key, problem = new TintProblem { Kind = kind, ColorName = colorName, Material = material });
            problem.Tables.Add(table.name);
            problem.Overlays.Add(overlay);
        }

        [MenuItem("UMA/Tools/Colors/Fill Multipliers Of Selected Color Tables", priority = 140)]
        static void FillSelectedTables()
        {
            int tables = 0, colors = 0;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (SharedColorTable table in Selection.GetFiltered<SharedColorTable>(SelectionMode.Assets))
            {
                int count = FillTable(table);
                if (count == 0) continue;
                tables++; colors += count;
                names.Add(table.sharedColorName);
                AssetDatabase.SaveAssetIfDirty(table);
            }
            int avatars = 0;
            foreach (string name in names) avatars += FillSceneAvatars(name).Count;
            Debug.Log("UMA: gave " + colors + " color(s) in " + tables + " table(s) a multiplier from their display color, and updated " + avatars +
                      " avatar(s) in the open scenes (not saved; rebuild them to see the change).");
        }

        [MenuItem("UMA/Tools/Colors/Fill Multipliers Of Selected Color Tables", true)]
        static bool CanFillSelectedTables() => Selection.GetFiltered<SharedColorTable>(SelectionMode.Assets).Length > 0;

        [MenuItem("UMA/Tools/Colors/Report Color Tint Problems", priority = 141)]
        static void ReportTintProblems()
        {
            List<TintProblem> problems;
            try
            {
                problems = FindTintProblems((path, fraction) => EditorUtility.DisplayCancelableProgressBar("Color tint check", path, fraction));
            }
            finally { EditorUtility.ClearProgressBar(); }
            string text = "UMA color tint check: " + Describe(problems);
            if (problems.Count > 0) Debug.LogWarning(text); else Debug.Log(text);
        }
    }
}
