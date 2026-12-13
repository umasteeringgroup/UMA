using System.Collections.Generic;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// The list the Content Doctor shows after Process: every recipe that was written (or was already as
    /// planned), each with Ping, to show it in the Project window, and Edit, to select it in the Content Doctor
    /// and put it on the test avatars. A tick marks a recipe as done, to work through them one by one.
    /// </summary>
    internal sealed class UMARecipeBuilderResultsWindow : EditorWindow
    {
        private const string StylePath = "Assets/UMA/Core/Editor/Scripts/RecipeBuilder/UMARecipeBuilderWindow.uss";
        private const string Title = "Processed Recipes";

        [SerializeField] private List<UMAWardrobeRecipe> recipes = new List<UMAWardrobeRecipe>();
        [SerializeField] private List<string> states = new List<string>();
        [SerializeField] private List<bool> done = new List<bool>();
        [SerializeField] private string summary = string.Empty;
        [SerializeField] private bool hideDone;
        [SerializeField] private string filter = string.Empty;

        private ScrollView list;
        private Label countLabel;

        internal IList<UMAWardrobeRecipe> Recipes => recipes;
        internal IList<string> States => states;
        internal IList<bool> Done => done;

        /// <summary>Opens the list for what a Process run wrote. A recipe that was ticked before stays ticked.</summary>
        internal static UMARecipeBuilderResultsWindow Open(RecipeBuilderResult result)
        {
            var window = GetWindow<UMARecipeBuilderResultsWindow>(Title);
            window.minSize = new Vector2(460f, 260f);
            window.Set(result);
            window.Show();
            return window;
        }

        // The last list, in the project's Library folder, so it can be brought back after the window was closed.
        private const string KeptPath = "Library/UMA/ContentDoctorProcessed.json";

        [System.Serializable]
        private sealed class Kept
        {
            public List<UMAWardrobeRecipe> recipes = new List<UMAWardrobeRecipe>();
            public List<string> states = new List<string>();
            public List<bool> done = new List<bool>();
            public string summary = string.Empty;
        }

        private void Keep()
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(KeptPath));
                System.IO.File.WriteAllText(KeptPath, EditorJsonUtility.ToJson(new Kept { recipes = recipes, states = states, done = done, summary = summary }));
            }
            catch (System.Exception)
            {
                // The list is still in the window; it is only not kept for later.
            }
        }

        private static Kept LoadKept()
        {
            try
            {
                if (!System.IO.File.Exists(KeptPath)) return null;
                var kept = new Kept();
                EditorJsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(KeptPath), kept);
                return kept.recipes.Count > 0 && kept.states.Count == kept.recipes.Count && kept.done.Count == kept.recipes.Count ? kept : null;
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        /// <summary>True when there is a list to bring back: the window is open, or a Process run left one.</summary>
        internal static bool HasLast()
        {
            return HasOpenInstances<UMARecipeBuilderResultsWindow>() || System.IO.File.Exists(KeptPath);
        }

        /// <summary>Brings the list of the last Process run back, with its ticks. Null when there is none.</summary>
        internal static UMARecipeBuilderResultsWindow OpenLast()
        {
            if (HasOpenInstances<UMARecipeBuilderResultsWindow>())
            {
                var open = GetWindow<UMARecipeBuilderResultsWindow>(Title);
                open.Focus();
                return open;
            }
            Kept kept = LoadKept();
            if (kept == null) return null;
            var window = GetWindow<UMARecipeBuilderResultsWindow>(Title);
            window.minSize = new Vector2(460f, 260f);
            window.recipes = kept.recipes;
            window.states = kept.states;
            window.done = kept.done;
            window.summary = kept.summary ?? string.Empty;
            window.Rebuild();
            window.Show();
            return window;
        }

        internal void Set(RecipeBuilderResult result)
        {
            var wasDone = new HashSet<UMAWardrobeRecipe>();
            // Ticks of a list that was closed count too.
            if (recipes.Count == 0)
            {
                Kept kept = LoadKept();
                for (int i = 0; kept != null && i < kept.recipes.Count; i++)
                {
                    if (kept.done[i] && kept.recipes[i] != null) wasDone.Add(kept.recipes[i]);
                }
            }
            for (int i = 0; i < recipes.Count && i < done.Count; i++)
            {
                if (done[i] && recipes[i] != null) wasDone.Add(recipes[i]);
            }
            recipes.Clear();
            states.Clear();
            done.Clear();
            summary = result != null ? result.Counts() : string.Empty;
            if (result != null)
            {
                foreach (UMAWardrobeRecipe recipe in result.Recipes)
                {
                    if (recipe == null || recipes.Contains(recipe)) continue;
                    string path = AssetDatabase.GetAssetPath(recipe);
                    recipes.Add(recipe);
                    states.Add(result.Created.Contains(path) ? "created" : result.Updated.Contains(path) ? "updated" : "unchanged");
                    done.Add(wasDone.Contains(recipe));
                }
            }
            Keep();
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

            var description = new Label("The recipes Process wrote. Ping shows a recipe in the Project window. Edit selects it in the Content Doctor and " +
                                        "puts it on the test avatars, to fine-tune it: its overlays, its mesh hides. Tick a recipe when it is done.");
            description.AddToClassList("rb-description");
            root.Add(description);

            var toolbar = new VisualElement();
            toolbar.AddToClassList("rb-toolbar");
            var search = new TextField { value = filter, tooltip = "Show only the recipes with this text in their name or folder." };
            search.AddToClassList("rb-results-search");
            search.RegisterValueChangedCallback(e => { filter = e.newValue ?? string.Empty; Rebuild(); });
            toolbar.Add(search);
            var hide = new Toggle("Hide done") { value = hideDone };
            hide.AddToClassList("rb-results-hide");
            hide.RegisterValueChangedCallback(e => { hideDone = e.newValue; Rebuild(); });
            toolbar.Add(hide);
            countLabel = new Label();
            countLabel.AddToClassList("rb-count");
            toolbar.Add(countLabel);
            root.Add(toolbar);

            list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("rb-cleanup-list");
            root.Add(list);

            Rebuild();
        }

        private void Rebuild()
        {
            if (list == null) return;
            list.Clear();
            string wanted = (filter ?? string.Empty).Trim();
            for (int i = 0; i < recipes.Count; i++)
            {
                UMAWardrobeRecipe recipe = recipes[i];
                if (recipe == null) continue; // deleted since
                if (hideDone && done[i]) continue;
                if (wanted.Length > 0 && AssetDatabase.GetAssetPath(recipe).IndexOf(wanted, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                list.Add(Row(i));
            }
            UpdateCount();
        }

        private void UpdateCount()
        {
            if (countLabel == null) return;
            int total = 0, ticked = 0;
            for (int i = 0; i < recipes.Count; i++)
            {
                if (recipes[i] == null) continue;
                total++;
                if (done[i]) ticked++;
            }
            countLabel.text = ticked + " of " + total + " done" + (summary.Length > 0 ? "  ·  " + summary : string.Empty);
            countLabel.tooltip = countLabel.text;
        }

        private VisualElement Row(int index)
        {
            UMAWardrobeRecipe recipe = recipes[index];
            string path = AssetDatabase.GetAssetPath(recipe);
            var row = new VisualElement { name = "resultRow" };
            row.AddToClassList("rb-cleanup-row");
            row.AddToClassList("rb-recipe");

            var tick = new Toggle { value = done[index], tooltip = "Tick when this recipe is done." };
            tick.AddToClassList("rb-cleanup-toggle");
            Label name = new Label(recipe.name) { tooltip = path };
            name.AddToClassList("rb-row-name");
            name.EnableInClassList("rb-results-done", done[index]);
            tick.RegisterValueChangedCallback(e =>
            {
                done[index] = e.newValue;
                Keep();
                name.EnableInClassList("rb-results-done", e.newValue);
                if (hideDone) Rebuild();
                else UpdateCount();
            });
            row.Add(tick);
            row.Add(name);

            var info = new Label(states[index] + "  ·  " + recipe.wardrobeSlot + "  ·  " + Folder(path));
            info.AddToClassList("rb-row-info");
            info.tooltip = path;
            row.Add(info);

            var ping = new Button(() => Ping(recipe)) { text = "Ping", name = "ping", tooltip = "Shows the recipe in the Project window and selects it." };
            ping.AddToClassList("rb-small-button");
            row.Add(ping);
            var edit = new Button(() => Edit(recipe)) { text = "Edit", name = "edit", tooltip = "Selects the recipe in the Content Doctor and puts it on the test avatars, to fine-tune it." };
            edit.AddToClassList("rb-small-button");
            row.Add(edit);
            return row;
        }

        private static string Folder(string path)
        {
            int slash = path.LastIndexOf('/');
            if (slash <= 0) return string.Empty;
            string folder = path.Substring(0, slash);
            int parent = folder.LastIndexOf('/', Mathf.Max(0, folder.LastIndexOf('/') - 1));
            return parent >= 0 ? folder.Substring(parent + 1) : folder;
        }

        internal static void Ping(UMAWardrobeRecipe recipe)
        {
            if (recipe == null) return;
            Selection.activeObject = recipe;
            EditorGUIUtility.PingObject(recipe);
        }

        /// <summary>Selects the recipe in the Content Doctor (opened when it is not) and puts it on the test avatars.</summary>
        internal static bool Edit(UMAWardrobeRecipe recipe)
        {
            if (recipe == null) return false;
            UMARecipeBuilderWindow doctor = UMARecipeBuilderWindow.Open();
            return doctor != null && doctor.EditRecipe(recipe);
        }
    }
}
