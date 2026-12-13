using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// The Cleanup dialog of the Content Doctor: lists the files a folder of older content does not need
    /// (see <see cref="UMARecipeBuilderCleanup"/>), each with a checkbox, and moves the ticked ones to the trash.
    /// </summary>
    internal sealed class UMARecipeBuilderCleanupWindow : EditorWindow
    {
        private const string StylePath = "Assets/UMA/Core/Editor/Scripts/RecipeBuilder/UMARecipeBuilderWindow.uss";

        [SerializeField] private string folder = string.Empty;
        [SerializeField] private List<RecipeBuilderCleanupItem> items = new List<RecipeBuilderCleanupItem>();
        [SerializeField] private string lastResult = string.Empty;

        private ScrollView list;
        private Label countLabel;
        private Label resultLabel;
        private Button deleteButton;

        /// <summary>Called after files were deleted.</summary>
        internal Action<RecipeBuilderCleanupResult> deleted;

        internal IList<RecipeBuilderCleanupItem> Items => items;

        /// <summary>Opens the dialog for the files found in <paramref name="projectFolder"/>.</summary>
        internal static UMARecipeBuilderCleanupWindow Open(string projectFolder, List<RecipeBuilderCleanupItem> found, Action<RecipeBuilderCleanupResult> onDeleted)
        {
            var window = CreateInstance<UMARecipeBuilderCleanupWindow>();
            window.Set(projectFolder, found);
            window.deleted = onDeleted;
            window.minSize = new Vector2(560f, 340f);
            window.ShowUtility();
            return window;
        }

        internal void Set(string projectFolder, List<RecipeBuilderCleanupItem> found)
        {
            titleContent = new GUIContent("Cleanup");
            folder = projectFolder ?? string.Empty;
            items = found ?? new List<RecipeBuilderCleanupItem>();
            lastResult = string.Empty;
            Rebuild();
        }

        public void CreateGUI()
        {
            titleContent = new GUIContent("Cleanup");
            VisualElement root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("rb-cleanup");

            var description = new Label("These files are not needed by UMA: skinned prefabs and mesh copies that old Slot Builders left next to each slot, " +
                                        "and saved characters in Generated folders. A slot keeps its own mesh. " +
                                        "Files that a scene, prefab or other asset still uses are not ticked. Deleted files go to the trash.");
            description.AddToClassList("rb-description");
            root.Add(description);

            var toolbar = new VisualElement();
            toolbar.AddToClassList("rb-toolbar");
            toolbar.Add(new Button(() => SelectAll(true)) { text = "Select all" });
            toolbar.Add(new Button(() => SelectAll(false)) { text = "Select none" });
            countLabel = new Label();
            countLabel.AddToClassList("rb-count");
            toolbar.Add(countLabel);
            root.Add(toolbar);

            list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("rb-cleanup-list");
            root.Add(list);

            resultLabel = new Label();
            resultLabel.AddToClassList("rb-cleanup-result");
            root.Add(resultLabel);

            var buttons = new VisualElement();
            buttons.AddToClassList("rb-cleanup-buttons");
            deleteButton = new Button(() => DeleteSelected()) { text = "Delete selected files" };
            buttons.Add(deleteButton);
            buttons.Add(new Button(Close) { text = "Close" });
            root.Add(buttons);

            Rebuild();
        }

        private void Rebuild()
        {
            if (list == null) return;
            list.Clear();
            foreach (IGrouping<RecipeBuilderCleanupKind, RecipeBuilderCleanupItem> group in items.GroupBy(i => i.kind).OrderBy(g => g.Key))
            {
                var header = new Label(group.First().KindText + " (" + group.Count() + ")");
                header.AddToClassList("rb-cleanup-group");
                list.Add(header);
                foreach (RecipeBuilderCleanupItem item in group) list.Add(Row(item));
            }
            UpdateCount();
            resultLabel.text = lastResult;
            resultLabel.EnableInClassList("rb-hidden", string.IsNullOrEmpty(lastResult));
        }

        private VisualElement Row(RecipeBuilderCleanupItem item)
        {
            var row = new VisualElement();
            row.AddToClassList("rb-cleanup-row");
            var toggle = new Toggle { value = item.selected };
            toggle.AddToClassList("rb-cleanup-toggle");
            toggle.RegisterValueChangedCallback(e =>
            {
                item.selected = e.newValue;
                UpdateCount();
            });
            row.Add(toggle);

            var name = new Label(Relative(item.path));
            name.AddToClassList("rb-row-name");
            name.tooltip = item.path + "\nClick to show it in the Project window.";
            name.RegisterCallback<ClickEvent>(e =>
            {
                UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(item.path);
                if (asset != null) EditorGUIUtility.PingObject(asset);
            });
            row.Add(name);

            string note = Note(item);
            if (note != null)
            {
                var info = new Label(note);
                info.AddToClassList("rb-row-info");
                info.tooltip = note;
                row.Add(info);
            }
            return row;
        }

        private string Note(RecipeBuilderCleanupItem item)
        {
            if (item.usedBy != null) return "Used by " + item.usedBy;
            if (item.inGlobalLibrary) return "In the Global Library";
            foreach (string user in item.usedByListed)
            {
                RecipeBuilderCleanupItem other = items.Find(i => i.path == user);
                if (other != null && !other.Unused) return "Used by " + Relative(user) + ", which is kept";
            }
            return null;
        }

        private string Relative(string path)
        {
            return !string.IsNullOrEmpty(folder) && path.StartsWith(folder + "/", StringComparison.Ordinal) ? path.Substring(folder.Length + 1) : path;
        }

        private void SelectAll(bool value)
        {
            foreach (RecipeBuilderCleanupItem item in items) item.selected = value;
            Rebuild();
        }

        private void UpdateCount()
        {
            int selected = items.Count(i => i.selected);
            if (countLabel != null) countLabel.text = selected + " of " + items.Count + " selected";
            deleteButton?.SetEnabled(selected > 0);
        }

        /// <summary>Moves the ticked files to the trash and takes them off the list.</summary>
        internal RecipeBuilderCleanupResult DeleteSelected()
        {
            RecipeBuilderCleanupResult result = UMARecipeBuilderCleanup.Delete(items);
            var log = new System.Text.StringBuilder("[UMA] Content Doctor cleanup: " + result.Summary());
            foreach (string path in result.Deleted) log.Append("\n  deleted ").Append(path);
            foreach (string path in result.Folders) log.Append("\n  deleted folder ").Append(path);
            foreach (string path in result.Kept) log.Append("\n  kept ").Append(path).Append(" (a file you kept uses it)");
            foreach (string path in result.Failed) log.Append("\n  could not delete ").Append(path);
            if (result.Failed.Count > 0) Debug.LogWarning(log.ToString());
            else Debug.Log(log.ToString());

            var gone = new HashSet<string>(result.Deleted, StringComparer.Ordinal);
            items.RemoveAll(i => gone.Contains(i.path));
            lastResult = result.Summary();
            deleted?.Invoke(result);
            Rebuild();
            return result;
        }
    }
}
