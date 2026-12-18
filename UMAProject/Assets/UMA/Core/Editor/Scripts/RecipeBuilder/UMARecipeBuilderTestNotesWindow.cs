using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// The Content Doctor's "View test notes" dialog: what the last Test all did with each recipe, a row per
    /// recipe (worn, not shown because another recipe has its wardrobe slot, or not tested), problems first.
    /// The rows are the Content Doctor's (<see cref="UMARecipeBuilderWindow.TestNotes"/>); nothing is kept here.
    /// </summary>
    internal sealed class UMARecipeBuilderTestNotesWindow : EditorWindow
    {
        private const string StylePath = "Assets/UMA/Core/Editor/Scripts/RecipeBuilder/UMARecipeBuilderWindow.uss";
        private const string Title = "Test Notes";

        // Not serialized: after a script reload the open Content Doctor is looked up again.
        private UMARecipeBuilderWindow owner;
        private bool hideWorn;
        private Label summary;
        private Label count;
        private ScrollView list;

        internal static UMARecipeBuilderTestNotesWindow Open(UMARecipeBuilderWindow owner)
        {
            var window = GetWindow<UMARecipeBuilderTestNotesWindow>(true, Title);
            window.owner = owner;
            window.minSize = new Vector2(620f, 260f);
            window.Rebuild();
            window.Show();
            return window;
        }

        /// <summary>Shows the new rows in a dialog that is open; does not open one.</summary>
        internal static void Refresh(UMARecipeBuilderWindow owner)
        {
            if (!HasOpenInstances<UMARecipeBuilderTestNotesWindow>()) return;
            foreach (UMARecipeBuilderTestNotesWindow window in Resources.FindObjectsOfTypeAll<UMARecipeBuilderTestNotesWindow>())
            {
                window.owner = owner;
                window.Rebuild();
            }
        }

        public void CreateGUI()
        {
            titleContent = new GUIContent(Title);
            VisualElement root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("rb-cleanup");

            summary = new Label { name = "notesSummary" };
            summary.AddToClassList("rb-description");
            root.Add(summary);

            var toolbar = new VisualElement();
            toolbar.AddToClassList("rb-toolbar");
            var only = new Toggle("Hide worn") { value = hideWorn, name = "hideWorn", tooltip = "Leave out the recipes that are worn." };
            only.RegisterValueChangedCallback(e => { hideWorn = e.newValue; Rebuild(); });
            toolbar.Add(only);
            count = new Label();
            count.AddToClassList("rb-count");
            toolbar.Add(count);
            root.Add(toolbar);

            var header = new VisualElement();
            header.AddToClassList("rb-notes-header");
            header.Add(Cell("Recipe", "rb-notes-name"));
            header.Add(Cell("Result", "rb-notes-result"));
            header.Add(Cell("Wardrobe slot", "rb-notes-slot"));
            header.Add(Cell("Note", "rb-notes-detail"));
            root.Add(header);

            list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("rb-cleanup-list");
            root.Add(list);

            var buttons = new VisualElement();
            buttons.AddToClassList("rb-cleanup-buttons");
            buttons.Add(new Button(Close) { text = "Close" });
            root.Add(buttons);

            Rebuild();
        }

        private static Label Cell(string text, string className)
        {
            var label = new Label(text) { tooltip = text };
            label.AddToClassList(className);
            return label;
        }

        private void Rebuild()
        {
            if (list == null) return;
            if (owner == null)
            {
                UMARecipeBuilderWindow[] open = Resources.FindObjectsOfTypeAll<UMARecipeBuilderWindow>();
                owner = open.Length > 0 ? open[0] : null;
            }
            list.Clear();
            IList<UMARecipeBuilderWindow.TestNote> notes = owner != null ? owner.TestNotes : new List<UMARecipeBuilderWindow.TestNote>();
            summary.text = owner != null && notes.Count > 0 ? owner.TestNotesSummary : "There are no test notes: press Test all on a set in the Content Doctor.";

            int worn = 0, notShown = 0, problems = 0;
            foreach (UMARecipeBuilderWindow.TestNote note in notes)
            {
                bool isWorn = note.result == "Worn";
                if (isWorn) worn++;
                else if (note.level == UMARecipeBuilderWindow.TestNote.Info) notShown++;
                else problems++;
                if (hideWorn && isWorn) continue;

                var row = new VisualElement { name = "noteRow" };
                row.AddToClassList("rb-cleanup-row");
                row.AddToClassList("rb-notes-row");
                if (isWorn) row.AddToClassList("rb-notes-worn");
                else if (note.level == UMARecipeBuilderWindow.TestNote.Warning) row.AddToClassList("rb-notes-warning");
                else if (note.level == UMARecipeBuilderWindow.TestNote.Error) row.AddToClassList("rb-notes-error");
                row.Add(Cell(note.name, "rb-notes-name"));
                row.Add(Cell(note.result, "rb-notes-result"));
                row.Add(Cell(note.wardrobeSlot, "rb-notes-slot"));
                row.Add(Cell(note.detail, "rb-notes-detail"));
                list.Add(row);
            }
            count.text = worn + " worn  ·  " + notShown + " not shown  ·  " + problems + (problems == 1 ? " problem" : " problems");
        }
    }
}
