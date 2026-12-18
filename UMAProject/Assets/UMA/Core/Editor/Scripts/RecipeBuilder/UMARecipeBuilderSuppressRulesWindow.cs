using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// The "Add Suppresses" dialog of the Content Doctor: rules that say which wardrobe slots the recipes of a
    /// wardrobe slot suppress (<see cref="UMARecipeBuilderSuppressRules"/>), and a button that applies them to
    /// the recipes of the list. The rules are remembered.
    /// </summary>
    internal sealed class UMARecipeBuilderSuppressRulesWindow : EditorWindow
    {
        private const string StylePath = "Assets/UMA/Core/Editor/Scripts/RecipeBuilder/UMARecipeBuilderWindow.uss";
        private const string Title = "Add Suppresses";
        private const string ChooseSlot = "(choose a wardrobe slot)";

        // Not serialized: after a script reload the dialog has nothing to work on and closes.
        private UMARecipeBuilderWindow owner;
        private List<RecipeBuilderSuppressRule> rules = new List<RecipeBuilderSuppressRule>();
        // True to apply the rules to the selected recipes only.
        private bool selectedOnly;

        private ScrollView list;
        private Label summary;
        private Button applyButton;
        private Toggle selectedToggle;

        internal IList<RecipeBuilderSuppressRule> Rules => rules;

        internal static UMARecipeBuilderSuppressRulesWindow Open(UMARecipeBuilderWindow owner)
        {
            var window = CreateInstance<UMARecipeBuilderSuppressRulesWindow>();
            window.minSize = new Vector2(560f, 260f);
            window.Set(owner);
            window.ShowUtility();
            return window;
        }

        internal void Set(UMARecipeBuilderWindow ownerWindow)
        {
            owner = ownerWindow;
            rules = UMARecipeBuilderSuppressRules.Load();
            selectedOnly = false;
            titleContent = new GUIContent(Title);
            Rebuild();
        }

        public void CreateGUI()
        {
            titleContent = new GUIContent(Title);
            VisualElement root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("rb-cleanup");

            var description = new Label("Each rule makes every recipe of one wardrobe slot suppress other wardrobe slots: while such a recipe is worn, the recipes in those slots are taken off. " +
                                        "Apply adds them to the recipes of the list; what a recipe suppresses already stays, and a slot you took off a recipe and kept off is left off. " +
                                        "A saved recipe is saved at once, a new one is written by Process. The rules are remembered.");
            description.AddToClassList("rb-description");
            root.Add(description);

            var header = new VisualElement();
            header.AddToClassList("rb-field-row");
            var title = new Label("Rules");
            title.AddToClassList("rb-cleanup-group");
            title.AddToClassList("rb-grow");
            header.Add(title);
            var add = new Button(() => AddRule()) { text = "Add rule", name = "addRule", tooltip = "Adds a rule for another wardrobe slot." };
            add.AddToClassList("rb-small-button");
            header.Add(add);
            var defaults = new Button(ResetRules) { text = "Defaults", name = "defaultRules", tooltip = "Puts back the rules a project starts with: Chest suppresses Underwear and TopUnderlayer, Legs suppresses Underwear and BottomUnderlayer." };
            defaults.AddToClassList("rb-small-button");
            header.Add(defaults);
            root.Add(header);

            list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("rb-cleanup-list");
            root.Add(list);

            selectedToggle = new Toggle("Selected recipes only") { name = "selectedOnly", tooltip = "Ticked: the rules are applied to the recipes that are selected in the list, not to all of them." };
            selectedToggle.RegisterValueChangedCallback(e => SetSelectedOnly(e.newValue));
            root.Add(selectedToggle);
            summary = new Label { name = "suppressSummary" };
            summary.AddToClassList("rb-cleanup-result");
            root.Add(summary);

            var buttons = new VisualElement();
            buttons.AddToClassList("rb-cleanup-buttons");
            applyButton = new Button(() => Apply()) { text = "Apply", name = "applySuppresses" };
            buttons.Add(applyButton);
            buttons.Add(new Button(CloseDialog) { text = "Close" });
            root.Add(buttons);

            if (owner == null)
            {
                // Opened by a layout restore or left over from a script reload.
                EditorApplication.delayCall += () => { if (this != null && owner == null) Close(); };
                return;
            }
            Rebuild();
        }

        // Close() on a window that was never shown (tests) throws.
        private void CloseDialog()
        {
            try { Close(); }
            catch (System.NullReferenceException) { }
        }

        /// <summary>The recipes the rules are applied to: the list's, or the selected ones.</summary>
        internal List<RecipeBuilderRecipe> Targets()
        {
            if (owner == null) return new List<RecipeBuilderRecipe>();
            return selectedOnly ? owner.SelectedRecipes() : new List<RecipeBuilderRecipe>(owner.Plan.recipes);
        }

        internal void SetSelectedOnly(bool value)
        {
            selectedOnly = value;
            Rebuild();
        }

        internal RecipeBuilderSuppressRule AddRule()
        {
            var rule = new RecipeBuilderSuppressRule();
            rules.Add(rule);
            Changed();
            return rule;
        }

        internal void RemoveRule(RecipeBuilderSuppressRule rule)
        {
            if (rules.Remove(rule)) Changed();
        }

        internal void SetRuleSlot(RecipeBuilderSuppressRule rule, string wardrobeSlot)
        {
            rule.wardrobeSlot = wardrobeSlot == ChooseSlot ? string.Empty : wardrobeSlot ?? string.Empty;
            // A recipe does not suppress its own slot.
            rule.suppresses.Remove(rule.wardrobeSlot);
            Changed();
        }

        internal void SetRuleSuppresses(RecipeBuilderSuppressRule rule, string wardrobeSlot, bool on)
        {
            if (on && !rule.suppresses.Contains(wardrobeSlot)) rule.suppresses.Add(wardrobeSlot);
            else if (!on) rule.suppresses.Remove(wardrobeSlot);
            Changed();
        }

        private void ResetRules()
        {
            rules = UMARecipeBuilderSuppressRules.Defaults();
            Changed();
        }

        private void Changed()
        {
            UMARecipeBuilderSuppressRules.Save(rules);
            Rebuild();
        }

        // The wardrobe slots to choose from: those of the races of the list's recipes, the slots the recipes are
        // in, and whatever the rules name already.
        private List<string> SlotChoices()
        {
            var names = owner != null ? owner.SuppressChoices(new List<RecipeBuilderRecipe>(owner.Plan.recipes)) : new List<string>();
            if (owner != null)
            {
                foreach (RecipeBuilderRecipe recipe in owner.Plan.recipes)
                {
                    if (!UMARecipeBuilderPlan.IsNone(recipe.wardrobeSlot) && !names.Contains(recipe.wardrobeSlot)) names.Add(recipe.wardrobeSlot);
                }
            }
            foreach (RecipeBuilderSuppressRule rule in rules)
            {
                if (!string.IsNullOrEmpty(rule.wardrobeSlot) && !names.Contains(rule.wardrobeSlot)) names.Add(rule.wardrobeSlot);
                foreach (string slot in rule.suppresses) if (!names.Contains(slot)) names.Add(slot);
            }
            names.Sort((a, b) => EditorUtility.NaturalCompare(a, b));
            return names;
        }

        private void Rebuild()
        {
            if (list == null || owner == null) return;
            selectedToggle.SetValueWithoutNotify(selectedOnly);
            List<string> choices = SlotChoices();
            List<RecipeBuilderRecipe> targets = Targets();
            list.Clear();
            if (rules.Count == 0)
            {
                var none = new Label("No rules. Press Add rule.");
                none.AddToClassList("rb-detail-note");
                list.Add(none);
            }
            int recipes = 0, additions = 0;
            foreach (RecipeBuilderSuppressRule rule in rules)
            {
                RecipeBuilderSuppressRule current = rule;
                var row = new VisualElement { name = "suppressRule" };
                row.AddToClassList("rb-cleanup-row");

                var slotChoices = new List<string> { ChooseSlot };
                slotChoices.AddRange(choices);
                var slot = new DropdownField(slotChoices, string.IsNullOrEmpty(current.wardrobeSlot) ? ChooseSlot : current.wardrobeSlot) { name = "ruleSlot" };
                slot.tooltip = "The wardrobe slot of the recipes this rule is for.";
                slot.style.width = 150f;
                slot.style.flexShrink = 0f;
                slot.RegisterValueChangedCallback(e => SetRuleSlot(current, e.newValue));
                row.Add(slot);

                var arrow = new Label("suppresses");
                arrow.style.marginLeft = 4f;
                arrow.style.marginRight = 4f;
                arrow.style.flexShrink = 0f;
                row.Add(arrow);

                var suppresses = new Button { name = "ruleSuppresses", text = current.suppresses.Count > 0 ? string.Join(", ", current.suppresses) : "(choose wardrobe slots)" };
                suppresses.tooltip = "The wardrobe slots the recipes of that slot suppress. Click to tick them.";
                suppresses.AddToClassList("rb-grow");
                suppresses.style.flexGrow = 1f;
                suppresses.style.flexShrink = 1f;
                suppresses.style.unityTextAlign = TextAnchor.MiddleLeft;
                suppresses.clicked += () =>
                {
                    var menu = new GenericMenu();
                    foreach (string name in choices)
                    {
                        string slotName = name;
                        if (slotName == current.wardrobeSlot) continue;
                        bool on = current.suppresses.Contains(slotName);
                        menu.AddItem(new GUIContent(slotName.Replace('/', '\u2215')), on, () => SetRuleSuppresses(current, slotName, !on));
                    }
                    menu.DropDown(suppresses.worldBound);
                };
                row.Add(suppresses);

                // What Apply would do for this rule.
                int ruleRecipes = 0, ruleAdds = 0;
                foreach (RecipeBuilderRecipe recipe in UMARecipeBuilderSuppressRules.RecipesFor(current, targets))
                {
                    int count = UMARecipeBuilderSuppressRules.ToAdd(current, recipe, out _).Count;
                    if (count == 0) continue;
                    ruleRecipes++;
                    ruleAdds += count;
                }
                int inSlot = UMARecipeBuilderSuppressRules.RecipesFor(current, targets).Count;
                var info = new Label(inSlot == 0 ? "no recipe" : ruleRecipes == 0 ? inSlot + (inSlot == 1 ? " recipe, has it" : " recipes, all have it") : ruleRecipes + " of " + inSlot + " to change");
                info.AddToClassList("rb-row-info");
                info.style.width = 130f;
                info.style.flexGrow = 0f;
                info.style.flexShrink = 0f;
                info.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(info);
                recipes += ruleRecipes;
                additions += ruleAdds;

                var remove = new Button(() => RemoveRule(current)) { text = "\u00d7", name = "removeRule", tooltip = "Removes this rule. The recipes are not changed." };
                remove.AddToClassList("rb-small-button");
                row.Add(remove);
                list.Add(row);
            }
            summary.text = selectedOnly && targets.Count == 0 ? "No recipe is selected in the list."
                : additions == 0 ? "Nothing to add: " + (selectedOnly ? "the selected recipes" : "the recipes of the list") + " suppress all of this already."
                : "Apply adds " + additions + (additions == 1 ? " suppressed wardrobe slot" : " suppressed wardrobe slots") + " in all, to " + recipes + (recipes == 1 ? " recipe" : " recipes") +
                  (selectedOnly ? " of the selection." : " of the list.");
            applyButton.SetEnabled(additions > 0);
        }

        /// <summary>Applies the rules to the recipes and shows what is left to do (nothing). The dialog stays open.</summary>
        internal RecipeBuilderSuppressResult Apply()
        {
            if (owner == null) return new RecipeBuilderSuppressResult();
            RecipeBuilderSuppressResult result = owner.ApplySuppressRules(rules, Targets());
            Rebuild();
            return result;
        }
    }
}
