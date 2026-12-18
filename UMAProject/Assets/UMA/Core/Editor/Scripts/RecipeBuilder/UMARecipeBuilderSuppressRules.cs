using System;
using System.Collections.Generic;
using UnityEditor;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// One rule of the Content Doctor's "Add Suppresses" dialog: every recipe in a wardrobe slot suppresses these
    /// wardrobe slots ("Chest" suppresses "Underwear" and "TopUnderlayer").
    /// </summary>
    public sealed class RecipeBuilderSuppressRule
    {
        /// <summary>The wardrobe slot of the recipes the rule is for.</summary>
        public string wardrobeSlot = string.Empty;
        /// <summary>The wardrobe slots those recipes suppress.</summary>
        public readonly List<string> suppresses = new List<string>();

        public RecipeBuilderSuppressRule()
        {
        }

        public RecipeBuilderSuppressRule(string wardrobeSlot, params string[] suppresses)
        {
            this.wardrobeSlot = wardrobeSlot ?? string.Empty;
            if (suppresses != null) this.suppresses.AddRange(suppresses);
        }
    }

    /// <summary>What applying the rules did.</summary>
    public sealed class RecipeBuilderSuppressResult
    {
        /// <summary>The recipes that suppress something more now.</summary>
        public readonly List<RecipeBuilderRecipe> changed = new List<RecipeBuilderRecipe>();
        /// <summary>How many wardrobe slots were added in all.</summary>
        public int added;
        /// <summary>How many were left off because the slot was taken off that recipe by hand and is kept off.</summary>
        public int keptOff;
    }

    /// <summary>
    /// The rules of the Content Doctor's "Add Suppresses" dialog: which wardrobe slots the recipes of a wardrobe
    /// slot suppress. They are kept in the Editor preferences and applied to the recipes of the list on request.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMARecipeBuilderSuppressRules
    {
        private const string PrefsKey = "UMA.ContentDoctor.SuppressRules";

        /// <summary>The rules a project starts with: clothes on the chest and legs take the underwear under them off.</summary>
        public static List<RecipeBuilderSuppressRule> Defaults()
        {
            return new List<RecipeBuilderSuppressRule>
            {
                new RecipeBuilderSuppressRule("Chest", "Underwear", "TopUnderlayer"),
                new RecipeBuilderSuppressRule("Legs", "Underwear", "BottomUnderlayer"),
            };
        }

        /// <summary>The rules as text, one a line: "Chest=Underwear,TopUnderlayer".</summary>
        public static string Format(IList<RecipeBuilderSuppressRule> rules)
        {
            var lines = new List<string>();
            foreach (RecipeBuilderSuppressRule rule in rules ?? new List<RecipeBuilderSuppressRule>())
            {
                if (rule != null) lines.Add((rule.wardrobeSlot ?? string.Empty) + "=" + string.Join(",", rule.suppresses));
            }
            return string.Join("\n", lines);
        }

        /// <summary>The rules of a text written by <see cref="Format"/>. Lines without "=" are left out.</summary>
        public static List<RecipeBuilderSuppressRule> Parse(string text)
        {
            var rules = new List<RecipeBuilderSuppressRule>();
            foreach (string line in (text ?? string.Empty).Split('\n'))
            {
                int cut = line.IndexOf('=');
                if (cut < 0) continue;
                var rule = new RecipeBuilderSuppressRule { wardrobeSlot = line.Substring(0, cut).Trim() };
                foreach (string name in line.Substring(cut + 1).Split(','))
                {
                    string slot = name.Trim();
                    if (slot.Length > 0 && !rule.suppresses.Contains(slot)) rule.suppresses.Add(slot);
                }
                rules.Add(rule);
            }
            return rules;
        }

        /// <summary>The rules as they were left in the dialog, or <see cref="Defaults"/> when none were kept.</summary>
        public static List<RecipeBuilderSuppressRule> Load()
        {
            return EditorPrefs.HasKey(PrefsKey) ? Parse(EditorPrefs.GetString(PrefsKey, string.Empty)) : Defaults();
        }

        public static void Save(IList<RecipeBuilderSuppressRule> rules)
        {
            EditorPrefs.SetString(PrefsKey, Format(rules));
        }

        /// <summary>The recipes a rule is for: those in its wardrobe slot.</summary>
        public static List<RecipeBuilderRecipe> RecipesFor(RecipeBuilderSuppressRule rule, IList<RecipeBuilderRecipe> recipes)
        {
            var found = new List<RecipeBuilderRecipe>();
            if (rule == null || string.IsNullOrEmpty(rule.wardrobeSlot) || recipes == null) return found;
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                if (recipe != null && string.Equals(recipe.wardrobeSlot, rule.wardrobeSlot, StringComparison.Ordinal)) found.Add(recipe);
            }
            return found;
        }

        /// <summary>
        /// What a rule would add to a recipe: the rule's wardrobe slots the recipe does not suppress yet. Its own
        /// wardrobe slot is never one of them, nor one that was taken off the recipe by hand and is kept off
        /// (<see cref="RecipeBuilderRecipe.declinedSuppresses"/>); those are counted in <paramref name="keptOff"/>.
        /// </summary>
        public static List<string> ToAdd(RecipeBuilderSuppressRule rule, RecipeBuilderRecipe recipe, out int keptOff)
        {
            keptOff = 0;
            var add = new List<string>();
            if (rule == null || recipe == null) return add;
            List<string> has = UMARecipeBuilderPlan.Suppresses(recipe);
            foreach (string slot in rule.suppresses)
            {
                if (UMARecipeBuilderPlan.IsNone(slot) || slot == recipe.wardrobeSlot || has.Contains(slot) || add.Contains(slot)) continue;
                if (recipe.declinedSuppresses != null && recipe.declinedSuppresses.Contains(slot))
                {
                    keptOff++;
                    continue;
                }
                add.Add(slot);
            }
            return add;
        }

        /// <summary>
        /// Applies the rules to recipes: each recipe in a rule's wardrobe slot suppresses the rule's wardrobe
        /// slots as well as what it suppressed already. Nothing is taken off. A saved recipe is saved at once,
        /// a new one keeps it with the list for Process (<see cref="UMARecipeBuilderPlan.SetSuppressed"/>).
        /// </summary>
        public static RecipeBuilderSuppressResult Apply(IList<RecipeBuilderSuppressRule> rules, IList<RecipeBuilderRecipe> recipes)
        {
            var result = new RecipeBuilderSuppressResult();
            foreach (RecipeBuilderSuppressRule rule in rules ?? new List<RecipeBuilderSuppressRule>())
            {
                foreach (RecipeBuilderRecipe recipe in RecipesFor(rule, recipes))
                {
                    List<string> add = ToAdd(rule, recipe, out int keptOff);
                    foreach (string slot in add)
                    {
                        if (!UMARecipeBuilderPlan.SetSuppressed(recipe, slot, true)) continue;
                        result.added++;
                        if (!result.changed.Contains(recipe)) result.changed.Add(recipe);
                    }
                    result.keptOff += keptOff;
                }
            }
            return result;
        }
    }
}
