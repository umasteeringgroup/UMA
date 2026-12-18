using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// The "Convert to" dialog of the Content Doctor's Mesh hides box: picks the races a Mesh Hide Asset is
    /// carried over to and how strictly, then has the Content Doctor make the hides
    /// (<see cref="UMARecipeBuilderWindow.ConvertHide"/>).
    /// </summary>
    internal sealed class UMARecipeBuilderConvertHideWindow : EditorWindow
    {
        private const string StylePath = "Assets/UMA/Core/Editor/Scripts/RecipeBuilder/UMARecipeBuilderWindow.uss";
        private const string StrategyPrefsKey = "UMA.ContentDoctor.ConvertHideStrategy";

        internal static readonly MeshHideAsset.TriangleHideStrategy[] Strategies =
        {
            MeshHideAsset.TriangleHideStrategy.Strict, MeshHideAsset.TriangleHideStrategy.Weighted, MeshHideAsset.TriangleHideStrategy.Conservative,
        };

        private static readonly string[] StrategyNotes =
        {
            "Strict: a triangle is hidden when all three of its corners land on hidden triangles of the source. Hides the least.",
            "Weighted: a triangle is hidden when two of its corners land on hidden triangles of the source.",
            "Conservative: a triangle is hidden when one of its corners lands on a hidden triangle of the source. Hides the most.",
        };

        // Not serialized: after a script reload the dialog has nothing to work on and closes.
        private UMARecipeBuilderWindow owner;
        private RecipeBuilderRecipe recipe;
        private MeshHideAsset hide;
        private MeshHideAsset.TriangleHideStrategy strategy = MeshHideAsset.TriangleHideStrategy.Weighted;
        private readonly HashSet<string> ticked = new HashSet<string>();
        private bool tickedSet;

        private ScrollView list;
        private Label strategyNote;
        private Button convertButton;

        internal MeshHideAsset.TriangleHideStrategy Strategy => strategy;
        internal ICollection<string> Ticked => ticked;

        internal static UMARecipeBuilderConvertHideWindow Open(UMARecipeBuilderWindow owner, RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            var window = CreateInstance<UMARecipeBuilderConvertHideWindow>();
            window.Set(owner, recipe, hide);
            window.minSize = new Vector2(520f, 300f);
            window.ShowUtility();
            return window;
        }

        internal void Set(UMARecipeBuilderWindow ownerWindow, RecipeBuilderRecipe forRecipe, MeshHideAsset source)
        {
            owner = ownerWindow;
            recipe = forRecipe;
            hide = source;
            // The bodies are placed afresh for each dialog, so a changed race or rig profile is seen.
            if (owner != null) owner.ClearHidePlacements();
            int saved = EditorPrefs.GetInt(StrategyPrefsKey, (int)MeshHideAsset.TriangleHideStrategy.Weighted);
            strategy = System.Enum.IsDefined(typeof(MeshHideAsset.TriangleHideStrategy), saved) ? (MeshHideAsset.TriangleHideStrategy)saved : MeshHideAsset.TriangleHideStrategy.Weighted;
            ticked.Clear();
            tickedSet = false;
            titleContent = new GUIContent("Convert Mesh Hide");
            Rebuild();
        }

        public void CreateGUI()
        {
            titleContent = new GUIContent("Convert Mesh Hide");
            VisualElement root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("rb-cleanup");

            var description = new Label { name = "convertDescription" };
            description.AddToClassList("rb-description");
            root.Add(description);

            var strategyRow = new VisualElement();
            strategyRow.AddToClassList("rb-field-row");
            var strategyLabel = new Label("Strategy");
            strategyLabel.AddToClassList("rb-field-label");
            strategyRow.Add(strategyLabel);
            var choices = new List<string>();
            foreach (MeshHideAsset.TriangleHideStrategy s in Strategies) choices.Add(s.ToString());
            var strategyField = new DropdownField(choices, System.Array.IndexOf(Strategies, strategy)) { name = "convertStrategy" };
            strategyField.AddToClassList("rb-grow");
            strategyField.RegisterValueChangedCallback(e => SetStrategy(Strategies[Mathf.Max(0, choices.IndexOf(e.newValue))]));
            strategyRow.Add(strategyField);
            root.Add(strategyRow);
            strategyNote = new Label();
            strategyNote.AddToClassList("rb-detail-note");
            root.Add(strategyNote);

            var header = new Label("Convert to");
            header.AddToClassList("rb-cleanup-group");
            root.Add(header);
            list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("rb-cleanup-list");
            root.Add(list);

            var buttons = new VisualElement();
            buttons.AddToClassList("rb-cleanup-buttons");
            convertButton = new Button(() => Convert()) { text = "Convert", name = "convert" };
            buttons.Add(convertButton);
            buttons.Add(new Button(Close) { text = "Cancel" });
            root.Add(buttons);

            if (owner == null || recipe == null || hide == null)
            {
                // Opened by a layout restore or left over from a script reload.
                EditorApplication.delayCall += () => { if (this != null && owner == null) Close(); };
                return;
            }
            Rebuild();
        }

        internal void SetStrategy(MeshHideAsset.TriangleHideStrategy value)
        {
            strategy = value;
            EditorPrefs.SetInt(StrategyPrefsKey, (int)strategy);
            Rebuild();
        }

        internal void SetTicked(string race, bool on)
        {
            if (on) ticked.Add(race);
            else ticked.Remove(race);
            if (convertButton != null) convertButton.SetEnabled(ticked.Count > 0);
        }

        private void Rebuild()
        {
            if (list == null || owner == null || recipe == null || hide == null) return;
            var description = rootVisualElement.Q<Label>("convertDescription");
            description.text = "Makes Mesh Hide Assets for other races from '" + hide.name + "' (" + hide.HiddenCount + " hidden, on " + hide.AssetSlotName + ") and adds them to '" + recipe.name +
                               "'. A race whose body has the same UV layout is matched in the texture: a triangle is hidden when it lies where the hidden triangles lie. " +
                               "A UMA 3 race and the UMA 2 race it replaces are matched by position instead (marked so): the two bodies are put in one pose, and a triangle is hidden when the nearest skin of the other body, on the same limb, is. " +
                               "A hide of the recipe's own for the same slot is replaced, unless it is Locked. The recipe is saved.";
            strategyNote.text = StrategyNotes[Mathf.Max(0, System.Array.IndexOf(Strategies, strategy))];

            List<UMARecipeBuilderWindow.ConvertHideChoice> choices = owner.ConvertHideChoices(recipe, hide, strategy);
            if (!tickedSet)
            {
                // The recipe's own races that get something, to start with.
                tickedSet = true;
                foreach (UMARecipeBuilderWindow.ConvertHideChoice choice in choices)
                {
                    if (choice.ofRecipe && choice.hidden > 0) ticked.Add(choice.race);
                }
            }
            list.Clear();
            if (choices.Count == 0)
            {
                var none = new Label("No other race in the Global Library has a body that " + hide.AssetSlotName + " can be matched with.");
                none.AddToClassList("rb-detail-note");
                list.Add(none);
            }
            foreach (UMARecipeBuilderWindow.ConvertHideChoice choice in choices)
            {
                UMARecipeBuilderWindow.ConvertHideChoice current = choice;
                if (current.hidden == 0) ticked.Remove(current.race);
                var row = new VisualElement { name = "convertRace" };
                row.AddToClassList("rb-cleanup-row");
                var toggle = new Toggle { value = ticked.Contains(current.race), text = current.race };
                toggle.AddToClassList("rb-cleanup-toggle");
                toggle.SetEnabled(current.hidden > 0);
                toggle.RegisterValueChangedCallback(e => SetTicked(current.race, e.newValue));
                row.Add(toggle);
                var info = new Label(current.note);
                info.AddToClassList("rb-row-info");
                info.tooltip = current.note;
                row.Add(info);
                list.Add(row);
            }
            convertButton.SetEnabled(ticked.Count > 0);
        }

        /// <summary>Makes the hides for the ticked races and closes the dialog.</summary>
        internal List<MeshHideAsset> Convert()
        {
            if (owner == null || recipe == null || hide == null) return new List<MeshHideAsset>();
            List<MeshHideAsset> made = owner.ConvertHide(recipe, hide, new List<string>(ticked), strategy);
            Close();
            return made;
        }
    }
}
