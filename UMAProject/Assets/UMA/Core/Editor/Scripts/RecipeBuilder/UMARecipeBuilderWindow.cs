using System;
using System.Collections.Generic;
using System.Linq;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// Content Doctor: makes wardrobe recipes for a folder of slots and overlays that came without any
    /// (older content packs). Drop a folder on the window: every slot gets a recipe with the overlays that
    /// fit its name. A folder that already has wardrobe recipes shows those instead. The tree (recipe,
    /// slots, overlays) can then be rearranged, recipes merged, renamed, given a new UMA Material and
    /// tried on an avatar. The recipes are listed in sets, by the folders of the pack (UMARecipeBuilderSets),
    /// and a whole set can be tried on at once. Nothing is written until Process.
    /// </summary>
    public sealed class UMARecipeBuilderWindow : EditorWindow
    {
        private const string StylePath = "Assets/UMA/Core/Editor/Scripts/RecipeBuilder/UMARecipeBuilderWindow.uss";
        private const string DocPath = "Assets/UMA/Docs/ContentDoctor.md";
        internal const string DragKey = "UMA.RecipeBuilder.Drag";
        private const string AddOverlayText = "+ overlay";
        private const string ChooseOverlayText = "Choose overlay...";
        private const string MixedText = "(mixed)";
        private const string ChooseRaceText = "Choose race...";

        // Tree ids: recipes and slots use their own ids (positive, from the plan).
        private const int OverlayIdBase = 1 << 24;
        // Not -1: the tree gives -1 as the parent when a drop lands between root rows.
        // The two headings of the Not used list: its slots and its overlays.
        private const int UnusedGroupId = -2;
        private const int UnusedOverlaysGroupId = -3;
        private const int UnusedSlotIdBase = -1000;
        private const int UnusedOverlayIdBase = -1000000;
        // A set's row: SetIdBase minus the set's place in setPaths.
        private const int SetIdBase = -50000000;

        internal enum NodeKind { Recipe, Slot, Overlay, UnusedGroup, UnusedSlot, UnusedOverlay, Set }

        /// <summary>One row of the tree.</summary>
        internal sealed class Node
        {
            public NodeKind kind;
            public RecipeBuilderRecipe recipe;
            public RecipeBuilderSlot slot;
            public OverlayDataAsset overlay;
            public SlotDataAsset slotAsset;
            public RecipeBuilderSet set;
            /// <summary>The text of a heading in the Not used list.</summary>
            public string title;
        }

        /// <summary>What is being dragged in the tree: recipes, slots (with their overlays) or overlays.</summary>
        internal sealed class DragPayload
        {
            public readonly List<RecipeBuilderRecipe> recipes = new List<RecipeBuilderRecipe>();
            public readonly List<RecipeBuilderSlot> slots = new List<RecipeBuilderSlot>();
            public readonly List<SlotDataAsset> unusedSlots = new List<SlotDataAsset>();
            public readonly List<KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>> overlays = new List<KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>>();

            public bool HasSlots => slots.Count + unusedSlots.Count > 0;

            public string Title
            {
                get
                {
                    if (recipes.Count > 0) return recipes.Count == 1 ? recipes[0].name : recipes.Count + " recipes";
                    if (HasSlots) return slots.Count + unusedSlots.Count == 1 ? "1 slot" : (slots.Count + unusedSlots.Count) + " slots";
                    return overlays.Count == 1 ? UMARecipeBuilderPlan.OverlayName(overlays[0].Value) : overlays.Count + " overlays";
                }
            }
        }

        [SerializeField] private UMARecipeBuilderPlan plan = new UMARecipeBuilderPlan();
        // The avatars recipes are tried on. Scene objects: kept while the window is open, never between sessions.
        [SerializeField] private List<DynamicCharacterAvatar> avatars = new List<DynamicCharacterAvatar>();
        // Where each of them is in its scene (a GlobalObjectId as text, empty for an object its scene has not
        // saved yet), in the same order. Unity builds the window again from a layout file when a window is
        // maximized and restored, or a layout is loaded, and a reloaded scene has new objects: both lose the
        // references above, and these find the avatars again.
        [SerializeField] private List<string> avatarIds = new List<string>();
        // True for a window opened from the menu: its settings are read from, and saved to, the project's
        // preferences (UMARecipeBuilderSettings). A window made by a test leaves them alone.
        [SerializeField] private bool usesSettings;
        [SerializeField] private string status = string.Empty;
        [SerializeField] private bool processed;
        [SerializeField] private List<int> selectedIds = new List<int>();
        // Whether "UMA 2 races and the races that replace them" is open. Its mesh hides are only looked up while it is.
        [SerializeField] private bool pairsOpen;
        // The folder of every set the list has shown since the last scan. A set's row id is its place here, so
        // the row stays folded and selected while the list is edited.
        [SerializeField] private List<string> setPaths = new List<string>();

        // Recipes shown on the avatar by Test: objects, not assets. previewIds holds the plan recipe each is for.
        [SerializeField] private List<UMAWardrobeRecipe> previews = new List<UMAWardrobeRecipe>();
        [SerializeField] private List<int> previewIds = new List<int>();
        // Play mode only: what an avatar wore in a wardrobe slot Test replaced.
        [SerializeField] private List<DynamicCharacterAvatar> playAvatars = new List<DynamicCharacterAvatar>();
        [SerializeField] private List<string> playSlots = new List<string>();
        [SerializeField] private List<UMATextRecipe> playOriginals = new List<UMATextRecipe>();
        // Overlays that carry a new UMA Material for a test, in memory only, with what they had. Serialized so
        // they are put back after a script reload as well.
        [SerializeField] private List<OverlayDataAsset> testOverlays = new List<OverlayDataAsset>();
        [SerializeField] private List<UMAMaterial> testOverlayMaterials = new List<UMAMaterial>();
        [SerializeField] private List<string> testOverlayMaterialNames = new List<string>();
        // The folders (sets) and recipes that are collapsed in the list, by RowKey. Kept in the Editor preferences
        // too, so the list opens the way it was left: after a rescan, a script reload, or closing the window.
        [SerializeField] private List<string> collapsedKeys = new List<string>();
        [SerializeField] private bool collapsedKeysLoaded;
        private readonly Dictionary<int, string> rowKeys = new Dictionary<int, string>();

        private TreeView tree;
        // The slots and overlays that are in no recipe, beside the list of recipes.
        private TreeView unusedTree;
        private Label unusedTitle;
        private Label unusedEmpty;
        private ScrollView detail;
        private Label statusLabel;
        private Label countLabel;
        private Label dropHint;
        private VisualElement workArea;
        // The list and the detail of what is selected in it are two tabs of the work area: side by side they
        // left too little room for either.
        private VisualElement listPane;
        private Button recipesTab;
        private Button detailTab;
        /// <summary>The tab that is shown: 0 for Recipes, 1 for Recipe Detail.</summary>
        [SerializeField] private int tab;
        private ObjectField folderField;
        private TextField outputField;
        private ObjectField materialField;
        private Toggle meshHidesToggle;
        private Toggle raceToggle;
        private Toggle retiredToggle;
        private Foldout pairFoldout;
        private VisualElement pairList;
        // The project's mesh hides for each pair of races shown under "UMA 2 races", by "legacy\tnew". Looked up
        // when the list is drawn open, and again after a scan or after hides were made.
        private readonly Dictionary<string, RecipeBuilderHideSet> hideSets = new Dictionary<string, RecipeBuilderHideSet>();
        private Toggle libraryToggle;
        private Toggle cleanupToggle;
        private UMARecipeBuilderCleanupWindow cleanupWindow;
        private VisualElement avatarList;
        private Button findButton;
        private Button unusedButton;
        private Button mergeButton;
        private Button processButton;
        private Button processBelowButton;
        private Button resultsButton;
        private Button cancelButton;
        private Button restoreButton;
        private Button removeAllButton;
        // The recipes by folder, as the tree shows them. Made again from the plan whenever the tree is.
        private RecipeBuilderSet sets = new RecipeBuilderSet();
        private List<string> overlayChoices = new List<string>();
        private DragPayload activeDrag;
        // The strips at the top and bottom of the list that scroll it while a row is dragged over them.
        internal const float DragScrollStripHeight = 12f;
        private const float DragScrollSpeed = 500f; // pixels a second
        private VisualElement dragScrollUp;
        private VisualElement dragScrollDown;
        private int dragScrollDirection;
        private double dragScrollTime;

        internal UMARecipeBuilderPlan Plan => plan;
        internal TreeView Tree => tree;
        /// <summary>The Not used list beside the recipes: a heading for the slots and one for the overlays, each with its rows.</summary>
        internal TreeView UnusedTree => unusedTree;
        internal RecipeBuilderSet Sets => sets;

        [MenuItem("UMA/Content Creation/Content Doctor", priority = 100)]
        public static UMARecipeBuilderWindow Open()
        {
            return Open(true);
        }

        // restoreFolder: a new window scans the folder it had last time (not when it is opened for another folder).
        private static UMARecipeBuilderWindow Open(bool restoreFolder)
        {
            var window = GetWindow<UMARecipeBuilderWindow>("Content Doctor");
            window.minSize = new Vector2(640f, 420f);
            window.LoadSettings(restoreFolder);
            return window;
        }

        [MenuItem("Assets/UMA/Build Recipes For Slots In Folder", false, 2001)]
        private static void OpenForSelectedFolder()
        {
            string folder = SelectedFolder();
            if (folder == null) return;
            UMARecipeBuilderWindow window = Open(false);
            window.SetFolder(folder);
        }

        [MenuItem("Assets/UMA/Build Recipes For Slots In Folder", true)]
        private static bool CanOpenForSelectedFolder()
        {
            return SelectedFolder() != null;
        }

        private static string SelectedFolder()
        {
            return UMAProjectSelection.GetSelectedFolder();
        }

        private void OnEnable()
        {
            // After a script reload the avatar no longer wears the test recipes (its wardrobe is rebuilt
            // from its defaults), so the leftover objects can go.
            DestroyPreviews();
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            ResumeHideStage();
        }

        // A window that was built again (script reload, maximize and restore, a loaded layout) while it had a
        // hide open in the Mesh Hide Editor has forgotten that. Still open: it waits for the editor to close
        // again. Closed meanwhile: it stops saying that a hide is being edited.
        private void ResumeHideStage()
        {
            if (hideStage != null || status == null || !status.StartsWith(EditingStatus, StringComparison.Ordinal)) return;
            hideStage = UnityEditor.SceneManagement.StageUtility.GetCurrentStage() as FaceEditorStage;
            hideStageAvatar = hideStage != null ? hideStage.thisDCA : null;
            if (hideStage == null) status = "The Mesh Hide Editor was closed.";
            // Not now: the window's controls are not made yet.
            EditorApplication.update -= WatchHideStage;
            EditorApplication.update += WatchHideStage;
        }

        private const string EditingStatus = "Editing '";

        // A folder that was moved while the window was in the background: the list follows it when the window is used again.
        private void OnFocus()
        {
            if (tree != null && FolderIsGone()) RefreshAll(false);
        }

        private bool FolderIsGone()
        {
            return !string.IsNullOrEmpty(plan.folder) && !AssetDatabase.IsValidFolder(plan.folder);
        }

        /// <summary>
        /// When the scanned folder is no longer where it was (moved or renamed in the project), finds where it is
        /// now from the slots, overlays and recipes of the list (<see cref="UMARecipeBuilderSets.MovedFolder"/>)
        /// and makes the list follow it: the folder, and where the recipes are saved when that was inside it.
        /// The list itself is kept as it is. Returns true when the folder was changed.
        /// </summary>
        internal bool FollowMovedFolder()
        {
            if (!FolderIsGone()) return false;
            var paths = new List<string>();
            void Note(Object asset)
            {
                string path = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
                if (!string.IsNullOrEmpty(path)) paths.Add(path);
            }
            foreach (SlotDataAsset slot in plan.allSlots) Note(slot);
            foreach (OverlayDataAsset overlay in plan.allOverlays) Note(overlay);
            foreach (RecipeBuilderRecipe recipe in plan.recipes) Note(recipe.asset);
            string moved = UMARecipeBuilderSets.MovedFolder(plan.folder, paths);
            if (!IsProjectFolder(moved) || !AssetDatabase.IsValidFolder(moved)) return false;
            string old = plan.folder;
            plan.folder = moved;
            string output = plan.outputFolder ?? string.Empty;
            if (output == old || output.StartsWith(old + "/", StringComparison.Ordinal)) plan.outputFolder = moved + output.Substring(old.Length);
            SaveSettings();
            SavePlanState();
            status = "The folder was moved: '" + old + "' is now '" + moved + "'. The list follows it, with your changes to it.";
            return true;
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            CaptureCollapsed();
            SavePlanState();
        }

        // Keeps the list as it is edited (slots and overlays removed or moved, recipes merged or renamed), so a
        // window that is closed and opened again shows it as it was left. Only Rescan reads the folder afresh.
        private void SavePlanState()
        {
            if (usesSettings && !string.IsNullOrEmpty(plan.folder)) UMARecipeBuilderSettings.SavePlan(plan);
        }

        // Notes which folders and recipes are collapsed right now, and keeps that in the Editor preferences.
        // Rows that are not in the list at the moment (another folder was scanned) keep what was noted for them.
        private void CaptureCollapsed()
        {
            if (tree == null || rowKeys.Count == 0) return;
            bool changed = false;
            try
            {
                if (tree.viewController == null) return;
                foreach (KeyValuePair<int, string> row in rowKeys)
                {
                    if (!tree.viewController.Exists(row.Key)) continue;
                    bool collapsed = !tree.IsExpanded(row.Key);
                    bool noted = collapsedKeys.Contains(row.Value);
                    if (collapsed && !noted) { collapsedKeys.Add(row.Value); changed = true; }
                    else if (!collapsed && noted) { collapsedKeys.Remove(row.Value); changed = true; }
                }
            }
            catch (Exception)
            {
                // A list that is being torn down: what was noted before stands.
            }
            if (changed) UMARecipeBuilderSettings.SaveCollapsed(collapsedKeys);
        }

        /// <summary>Closes every row of the list (the Collapse all button) and notes it, so it stays that way.</summary>
        internal void CollapseAll()
        {
            if (tree == null || tree.viewController == null) return;
            tree.CollapseAll();
            CaptureCollapsed();
        }

        /// <summary>The folders and recipes noted as collapsed ("set:UMA Dark Elf armor/Male", "recipe:FighterShirtM").</summary>
        internal List<string> CollapsedKeys()
        {
            CaptureCollapsed();
            return new List<string>(collapsedKeys);
        }

        // An avatar that was deleted, or left behind with its scene, drops off the list.
        private void OnHierarchyChanged()
        {
            if (avatarList == null || avatarList.childCount == Avatars().Count) return;
            if (!HasAvatars) DestroyPreviews();
            RebuildAvatarList();
            RefreshTestState();
        }

        private void OnDestroy()
        {
            EditorApplication.update -= WatchHideStage;
            if (addOverlaysWindow != null) addOverlaysWindow.Close();
            if (previews.Count > 0 && HasAvatars && !EditorApplication.isCompiling)
            {
                try { RestoreAvatar(); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
            DestroyPreviews();
        }

        // --- layout ------------------------------------------------------------------------------------

        public void CreateGUI()
        {
            // A docked window keeps the tab title it was saved with; set it here so it follows a rename.
            titleContent = new GUIContent("Content Doctor");
            VisualElement root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("recipe-builder");

            var header = Row(root, "rb-header");
            header.Add(Text("Content Doctor", "rb-title"));
            header.Add(new Button(() => UMAMarkdownViewer.Open(DocPath)) { text = "Help" });
            root.Add(Text("Checks a folder of slots and overlays and makes or updates their wardrobe recipes. Each slot gets a recipe with the overlays that fit its name; " +
                          "a folder that already has wardrobe recipes shows those instead. " +
                          "Rearrange them below, then press Process. Nothing is written before that.", "rb-description"));

            var settings = new VisualElement();
            settings.AddToClassList("rb-settings");
            root.Add(settings);

            var folderRow = Row(settings, "rb-settings-row");
            folderField = new ObjectField("Folder") { objectType = typeof(DefaultAsset), allowSceneObjects = false };
            folderField.tooltip = "The folder with the slots and overlays. Its subfolders are searched too. You can also drop it anywhere on this window.";
            folderField.RegisterValueChangedCallback(e =>
            {
                string path = e.newValue != null ? AssetDatabase.GetAssetPath(e.newValue) : null;
                if (!string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path))
                {
                    if (path != plan.folder) SetFolder(path);
                }
                else if (e.newValue != null)
                {
                    SetStatus("That is not a folder.");
                    folderField.SetValueWithoutNotify(e.previousValue);
                }
            });
            folderRow.Add(folderField);
            folderRow.Add(new Button(() => { if (!string.IsNullOrEmpty(plan.folder)) SetFolder(plan.folder); })
            {
                text = "Rescan",
                tooltip = "Reads the folder again and starts over: the wardrobe recipes saved in the folder are shown, or, when it has none, every slot gets its own recipe again."
            });

            outputField = new TextField("Save recipes to") { isDelayed = true };
            outputField.tooltip = "Project folder the recipes are written to. It is created when needed.";
            outputField.RegisterValueChangedCallback(e =>
            {
                plan.outputFolder = (e.newValue ?? string.Empty).Replace('\\', '/').Trim().TrimEnd('/');
                SaveSettings();
                RefreshDetail();
            });
            settings.Add(outputField);

            materialField = new ObjectField("UMA Material") { objectType = typeof(UMAMaterial), allowSceneObjects = false, value = plan.material };
            materialField.tooltip = "A new UMA Material for the slots of every recipe in the list. A slot takes its material from its overlays, so Process sets it on " +
                                    "the overlay assets. Leave it empty to keep the materials they have. A selected recipe can be given its own on the right.";
            materialField.RegisterValueChangedCallback(e =>
            {
                plan.material = e.newValue as UMAMaterial;
                SaveSettings();
                MaterialChanged();
            });
            settings.Add(materialField);

            var avatarArea = new VisualElement();
            settings.Add(avatarArea);
            var avatarRow = Row(avatarArea, "rb-settings-row");
            var avatarAdd = new ObjectField("Test avatars") { objectType = typeof(DynamicCharacterAvatar), allowSceneObjects = true };
            avatarAdd.tooltip = "Dynamic Character Avatars in the scene to try recipes on. Test puts a recipe on every one whose race can wear it, so several races can be checked at once. " +
                                "Pick an avatar here to add it, drop a GameObject here to add every avatar on it and its children, or press Find in scene. " +
                                "They belong to the scene, so they are not kept between sessions.";
            avatarAdd.RegisterValueChangedCallback(e =>
            {
                var picked = e.newValue as DynamicCharacterAvatar;
                avatarAdd.SetValueWithoutNotify(null);
                if (picked != null) AddAvatars(new[] { picked });
            });
            avatarRow.Add(avatarAdd);
            findButton = new Button(FindInScene)
            {
                text = "Find in scene",
                tooltip = "Adds the Dynamic Character Avatars of the open scene. With more than one, a menu lets you add all of them or pick."
            };
            avatarRow.Add(findButton);
            restoreButton = new Button(RemoveAllTests)
            {
                text = "Restore avatars",
                tooltip = "Takes the tested recipes off the avatars again."
            };
            avatarRow.Add(restoreButton);
            avatarList = new VisualElement();
            avatarList.AddToClassList("rb-avatars");
            avatarArea.Add(avatarList);

            // A GameObject dropped on the avatars adds every avatar on it and its children.
            avatarArea.RegisterCallback<DragUpdatedEvent>(e =>
            {
                if (AvatarsIn(DragAndDrop.objectReferences).Count == 0) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Link;
                avatarArea.AddToClassList("rb-avatars-hover");
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            avatarArea.RegisterCallback<DragLeaveEvent>(e => avatarArea.RemoveFromClassList("rb-avatars-hover"));
            avatarArea.RegisterCallback<DragExitedEvent>(e => avatarArea.RemoveFromClassList("rb-avatars-hover"));
            avatarArea.RegisterCallback<DragPerformEvent>(e =>
            {
                avatarArea.RemoveFromClassList("rb-avatars-hover");
                List<DynamicCharacterAvatar> dropped = AvatarsIn(DragAndDrop.objectReferences);
                if (dropped.Count == 0) return;
                DragAndDrop.AcceptDrag();
                AddAvatars(dropped);
                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            libraryToggle = new Toggle("Add to Global Library") { value = plan.addToGlobalLibrary };
            libraryToggle.tooltip = "Adds the new recipes to the Global Library, with any of their slots and overlays that are not in it yet.";
            libraryToggle.RegisterValueChangedCallback(e =>
            {
                plan.addToGlobalLibrary = e.newValue;
                SaveSettings();
            });
            settings.Add(libraryToggle);

            raceToggle = new Toggle("Add the UMA 3 race") { value = plan.addUma3Race };
            raceToggle.tooltip = "Gives each recipe for a UMA 2 race the UMA 3 race that replaces it (HumanMale gets Human Male 3.0, HumanFemale gets Human Female 3.0), " +
                                 "so the UMA 3 race wears it. A recipe that puts a slot on the UMA 2 head is left without it, as on a UMA 3 character it would add a second head. " +
                                 "Process writes the race; a tested recipe has it too.";
            raceToggle.RegisterValueChangedCallback(e =>
            {
                plan.addUma3Race = e.newValue;
                SaveSettings();
                RaceOptionChanged();
            });
            settings.Add(raceToggle);

            retiredToggle = new Toggle("Remove retired races") { value = plan.removeRetiredRaces };
            retiredToggle.tooltip = "Takes the retired name of a UMA 2 race (HumanMaleDCS, HumanFemaleDCS) off each recipe that also lists that race. " +
                                    "A recipe that lists only the retired name keeps it, and so does every recipe while a race of that name is in the Global Library.";
            retiredToggle.RegisterValueChangedCallback(e =>
            {
                plan.removeRetiredRaces = e.newValue;
                SaveSettings();
                RetiredOptionChanged();
            });
            settings.Add(retiredToggle);

            meshHidesToggle = new Toggle("Mesh hides for hidden slots") { value = plan.applyMeshHides };
            meshHidesToggle.tooltip = "A UMA 2 recipe hides parts of the body by naming UMA 2 body slots (MaleTorso, FemaleFeet...), which does nothing on a UMA 3 body. " +
                                      "With this on, Process gives each recipe the Mesh Hide Assets that were made for the slots it hides " +
                                      "(named Legacy<race>_<hidden slot>_<UMA 3 slot>, found anywhere in the project), so the same part of the UMA 3 body is hidden. " +
                                      "The recipe's own hides stay. A tested recipe has them too.";
            meshHidesToggle.RegisterValueChangedCallback(e =>
            {
                plan.applyMeshHides = e.newValue;
                SaveSettings();
                MeshHidesChanged();
            });
            settings.Add(meshHidesToggle);

            cleanupToggle = new Toggle("Cleanup unnecessary files") { value = plan.cleanupFiles };
            cleanupToggle.tooltip = "After Process, shows the files of the folder that UMA does not need in a Cleanup dialog: skinned prefabs and mesh copies " +
                                    "that old Slot Builders left next to each slot, and saved characters in Generated folders. " +
                                    "Each has a checkbox; nothing is deleted until you press Delete selected files there.";
            cleanupToggle.RegisterValueChangedCallback(e =>
            {
                plan.cleanupFiles = e.newValue;
                SaveSettings();
            });
            settings.Add(cleanupToggle);

            pairFoldout = new Foldout { text = "UMA 2 races and the races that replace them", value = pairsOpen };
            pairFoldout.tooltip = "Which race gets the recipes of which UMA 2 race, and the Mesh Hide Assets that hide the body of each under UMA 2 clothes.";
            pairFoldout.RegisterValueChangedCallback(e =>
            {
                if (e.target != pairFoldout) return;
                pairsOpen = e.newValue;
                RebuildPairList();
            });
            pairList = new VisualElement();
            pairList.AddToClassList("rb-pairs");
            pairFoldout.Add(pairList);
            settings.Add(pairFoldout);

            dropHint = Text("Drop a folder of slots and overlays here.", "rb-drop-hint");
            root.Add(dropHint);

            workArea = new VisualElement();
            workArea.AddToClassList("rb-split");
            root.Add(workArea);
            var tabs = Row(workArea, "rb-tabs");
            recipesTab = new Button(() => SelectTab(0))
            {
                text = "Recipes",
                name = "recipesTab",
                tooltip = "The list of recipes, with their slots and overlays. Double-click a row to see it on the Recipe Detail tab."
            };
            recipesTab.AddToClassList("rb-tab");
            tabs.Add(recipesTab);
            detailTab = new Button(() => SelectTab(1))
            {
                text = "Recipe Detail",
                name = "detailTab",
                tooltip = "What is selected in the list: its name, wardrobe slot, races, overlays and mesh hides."
            };
            detailTab.AddToClassList("rb-tab");
            tabs.Add(detailTab);

            var left = new VisualElement();
            left.AddToClassList("rb-left");
            listPane = left;
            workArea.Add(left);
            var toolbar = Row(left, "rb-toolbar");
            mergeButton = new Button(MergeSelected)
            {
                text = "Merge selected",
                tooltip = "Makes one recipe of the selected recipes. You can also drag a recipe onto another."
            };
            toolbar.Add(mergeButton);
            removeAllButton = new Button(RemoveAllTests)
            {
                text = "Remove all",
                name = "removeAll",
                tooltip = "Takes every tested recipe off the test avatars again. They get their own wardrobes back. The list is not changed."
            };
            toolbar.Add(removeAllButton);
            toolbar.Add(new Button(CollapseAll)
            {
                text = "Collapse all",
                name = "collapseAll",
                tooltip = "Closes every row of the list, down to the top folders. What is collapsed is remembered."
            });
            toolbar.Add(new Button(() => UMARecipeBuilderSuppressRulesWindow.Open(this))
            {
                text = "Add suppresses",
                name = "addSuppresses",
                tooltip = "Opens a dialog with rules that say which wardrobe slots the recipes of a wardrobe slot suppress (Chest suppresses Underwear and TopUnderlayer, for example), and adds them to the recipes of the list."
            });
            countLabel = Text(string.Empty, "rb-count");
            toolbar.Add(countLabel);

            // The recipes on the left, what is in none of them on the right. The bar between them can be dragged.
            var split = new TwoPaneSplitView(1, 340f, TwoPaneSplitViewOrientation.Horizontal) { name = "listSplit", viewDataKey = "UMAContentDoctor.recipesAndNotUsed" };
            split.AddToClassList("rb-list-split");
            left.Add(split);
            var recipesPane = new VisualElement { name = "recipesPane" };
            recipesPane.AddToClassList("rb-recipes-pane");
            split.Add(recipesPane);
            VisualElement unusedPane = MakeUnusedPane();
            split.Add(unusedPane);

            tree = new TreeView { fixedItemHeight = 22f, selectionType = SelectionType.Multiple, reorderable = true };
            tree.AddToClassList("rb-tree");
            tree.makeItem = MakeRow;
            tree.bindItem = (row, index) => BindRow(tree, row, index);
            tree.selectionChanged += _ => OnSelectionChanged();
            // A double-click (or Enter) on a row goes to its detail.
            tree.itemsChosen += _ => SelectTab(1);
            tree.canStartDrag += args => BuildPayload(args.selectedIds) != null;
            tree.setupDragAndDrop += SetupDrag;
            tree.dragAndDropUpdate += args => TreeDrag(args, false);
            tree.handleDrop += args => TreeDrag(args, true);
            tree.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace)
                {
                    RemoveSelected();
                    e.StopPropagation();
                }
            });
            tree.AddManipulator(new ContextualMenuManipulator(BuildContextMenu));
            recipesPane.Add(tree);
            AddDragScrollStrips();

            Label newRecipe = Text("Drop slots here to start a new recipe", "rb-new-recipe");
            newRecipe.RegisterCallback<DragUpdatedEvent>(e =>
            {
                DragPayload payload = CurrentDrag();
                if (payload == null || !payload.HasSlots) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                newRecipe.AddToClassList("hover");
                e.StopPropagation();
            });
            newRecipe.RegisterCallback<DragLeaveEvent>(e => newRecipe.RemoveFromClassList("hover"));
            newRecipe.RegisterCallback<DragExitedEvent>(e => newRecipe.RemoveFromClassList("hover"));
            newRecipe.RegisterCallback<DragPerformEvent>(e =>
            {
                newRecipe.RemoveFromClassList("hover");
                DragPayload payload = CurrentDrag();
                Action drop = ResolveDrop(payload, DragAndDropPosition.OutsideItems, null, -1);
                if (drop == null) return;
                DragAndDrop.AcceptDrag();
                activeDrag = null;
                drop();
                AfterEdit();
                e.StopPropagation();
            });
            recipesPane.Add(newRecipe);

            detail = new ScrollView();
            detail.AddToClassList("rb-right");
            detail.AddToClassList("rb-detail");
            workArea.Add(detail);
            SelectTab(tab);

            // Warnings and errors are said here; what Test all did, recipe by recipe, is behind the button.
            var statusRow = Row(root, "rb-status-row");
            statusLabel = Text(status, "rb-status");
            statusRow.Add(statusLabel);
            viewNotesButton = new Button(() => UMARecipeBuilderTestNotesWindow.Open(this))
            {
                text = "View test notes",
                name = "viewTestNotes",
                tooltip = "Lists what the last Test all did with each recipe: worn, not shown because another recipe has its wardrobe slot, or not tested."
            };
            statusRow.Add(viewNotesButton);
            RefreshNotesButton();

            var footer = Row(root, "rb-footer");
            var spacer = new VisualElement();
            spacer.AddToClassList("rb-spacer");
            footer.Add(spacer);
            resultsButton = new Button(() => ShowLastResults()) { text = "Processed recipes", name = "results" };
            footer.Add(resultsButton);
            processBelowButton = new Button(OnProcessBelow) { text = "Process all below", name = "processBelow" };
            footer.Add(processBelowButton);
            processButton = new Button(OnProcess) { text = "Process", name = "process", tooltip = "Writes every recipe in the list." };
            footer.Add(processButton);
            cancelButton = new Button(Close) { text = "Cancel", tooltip = "Closes the window without writing anything more." };
            footer.Add(cancelButton);

            // A folder dropped anywhere on the window.
            root.RegisterCallback<DragUpdatedEvent>(e =>
            {
                if (DraggedFolder() == null) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                dropHint.AddToClassList("hover");
                e.StopPropagation();
            });
            root.RegisterCallback<DragLeaveEvent>(e => dropHint.RemoveFromClassList("hover"));
            root.RegisterCallback<DragExitedEvent>(e => { dropHint.RemoveFromClassList("hover"); activeDrag = null; });
            root.RegisterCallback<DragPerformEvent>(e =>
            {
                dropHint.RemoveFromClassList("hover");
                string folder = DraggedFolder();
                if (folder == null) return;
                DragAndDrop.AcceptDrag();
                SetFolder(folder);
                e.StopPropagation();
            });

            RefreshAll(true);
        }

        // The Not used list: the slots and overlays of the folder that are in no recipe. Its rows are dragged
        // into the recipes on its left, and a slot or overlay dropped here comes out of its recipe.
        private VisualElement MakeUnusedPane()
        {
            var pane = new VisualElement { name = "unusedPane" };
            pane.AddToClassList("rb-unused-pane");
            var header = Row(pane, "rb-unused-header");
            unusedTitle = Text("Not used", "rb-unused-title");
            unusedTitle.tooltip = "Slots and overlays from the folder that are in no recipe. Drag them into a recipe on the left, or drop a slot or overlay here to take it out of its recipe.";
            header.Add(unusedTitle);
            unusedButton = new Button(NewRecipesForUnusedSlots)
            {
                text = "Recipes for all",
                name = "recipesForUnused",
                tooltip = "Makes a recipe for every slot under Not used, each with the overlays that fit its name."
            };
            header.Add(unusedButton);

            unusedEmpty = Text("Everything is in a recipe. Drop a slot or an overlay here to take it out of its recipe.", "rb-unused-empty");
            pane.Add(unusedEmpty);

            unusedTree = new TreeView { name = "unusedTree", fixedItemHeight = 22f, selectionType = SelectionType.Multiple, reorderable = true };
            unusedTree.AddToClassList("rb-tree");
            unusedTree.makeItem = MakeRow;
            unusedTree.bindItem = (row, index) => BindRow(unusedTree, row, index);
            unusedTree.canStartDrag += args => BuildPayload(args.selectedIds) != null;
            unusedTree.setupDragAndDrop += SetupDrag;
            unusedTree.dragAndDropUpdate += args => UnusedDrag(args, false);
            unusedTree.handleDrop += args => UnusedDrag(args, true);
            unusedTree.AddManipulator(new ContextualMenuManipulator(BuildUnusedContextMenu));
            pane.Add(unusedTree);

            // A drop beside the rows (on the heading, or on the note of an empty list) counts as well.
            pane.RegisterCallback<DragUpdatedEvent>(e =>
            {
                if (ResolveDrop(CurrentDrag(), DragAndDropPosition.OverItem, UnusedTarget, -1) == null) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                pane.AddToClassList("hover");
                e.StopPropagation();
            });
            pane.RegisterCallback<DragLeaveEvent>(e => pane.RemoveFromClassList("hover"));
            pane.RegisterCallback<DragExitedEvent>(e => pane.RemoveFromClassList("hover"));
            pane.RegisterCallback<DragPerformEvent>(e =>
            {
                pane.RemoveFromClassList("hover");
                Action drop = ResolveDrop(CurrentDrag(), DragAndDropPosition.OverItem, UnusedTarget, -1);
                if (drop == null) return;
                DragAndDrop.AcceptDrag();
                activeDrag = null;
                drop();
                AfterEdit();
                e.StopPropagation();
            });
            return pane;
        }

        // What a drop anywhere on the Not used list lands on.
        private static readonly Node UnusedTarget = new Node { kind = NodeKind.UnusedGroup };

        // A drag over the rows of the Not used list: a slot or overlay of a recipe comes out of it. The list's
        // own rows cannot be put in another order.
        private DragVisualMode UnusedDrag(HandleDragAndDropArgs args, bool drop)
        {
            DragPayload payload = args.dragAndDropData != null ? args.dragAndDropData.GetGenericData(DragKey) as DragPayload : null;
            if (payload == null && args.dragAndDropData != null && (ReferenceEquals(args.dragAndDropData.source, tree) || ReferenceEquals(args.dragAndDropData.source, unusedTree))) payload = activeDrag;
            if (payload == null)
            {
                // Not from this window: a folder from the Project window.
                string folder = DraggedFolder();
                if (folder == null) return DragVisualMode.Rejected;
                if (drop) SetFolder(folder);
                return DragVisualMode.Copy;
            }
            Action action = ResolveDrop(payload, DragAndDropPosition.OverItem, UnusedTarget, -1);
            if (!drop) return action != null ? DragVisualMode.Move : DragVisualMode.Rejected;
            activeDrag = null;
            if (action != null) action();
            AfterEdit();
            return action != null ? DragVisualMode.Move : DragVisualMode.Rejected;
        }

        /// <summary>The slots selected in the Not used list.</summary>
        internal List<SlotDataAsset> SelectedUnusedSlots()
        {
            var slots = new List<SlotDataAsset>();
            if (unusedTree == null) return slots;
            foreach (int index in unusedTree.selectedIndices)
            {
                Node node = unusedTree.GetItemDataForIndex<Node>(index);
                if (node != null && node.kind == NodeKind.UnusedSlot && node.slotAsset != null && !slots.Contains(node.slotAsset)) slots.Add(node.slotAsset);
            }
            return slots;
        }

        /// <summary>
        /// Makes a recipe for each of these slots that is in none, or one recipe for all of them. The new
        /// recipes are selected and the list of recipes scrolls to the first.
        /// </summary>
        internal void NewRecipesFor(IList<SlotDataAsset> slots, bool together)
        {
            var made = new List<int>();
            RecipeBuilderRecipe into = null;
            foreach (SlotDataAsset slot in slots)
            {
                if (!plan.UnusedSlots().Contains(slot)) continue;
                RecipeBuilderSlot added = plan.AddSlot(slot, together ? into : null);
                if (added == null) continue;
                into = plan.RecipeOf(added);
                if (!made.Contains(into.id)) made.Add(into.id);
            }
            if (made.Count == 0) return;
            Select(made.ToArray());
            AfterEdit();
            ShowInList(made[0]);
        }

        // Scrolls the list of recipes to a row.
        private void ShowInList(int id)
        {
            if (tree == null || tree.viewController == null) return;
            try
            {
                if (tree.viewController.Exists(id)) tree.ScrollToItemById(id);
            }
            catch (Exception)
            {
                // A list that is not laid out yet: the row is selected all the same.
            }
        }

        private void BuildUnusedContextMenu(ContextualMenuPopulateEvent e)
        {
            List<SlotDataAsset> slots = SelectedUnusedSlots();
            AppendInspect(e.menu, SelectedAssets(true));
            e.menu.AppendSeparator();
            e.menu.AppendAction(slots.Count > 1 ? "New recipe for each selected slot" : "New recipe", _ => NewRecipesFor(slots, false),
                slots.Count > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            e.menu.AppendAction("One new recipe with the selected slots", _ => NewRecipesFor(slots, true),
                slots.Count > 1 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            e.menu.AppendSeparator();
            e.menu.AppendAction("Recipes for all unused slots", _ => NewRecipesForUnusedSlots(),
                plan.UnusedSlots().Count > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        /// <summary>Shows one of the two tabs of the work area: 0 for Recipes (the list), 1 for Recipe Detail.</summary>
        internal void SelectTab(int which)
        {
            tab = which == 1 ? 1 : 0;
            if (listPane == null || detail == null) return;
            listPane.style.display = tab == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            detail.style.display = tab == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            recipesTab.EnableInClassList("rb-tab--on", tab == 0);
            detailTab.EnableInClassList("rb-tab--on", tab == 1);
        }

        /// <summary>The tab that is shown: 0 for Recipes, 1 for Recipe Detail.</summary>
        internal int ShownTab => tab;

        private static VisualElement Row(VisualElement parent, string className)
        {
            var row = new VisualElement();
            row.AddToClassList(className);
            parent.Add(row);
            return row;
        }

        private static Label Text(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        private static string DraggedFolder()
        {
            foreach (string path in DragAndDrop.paths)
            {
                if (!string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path)) return path;
            }
            return null;
        }

        // --- folder ------------------------------------------------------------------------------------

        /// <summary>
        /// Reads a project folder. The wardrobe recipes it has become the list; with none, one recipe is planned
        /// per slot. Replaces the current list.
        /// </summary>
        internal void SetFolder(string folder)
        {
            if (previews.Count > 0 && HasAvatars) RestoreAvatar();
            DestroyPreviews();
            UMARecipeBuilderCoverage.Clear();
            // A rescan of the same folder keeps the folder the recipes are saved to.
            string sameFolder = (folder ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            string keepOutput = sameFolder == plan.folder && IsProjectFolder(plan.outputFolder) ? plan.outputFolder : null;
            plan.Scan(folder);
            hideSets.Clear(); // hides may have been made or deleted since
            if (keepOutput != null) plan.outputFolder = keepOutput;
            processed = false;
            selectedIds.Clear();
            setPaths.Clear();
            int withoutOverlay = 0;
            foreach (RecipeBuilderRecipe recipe in plan.recipes)
            {
                if (recipe.slots.Exists(s => s.overlays.Count == 0)) withoutOverlay++;
            }
            if (plan.recipesRead > 0)
            {
                int unused = plan.UnusedSlots().Count;
                int incomplete = plan.recipes.FindAll(r => r.notFound.Count > 0).Count;
                status = (plan.recipesRead == 1 ? "1 wardrobe recipe was" : plan.recipesRead + " wardrobe recipes were") + " found in " + plan.folder +
                         " and shown as saved; " + (plan.plannedForNewFolders == 0 ? "no new ones were planned."
                             : (plan.plannedForNewFolders == 1 ? "1 new one was" : plan.plannedForNewFolders + " new ones were") + " planned, for the folders that had none yet.") +
                         (unused > 0 ? " " + (unused == 1 ? "1 slot is" : unused + " slots are") + " in none of them: see Not used." : string.Empty) +
                         (incomplete > 0 ? " " + (incomplete == 1 ? "1 recipe names" : incomplete + " recipes name") + " slots or overlays that were not found: see its warning." : string.Empty) +
                         PendingRacesNote() + PendingRetiredNote() + PendingMeshHidesNote() + WarningsNote();
            }
            else
            {
                status = plan.allSlots.Count == 0
                    ? "No slots found in " + plan.folder + "."
                    : plan.allSlots.Count + " slots and " + plan.allOverlays.Count + " overlays found. " +
                      (withoutOverlay > 0 ? withoutOverlay + " slots have no matching overlay: choose one from the slot's dropdown, or merge the slot into another recipe." : "Every slot has an overlay.");
            }
            SaveSettings();
            SavePlanState();
            RefreshAll(true);
        }

        private void RefreshAll(bool expandAll)
        {
            if (tree == null) return;
            FollowMovedFolder();
            overlayChoices = BuildOverlayChoices();
            folderField.SetValueWithoutNotify(string.IsNullOrEmpty(plan.folder) ? null : AssetDatabase.LoadAssetAtPath<DefaultAsset>(plan.folder));
            outputField.SetValueWithoutNotify(plan.outputFolder);
            materialField.SetValueWithoutNotify(plan.material);
            meshHidesToggle.SetValueWithoutNotify(plan.applyMeshHides);
            raceToggle.SetValueWithoutNotify(plan.addUma3Race);
            retiredToggle.SetValueWithoutNotify(plan.removeRetiredRaces);
            libraryToggle.SetValueWithoutNotify(plan.addToGlobalLibrary);
            cleanupToggle.SetValueWithoutNotify(plan.cleanupFiles);
            RebuildPairList();
            RebuildAvatarList();
            bool hasContent = plan.allSlots.Count > 0 || plan.recipes.Count > 0;
            dropHint.EnableInClassList("rb-hidden", hasContent);
            workArea.EnableInClassList("rb-hidden", !hasContent);
            RebuildTree(expandAll);
            RefreshDetail();
            SetStatus(status);
        }

        /// <summary>Call after any change to the plan.</summary>
        private void AfterEdit()
        {
            PrunePreviews();
            RebuildTree(false);
            RefreshDetail();
            SavePlanState();
        }

        /// <summary>One row of the test notes: what the last Test all did with a recipe (or with an avatar it could not build).</summary>
        [Serializable]
        internal sealed class TestNote
        {
            public const int Info = 0, Warning = 1, Error = 2;
            public string name;
            public string wardrobeSlot;
            public string result;
            public string detail;
            public int level;

            public TestNote(string name, string wardrobeSlot, string result, string detail, int level)
            {
                this.name = name;
                this.wardrobeSlot = wardrobeSlot;
                this.result = result;
                this.detail = detail;
                this.level = level;
            }
        }

        [SerializeField] private List<TestNote> testNotes = new List<TestNote>();
        [SerializeField] private string testNotesSummary = string.Empty;
        private Button viewNotesButton;

        /// <summary>What the last Test all did, a row per recipe, problems first. Empty before the first one and after Remove all.</summary>
        internal IList<TestNote> TestNotes => testNotes;
        /// <summary>The line above the rows: how many recipes are on which avatars.</summary>
        internal string TestNotesSummary => testNotesSummary;
        /// <summary>The note at the bottom of the window.</summary>
        internal string Status => status;

        private void SetTestNotes(List<TestNote> notes, string summary)
        {
            testNotes = notes ?? new List<TestNote>();
            // Problems first; the order of the list within each.
            var sorted = new List<TestNote>();
            for (int level = TestNote.Error; level >= TestNote.Info; level--)
            {
                sorted.AddRange(testNotes.FindAll(n => n.level == level && n.result != "Worn"));
            }
            sorted.AddRange(testNotes.FindAll(n => n.result == "Worn"));
            testNotes = sorted;
            testNotesSummary = summary ?? string.Empty;
            RefreshNotesButton();
            UMARecipeBuilderTestNotesWindow.Refresh(this);
        }

        private void RefreshNotesButton()
        {
            if (viewNotesButton != null) viewNotesButton.style.display = testNotes.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static string RecipeCount(int count)
        {
            return count == 1 ? "1 recipe" : count + " recipes";
        }

        private void SetStatus(string text)
        {
            status = text ?? string.Empty;
            if (statusLabel != null) statusLabel.text = status;
        }

        // --- UMA Material ------------------------------------------------------------------------------

        /// <summary>Call after the plan's UMA Material, or a recipe's own, changed. Recipes on the test avatar are shown with it.</summary>
        internal void MaterialChanged()
        {
            if (previews.Count > 0 && HasAvatars) WearPreviews();
            int count = PendingMaterialChanges().Count;
            SetStatus(count == 0
                ? "No overlay needs another UMA Material."
                : (count == 1 ? "1 overlay gets" : count + " overlays get") + " another UMA Material when you press Process. Nothing is changed before that.");
            RefreshTestState();
        }

        // --- mesh hides --------------------------------------------------------------------------------

        /// <summary>Call after "Mesh hides for hidden slots" changed: tested recipes are built again, with or without them.</summary>
        internal void MeshHidesChanged()
        {
            RetestAll();
            string note = PendingMeshHidesNote().Trim();
            SetStatus(!plan.applyMeshHides ? "Process leaves the mesh hides of the recipes as they are."
                : note.Length > 0 ? note
                : "No recipe needs a mesh hide for a slot it hides.");
            RefreshTestState();
        }

        /// <summary>Call after "Add the UMA 3 race" changed: tested recipes are built again, with or without it.</summary>
        internal void RaceOptionChanged()
        {
            RetestAll();
            string note = PendingRacesNote().Trim();
            SetStatus(!plan.addUma3Race ? "Process leaves the races of the recipes as they are in the list."
                : note.Length > 0 ? note
                : "No recipe needs a UMA 3 race.");
            RefreshTestState();
        }

        /// <summary>Call after "Remove retired races" changed.</summary>
        internal void RetiredOptionChanged()
        {
            string note = PendingRetiredNote().Trim();
            SetStatus(!plan.removeRetiredRaces ? "Process leaves retired races on the recipes."
                : note.Length > 0 ? note
                : "No recipe lists a retired race next to its UMA 2 race.");
            RefreshTestState();
        }

        // " N recipes lose a retired race..." for the status line, or nothing.
        private string PendingRetiredNote()
        {
            int recipes = plan.recipes.FindAll(r => plan.RacesToRemove(r).Count > 0).Count;
            if (recipes == 0) return string.Empty;
            return " " + (recipes == 1 ? "1 recipe loses" : recipes + " recipes lose") + " a retired race (such as HumanMaleDCS) when you press Process.";
        }

        // " N recipes have a warning..." for the status line, or nothing.
        private string WarningsNote()
        {
            int recipes = plan.recipes.FindAll(r => plan.Warnings(r).Count > 0).Count;
            if (recipes == 0) return string.Empty;
            return " " + (recipes == 1 ? "1 recipe has" : recipes + " recipes have") + " a warning about the race that replaces " + (recipes == 1 ? "its" : "their") +
                   " UMA 2 race: see the yellow !.";
        }

        // --- UMA 2 races and the races that replace them -----------------------------------------------

        /// <summary>The pairs read from the Legacy Rigs of the races in the Global Library: UMA 2 race, the race that replaces it.</summary>
        internal List<KeyValuePair<string, string>> RigPairs()
        {
            var pairs = new List<KeyValuePair<string, string>>();
            foreach (string legacy in plan.Races.LegacyRaces())
            {
                string replacement = plan.Races.ReplacementFor(legacy);
                if (!string.IsNullOrEmpty(replacement)) pairs.Add(new KeyValuePair<string, string>(legacy, replacement));
            }
            return pairs;
        }

        // The rows under "UMA 2 races and the races that replace them". Drawn only while it is open: looking up
        // the mesh hides of a pair loads the base recipes of both races.
        private void RebuildPairList()
        {
            if (pairList == null) return;
            pairList.Clear();
            if (!pairsOpen) return;

            List<KeyValuePair<string, string>> rigPairs = RigPairs();
            foreach (KeyValuePair<string, string> rigPair in rigPairs)
            {
                VisualElement row = Row(pairList, "rb-pair-row");
                Label name = Text(rigPair.Key + "  →  " + rigPair.Value, "rb-pair-name");
                name.tooltip = rigPair.Value + " has a Legacy Rig baked from " + rigPair.Key + ", so it converts that race's slots when a character is built. " +
                               "This pair is read from the race and cannot be changed here.";
                row.Add(name);
                AddHideControls(row, rigPair.Key, rigPair.Value);
            }
            if (rigPairs.Count == 0)
            {
                pairList.Add(Text("No race in the Global Library has a Legacy Rig baked from a UMA 2 race.", "rb-detail-note"));
            }

            List<string> raceNames = plan.Races.AllRaceNames();
            foreach (RecipeBuilderRacePair own in new List<RecipeBuilderRacePair>(plan.racePairs))
            {
                RecipeBuilderRacePair pair = own;
                VisualElement row = Row(pairList, "rb-pair-row");
                row.Add(RaceDropdown(pair.legacyRace, raceNames, "The UMA 2 race the recipes were made for.", value => { pair.legacyRace = value; PairsChanged(); }));
                row.Add(Text("→", "rb-pair-arrow"));
                row.Add(RaceDropdown(pair.newRace, raceNames, "The race that gets those recipes too.", value => { pair.newRace = value; PairsChanged(); }));
                if (pair.IsComplete) AddHideControls(row, pair.legacyRace, pair.newRace);
                else row.Add(Text("choose both races", "rb-pair-info"));
                AddSmallButton(row, "×", "Removes this pair. Recipes keep the races they have.", true, () => { plan.racePairs.Remove(pair); PairsChanged(); });
            }

            VisualElement actions = Row(pairList, "rb-pair-row");
            var addPair = new Button(() => { plan.racePairs.Add(new RecipeBuilderRacePair()); PairsChanged(); })
            {
                text = "Add pair",
                name = "addPair",
                tooltip = "Pairs a UMA 2 race with another race that should get its recipes, for a race that has no Legacy Rig. " +
                          "The UMA 2 slots of the recipes are only converted to that race's rig once it has a Legacy Rig baked from the UMA 2 race."
            };
            addPair.AddToClassList("rb-small-button");
            actions.Add(addPair);
        }

        private static DropdownField RaceDropdown(string current, List<string> names, string tooltip, Action<string> changed)
        {
            var choices = new List<string>(names);
            if (!string.IsNullOrEmpty(current) && !choices.Contains(current)) choices.Add(current);
            var field = new DropdownField { choices = choices, tooltip = tooltip };
            field.SetValueWithoutNotify(string.IsNullOrEmpty(current) ? ChooseRaceText : current);
            field.AddToClassList("rb-pair-race");
            field.RegisterValueChangedCallback(e =>
            {
                if (!string.IsNullOrEmpty(e.newValue) && e.newValue != ChooseRaceText) changed(e.newValue);
            });
            return field;
        }

        // How many mesh hides a pair has, and the button that makes them or works them out again.
        private void AddHideControls(VisualElement row, string legacy, string replacement)
        {
            RecipeBuilderHideSet set = HideSet(legacy, replacement);
            string sharedWith = HidesSharedWith(legacy, replacement);
            string shared = sharedWith == null ? null
                : replacement + " is built from the same body slots as " + sharedWith + ", so the two races share these hides. Work them out again on the pair " +
                  legacy + " → " + sharedWith + ".";
            Label info = Text(set.problem ?? (!set.Exists ? "no mesh hides yet" : (set.paths.Count == 1 ? "1 mesh hide" : set.paths.Count + " mesh hides") +
                                                                                 (sharedWith != null ? ", shared with " + sharedWith : string.Empty)), "rb-pair-info");
            info.tooltip = !set.Exists ? "The Mesh Hide Assets that hide the body of " + replacement + " where a recipe hides a body slot of " + legacy + "."
                : shared != null ? shared
                : set.root != null ? "In " + set.root + "/" + UMALegacyContentConverter.HideFolderName + "."
                : "They are in more than one folder, or not in a " + UMALegacyContentConverter.HideFolderName + "/" + legacy + " folder.";
            row.Add(info);

            bool hasFolder = IsProjectFolder(plan.folder) && AssetDatabase.IsValidFolder(plan.folder);
            bool can = set.problem == null && shared == null && (set.Exists ? set.root != null : hasFolder);
            var make = new Button(() => MakeHides(legacy, replacement, true)) { text = set.Exists ? "Update mesh hides" : "Create mesh hides", name = "makeHides" };
            make.AddToClassList("rb-small-button");
            make.SetEnabled(can);
            make.tooltip = set.problem != null ? set.problem
                : shared != null ? shared
                : set.Exists && set.root == null ? "These hides are not all in one " + UMALegacyContentConverter.HideFolderName + "/" + legacy + " folder, so they cannot be worked out again here."
                : set.Exists ? "Works the hides out again from the two bodies, where they are. A hide whose Locked box is ticked is left as it is."
                : !hasFolder ? "Choose a folder first: the hides are saved in a " + UMALegacyContentConverter.HideFolderName + " folder inside it."
                : "Works out which part of " + replacement + "'s body each body slot of " + legacy + " covers and saves a Mesh Hide Asset for each, in " +
                  plan.folder + "/" + UMALegacyContentConverter.HideFolderName + ". Process then adds them to the recipes that hide those slots.";
            row.Add(make);
        }

        /// <summary>The project's mesh hides for a pair of races. Looked up once, until a scan or until hides are made.</summary>
        internal RecipeBuilderHideSet HideSet(string legacy, string replacement)
        {
            string key = legacy + "\t" + replacement;
            if (!hideSets.TryGetValue(key, out RecipeBuilderHideSet set))
            {
                set = UMARecipeBuilderLegacyHides.Find(plan.Races.Find(legacy), plan.Races.Find(replacement));
                hideSets[key] = set;
            }
            return set;
        }

        /// <summary>
        /// The race a pair's mesh hides were made for, when that is another race: a hide is named after the UMA 2
        /// race and the body slot it hides, so two races built from the same body slots share one set. The set
        /// belongs to the first pair that has it (the pair read from a Legacy Rig, then the pairs set by hand in
        /// order) and is only worked out again there. Null when the hides are this pair's own, or there are none.
        /// </summary>
        internal string HidesSharedWith(string legacy, string replacement)
        {
            RecipeBuilderHideSet set = HideSet(legacy, replacement);
            if (!set.Exists) return null;
            foreach (string other in plan.ReplacementsFor(legacy))
            {
                if (other == replacement) return null;
                if (HideSet(legacy, other).paths.Exists(set.paths.Contains)) return other;
            }
            return null;
        }

        /// <summary>Call after the plan's own race pairs changed: the list, the tested recipes and the rows follow.</summary>
        internal void PairsChanged()
        {
            SaveSettings();
            RebuildPairList();
            RetestAll();
            string note = (PendingRacesNote() + PendingMeshHidesNote() + WarningsNote()).Trim();
            SetStatus(note.Length > 0 ? note : "No recipe is changed by these pairs.");
            RefreshTestState();
        }

        /// <summary>
        /// Makes the Mesh Hide Assets for a pair of races, or works them out again where they are. New ones are
        /// saved in a MeshHides folder inside the scanned folder. Nothing is added to a recipe before Process.
        /// </summary>
        /// <param name="interactive">Ask first.</param>
        /// <returns>What was created and updated, or null when nothing was done.</returns>
        internal UMALegacyContentConversionResult MakeHides(string legacy, string replacement, bool interactive)
        {
            RaceData legacyRace = plan.Races.Find(legacy);
            RaceData newRace = plan.Races.Find(replacement);
            hideSets.Remove(legacy + "\t" + replacement);
            RecipeBuilderHideSet set = HideSet(legacy, replacement);
            if (set.problem != null)
            {
                SetStatus("No mesh hides were made: " + set.problem);
                return null;
            }
            string sharedWith = HidesSharedWith(legacy, replacement);
            if (sharedWith != null)
            {
                SetStatus("No mesh hides were made: " + replacement + " is built from the same body slots as " + sharedWith + " and shares its mesh hides for " + legacy +
                          ". Work them out again on the pair " + legacy + " → " + sharedWith + ".");
                return null;
            }
            if (set.Exists && set.root == null)
            {
                SetStatus("The mesh hides for " + legacy + " on " + replacement + " are not all in one " + UMALegacyContentConverter.HideFolderName + "/" + legacy +
                          " folder, so they cannot be worked out again here.");
                return null;
            }
            string root = set.Exists ? set.root : plan.folder;
            if (!IsProjectFolder(root) || !AssetDatabase.IsValidFolder(root))
            {
                SetStatus("Choose a folder first: the mesh hides are saved in a " + UMALegacyContentConverter.HideFolderName + " folder inside it.");
                return null;
            }
            string folder = UMARecipeBuilderLegacyHides.FolderOf(root, legacyRace);
            if (interactive && !EditorUtility.DisplayDialog("Content Doctor",
                    set.Exists
                        ? "Work out the " + set.paths.Count + " Mesh Hide Assets for " + legacy + " on " + replacement + " again?\n\n" + folder +
                          "\n\nA hide whose Locked box is ticked is left as it is. Changes made by hand to the others are lost."
                        : "Make Mesh Hide Assets for the body slots of " + legacy + " on the body of " + replacement + "?\n\nThey are saved in " + folder +
                          ".\n\nNo recipe is changed: Process adds them to the recipes that hide those slots.",
                    set.Exists ? "Update" : "Create", "Cancel"))
            {
                return null;
            }

            UMALegacyContentConversionResult result;
            try
            {
                result = UMARecipeBuilderLegacyHides.Create(legacyRace, newRace, root);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                SetStatus("Failed: " + ex.GetType().Name + ": " + ex.Message);
                return null;
            }
            var log = new System.Text.StringBuilder("[UMA] Content Doctor: mesh hides for " + legacy + " on " + replacement + ": " +
                                                    result.CreatedHides.Count + " created, " + result.UpdatedHides.Count + " updated");
            foreach (string warning in result.Warnings) log.Append("\n  ! ").Append(warning);
            foreach (string line in result.Lines) log.Append("\n").Append(line);
            if (result.Warnings.Count > 0) Debug.LogWarning(log.ToString());
            else Debug.Log(log.ToString());

            hideSets.Clear();
            plan.RefreshMeshHides();
            RebuildPairList();
            RetestAll();
            SetStatus("Mesh hides for " + legacy + " on " + replacement + ": " + result.CreatedHides.Count + " created, " + result.UpdatedHides.Count + " updated" +
                      (result.Warnings.Count > 0 ? ", " + (result.Warnings.Count == 1 ? "1 warning" : result.Warnings.Count + " warnings") + " (see the Console)" : string.Empty) +
                      "." + PendingMeshHidesNote());
            RefreshTestState();
            return result;
        }

        // Tested recipes are built again after an option changed. One that no avatar can wear any more comes off.
        private void RetestAll()
        {
            if (!HasAvatars) return;
            foreach (RecipeBuilderRecipe recipe in plan.recipes.FindAll(IsTested))
            {
                if (!Test(recipe, false)) RemoveTest(recipe);
            }
        }

        // " N recipes get the UMA 3 race..." for the status line, or nothing.
        private string PendingRacesNote()
        {
            int missing = plan.recipes.FindAll(r => plan.LegacyRaceToAdd(r) != null).Count;
            int recipes = plan.recipes.FindAll(r => plan.RacesToAdd(r).Exists(n => n != plan.LegacyRaceToAdd(r))).Count;
            string note = string.Empty;
            if (missing > 0)
            {
                note += " " + (missing == 1 ? "1 recipe that only its own race can wear gets" : missing + " recipes that only their own races can wear get") +
                        " the UMA 2 race " + (missing == 1 ? "its" : "their") + " slots were built for when you press Process.";
            }
            if (recipes > 0)
            {
                note += " " + (recipes == 1 ? "1 recipe gets" : recipes + " recipes get") + " the UMA 3 race that replaces " + (recipes == 1 ? "its" : "their") +
                        " UMA 2 race when you press Process.";
            }
            return note;
        }

        // Why Process adds a UMA 2 race to a recipe that only races missing from the library, or with a body of their own, can wear.
        private static string MissingRaceNote(RecipeBuilderRecipe recipe, string builtFor, List<string> ownBody, List<string> newRaces)
        {
            List<string> missing = recipe.races.FindAll(r => !string.IsNullOrEmpty(r) && !ownBody.Contains(r));
            string note;
            if (ownBody.Count == 0)
            {
                note = "None of its races (" + string.Join(", ", missing) + ") is in the Global Library, so no avatar can wear it.";
            }
            else
            {
                note = (missing.Count > 0 ? string.Join(", ", missing) + (missing.Count == 1 ? " is" : " are") + " not in the Global Library and " : string.Empty) +
                       string.Join(", ", ownBody) + (ownBody.Count == 1 ? " has a body" : " have bodies") + " of " + (ownBody.Count == 1 ? "its" : "their") +
                       " own, so only " + string.Join(", ", ownBody) + " avatars can wear it.";
            }
            note += " Its slots were built on the " + builtFor + " rig, so Process adds " + builtFor;
            List<string> others = newRaces.FindAll(r => r != builtFor);
            if (others.Count > 0) note += ", and " + string.Join(", ", others) + ", the UMA 3 race that replaces it";
            return note + ". Its races stay.";
        }

        // Why Process adds body slots of those races to a recipe's Hides.
        private static string HideNamesNote(List<KeyValuePair<string, string>> pairs)
        {
            return "It hides body slots its races do not have. Process also hides " + UMARecipeBuilderPlan.DescribeHides(pairs) +
                   (pairs.Count == 1 ? ": the body slot whose name ends" : ": the body slots whose names end") + " the same. Its own hides stay.";
        }

        // Why Process adds the UMA 3 underlayers to a recipe's suppressed wardrobe slots.
        private static string SuppressionNote(List<string> added)
        {
            return "It suppresses " + UMARecipeBuilderPlan.UnderwearSlot + ", a UMA 2 wardrobe slot. Process also suppresses " + string.Join(" and ", added) +
                   ", the wardrobe slots UMA 3 races wear underwear in, so the underwear comes off there too. A test shows it.";
        }

        // What a saved recipe hides, and what Process does about it. Empty for a recipe that hides no slot.
        private string MeshHideNote(RecipeBuilderRecipe recipe)
        {
            UMAWardrobeRecipe asset = recipe.asset;
            if (asset == null || asset.Hides == null || asset.Hides.Count == 0) return string.Empty;
            string note = "Hides " + string.Join(", ", asset.Hides) + ".";
            if (!plan.applyMeshHides) return note;

            var without = new List<string>();
            List<MeshHideAsset> toAdd = plan.MeshHidesToAdd(recipe, null, without);
            int has = asset.MeshHideAssets != null ? asset.MeshHideAssets.FindAll(h => h != null).Count : 0;
            if (toAdd.Count > 0)
            {
                note += " Process adds " + (toAdd.Count == 1 ? "1 Mesh Hide Asset" : toAdd.Count + " Mesh Hide Assets") + " that " + (toAdd.Count == 1 ? "hides" : "hide") +
                        " the same on a UMA 3 body: " + string.Join(", ", toAdd.ConvertAll(h => h.name)) + ".";
            }
            else if (has > 0 && without.Count < asset.Hides.Count)
            {
                note += " It has the Mesh Hide Assets for a UMA 3 body already.";
            }
            if (without.Count > 0) note += " No Mesh Hide Asset was found for " + string.Join(", ", without) + ".";
            return note;
        }

        // " N recipes get mesh hides..." for the status line, or nothing.
        private string PendingMeshHidesNote()
        {
            int recipes = 0, hides = 0;
            foreach (RecipeBuilderRecipe recipe in plan.recipes)
            {
                int count = plan.MeshHidesToAdd(recipe).Count;
                if (count == 0) continue;
                recipes++;
                hides += count;
            }
            if (recipes == 0) return string.Empty;
            return " " + (recipes == 1 ? "1 recipe gets" : recipes + " recipes get") + " mesh hides for the body slots " + (recipes == 1 ? "it hides" : "they hide") +
                   " (" + hides + " in all) when you press Process.";
        }

        // What Process would change. Tested recipes carry their new material in memory already, so that is
        // put back for the count.
        private List<KeyValuePair<OverlayDataAsset, UMAMaterial>> PendingMaterialChanges()
        {
            bool testing = testOverlays.Count > 0;
            RestoreTestMaterials();
            List<KeyValuePair<OverlayDataAsset, UMAMaterial>> changes = plan.MaterialChanges();
            if (testing) ApplyTestMaterials();
            return changes;
        }

        // The UMA Material an overlay is saved with: during a test it can carry another in memory.
        private UMAMaterial SavedMaterial(OverlayDataAsset overlay)
        {
            if (overlay == null) return null;
            int index = testOverlays.IndexOf(overlay);
            return index >= 0 ? testOverlayMaterials[index] : overlay.material;
        }

        // Puts the new UMA Material of every recipe on the test avatar on its overlays, in memory only: a
        // character is built from the overlay assets, so this is the only way to show it before Process.
        // Nothing is marked as changed, and RestoreTestMaterials puts back what they had.
        internal void ApplyTestMaterials()
        {
            RestoreTestMaterials();
            foreach (int id in previewIds)
            {
                RecipeBuilderRecipe recipe = plan.FindRecipe(id);
                UMAMaterial target = plan.MaterialFor(recipe);
                if (target == null) continue;
                foreach (RecipeBuilderSlot slot in recipe.slots)
                {
                    foreach (OverlayDataAsset overlay in slot.overlays)
                    {
                        if (overlay == null || overlay.material == target || testOverlays.Contains(overlay)) continue;
                        testOverlays.Add(overlay);
                        testOverlayMaterials.Add(overlay.material);
                        testOverlayMaterialNames.Add(overlay.materialName);
                        overlay.material = target;
                        overlay.materialName = target.name;
                    }
                }
            }
        }

        internal void RestoreTestMaterials()
        {
            for (int i = 0; i < testOverlays.Count; i++)
            {
                if (testOverlays[i] == null) continue;
                testOverlays[i].material = i < testOverlayMaterials.Count ? testOverlayMaterials[i] : null;
                testOverlays[i].materialName = i < testOverlayMaterialNames.Count ? testOverlayMaterialNames[i] : string.Empty;
            }
            testOverlays.Clear();
            testOverlayMaterials.Clear();
            testOverlayMaterialNames.Clear();
        }

        // Builds every test avatar with the tested recipes it wears, each with its new UMA Material.
        private void WearPreviews()
        {
            ApplyTestMaterials();
            buildFailures.Clear();
            foreach (DynamicCharacterAvatar dca in Avatars()) WearOn(dca);
        }

        // Builds one test avatar with the tested recipes it wears.
        private void WearOn(DynamicCharacterAvatar dca)
        {
            DynamicCharacterAvatar current = dca;
            List<UMAWardrobeRecipe> worn = WornBy(dca);
            if (Application.isPlaying)
            {
                // A wardrobe slot no tested recipe uses any more gets back what the avatar wore there.
                for (int i = playAvatars.Count - 1; i >= 0; i--)
                {
                    string slot = playSlots[i];
                    if (playAvatars[i] == dca && !worn.Exists(w => w.wardrobeSlot == slot)) PutBack(i);
                }
                foreach (UMAWardrobeRecipe preview in worn)
                {
                    bool recorded = false;
                    for (int i = 0; i < playAvatars.Count && !recorded; i++) recorded = playAvatars[i] == dca && playSlots[i] == preview.wardrobeSlot;
                    if (!recorded)
                    {
                        dca.WardrobeRecipes.TryGetValue(preview.wardrobeSlot, out UMATextRecipe original);
                        playAvatars.Add(dca);
                        playSlots.Add(preview.wardrobeSlot);
                        playOriginals.Add(original);
                    }
                    dca.SetSlot(preview);
                }
                BuildSafely(current, () => current.BuildCharacter(true));
            }
            else if (dca.umaGenerator != null)
            {
                BuildSafely(current, () => current.BuildNow(new List<UMATextRecipe>(worn)));
            }
        }

        /// <summary>
        /// Builds one test avatar again with the tested recipes it wears, and with its UMA 2 slots converted
        /// afresh: a character keeps the conversion it was built with, so this is what shows a change to its
        /// race's Legacy Rig Profile. False when it could not be built.
        /// </summary>
        internal bool RebuildAvatar(DynamicCharacterAvatar dca)
        {
            if (dca == null || !Avatars().Contains(dca)) return false;
            if (!Application.isPlaying && dca.umaGenerator == null)
            {
                SetStatus("'" + dca.name + "' cannot be built: the scene has no UMA generator.");
                return false;
            }
            UMASlotRigConversionProfile profile = UMARigProfileAvatars.ProfileOf(dca, out _);
            UMALegacySlotConverter.ClearCache();
            ApplyTestMaterials();
            buildFailures.Clear();
            WearOn(dca);
            SetStatus("'" + dca.name + "' was built again" + (profile != null ? ", its UMA 2 clothes converted with '" + profile.name + "' as it is now" : string.Empty) + "." +
                      BuildFailureNote());
            RefreshTestState();
            return buildFailures.Count == 0;
        }

        /// <summary>
        /// Opens the Legacy Rig Profile of a test avatar's race in the Rig Profile Editor, with the avatar as
        /// its character: the editor's preview wears the UMA 2 clothes that are being tested on it. Null when
        /// the race has no profile.
        /// </summary>
        internal UMARigProfileEditorWindow OpenRigProfile(DynamicCharacterAvatar dca)
        {
            UMASlotRigConversionProfile profile = UMARigProfileAvatars.ProfileOf(dca, out RaceData race);
            if (profile == null)
            {
                SetStatus("The race of '" + (dca != null ? dca.name : "the avatar") + "' has no Legacy Rig Profile.");
                return null;
            }
            UMARigProfileEditorWindow window = UMARigProfileEditorWindow.Open(race, profile);
            window.SetCharacter(dca);
            SetStatus("'" + profile.name + "' is open in the Rig Profile Editor with " + dca.name + " as its character. " +
                      "Its preview wears the UMA 2 clothes tested here. After changing the profile, press ↻ on the avatar to build it again with the change.");
            return window;
        }

        // The avatars whose build threw since the last WearPreviews or restore: "name: message".
        private readonly List<string> buildFailures = new List<string>();

        // One avatar that cannot be built (an exception from one of its own components, say) must not keep
        // the others from being built, or leave the list of tested recipes half changed.
        private void BuildSafely(DynamicCharacterAvatar dca, Action build)
        {
            try
            {
                build();
            }
            catch (Exception e)
            {
                Debug.LogException(e, dca);
                buildFailures.Add(dca.name + " (" + e.GetType().Name + ": " + e.Message + ")");
            }
        }

        // " Could not build ..." for the status line, or nothing.
        private string BuildFailureNote()
        {
            if (buildFailures.Count == 0) return string.Empty;
            return " Could not build " + string.Join("; ", buildFailures) + ": see the Console.";
        }

        /// <summary>Makes a recipe for every slot from the folder that is in none, each with the overlays that fit its name.</summary>
        internal void NewRecipesForUnusedSlots()
        {
            var made = new List<int>();
            foreach (SlotDataAsset slot in plan.UnusedSlots())
            {
                RecipeBuilderSlot added = plan.AddSlot(slot, null);
                if (added != null) made.Add(plan.RecipeOf(added).id);
            }
            if (made.Count == 0) return;
            Select(made.ToArray());
            SetStatus((made.Count == 1 ? "1 recipe" : made.Count + " recipes") + " made for the slots that were in none.");
            AfterEdit();
            ShowInList(made[0]);
        }

        // Overlay names for the dropdowns, in the order of plan.allOverlays. Equal names get a number.
        private List<string> BuildOverlayChoices()
        {
            var choices = new List<string>();
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (OverlayDataAsset overlay in plan.allOverlays)
            {
                string name = UMARecipeBuilderPlan.OverlayName(overlay);
                // "/" would make a submenu.
                name = string.IsNullOrEmpty(name) ? "(missing)" : name.Replace('/', '∕');
                string unique = name;
                for (int n = 2; !used.Add(unique); n++) unique = name + " (" + n + ")";
                choices.Add(unique);
            }
            return choices;
        }

        private string OverlayChoice(OverlayDataAsset overlay)
        {
            int index = plan.allOverlays.IndexOf(overlay);
            return index >= 0 && index < overlayChoices.Count ? overlayChoices[index] : UMARecipeBuilderPlan.OverlayName(overlay);
        }

        // --- tree --------------------------------------------------------------------------------------

        private static int OverlayId(RecipeBuilderSlot slot, int index)
        {
            return OverlayIdBase + slot.id * 256 + index;
        }

        private void RebuildTree(bool expandAll)
        {
            if (tree == null) return;

            if (!collapsedKeysLoaded)
            {
                collapsedKeysLoaded = true;
                collapsedKeys = UMARecipeBuilderSettings.LoadCollapsed();
            }
            CaptureCollapsed();
            rowKeys.Clear();

            var collapsed = new List<int>();
            if (!expandAll)
            {
                foreach (RecipeBuilderRecipe recipe in plan.recipes)
                {
                    if (IsCollapsed(recipe.id)) collapsed.Add(recipe.id);
                    foreach (RecipeBuilderSlot slot in recipe.slots)
                    {
                        if (IsCollapsed(slot.id)) collapsed.Add(slot.id);
                    }
                }
                for (int i = 0; i < setPaths.Count; i++)
                {
                    if (IsCollapsed(SetIdBase - i)) collapsed.Add(SetIdBase - i);
                }
            }

            var known = new HashSet<int>();
            sets = UMARecipeBuilderSets.Build(plan);
            List<TreeViewItemData<Node>> items = SetItems(sets, known);

            List<SlotDataAsset> unusedSlots = plan.UnusedSlots();
            List<OverlayDataAsset> unusedOverlays = plan.UnusedOverlays();
            RebuildUnused(unusedSlots, unusedOverlays, expandAll);

            // The list stays where it is scrolled to: a full Rebuild would jump back to the top on every edit.
            ScrollView scroller = tree.Q<ScrollView>();
            Vector2 offset = scroller != null && !expandAll ? scroller.scrollOffset : Vector2.zero;
            tree.SetRootItems(items);
            tree.ExpandAll();
            foreach (int id in collapsed)
            {
                if (known.Contains(id)) tree.CollapseItem(id);
            }
            // The folders and recipes that were left collapsed, also after a rescan or a reload.
            if (collapsedKeys.Count > 0)
            {
                var noted = new HashSet<string>(collapsedKeys);
                foreach (KeyValuePair<int, string> row in rowKeys)
                {
                    if (noted.Contains(row.Value) && !collapsed.Contains(row.Key)) tree.CollapseItem(row.Key, false, false);
                }
            }
            tree.RefreshItems();
            if (scroller != null) scroller.scrollOffset = offset;

            selectedIds.RemoveAll(id => !known.Contains(id));
            tree.SetSelectionByIdWithoutNotify(selectedIds);

            countLabel.text = plan.recipes.Count + (plan.recipes.Count == 1 ? " recipe" : " recipes") +
                              (sets.children.Count > 0 ? " in " + (sets.children.Count == 1 ? "1 set" : sets.children.Count + " sets") : string.Empty) +
                              (unusedSlots.Count + unusedOverlays.Count > 0 ? ", " + (unusedSlots.Count + unusedOverlays.Count) + " not used" : string.Empty);
            countLabel.tooltip = countLabel.text;
            RefreshButtons();
        }

        // The Not used list: a heading with the slots, a heading with the overlays. A heading that was closed
        // stays closed, and the list stays where it is scrolled to.
        private void RebuildUnused(List<SlotDataAsset> unusedSlots, List<OverlayDataAsset> unusedOverlays, bool expandAll)
        {
            if (unusedTree == null) return;
            bool slotsClosed = !expandAll && IsCollapsed(unusedTree, UnusedGroupId);
            bool overlaysClosed = !expandAll && IsCollapsed(unusedTree, UnusedOverlaysGroupId);
            var keep = new List<int>();
            try
            {
                foreach (int index in unusedTree.selectedIndices) keep.Add(unusedTree.GetIdForIndex(index));
            }
            catch (Exception)
            {
                keep.Clear();
            }

            var items = new List<TreeViewItemData<Node>>();
            var ids = new HashSet<int>();
            if (unusedSlots.Count > 0)
            {
                var rows = new List<TreeViewItemData<Node>>();
                foreach (SlotDataAsset slot in unusedSlots)
                {
                    int id = UnusedSlotIdBase - plan.allSlots.IndexOf(slot);
                    ids.Add(id);
                    rows.Add(new TreeViewItemData<Node>(id, new Node { kind = NodeKind.UnusedSlot, slotAsset = slot }));
                }
                items.Add(new TreeViewItemData<Node>(UnusedGroupId, new Node { kind = NodeKind.UnusedGroup, title = "Slots (" + unusedSlots.Count + ")" }, rows));
            }
            if (unusedOverlays.Count > 0)
            {
                var rows = new List<TreeViewItemData<Node>>();
                foreach (OverlayDataAsset overlay in unusedOverlays)
                {
                    int id = UnusedOverlayIdBase - plan.allOverlays.IndexOf(overlay);
                    ids.Add(id);
                    rows.Add(new TreeViewItemData<Node>(id, new Node { kind = NodeKind.UnusedOverlay, overlay = overlay }));
                }
                items.Add(new TreeViewItemData<Node>(UnusedOverlaysGroupId, new Node { kind = NodeKind.UnusedGroup, title = "Overlays (" + unusedOverlays.Count + ")" }, rows));
            }

            ScrollView scroller = unusedTree.Q<ScrollView>();
            Vector2 offset = scroller != null && !expandAll ? scroller.scrollOffset : Vector2.zero;
            unusedTree.SetRootItems(items);
            unusedTree.ExpandAll();
            if (slotsClosed && unusedSlots.Count > 0) unusedTree.CollapseItem(UnusedGroupId);
            if (overlaysClosed && unusedOverlays.Count > 0) unusedTree.CollapseItem(UnusedOverlaysGroupId);
            unusedTree.RefreshItems();
            if (scroller != null) scroller.scrollOffset = offset;
            keep.RemoveAll(id => !ids.Contains(id));
            unusedTree.SetSelectionByIdWithoutNotify(keep);

            int total = unusedSlots.Count + unusedOverlays.Count;
            unusedTitle.text = total > 0 ? "Not used (" + total + ")" : "Not used";
            Show(unusedEmpty, total == 0);
            Show(unusedTree, total > 0);
        }

        // The rows of a set: the sets under it, then its own recipes.
        private List<TreeViewItemData<Node>> SetItems(RecipeBuilderSet set, HashSet<int> known)
        {
            var items = new List<TreeViewItemData<Node>>();
            foreach (RecipeBuilderSet child in set.children)
            {
                int id = SetId(child);
                known.Add(id);
                rowKeys[id] = "set:" + child.path;
                items.Add(new TreeViewItemData<Node>(id, new Node { kind = NodeKind.Set, set = child }, SetItems(child, known)));
            }
            foreach (RecipeBuilderRecipe recipe in set.recipes)
            {
                var slotItems = new List<TreeViewItemData<Node>>();
                foreach (RecipeBuilderSlot slot in recipe.slots)
                {
                    var overlayItems = new List<TreeViewItemData<Node>>();
                    for (int i = 0; i < slot.overlays.Count; i++)
                    {
                        int overlayId = OverlayId(slot, i);
                        known.Add(overlayId);
                        overlayItems.Add(new TreeViewItemData<Node>(overlayId, new Node { kind = NodeKind.Overlay, recipe = recipe, slot = slot, overlay = slot.overlays[i] }));
                    }
                    known.Add(slot.id);
                    slotItems.Add(new TreeViewItemData<Node>(slot.id, new Node { kind = NodeKind.Slot, recipe = recipe, slot = slot }, overlayItems));
                }
                known.Add(recipe.id);
                rowKeys[recipe.id] = "recipe:" + recipe.name;
                items.Add(new TreeViewItemData<Node>(recipe.id, new Node { kind = NodeKind.Recipe, recipe = recipe }, slotItems));
            }
            return items;
        }

        /// <summary>The tree row of a set.</summary>
        internal int SetId(RecipeBuilderSet set)
        {
            int index = setPaths.IndexOf(set.path);
            if (index < 0)
            {
                index = setPaths.Count;
                setPaths.Add(set.path);
            }
            return SetIdBase - index;
        }

        private bool IsCollapsed(int id)
        {
            return IsCollapsed(tree, id);
        }

        private static bool IsCollapsed(TreeView view, int id)
        {
            try
            {
                return view != null && view.viewController != null && view.viewController.Exists(id) && !view.IsExpanded(id);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>The row with this id: one of the list of recipes, or one of the Not used list.</summary>
        internal Node NodeFor(int id)
        {
            return NodeFor(tree, id) ?? NodeFor(unusedTree, id);
        }

        private static Node NodeFor(TreeView view, int id)
        {
            try
            {
                return view != null && view.viewController != null && view.viewController.Exists(id) ? view.GetItemDataForId<Node>(id) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("rb-row");
            var icon = new Image { name = "icon" };
            icon.AddToClassList("rb-row-icon");
            row.Add(icon);
            var name = new Label { name = "name" };
            name.AddToClassList("rb-row-name");
            row.Add(name);
            var info = new Label { name = "info" };
            info.AddToClassList("rb-row-info");
            row.Add(info);
            var warn = new Label("!") { name = "warn" };
            warn.AddToClassList("rb-row-warn");
            row.Add(warn);
            // Its own tooltip (the full names), not the cut-off text Unity would show instead.
            var races = new Button { name = "races", displayTooltipWhenElided = false };
            races.AddToClassList("rb-row-races");
            races.clicked += () =>
            {
                var node = row.userData as Node;
                if (node != null && node.kind == NodeKind.Recipe) ShowRaceMenu(new List<RecipeBuilderRecipe> { node.recipe }, races);
            };
            row.Add(races);
            var add = new Button { name = "add" };
            add.AddToClassList("rb-row-add");
            add.clicked += () =>
            {
                var node = row.userData as Node;
                if (node != null && node.slot != null) ShowAddOverlays(node.slot);
            };
            row.Add(add);
            var action = new Button { name = "action" };
            action.AddToClassList("rb-row-button");
            action.clicked += () => RowAction(row.userData as Node);
            row.Add(action);
            var untest = new Button { name = "untest", text = "Remove all" };
            untest.AddToClassList("rb-row-button");
            untest.clicked += () =>
            {
                var node = row.userData as Node;
                if (node != null && node.kind == NodeKind.Set) RemoveTests(node.set.AllRecipes(), node.set.name);
            };
            row.Add(untest);
            var tint = new Button { name = "tint" };
            tint.AddToClassList("rb-swatch");
            tint.clicked += () =>
            {
                var node = row.userData as Node;
                if (node != null && node.kind == NodeKind.Overlay) ShowTestColorPopup(node.slot, node.overlay, tint);
            };
            row.Add(tint);
            var remove = new Button { name = "remove", text = "×" };
            remove.AddToClassList("rb-row-button");
            remove.clicked += () => RowRemove(row.userData as Node);
            row.Add(remove);
            return row;
        }

        private void BindRow(TreeView view, VisualElement row, int index)
        {
            Node node = view.GetItemDataForIndex<Node>(index);
            row.userData = node;
            var races = row.Q<Button>("races");
            Show(races, false);
            var icon = row.Q<Image>("icon");
            var name = row.Q<Label>("name");
            var info = row.Q<Label>("info");
            var warn = row.Q<Label>("warn");
            var add = row.Q<Button>("add");
            var action = row.Q<Button>("action");
            var untest = row.Q<Button>("untest");
            var tint = row.Q<Button>("tint");
            var remove = row.Q<Button>("remove");

            Show(tint, false);
            Show(untest, false);
            row.EnableInClassList("rb-set", node.kind == NodeKind.Set);
            row.EnableInClassList("rb-recipe", node.kind == NodeKind.Recipe);
            row.EnableInClassList("rb-unused", node.kind == NodeKind.UnusedGroup || node.kind == NodeKind.UnusedSlot || node.kind == NodeKind.UnusedOverlay);
            row.EnableInClassList("rb-missing", false);
            row.EnableInClassList("rb-noeffect", false);
            Show(warn, false);
            Show(add, false);
            Show(action, false);
            Show(remove, false);
            Show(icon, node.kind != NodeKind.UnusedGroup);
            info.text = string.Empty;
            row.tooltip = string.Empty;

            switch (node.kind)
            {
                case NodeKind.Recipe:
                {
                    icon.image = EditorGUIUtility.ObjectContent(null, typeof(UMAWardrobeRecipe)).image;
                    name.text = node.recipe.name;
                    List<string> newRaces = plan.RacesToAdd(node.recipe);
                    info.text = node.recipe.wardrobeSlot;
                    string builtFor = plan.LegacyRaceToAdd(node.recipe);
                    if (builtFor != null) row.tooltip = MissingRaceNote(node.recipe, builtFor, plan.OwnBodyRaces(node.recipe, builtFor), newRaces);
                    else if (newRaces.Count > 0) row.tooltip = "Process adds " + string.Join(", ", newRaces) + ": the UMA 3 race that replaces this recipe's UMA 2 race.";
                    List<string> retiredRaces = plan.RacesToRemove(node.recipe);
                    if (retiredRaces.Count > 0)
                    {
                        row.tooltip = (row.tooltip.Length > 0 ? row.tooltip + " " : string.Empty) + "Process takes off " + string.Join(", ", retiredRaces) +
                                      ": the retired name of a UMA 2 race this recipe also lists.";
                    }
                    // The races in short, in a column of their own; the button opens the list of races to tick.
                    Show(races, true);
                    races.text = RacesShort(node.recipe.races, newRaces, retiredRaces);
                    races.tooltip = RacesLong(node.recipe.races, newRaces, retiredRaces) + "\n\nClick to choose the races this recipe is for.";
                    List<KeyValuePair<string, string>> newHideNames = plan.HidesToAdd(node.recipe);
                    if (newHideNames.Count > 0)
                    {
                        info.text += "  ·  hides +" + string.Join(", +", newHideNames.ConvertAll(p => p.Value));
                        row.tooltip = (row.tooltip.Length > 0 ? row.tooltip + " " : string.Empty) + HideNamesNote(newHideNames);
                    }
                    int newHides = plan.MeshHidesToAdd(node.recipe).Count;
                    if (newHides > 0)
                    {
                        info.text += "  ·  +" + newHides + (newHides == 1 ? " mesh hide" : " mesh hides");
                        row.tooltip = (row.tooltip.Length > 0 ? row.tooltip + " " : string.Empty) + "Process adds " + (newHides == 1 ? "the Mesh Hide Asset" : newHides + " Mesh Hide Assets") + " for the body slots this recipe hides (" +
                                      string.Join(", ", node.recipe.asset.Hides) + "), so the same part of a UMA 3 body is hidden.";
                    }
                    List<string> newSuppressed = plan.SuppressionsToAdd(node.recipe);
                    if (newSuppressed.Count > 0)
                    {
                        info.text += "  ·  suppresses +" + string.Join(", +", newSuppressed);
                        row.tooltip = (row.tooltip.Length > 0 ? row.tooltip + " " : string.Empty) + SuppressionNote(newSuppressed);
                    }
                    if (UMARecipeBuilderPlan.OnlyWildcardSlots(node.recipe))
                    {
                        info.text += "  ·  wildcard slots only";
                        row.tooltip = "This recipe has only wildcard slots: it adds overlays to slots of other recipes. They are not shown here, and Process keeps them as they are.";
                    }
                    List<string> issues = plan.Issues(node.recipe);
                    issues.AddRange(plan.Warnings(node.recipe));
                    Show(warn, issues.Count > 0);
                    warn.tooltip = string.Join("\n", issues);
                    Show(action, true);
                    bool tested = IsTested(node.recipe);
                    action.text = tested ? "Remove" : "Test";
                    action.tooltip = tested
                        ? "Takes this recipe off the test avatars again and rebuilds them."
                        : "Puts this recipe on every test avatar whose race can wear it. Nothing is saved.";
                    action.SetEnabled(HasAvatars);
                    Show(remove, true);
                    remove.tooltip = "Removes the recipe from the list. Its slots stay available under Not used.";
                    break;
                }
                case NodeKind.Slot:
                {
                    icon.image = node.slot.slot != null ? AssetPreview.GetMiniThumbnail(node.slot.slot) : null;
                    name.text = node.slot.slot != null ? UMARecipeBuilderPlan.SlotName(node.slot.slot) : "(missing slot)";
                    bool missing = node.slot.overlays.Count == 0;
                    row.EnableInClassList("rb-missing", missing);
                    if (missing)
                    {
                        row.tooltip = "No overlay was found for this slot. Choose one, or drag one here.";
                    }
                    else
                    {
                        // The slot's UMA Material is that of its first overlay.
                        UMAMaterial has = SavedMaterial(node.slot.overlays[0]);
                        UMAMaterial gets = plan.MaterialFor(node.recipe);
                        string hasName = has != null ? has.name : "no UMA Material";
                        if (gets != null && gets != has)
                        {
                            info.text = hasName + " → " + gets.name;
                            row.tooltip = "Process puts UMA Material '" + gets.name + "' on this slot's overlays. Now: " + hasName + ".";
                        }
                        else
                        {
                            info.text = hasName;
                            row.tooltip = "The slot's UMA Material, which is that of its first overlay.";
                        }
                    }
                    Show(add, true);
                    add.text = missing ? ChooseOverlayText : AddOverlayText;
                    add.tooltip = AddOverlaysTooltip;
                    Show(remove, true);
                    remove.tooltip = "Takes the slot out of the recipe. It stays available under Not used.";
                    break;
                }
                case NodeKind.Overlay:
                {
                    icon.image = node.overlay != null ? AssetPreview.GetMiniThumbnail(node.overlay) : null;
                    name.text = node.overlay != null ? UMARecipeBuilderPlan.OverlayName(node.overlay) : "(missing overlay)";
                    int position = node.slot.overlays.IndexOf(node.overlay);
                    info.text = position == 0 ? "base" : "over it";
                    if (position > 0)
                    {
                        // An overlay above the base only shows where its alpha lets it.
                        float coverage = UMARecipeBuilderCoverage.Measure(node.slot.slot, node.overlay);
                        if (coverage >= 0f && coverage < UMARecipeBuilderCoverage.Nothing)
                        {
                            info.text += "  ·  covers nothing";
                            row.EnableInClassList("rb-noeffect", true);
                            row.tooltip = NothingNote(node.overlay);
                        }
                        else if (coverage >= 0f)
                        {
                            info.text += "  ·  covers " + Mathf.Max(1, Mathf.RoundToInt(coverage * 100f)) + "%";
                            row.tooltip = "This overlay is opaque over about " + Mathf.Max(1, Mathf.RoundToInt(coverage * 100f)) + "% of the slot. A colour on it shows there; the rest stays as the overlays under it.";
                        }
                    }
                    Show(tint, true);
                    StyleSwatch(tint, node.slot, node.overlay);
                    Show(remove, true);
                    remove.tooltip = "Takes the overlay off this slot.";
                    break;
                }
                case NodeKind.Set:
                {
                    icon.image = EditorGUIUtility.IconContent("Folder Icon").image;
                    name.text = node.set.name;
                    List<RecipeBuilderRecipe> inSet = node.set.AllRecipes();
                    int worn = inSet.FindAll(IsTested).Count;
                    info.text = inSet.Count + " recipes" + (worn > 0 ? "  ·  " + worn + " on the avatars" : string.Empty);
                    row.tooltip = "A set: the recipes of the folder " + plan.folder + "/" + node.set.path + ". Test all puts them on the test avatars together.";
                    Show(action, true);
                    action.text = "Test all";
                    action.tooltip = "Puts every recipe of this set on the test avatars whose race can wear it. Nothing is saved.";
                    action.SetEnabled(HasAvatars);
                    Show(untest, worn > 0);
                    untest.tooltip = "Takes the recipes of this set off the test avatars again and rebuilds them.";
                    break;
                }
                case NodeKind.UnusedGroup:
                    name.text = string.IsNullOrEmpty(node.title) ? "Not used" : node.title;
                    row.tooltip = "From the folder, and in no recipe. Drag them into a recipe on the left, or drop a slot or overlay here to take it out of its recipe.";
                    break;
                case NodeKind.UnusedSlot:
                    icon.image = AssetPreview.GetMiniThumbnail(node.slotAsset);
                    name.text = UMARecipeBuilderPlan.SlotName(node.slotAsset);
                    row.tooltip = name.text + "\nA slot that is in no recipe. Drag it onto a recipe, or between recipes for a recipe of its own.";
                    Show(action, true);
                    action.text = "New recipe";
                    action.tooltip = "Makes a recipe for this slot.";
                    action.SetEnabled(true);
                    break;
                case NodeKind.UnusedOverlay:
                    icon.image = AssetPreview.GetMiniThumbnail(node.overlay);
                    name.text = UMARecipeBuilderPlan.OverlayName(node.overlay);
                    row.tooltip = name.text + "\nAn overlay that is on no slot. Drag it onto a slot on the left.";
                    break;
            }
        }

        private static void Show(VisualElement element, bool visible)
        {
            element.EnableInClassList("rb-hidden", !visible);
        }

        /// <summary>How many races a row of the list names before it says how many more there are.</summary>
        internal const int RacesShown = 4;

        [NonSerialized] private Dictionary<string, string> raceShortNames;
        [NonSerialized] private int raceShortNamesFor = -1;
        // Races a row named that are neither in the Global Library nor on a recipe of the list.
        [NonSerialized] private readonly List<string> otherRaces = new List<string>();

        // Every race the list may name, with its short name: those of the Global Library and those of the recipes.
        private Dictionary<string, string> RaceShortNames()
        {
            if (raceShortNames != null && raceShortNamesFor == plan.recipes.Count) return raceShortNames;
            var names = new List<string>();
            try { names.AddRange(plan.Races.AllRaceNames()); }
            catch (Exception) { /* no library: the recipes' own races still get short names */ }
            foreach (RecipeBuilderRecipe recipe in plan.recipes)
            {
                foreach (string race in recipe.races) if (!names.Contains(race)) names.Add(race);
            }
            foreach (string race in otherRaces) if (!names.Contains(race)) names.Add(race);
            names.Sort(StringComparer.Ordinal);
            raceShortNames = UMARecipeBuilderNames.RaceAbbreviations(names);
            raceShortNamesFor = plan.recipes.Count;
            return raceShortNames;
        }

        private string ShortRace(string race)
        {
            if (string.IsNullOrEmpty(race)) return string.Empty;
            if (!RaceShortNames().TryGetValue(race, out string found))
            {
                // A race named since the names were made (ticked in the menu, added by Process).
                if (!string.IsNullOrEmpty(race) && !otherRaces.Contains(race)) otherRaces.Add(race);
                raceShortNames = null;
                if (!RaceShortNames().TryGetValue(race ?? string.Empty, out found)) found = race;
            }
            return found;
        }

        /// <summary>
        /// The races of a recipe in short, for its row ("HM, −HMDCS, +HM3"): those it lists, with a minus
        /// before one Process takes off, then with a plus those Process adds. After <see cref="RacesShown"/>
        /// it says how many more there are. See <see cref="UMARecipeBuilderNames.RaceAbbreviations"/>.
        /// </summary>
        internal string RacesShort(IList<string> races, IList<string> added, IList<string> removed)
        {
            var parts = new List<string>();
            foreach (string race in races) parts.Add((removed.Contains(race) ? "−" : string.Empty) + ShortRace(race));
            foreach (string race in added) parts.Add("+" + ShortRace(race));
            if (parts.Count == 0) return "any race";
            if (parts.Count > RacesShown + 1)
            {
                int more = parts.Count - RacesShown;
                parts.RemoveRange(RacesShown, more);
                parts.Add("… " + more + " more");
            }
            return string.Join(", ", parts);
        }

        /// <summary>The same races by their full names, a line each, for the tooltip.</summary>
        internal string RacesLong(IList<string> races, IList<string> added, IList<string> removed)
        {
            var lines = new List<string>();
            foreach (string race in races) lines.Add((removed.Contains(race) ? "−" : string.Empty) + ShortRace(race) + "  =  " + race + (removed.Contains(race) ? "  (Process takes it off)" : string.Empty));
            foreach (string race in added) lines.Add("+" + ShortRace(race) + "  =  " + race + "  (added by Process)");
            return lines.Count == 0 ? "Any race can wear this recipe." : string.Join("\n", lines);
        }

        private void RowAction(Node node)
        {
            if (node == null) return;
            if (node.kind == NodeKind.Recipe)
            {
                if (IsTested(node.recipe)) RemoveTest(node.recipe);
                else Test(node.recipe, true);
            }
            else if (node.kind == NodeKind.Set)
            {
                TestAll(node.set.AllRecipes(), node.set.name, true);
            }
            else if (node.kind == NodeKind.UnusedSlot)
            {
                NewRecipesFor(new List<SlotDataAsset> { node.slotAsset }, false);
            }
        }

        private void RowRemove(Node node)
        {
            if (node == null) return;
            switch (node.kind)
            {
                case NodeKind.Recipe: plan.RemoveRecipe(node.recipe); break;
                case NodeKind.Slot: plan.RemoveSlot(node.slot); break;
                case NodeKind.Overlay: plan.RemoveOverlay(node.slot, node.overlay); break;
                default: return;
            }
            AfterEdit();
        }

        private void Select(params int[] ids)
        {
            selectedIds.Clear();
            selectedIds.AddRange(ids);
        }

        private void OnSelectionChanged()
        {
            selectedIds.Clear();
            foreach (int index in tree.selectedIndices)
            {
                selectedIds.Add(tree.GetIdForIndex(index));
            }
            RefreshDetail();
            RefreshButtons();
        }

        /// <summary>The recipes of the selected rows (a selected slot or overlay counts as its recipe), in list order.</summary>
        internal List<RecipeBuilderRecipe> SelectedRecipes()
        {
            var found = new HashSet<RecipeBuilderRecipe>();
            foreach (int id in selectedIds)
            {
                Node node = NodeFor(id);
                if (node != null && node.recipe != null) found.Add(node.recipe);
            }
            return plan.recipes.Where(found.Contains).ToList();
        }

        /// <summary>The sets of the selected rows.</summary>
        internal List<RecipeBuilderSet> SelectedSets()
        {
            var found = new List<RecipeBuilderSet>();
            foreach (int id in selectedIds)
            {
                Node node = NodeFor(id);
                if (node != null && node.kind == NodeKind.Set && !found.Contains(node.set)) found.Add(node.set);
            }
            return found;
        }

        // The selected recipes with those of the selected sets, in list order.
        private List<RecipeBuilderRecipe> SelectedWithSets()
        {
            var found = new HashSet<RecipeBuilderRecipe>(SelectedRecipes());
            foreach (RecipeBuilderSet set in SelectedSets()) found.UnionWith(set.AllRecipes());
            return plan.recipes.Where(found.Contains).ToList();
        }

        private void RefreshButtons()
        {
            if (mergeButton == null) return;
            mergeButton.SetEnabled(SelectedRecipes().Count > 1);
            Show(unusedButton, plan.UnusedSlots().Count > 0);
            processButton.SetEnabled(plan.recipes.Count > 0);
            List<RecipeBuilderRecipe> below = SelectedWithSets();
            processBelowButton.SetEnabled(below.Count > 0);
            processBelowButton.tooltip = below.Count == 0
                ? "Writes only the recipes under the selected row. Select a set (or one or more recipes) first."
                : "Writes only " + (below.Count == 1 ? "'" + below[0].name + "'" : "the " + below.Count + " recipes under the selected " + (selectedIds.Count == 1 ? "row" : "rows")) +
                  ", so the list can be worked through one set at a time. The other recipes are left as they are, and the Cleanup dialog is not shown.";
            bool hasResults = UMARecipeBuilderResultsWindow.HasLast();
            resultsButton.SetEnabled(hasResults);
            resultsButton.tooltip = hasResults ? "Brings back the list of the recipes the last Process wrote, with Ping, Edit and your ticks."
                : "The list of the recipes Process wrote. There is none yet: press Process first.";
            cancelButton.text = processed ? "Close" : "Cancel";
            restoreButton.SetEnabled(previews.Count > 0 && HasAvatars);
            removeAllButton.SetEnabled(previews.Count > 0 && HasAvatars);
            if (avatarList != null && avatarList.childCount != avatars.Count) RebuildAvatarList();
        }

        internal void MergeSelected()
        {
            List<RecipeBuilderRecipe> selected = SelectedRecipes();
            RecipeBuilderRecipe merged = plan.Merge(selected);
            if (merged == null) return;
            Select(merged.id);
            SetStatus("Merged " + selected.Count + " recipes into '" + merged.name + "'.");
            AfterEdit();
        }

        private void RemoveSelected()
        {
            bool changed = false;
            foreach (int id in selectedIds.ToArray())
            {
                Node node = NodeFor(id);
                if (node == null) continue;
                if (node.kind == NodeKind.Recipe) { plan.RemoveRecipe(node.recipe); changed = true; }
                else if (node.kind == NodeKind.Slot) { plan.RemoveSlot(node.slot); changed = true; }
                else if (node.kind == NodeKind.Overlay) { plan.RemoveOverlay(node.slot, node.overlay); changed = true; }
            }
            if (changed) AfterEdit();
        }

        private void BuildContextMenu(ContextualMenuPopulateEvent e)
        {
            List<RecipeBuilderRecipe> recipes = SelectedRecipes();
            var slots = new List<RecipeBuilderSlot>();
            foreach (int id in selectedIds)
            {
                Node node = NodeFor(id);
                if (node != null && node.kind == NodeKind.Slot) slots.Add(node.slot);
            }

            AppendInspect(e.menu, SelectedAssets(false));
            e.menu.AppendSeparator();
            e.menu.AppendAction("Merge selected recipes", _ => MergeSelected(),
                recipes.Count > 1 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            e.menu.AppendAction("Move slot to a new recipe", _ =>
            {
                RecipeBuilderRecipe created = null;
                foreach (RecipeBuilderSlot slot in slots)
                {
                    created = plan.MoveSlot(slot, created);
                }
                if (created != null) Select(created.id);
                AfterEdit();
            }, slots.Count > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            List<RecipeBuilderRecipe> toTest = SelectedWithSets();
            List<RecipeBuilderSet> selectedSets = SelectedSets();
            string setName = selectedSets.Count == 1 && SelectedRecipes().Count == 0 ? selectedSets[0].name : null;
            e.menu.AppendAction(toTest.Count > 1 ? "Test all on avatars" : "Test on avatars", _ =>
            {
                if (toTest.Count == 1) Test(toTest[0], true);
                else TestAll(toTest, setName, true);
            }, toTest.Count > 0 && HasAvatars ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            e.menu.AppendAction(toTest.Count > 1 ? "Remove all from avatars" : "Remove from avatars", _ => RemoveTests(toTest, setName),
                toTest.Exists(IsTested) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            e.menu.AppendSeparator();
            e.menu.AppendAction("Expand all below", _ => ExpandBelow(true));
            e.menu.AppendAction("Collapse all below", _ => ExpandBelow(false));
            e.menu.AppendSeparator();
            e.menu.AppendAction("Remove", _ => RemoveSelected(),
                selectedIds.Count > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        /// <summary>
        /// The slot and overlay assets of the selected slot and overlay rows, each once: those of the list of
        /// recipes, or with <paramref name="unused"/> those of the Not used list. A slot that was not found has none.
        /// </summary>
        internal List<Object> SelectedAssets(bool unused)
        {
            var assets = new List<Object>();
            var nodes = new List<Node>();
            if (unused)
            {
                if (unusedTree != null)
                {
                    foreach (int index in unusedTree.selectedIndices) nodes.Add(unusedTree.GetItemDataForIndex<Node>(index));
                }
            }
            else
            {
                foreach (int id in selectedIds) nodes.Add(NodeFor(tree, id));
            }
            foreach (Node node in nodes)
            {
                if (node == null) continue;
                Object asset = null;
                if (node.kind == NodeKind.Slot) asset = node.slot != null ? node.slot.slot : null;
                else if (node.kind == NodeKind.UnusedSlot) asset = node.slotAsset;
                else if (node.kind == NodeKind.Overlay || node.kind == NodeKind.UnusedOverlay) asset = node.overlay;
                if (asset != null && !assets.Contains(asset)) assets.Add(asset);
            }
            return assets;
        }

        // "Inspect" at the top of a list's menu: an Inspector window of its own for each selected slot or overlay
        // asset. The selection of the Editor stays as it is.
        private static void AppendInspect(DropdownMenu menu, List<Object> assets)
        {
            menu.AppendAction(assets.Count > 1 ? "Inspect (" + assets.Count + ")" : "Inspect", _ => Inspect(assets),
                assets.Count > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        /// <summary>Opens an Inspector window for each of these assets.</summary>
        internal static void Inspect(IList<Object> assets)
        {
            foreach (Object asset in assets)
            {
                if (asset != null) EditorUtility.OpenPropertyEditor(asset);
            }
        }

        /// <summary>
        /// Opens or closes every row under the selected rows, all the way down. A selected row itself is opened,
        /// and stays open when the rows under it are closed. With nothing selected it is the whole list.
        /// </summary>
        internal void ExpandBelow(bool expand)
        {
            if (tree == null || tree.viewController == null) return;
            var top = new List<int>();
            foreach (int id in selectedIds)
            {
                if (tree.viewController.Exists(id)) top.Add(id);
            }
            if (top.Count == 0)
            {
                if (expand) tree.ExpandAll();
                else tree.CollapseAll();
                CaptureCollapsed();
                return;
            }
            foreach (int id in top)
            {
                if (expand)
                {
                    // Row by row from the top, each shown before the rows under it: a row that is not shown yet
                    // does not stay open, which is also why ExpandItem's own "all children" falls short.
                    var open = new List<int> { id };
                    for (int i = 0; i < open.Count; i++)
                    {
                        if (!tree.viewController.HasChildren(open[i])) continue;
                        tree.ExpandItem(open[i], false, true);
                        open.AddRange(tree.viewController.GetChildrenIds(open[i]));
                    }
                    continue;
                }
                var children = new List<int>(tree.viewController.GetChildrenIds(id) ?? new List<int>());
                foreach (int child in children) tree.CollapseItem(child, true, false);
            }
            tree.RefreshItems();
            CaptureCollapsed();
        }

        // --- a recipe's own mesh hide -------------------------------------------------------------------

        /// <summary>The Mesh Hide Assets of a saved recipe: the ones it has, then the ones Process will add.</summary>
        internal List<MeshHideAsset> HidesOf(RecipeBuilderRecipe recipe)
        {
            var hides = new List<MeshHideAsset>();
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null) return hides;
            if (asset.MeshHideAssets != null)
            {
                foreach (MeshHideAsset hide in asset.MeshHideAssets)
                {
                    if (hide != null && !hides.Contains(hide)) hides.Add(hide);
                }
            }
            foreach (MeshHideAsset hide in plan.MeshHidesToAdd(recipe))
            {
                if (hide != null && !hides.Contains(hide)) hides.Add(hide);
            }
            return hides;
        }

        /// <summary>True when the hide is the recipe's own: saved in the recipe's folder (or the MeshHides folder in it) under the recipe's name.</summary>
        internal static bool IsOwnHide(UMAWardrobeRecipe asset, MeshHideAsset hide)
        {
            string recipePath = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            string hidePath = hide != null ? AssetDatabase.GetAssetPath(hide) : null;
            if (string.IsNullOrEmpty(recipePath) || string.IsNullOrEmpty(hidePath)) return false;
            string folder = System.IO.Path.GetDirectoryName(recipePath).Replace('\\', '/');
            string hideFolder = System.IO.Path.GetDirectoryName(hidePath).Replace('\\', '/');
            if (hideFolder != folder && hideFolder != folder + "/" + UMAMeshHideAutoGenerator.FolderName) return false;
            return System.IO.Path.GetFileNameWithoutExtension(hidePath).StartsWith(asset.name + "_", StringComparison.Ordinal);
        }

        /// <summary>
        /// Gives a saved recipe its own copy of a Mesh Hide Asset: the copy is saved next to the recipe as
        /// "&lt;recipe&gt;_&lt;slot label&gt;" and takes the hide's place on the recipe (or is added, for a hide Process would
        /// have added). The recipe is saved. Null when the recipe is not saved yet.
        /// </summary>
        internal MeshHideAsset CloneHide(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            string recipePath = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            if (string.IsNullOrEmpty(recipePath) || hide == null) return null;
            // Named after what the slot is ("FighterShirtM_Arms"), not after the shared hide and its slot.
            SlotDataAsset slot = UMAMeshHideAutoGenerator.SlotOf(hide);
            string path = slot != null ? UMAMeshHideAutoGenerator.GetHidePath(asset, slot, true)
                : System.IO.Path.GetDirectoryName(recipePath).Replace('\\', '/') + "/" + asset.name + "_" + hide.name + ".asset";
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            // A copy made before (and taken off the recipe since) is used again rather than written over.
            var clone = AssetDatabase.LoadAssetAtPath<MeshHideAsset>(path);
            if (clone == null)
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                {
                    SetStatus("'" + path + "' is in the way: it is not a Mesh Hide Asset.");
                    return null;
                }
                clone = Instantiate(hide);
                clone.name = name;
                // The copy is this recipe's own, whatever recipes the shared one was made for.
                clone.madeForRecipes = new List<string> { asset.name };
                AssetDatabase.CreateAsset(clone, path);
            }
            else if (clone.AddMadeFor(asset.name))
            {
                EditorUtility.SetDirty(clone);
                AssetDatabase.SaveAssetIfDirty(clone);
            }
            if (asset.MeshHideAssets == null) asset.MeshHideAssets = new List<MeshHideAsset>();
            int at = asset.MeshHideAssets.IndexOf(hide);
            if (asset.MeshHideAssets.Contains(clone))
            {
                if (at >= 0) asset.MeshHideAssets.RemoveAt(at);
            }
            else if (at >= 0) asset.MeshHideAssets[at] = clone;
            else asset.MeshHideAssets.Add(clone);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            return clone;
        }

        // The test avatars that can wear the recipe.
        private List<DynamicCharacterAvatar> AvatarsFor(RecipeBuilderRecipe recipe)
        {
            List<string> races = plan.RacesAfterProcess(recipe);
            return Avatars().FindAll(dca => CanTestOn(dca, recipe.wardrobeSlot, races, out _));
        }

        // The test avatar to edit a hide on: one that can wear the recipe and whose body has the hide's slot.
        private DynamicCharacterAvatar AvatarFor(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            foreach (DynamicCharacterAvatar dca in AvatarsFor(recipe))
            {
                UMAData.UMARecipe built = dca.umaData != null ? dca.umaData.umaRecipe : null;
                if (built != null && built.slotDataList != null && hide.FindMatchingSlot(built.slotDataList) != null) return dca;
            }
            return null;
        }

        /// <summary>
        /// Why no test avatar can show a hide although the body of one's race has its slot: the tested recipes
        /// the avatar wears hide that slot whole, so it is built without it. Null when that is not the reason.
        /// </summary>
        internal string HiddenSlotNote(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            if (recipe == null || hide == null) return null;
            foreach (DynamicCharacterAvatar dca in AvatarsFor(recipe))
            {
                RaceData race = UMARigProfileAvatars.RaceOf(dca);
                UMAData.UMARecipe body = race != null && race.baseRaceRecipe != null ? race.baseRaceRecipe.GetCachedRecipe(true) : null;
                SlotData slot = body != null ? hide.FindMatchingSlot(body.GetAllSlots()) : null;
                if (slot == null) continue;
                var by = new List<string>();
                foreach (UMAWardrobeRecipe worn in WornBy(dca))
                {
                    foreach (string name in worn.Hides)
                    {
                        if (name == slot.slotName) by.Add("'" + worn.name + "' hides the slot '" + name + "'");
                        else if (race.FindEquivalentSlot(worn.compatibleRaces, name, false) == slot.slotName)
                        {
                            by.Add("'" + worn.name + "' hides the slot '" + name + "', which is '" + slot.slotName + "' on " + race.raceName);
                        }
                    }
                    foreach (string tag in worn.HideTags)
                    {
                        if (slot.HasTag(tag)) by.Add("'" + worn.name + "' hides the tag '" + tag + "', which '" + slot.slotName + "' has");
                    }
                }
                if (by.Count == 0) continue;
                return "'" + hide.name + "' cannot be shown on " + dca.name + ": " + string.Join("; ", by) + ", so the avatar is built without the slot. " +
                       "Take that out of the recipe's Hides box to edit this hide.";
            }
            return null;
        }

        /// <summary>
        /// Opens a Mesh Hide Asset in the Mesh Hide Editor on the test avatar whose body it acts on, wearing the
        /// recipe as it is now. False when no test avatar can show it.
        /// </summary>
        internal bool EditHide(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            if (recipe == null || hide == null) return false;
            if (Application.isPlaying)
            {
                SetStatus("Mesh hides are edited in Edit mode: leave Play mode first.");
                return false;
            }
            DynamicCharacterAvatar dca = AvatarFor(recipe, hide);
            if (dca == null)
            {
                string hidden = HiddenSlotNote(recipe, hide);
                if (hidden != null)
                {
                    SetStatus(hidden);
                    return false;
                }
                SetStatus("'" + hide.name + "' is ready, but no test avatar can show it: add a built avatar that can wear '" + recipe.name +
                          "' and whose body has the slot '" + hide.AssetSlotName + "'.");
                return false;
            }
            // The avatar wears the recipe as it is now, with every body triangle shown: the editor draws the hide itself.
            Test(recipe, false);
            dca.ignoreMeshHideAssets = true;
            buildFailures.Clear();
            WearOn(dca);
            SetStatus(EditingStatus + hide.name + "' on " + dca.name + ". Save in the Mesh Hide Editor, then leave it to come back here." + BuildFailureNote());
            // A stage that fails to open is destroyed. The avatar then gets its hides back.
            FaceEditorStage stage = FaceEditorStage.ShowStage(dca, hide);
            if (stage == null)
            {
                dca.ignoreMeshHideAssets = false;
                WearOn(dca);
                SetStatus("The Mesh Hide Editor could not be opened on " + dca.name + ": see the Console.");
                return false;
            }
            hideStage = stage;
            hideStageAvatar = dca;
            hideStageHide = hide;
            EditorApplication.update -= WatchHideStage;
            EditorApplication.update += WatchHideStage;
            return true;
        }

        // The Mesh Hide Editor this window opened, the avatar it is open on and the hide in it.
        [NonSerialized] private FaceEditorStage hideStage;
        [NonSerialized] private DynamicCharacterAvatar hideStageAvatar;
        [NonSerialized] private MeshHideAsset hideStageHide;

        // Waits for the Mesh Hide Editor to close, then builds its avatar again with the tested recipes and the
        // hides as they are now. The editor itself only queues the avatar's own build, which wears the default
        // wardrobe and would take the tested recipes off, so that one is dropped.
        private void WatchHideStage()
        {
            if (hideStage != null && UnityEditor.SceneManagement.StageUtility.GetCurrentStage() == hideStage) return;
            EditorApplication.update -= WatchHideStage;
            DynamicCharacterAvatar dca = hideStageAvatar;
            MeshHideAsset hide = hideStageHide;
            hideStage = null;
            hideStageAvatar = null;
            hideStageHide = null;
            if (dca == null)
            {
                // Nothing to build again (the window lost track of the avatar, or it is gone), but the
                // window must not go on saying that a hide is being edited.
                if (status != null && status.StartsWith(EditingStatus, StringComparison.Ordinal)) SetStatus("The Mesh Hide Editor was closed.");
                if (statusLabel != null)
                {
                    RefreshTestState();
                    RefreshDetail();
                }
                return;
            }
            if (Application.isPlaying) return;
            dca.CancelQueuedEditorGeneration();
            dca.ignoreMeshHideAssets = false;
            buildFailures.Clear();
            WearOn(dca);
            SetStatus(dca.name + " wears the tested recipes again" + (hide != null ? ", with '" + hide.name + "' as it was saved" : string.Empty) + "." + BuildFailureNote());
            RefreshTestState();
            RefreshDetail();
        }

        /// <summary>Gives the recipe its own copy of a hide (<see cref="CloneHide"/>) and opens the copy in the Mesh Hide Editor.</summary>
        internal MeshHideAsset CloneHideAndEdit(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            MeshHideAsset clone = CloneHide(recipe, hide);
            if (clone == null) return null;
            RefreshDetail();
            tree.RefreshItems();
            EditHide(recipe, clone);
            return clone;
        }

        /// <summary>
        /// Makes Mesh Hide Assets for a saved recipe that has none: works out which triangles of the avatar's body
        /// the recipe's clothes cover, saves one hide for each body slot with something to hide (in a MeshHides
        /// folder next to the recipe) and adds them to the recipe. Returns the one that hides the most.
        /// </summary>
        internal MeshHideAsset CreateHide(RecipeBuilderRecipe recipe, DynamicCharacterAvatar dca)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            RaceData race = UMARigProfileAvatars.RaceOf(dca);
            if (asset == null || race == null) return null;
            if (!UMARigRestPose.TryFromRace(race, out UMARigRestPose rig, out string reason))
            {
                SetStatus(reason);
                return null;
            }
            var messages = new List<string>();
            UMAMeshHideAutoGenerator.RecipeResult result;
            try
            {
                EditorUtility.DisplayProgressBar("Content Doctor", "Working out what '" + recipe.name + "' covers on " + race.raceName, 0.5f);
                List<UMAMeshHideAutoGenerator.BodySlot> bodySlots = UMAMeshHideAutoGenerator.CollectBodySlots(race, rig, messages);
                race.GetLegacyRig(out UMASlotRigConversionProfile profile);
                result = UMAMeshHideAutoGenerator.Generate(asset, race, rig, bodySlots, profile, new UMAMeshHideOcclusionSettings(), true);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            messages.AddRange(result.Messages);
            UMAMeshHideAutoGenerator.SlotResult best = null;
            int made = 0;
            foreach (UMAMeshHideAutoGenerator.SlotResult slot in result.Slots)
            {
                if (slot.Asset == null || slot.HiddenTriangles == 0) continue;
                made++;
                if (best == null || slot.HiddenTriangles > best.HiddenTriangles) best = slot;
            }
            if (best == null)
            {
                SetStatus("'" + recipe.name + "' covers no triangle of the body of " + race.raceName + ", so no Mesh Hide Asset was made." +
                          (messages.Count > 0 ? " " + string.Join(" ", messages) : string.Empty));
                return null;
            }
            lastCreatedHides = made;
            return best.Asset;
        }

        private int lastCreatedHides;

        /// <summary>Makes the recipe's Mesh Hide Assets on an avatar's body (<see cref="CreateHide"/>) and opens the largest in the Mesh Hide Editor.</summary>
        internal MeshHideAsset CreateHideAndEdit(RecipeBuilderRecipe recipe, DynamicCharacterAvatar dca)
        {
            MeshHideAsset hide = CreateHide(recipe, dca);
            if (hide == null) return null;
            RefreshDetail();
            tree.RefreshItems();
            if (EditHide(recipe, hide) && lastCreatedHides > 1)
            {
                SetStatus(lastCreatedHides + " Mesh Hide Assets were made for '" + recipe.name + "', one for each body slot it covers. Editing '" + hide.name +
                          "', which hides the most; press Edit Mesh Hide again for the others.");
            }
            return hide;
        }

        /// <summary>
        /// Adds an empty Mesh Hide Asset of the recipe's own for one body slot (saved in the recipe's folder, added
        /// to the recipe, the recipe saved) and opens it in the Mesh Hide Editor. Returns the hide the recipe has
        /// for that slot when there is one already.
        /// </summary>
        internal MeshHideAsset AddEmptyHideAndEdit(RecipeBuilderRecipe recipe, UMAMeshHideAutoGenerator.BodySlot body)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null || body == null || body.BaseSlot == null || body.Triangles == null) return null;
            var counts = new int[body.Triangles.Length];
            for (int s = 0; s < counts.Length; s++) counts[s] = body.Triangles[s] != null ? body.Triangles[s].Length / 3 : 0;
            MeshHideAsset hide = UMAMeshHideAutoGenerator.GetOrCreateHide(asset, body.BaseSlot, counts, true);
            if (hide == null) return null;
            RefreshDetail();
            tree.RefreshItems();
            EditHide(recipe, hide);
            return hide;
        }

        /// <summary>
        /// Adds a Mesh Hide Asset of the recipe's own that hides every triangle of one body slot (saved in the
        /// recipe's folder, added to the recipe, the recipe saved): the slot is gone under the recipe on the race
        /// that has it, and on no other race. A hide the recipe has of its own for that slot is set to hide all
        /// of it, unless it is locked. It is not opened in the Mesh Hide Editor. Returns the hide.
        /// </summary>
        internal MeshHideAsset AddFullHide(RecipeBuilderRecipe recipe, UMAMeshHideAutoGenerator.BodySlot body)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null || body == null || body.BaseSlot == null || body.Triangles == null) return null;
            var counts = new int[body.Triangles.Length];
            int total = 0;
            for (int s = 0; s < counts.Length; s++)
            {
                counts[s] = body.Triangles[s] != null ? body.Triangles[s].Length / 3 : 0;
                total += counts[s];
            }
            MeshHideAsset hide = UMAMeshHideAutoGenerator.GetOrCreateHide(asset, body.BaseSlot, counts, true, true);
            if (hide == null) return null;
            if (hide.HiddenCount < total)
            {
                // One the recipe had already: everything is hidden in it now.
                if (hide.autoGenerationLocked)
                {
                    RefreshDetail();
                    SetStatus("'" + hide.name + "' is locked and was left as it is (" + hide.HiddenCount.ToString("N0") + " of " + total.ToString("N0") + " triangles hidden). Untick Auto Generation Locked in its Inspector to change it.");
                    return hide;
                }
                hide.asset = body.BaseSlot;
                hide.SaveSelectionForLOD(AllHidden(counts), 0);
                hide.UpdateEditorHashAndUVMaskFromFlags(body.BaseSlot);
                EditorUtility.SetDirty(hide);
                AssetDatabase.SaveAssetIfDirty(hide);
            }
            AfterHideListChanged(recipe);
            SetStatus("'" + hide.name + "' hides all of " + body.BaseSlot.slotName + " (" + total.ToString("N0") + " triangles) under '" + asset.name + "'. The recipe was saved.");
            return hide;
        }

        /// <summary>Hide flags with every triangle of every submesh set: one array per submesh, sized by its triangle count.</summary>
        internal static System.Collections.BitArray[] AllHidden(int[] triangleCounts)
        {
            var flags = new System.Collections.BitArray[triangleCounts != null ? triangleCounts.Length : 0];
            for (int s = 0; s < flags.Length; s++) flags[s] = new System.Collections.BitArray(Mathf.Max(0, triangleCounts[s]), true);
            return flags;
        }

        /// <summary>
        /// Takes a Mesh Hide Asset off a saved recipe and saves the recipe. The hide's body slot is noted on the
        /// recipe (<see cref="UMATextRecipe.declinedMeshHideSlots"/>) when a shared hide would otherwise come
        /// (back) for it, so it stays off. The Mesh Hide Asset file itself is not deleted.
        /// </summary>
        internal bool RemoveHide(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null || hide == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset))) return false;
            string slot = UMAMeshHideAutoGenerator.BaseSlotName(hide.AssetSlotName);
            if (asset.MeshHideAssets != null) asset.MeshHideAssets.RemoveAll(h => h == hide);
            if (asset.declinedMeshHideSlots == null) asset.declinedMeshHideSlots = new List<string>();
            bool comesBack = plan.MeshHidesToAdd(recipe).Exists(h => UMAMeshHideAutoGenerator.BaseSlotName(h.AssetSlotName) == slot);
            if (comesBack && !string.IsNullOrEmpty(slot) && !asset.declinedMeshHideSlots.Contains(slot)) asset.declinedMeshHideSlots.Add(slot);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            AfterHideListChanged(recipe);
            SetStatus("'" + hide.name + "' was taken off '" + asset.name + "' and the recipe was saved. The Mesh Hide Asset itself was not deleted.");
            return true;
        }

        /// <summary>Lets the shared Mesh Hide Asset for a body slot come back on a recipe it was removed from, and saves the recipe.</summary>
        internal bool RestoreHideSlot(RecipeBuilderRecipe recipe, string slot)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null || asset.declinedMeshHideSlots == null || !asset.declinedMeshHideSlots.Remove(slot)) return false;
            // Straight onto the recipe, so it does not wait for Process.
            if (asset.MeshHideAssets == null) asset.MeshHideAssets = new List<MeshHideAsset>();
            foreach (MeshHideAsset hide in plan.MeshHidesToAdd(recipe))
            {
                if (UMAMeshHideAutoGenerator.BaseSlotName(hide.AssetSlotName) == slot && !asset.MeshHideAssets.Contains(hide)) asset.MeshHideAssets.Add(hide);
            }
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            AfterHideListChanged(recipe);
            SetStatus("'" + asset.name + "' has the shared Mesh Hide Asset for " + slot + " again, and was saved.");
            return true;
        }

        /// <summary>
        /// The Mesh Hide Assets a recipe would get from other recipes: every hide of each of them (for a recipe of
        /// the list also those Process adds to it) that the recipe does not have yet, each once. The recipe itself
        /// is not a source.
        /// </summary>
        internal List<MeshHideAsset> HidesToCopy(RecipeBuilderRecipe recipe, IList<UMATextRecipe> sources)
        {
            var found = new List<MeshHideAsset>();
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null || sources == null) return found;
            foreach (UMATextRecipe source in sources)
            {
                if (source == null || source == asset) continue;
                RecipeBuilderRecipe listed = plan.recipes.Find(r => r.asset == source);
                List<MeshHideAsset> theirs = listed != null ? HidesOf(listed) : source.MeshHideAssets;
                if (theirs == null) continue;
                foreach (MeshHideAsset hide in theirs)
                {
                    if (hide == null || found.Contains(hide)) continue;
                    if (asset.MeshHideAssets != null && asset.MeshHideAssets.Contains(hide)) continue;
                    found.Add(hide);
                }
            }
            return found;
        }

        /// <summary>
        /// Copies the mesh hides of other recipes onto a saved recipe and saves it: the same Mesh Hide Assets are
        /// put on it (<see cref="HidesToCopy"/>), no new files are made, so they are shared with the recipes they
        /// came from until one is cloned. A body slot whose shared hide was removed from the recipe before is no
        /// longer kept off when a copied hide is for it. Returns how many were added.
        /// </summary>
        internal int CopyHidesFrom(RecipeBuilderRecipe recipe, IList<UMATextRecipe> sources)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset)))
            {
                SetStatus("The recipe is not saved yet: press Process first, so the mesh hides have a recipe to go on.");
                return 0;
            }
            var named = new List<string>();
            foreach (UMATextRecipe source in sources ?? new List<UMATextRecipe>())
            {
                if (source != null && source != asset && !named.Contains(source.name)) named.Add(source.name);
            }
            if (named.Count == 0)
            {
                SetStatus("Drop another recipe: '" + asset.name + "' has its own mesh hides already.");
                return 0;
            }
            List<MeshHideAsset> hides = HidesToCopy(recipe, sources);
            string from = named.Count == 1 ? "'" + named[0] + "'" : named.Count + " recipes";
            if (hides.Count == 0)
            {
                SetStatus(from + (named.Count == 1 ? " has" : " have") + " no Mesh Hide Asset that '" + asset.name + "' does not have already. Nothing was changed.");
                return 0;
            }
            if (asset.MeshHideAssets == null) asset.MeshHideAssets = new List<MeshHideAsset>();
            foreach (MeshHideAsset hide in hides)
            {
                asset.MeshHideAssets.Add(hide);
                if (asset.declinedMeshHideSlots != null) asset.declinedMeshHideSlots.Remove(UMAMeshHideAutoGenerator.BaseSlotName(hide.AssetSlotName));
            }
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            AfterHideListChanged(recipe);
            SetStatus((hides.Count == 1 ? "1 Mesh Hide Asset was" : hides.Count + " Mesh Hide Assets were") + " copied from " + from + " to '" + asset.name +
                      "' and the recipe was saved. They are shared with " + (named.Count == 1 ? "that recipe" : "those recipes") + ": use Clone on one to change it for this recipe only.");
            return hides.Count;
        }

        /// <summary>
        /// True when a Mesh Hide Asset was made for a recipe: the recipe's name is noted on it
        /// (<see cref="MeshHideAsset.madeForRecipes"/>), or, for a hide made before that was noted, its file is
        /// named after the recipe ("&lt;recipe&gt;_&lt;slot label&gt;"), in whatever folder it is.
        /// </summary>
        internal static bool IsMadeFor(MeshHideAsset hide, string recipeName, string hideFileName)
        {
            if (hide == null || string.IsNullOrEmpty(recipeName)) return false;
            if (hide.IsMadeFor(recipeName)) return true;
            return !string.IsNullOrEmpty(hideFileName) && hideFileName.StartsWith(recipeName + "_", StringComparison.Ordinal);
        }

        /// <summary>
        /// The Mesh Hide Assets among <paramref name="candidates"/> that were made for a recipe
        /// (<see cref="IsMadeFor"/>) and that it does not have, by name.
        /// </summary>
        internal static List<MeshHideAsset> HidesMadeFor(UMAWardrobeRecipe asset, IEnumerable<MeshHideAsset> candidates)
        {
            var found = new List<MeshHideAsset>();
            if (asset == null || candidates == null) return found;
            foreach (MeshHideAsset hide in candidates)
            {
                if (hide == null || found.Contains(hide)) continue;
                if (asset.MeshHideAssets != null && asset.MeshHideAssets.Contains(hide)) continue;
                string path = AssetDatabase.GetAssetPath(hide);
                string file = string.IsNullOrEmpty(path) ? hide.name : System.IO.Path.GetFileNameWithoutExtension(path);
                if (IsMadeFor(hide, asset.name, file)) found.Add(hide);
            }
            found.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return found;
        }

        /// <summary>The Mesh Hide Assets of the whole project that were made for a saved recipe and that it does not have.</summary>
        internal List<MeshHideAsset> FindHidesMadeFor(RecipeBuilderRecipe recipe)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            var all = new List<MeshHideAsset>();
            if (asset == null) return all;
            foreach (string guid in AssetDatabase.FindAssets("t:MeshHideAsset"))
            {
                var hide = AssetDatabase.LoadAssetAtPath<MeshHideAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (hide != null) all.Add(hide);
            }
            return HidesMadeFor(asset, all);
        }

        /// <summary>
        /// Puts Mesh Hide Assets that were made for a saved recipe back on it and saves it. The recipe's name is
        /// noted on a hide that was found by its file name alone, so it is found by the note from then on. A body
        /// slot whose shared hide was removed before is no longer kept off when one of the hides is for it.
        /// Returns how many were added.
        /// </summary>
        internal int AddFoundHides(RecipeBuilderRecipe recipe, IList<MeshHideAsset> hides)
        {
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            if (asset == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset)) || hides == null) return 0;
            if (asset.MeshHideAssets == null) asset.MeshHideAssets = new List<MeshHideAsset>();
            var names = new List<string>();
            foreach (MeshHideAsset hide in hides)
            {
                if (hide == null || asset.MeshHideAssets.Contains(hide)) continue;
                asset.MeshHideAssets.Add(hide);
                if (asset.declinedMeshHideSlots != null) asset.declinedMeshHideSlots.Remove(UMAMeshHideAutoGenerator.BaseSlotName(hide.AssetSlotName));
                if (hide.AddMadeFor(asset.name))
                {
                    EditorUtility.SetDirty(hide);
                    AssetDatabase.SaveAssetIfDirty(hide);
                }
                names.Add("'" + hide.name + "'");
            }
            if (names.Count == 0) return 0;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            AfterHideListChanged(recipe);
            SetStatus((names.Count == 1 ? "The Mesh Hide Asset " + names[0] + " was" : names.Count + " Mesh Hide Assets (" + string.Join(", ", names) + ") were") +
                      " put back on '" + asset.name + "' and the recipe was saved.");
            return names.Count;
        }

        // The menu of "Find mesh hides by recipe": the hides made for the recipe that are not on it.
        private void ShowFindHidesMenu(RecipeBuilderRecipe recipe, VisualElement anchor)
        {
            List<MeshHideAsset> found = FindHidesMadeFor(recipe);
            if (found.Count == 0)
            {
                SetStatus("No Mesh Hide Asset made for '" + recipe.name + "' was found that the recipe does not have already.");
                return;
            }
            var menu = new GenericMenu();
            if (found.Count > 1)
            {
                menu.AddItem(new GUIContent("Add all " + found.Count), false, () => AddFoundHides(recipe, found));
                menu.AddSeparator(string.Empty);
            }
            foreach (MeshHideAsset hide in found)
            {
                MeshHideAsset current = hide;
                string label = UMAMeshHideAutoGenerator.SlotLabel(UMAMeshHideAutoGenerator.SlotOf(current));
                string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(current)).Replace('\\', '/');
                menu.AddItem(new GUIContent(MenuName(current.name) + "  (" + (label.Length > 0 ? label : current.AssetSlotName) + ", " + current.HiddenCount + " hidden, in " + MenuName(System.IO.Path.GetFileName(folder)) + ")"),
                             false, () => AddFoundHides(recipe, new[] { current }));
            }
            menu.DropDown(anchor.worldBound);
        }

        // The recipes of a drag over the Mesh hides box: recipe assets from the Project window, or the saved
        // recipes of rows dragged in this window.
        private List<UMATextRecipe> DraggedRecipeAssets()
        {
            var recipes = new List<UMATextRecipe>();
            foreach (Object dragged in DragAndDrop.objectReferences ?? new Object[0])
            {
                if (dragged is UMATextRecipe recipe && !recipes.Contains(recipe)) recipes.Add(recipe);
            }
            DragPayload payload = recipes.Count == 0 ? CurrentDrag() : null;
            if (payload != null)
            {
                foreach (RecipeBuilderRecipe row in payload.recipes)
                {
                    if (row != null && row.asset != null && !recipes.Contains(row.asset)) recipes.Add(row.asset);
                }
            }
            return recipes;
        }

        // "Drop recipe here to copy mesh hides", at the foot of the Mesh hides box.
        private void AddCopyHidesDrop(VisualElement box, RecipeBuilderRecipe recipe)
        {
            Label drop = Text("Drop recipe here to copy mesh hides", "rb-new-recipe");
            drop.name = "copyHidesDrop";
            drop.AddToClassList("rb-copy-hides");
            bool saved = recipe.asset != null;
            drop.tooltip = saved
                ? "Drag a wardrobe recipe here from the Project window: its Mesh Hide Assets are put on this recipe as well, and this recipe is saved. " +
                  "No new files are made, so the hides are shared with that recipe; Clone gives this recipe a copy of its own. Hides this recipe has already are skipped."
                : "The recipe is not saved yet: press Process first, so the mesh hides have a recipe to go on.";
            drop.SetEnabled(saved);
            box.Add(drop);
            if (!saved) return;
            drop.RegisterCallback<DragUpdatedEvent>(e =>
            {
                List<UMATextRecipe> sources = DraggedRecipeAssets();
                sources.Remove(recipe.asset);
                if (sources.Count == 0) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                drop.AddToClassList("hover");
                e.StopPropagation();
            });
            drop.RegisterCallback<DragLeaveEvent>(e => drop.RemoveFromClassList("hover"));
            drop.RegisterCallback<DragExitedEvent>(e => drop.RemoveFromClassList("hover"));
            drop.RegisterCallback<DragPerformEvent>(e =>
            {
                drop.RemoveFromClassList("hover");
                List<UMATextRecipe> sources = DraggedRecipeAssets();
                if (sources.Count == 0) return;
                DragAndDrop.AcceptDrag();
                activeDrag = null;
                e.StopPropagation();
                CopyHidesFrom(recipe, sources);
            });
        }

        // The mesh hides ticked Ignore, each with the recipe it is ignored on. For testing only: they are left out
        // of the recipe on the test avatars and never written to the recipe asset. Nothing is ignored to start with.
        [NonSerialized] private readonly List<KeyValuePair<RecipeBuilderRecipe, MeshHideAsset>> ignoredHides = new List<KeyValuePair<RecipeBuilderRecipe, MeshHideAsset>>();

        /// <summary>True when the hide is ticked Ignore on this recipe: the test avatars wear the recipe without it.</summary>
        internal bool IsHideIgnored(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            return recipe != null && hide != null && ignoredHides.Exists(e => e.Key == recipe && e.Value == hide);
        }

        /// <summary>
        /// Ignores a Mesh Hide Asset of a recipe on the test avatars, or includes it again, and builds the avatars
        /// again when the recipe is on them. For testing only: the recipe asset is not changed, and Process writes
        /// the recipe with all its hides. Returns true when the avatars were built again.
        /// </summary>
        internal bool SetHideIgnored(RecipeBuilderRecipe recipe, MeshHideAsset hide, bool ignore)
        {
            if (recipe == null || hide == null || IsHideIgnored(recipe, hide) == ignore) return false;
            // Recipes of an earlier scan and hides that were deleted are forgotten.
            ignoredHides.RemoveAll(e => e.Value == null || !plan.recipes.Contains(e.Key) || (e.Key == recipe && e.Value == hide));
            if (ignore) ignoredHides.Add(new KeyValuePair<RecipeBuilderRecipe, MeshHideAsset>(recipe, hide));
            bool rebuilt = IsTested(recipe) && !Application.isPlaying && Test(recipe, false);
            string what = "'" + hide.name + "' is " + (ignore ? "ignored on" : "included again on") + " '" + recipe.name + "'";
            SetStatus(rebuilt ? what + " and the test avatars were built again. For testing only: the recipe is not changed."
                : Application.isPlaying && IsTested(recipe) ? what + ". Leave Play mode and test the recipe again to see it."
                : what + ". Press Test on avatars to see it. For testing only: the recipe is not changed.");
            if (detail != null) RefreshDetail();
            return rebuilt;
        }

        /// <summary>Takes the hides ticked Ignore on a recipe off the copy of it that the test avatars wear.</summary>
        internal void ApplyIgnoredHides(RecipeBuilderRecipe recipe, UMAWardrobeRecipe preview)
        {
            if (recipe == null || preview == null || preview.MeshHideAssets == null || ignoredHides.Count == 0) return;
            preview.MeshHideAssets.RemoveAll(h => IsHideIgnored(recipe, h));
        }

        /// <summary>Shows a Mesh Hide Asset in the Project window (a click on its row).</summary>
        internal void PingHide(MeshHideAsset hide)
        {
            if (hide == null) return;
            lastPinged = hide;
            EditorGUIUtility.PingObject(hide);
        }

        /// <summary>The Mesh Hide Asset a row click showed last (for tests).</summary>
        internal MeshHideAsset lastPinged;

        /// <summary>One race in the Convert to dialog of a Mesh Hide Asset.</summary>
        internal sealed class ConvertHideChoice
        {
            public string race;
            /// <summary>True when the bodies are matched by where they lie, as their UV layouts differ.</summary>
            public bool bySurface;
            /// <summary>True when the recipe is for the race (after Process).</summary>
            public bool ofRecipe;
            /// <summary>Triangles the conversion hides on the race's body with the strategy asked about.</summary>
            public int hidden;
            /// <summary>"Hands 310 of 3,900 triangles", or why nothing comes of it.</summary>
            public string note;
        }

        // The slot a hide's flags were made for (a baked copy when it names one), and a race whose body has it:
        // one of the recipe's when there is one.
        private RaceData HideSource(RecipeBuilderRecipe recipe, MeshHideAsset hide, out SlotDataAsset slot)
        {
            slot = hide.asset;
            if (slot == null) slot = UMAMeshHideAutoGenerator.SlotOf(hide);
            if (slot == null) return null;
            var names = new List<string>(plan.RacesAfterProcess(recipe));
            foreach (string other in plan.Races.AllRaceNames())
            {
                if (!names.Contains(other)) names.Add(other);
            }
            // A hide that names a race's baked copy is that race's.
            foreach (string raceName in names)
            {
                if (!string.IsNullOrEmpty(raceName) && hide.AssetSlotName.EndsWith("_baked_" + raceName, StringComparison.Ordinal)) return plan.Races.Find(raceName);
            }
            foreach (string raceName in names)
            {
                RaceData race = string.IsNullOrEmpty(raceName) ? null : plan.Races.Find(raceName);
                if (race != null && UMAMeshHideUVConverter.HasSlot(race, slot.slotName)) return race;
            }
            return null;
        }

        // Pairs of bodies put in one pose for the surface match, by "race\trace"; null for a pair that cannot be.
        // Kept while one Convert to dialog is open: placing a pair builds a character.
        private readonly Dictionary<string, UMAMeshHideSurfaceConverter.Placement> hidePlacements = new Dictionary<string, UMAMeshHideSurfaceConverter.Placement>();

        /// <summary>Forgets the placed bodies, so the next conversion sees the races and rig profiles as they are now.</summary>
        internal void ClearHidePlacements()
        {
            hidePlacements.Clear();
            hideMatches.Clear();
            hideMatchProblems.Clear();
        }

        // What the surface match found for a hide on a race: it does not depend on the strategy, so the dialog
        // can show all three without matching again.
        private readonly Dictionary<(MeshHideAsset, string), List<UMAMeshHideSurfaceConverter.Match>> hideMatches = new Dictionary<(MeshHideAsset, string), List<UMAMeshHideSurfaceConverter.Match>>();
        private readonly Dictionary<(MeshHideAsset, string), string> hideMatchProblems = new Dictionary<(MeshHideAsset, string), string>();

        // What converting a hide to one race gives: by texture coordinates when the two bodies share a UV layout,
        // else by where the bodies lie (a UMA 3 body and the UMA 2 body it replaces). Nothing is saved.
        private List<UMAMeshHideUVConverter.SlotResult> ConvertFor(MeshHideAsset hide, SlotDataAsset sourceSlot, RaceData sourceRace, RaceData race,
            MeshHideAsset.TriangleHideStrategy strategy, out string problem, out bool bySurface)
        {
            bySurface = false;
            List<UMAMeshHideUVConverter.SlotResult> results = UMAMeshHideUVConverter.Convert(hide, sourceSlot, sourceRace, race, strategy, out problem);
            if (problem == null || sourceRace == null || sourceRace == race) return results;
            string key = sourceRace.raceName + "\t" + race.raceName;
            if (!hidePlacements.TryGetValue(key, out UMAMeshHideSurfaceConverter.Placement placement))
            {
                UMAMeshHideSurfaceConverter.TryPlace(sourceRace, race, out placement, out _);
                hidePlacements[key] = placement;
            }
            // Neither way: the texture's reason stands.
            if (placement == null) return results;
            bySurface = true;
            var matchKey = (hide, key);
            if (!hideMatches.TryGetValue(matchKey, out List<UMAMeshHideSurfaceConverter.Match> matches))
            {
                matches = UMAMeshHideSurfaceConverter.FindMatches(hide, sourceSlot, placement, race, out string matchProblem);
                hideMatches[matchKey] = matches;
                hideMatchProblems[matchKey] = matchProblem;
            }
            problem = hideMatchProblems[matchKey];
            return UMAMeshHideSurfaceConverter.Apply(matches, strategy);
        }

        // True when the hide hides triangles on the race's body as it is: nothing to convert for that race.
        private static bool ActsOn(MeshHideAsset hide, RaceData race)
        {
            string name = hide.AssetSlotName;
            if (string.IsNullOrEmpty(name)) return false;
            if (name.EndsWith("_baked_" + race.raceName, StringComparison.Ordinal)) return true;
            // A hide that names a base slot follows it into every race's body.
            return name == UMAMeshHideAutoGenerator.BaseSlotName(name) && UMAMeshHideUVConverter.HasSlot(race, name);
        }

        /// <summary>
        /// The races a Mesh Hide Asset can be converted to: every race in the Global Library whose body has the UV
        /// layout of the hide's slot, or can be put in one pose with the hide's own race (a UMA 3 race and the
        /// UMA 2 race it replaces), and that the hide does not act on already. The recipe's own races come first.
        /// Each says what the conversion would hide with <paramref name="strategy"/>. Nothing is saved.
        /// </summary>
        internal List<ConvertHideChoice> ConvertHideChoices(RecipeBuilderRecipe recipe, MeshHideAsset hide, MeshHideAsset.TriangleHideStrategy strategy)
        {
            var choices = new List<ConvertHideChoice>();
            if (recipe == null || hide == null) return choices;
            RaceData sourceRace = HideSource(recipe, hide, out SlotDataAsset sourceSlot);
            if (sourceSlot == null) return choices;
            List<string> own = plan.RacesAfterProcess(recipe);
            var names = new List<string>(own);
            foreach (string other in plan.Races.AllRaceNames())
            {
                if (!names.Contains(other)) names.Add(other);
            }
            foreach (string raceName in names)
            {
                RaceData race = string.IsNullOrEmpty(raceName) ? null : plan.Races.Find(raceName);
                if (race == null || ActsOn(hide, race)) continue;
                List<UMAMeshHideUVConverter.SlotResult> results = ConvertFor(hide, sourceSlot, sourceRace, race, strategy, out string problem, out bool bySurface);
                if (problem != null) continue;
                var parts = new List<string>();
                int hidden = 0;
                foreach (UMAMeshHideUVConverter.SlotResult result in results)
                {
                    hidden += result.Hidden;
                    string label = UMAMeshHideAutoGenerator.SlotLabel(result.Slot);
                    parts.Add((label.Length > 0 ? label : result.Slot.slotName) + " " + result.Hidden.ToString("N0") + " of " + result.Total.ToString("N0") + " triangles");
                }
                choices.Add(new ConvertHideChoice
                {
                    race = raceName, ofRecipe = own.Contains(raceName), hidden = hidden, bySurface = bySurface,
                    note = (parts.Count > 0 ? string.Join(", ", parts) : "nothing to hide: no triangle of its body lies where the hidden ones do") +
                           (bySurface ? "  -  matched by position" : string.Empty) +
                           (own.Contains(raceName) ? string.Empty : "  -  not a race of this recipe"),
                });
            }
            return choices;
        }

        /// <summary>
        /// Makes Mesh Hide Assets for other races from one of a saved recipe's (<see cref="UMAMeshHideUVConverter"/>,
        /// or <see cref="UMAMeshHideSurfaceConverter"/> for a body with another UV layout),
        /// saves them in the recipe's folder, adds them to the recipe and saves the recipe. A hide of the recipe's
        /// own for the same slot is written over, unless it is locked. Returns the hides made or updated.
        /// </summary>
        internal List<MeshHideAsset> ConvertHide(RecipeBuilderRecipe recipe, MeshHideAsset hide, IList<string> races, MeshHideAsset.TriangleHideStrategy strategy)
        {
            var made = new List<MeshHideAsset>();
            UMAWardrobeRecipe asset = recipe != null ? recipe.asset : null;
            string recipePath = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            if (hide == null || races == null) return made;
            if (string.IsNullOrEmpty(recipePath))
            {
                SetStatus("The recipe is not saved yet: press Process first, so the new Mesh Hide Assets have a recipe to go on and a folder to be saved in.");
                return made;
            }
            RaceData sourceRace = HideSource(recipe, hide, out SlotDataAsset sourceSlot);
            if (sourceSlot == null)
            {
                SetStatus("'" + hide.name + "' cannot be converted: its slot '" + hide.AssetSlotName + "' is not in the Global Library.");
                return made;
            }
            string folder = System.IO.Path.GetDirectoryName(recipePath).Replace('\\', '/');
            var notes = new List<string>();
            foreach (string raceName in races)
            {
                RaceData race = string.IsNullOrEmpty(raceName) ? null : plan.Races.Find(raceName);
                if (race == null) continue;
                List<UMAMeshHideUVConverter.SlotResult> results = ConvertFor(hide, sourceSlot, sourceRace, race, strategy, out string problem, out _);
                if (problem != null)
                {
                    notes.Add(raceName + ": nothing made, " + problem);
                    continue;
                }
                if (results.Count == 0)
                {
                    notes.Add(raceName + ": nothing to hide");
                    continue;
                }
                foreach (UMAMeshHideUVConverter.SlotResult result in results)
                {
                    SlotDataAsset slot = result.Slot;
                    MeshHideAsset target = asset.MeshHideAssets != null
                        ? asset.MeshHideAssets.Find(h => h != null && h != hide && IsOwnHide(asset, h) && h.AssetSlotName == slot.slotName)
                        : null;
                    if (made.Contains(target))
                    {
                        // Two of the races build from the same slot: the hide made for the first is the second's too.
                        notes.Add(raceName + ": '" + target.name + "' acts on its body too");
                        continue;
                    }
                    if (target != null && target.autoGenerationLocked)
                    {
                        notes.Add(raceName + ": '" + target.name + "' is locked and was left as it is");
                        continue;
                    }
                    bool isNew = target == null;
                    if (isNew) target = CreateInstance<MeshHideAsset>();
                    target.asset = slot;
                    target.SaveSelectionForLOD(result.Flags, 0);
                    target.UpdateEditorHashAndUVMaskFromFlags(slot);
                    target.AddMadeFor(asset.name);
                    if (isNew)
                    {
                        // Written complete: a hide filled in after its file was made can come back empty.
                        string path = UMAMeshHideAutoGenerator.GetHidePath(asset, slot, true);
                        if (path == null || AssetDatabase.LoadMainAssetAtPath(path) != null)
                        {
                            string label = UMAMeshHideAutoGenerator.SlotLabel(slot);
                            string file = asset.name + "_" + label + "_" + raceName;
                            foreach (char invalid in System.IO.Path.GetInvalidFileNameChars()) file = file.Replace(invalid, '_');
                            path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + file + ".asset");
                        }
                        AssetDatabase.CreateAsset(target, path);
                    }
                    else
                    {
                        EditorUtility.SetDirty(target);
                        AssetDatabase.SaveAssetIfDirty(target);
                    }
                    made.Add(target);
                    notes.Add(raceName + ": '" + target.name + "' " + (isNew ? "made" : "updated") + ", " + result.Hidden.ToString("N0") + " of " + result.Total.ToString("N0") + " triangles hidden");
                }
            }
            if (made.Count > 0)
            {
                if (asset.MeshHideAssets == null) asset.MeshHideAssets = new List<MeshHideAsset>();
                foreach (MeshHideAsset target in made)
                {
                    if (!asset.MeshHideAssets.Contains(target)) asset.MeshHideAssets.Add(target);
                }
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                AfterHideListChanged(recipe);
            }
            ClearHidePlacements();
            SetStatus((made.Count > 0 ? "Converted '" + hide.name + "' (" + strategy + ") and saved '" + asset.name + "'. " : "'" + hide.name + "' was not converted. ") + string.Join("; ", notes) + ".");
            return made;
        }

        // A recipe's hides changed: show it, and on the avatars when the recipe is tested.
        private void AfterHideListChanged(RecipeBuilderRecipe recipe)
        {
            if (IsTested(recipe) && !Application.isPlaying) Test(recipe, false);
            RefreshDetail();
            tree.RefreshItems();
        }

        // Why a recipe's mesh hides cannot be made or edited right now, or null when they can.
        private string MeshHideBlocker(RecipeBuilderRecipe recipe, List<DynamicCharacterAvatar> wearers)
        {
            return recipe.asset == null ? "The recipe is not saved yet: press Process first, so a Mesh Hide Asset has a recipe to go on and a folder to be saved in."
                : Application.isPlaying ? "Leave Play mode first."
                : wearers.Count == 0 ? "Add a test avatar that can wear this recipe: a Mesh Hide Asset is edited on it."
                : null;
        }

        // ", of the body of HumanFemale2": the races of the recipe whose body has the slot a hide acts on.
        private string HideRaceNote(RecipeBuilderRecipe recipe, MeshHideAsset hide)
        {
            string slotName = UMAMeshHideAutoGenerator.BaseSlotName(hide.AssetSlotName);
            List<string> races = plan.RacesAfterProcess(recipe).FindAll(r => !string.IsNullOrEmpty(r) && BaseSlots(r).Contains(slotName));
            return races.Count > 0 ? ", of the body of " + string.Join(", ", races) : string.Empty;
        }

        /// <summary>
        /// The races a Mesh Hide Asset acts on, by the slot it names: a race's baked copy is that race only; a base
        /// slot is every race whose body has it or a baked copy of it. The recipe's races (after Process) when it
        /// acts on one of them (<paramref name="ofRecipe"/> true), else those of the Global Library.
        /// </summary>
        internal List<string> HideAffectsRaces(RecipeBuilderRecipe recipe, string slotName, out bool ofRecipe)
        {
            var result = new List<string>();
            ofRecipe = true;
            if (string.IsNullOrEmpty(slotName)) return result;
            foreach (string raceName in plan.RacesAfterProcess(recipe))
            {
                if (!string.IsNullOrEmpty(raceName) && !result.Contains(raceName) && HideActsOnRace(slotName, raceName)) result.Add(raceName);
            }
            if (result.Count > 0) return result;
            ofRecipe = false;
            List<string> all;
            try { all = plan.Races.AllRaceNames(); }
            catch (Exception) { return result; }
            foreach (string raceName in all)
            {
                if (!string.IsNullOrEmpty(raceName) && !result.Contains(raceName) && HideActsOnRace(slotName, raceName)) result.Add(raceName);
            }
            return result;
        }

        // True when a hide that names the slot acts on the race's body (see MeshHideAsset.FindMatchingSlot).
        private bool HideActsOnRace(string slotName, string raceName)
        {
            if (slotName.EndsWith("_baked_" + raceName, StringComparison.Ordinal)) return true;
            string baseName = UMAMeshHideAutoGenerator.BaseSlotName(slotName);
            // Another race's baked copy.
            if (baseName != slotName) return false;
            RaceData race = plan.Races.Find(raceName);
            return race != null && UMAMeshHideUVConverter.BodySlots(race).Exists(s => UMAMeshHideAutoGenerator.BaseSlotName(s.slotName) == baseName);
        }

        // The race column of a Mesh hides row: the short names of the races the hide acts on, the full names in
        // the tooltip. Dimmed when it acts on none of the recipe's races.
        private void AddHideRaceCell(VisualElement row, RecipeBuilderRecipe recipe, string slotName)
        {
            List<string> races = HideAffectsRaces(recipe, slotName, out bool ofRecipe);
            var none = new List<string>();
            Label cell = Text(races.Count == 0 ? "\u2014" : RacesShort(races, none, none), "rb-hide-race");
            cell.name = "hideRace";
            cell.EnableInClassList("rb-hide-race-other", races.Count == 0 || !ofRecipe);
            cell.tooltip = string.IsNullOrEmpty(slotName) ? "This Mesh Hide Asset names no slot, so it acts on no race."
                : races.Count == 0 ? "No race in the Global Library has the slot " + slotName + " in its body."
                : (ofRecipe ? "The race" + (races.Count == 1 ? " this hide acts on:" : "s this hide acts on:")
                            : "This hide acts on none of the recipe's races, only on:") + "\n" + RacesLong(races, none, none);
            row.Add(cell);
        }

        // The Mesh hides box of a recipe: its Mesh Hide Assets, each with Convert to (hides for other races from
        // it), Edit (one of its own) or Clone (one it shares with other recipes: the copy takes its place on the
        // recipe and is opened), and Add new. A click on a row shows the asset in the Project window.
        private void AddMeshHideSection(VisualElement parent, RecipeBuilderRecipe recipe)
        {
            UMAWardrobeRecipe asset = recipe.asset;
            List<MeshHideAsset> hides = HidesOf(recipe);
            List<DynamicCharacterAvatar> wearers = asset != null ? AvatarsFor(recipe) : new List<DynamicCharacterAvatar>();
            string blocked = MeshHideBlocker(recipe, wearers);

            var box = new VisualElement { name = "meshHides" };
            box.AddToClassList("rb-slot-box");
            parent.Add(box);
            var titleRow = Row(box, "rb-field-row");
            titleRow.Add(Text("Mesh hides", "rb-slot-title"));
            var add = new Button { text = "Add new", name = "addMeshHide" };
            add.tooltip = blocked ?? "Adds a Mesh Hide Asset of this recipe's own, saved in the recipe's folder, and opens it in the Mesh Hide Editor: worked out from what the recipe covers on a test avatar, or empty for one body slot of any of the recipe's races. 'Completely hidden, for' makes one that hides the whole body slot, without opening it. The recipe is saved. A hide for a race with no test avatar is made, and edited once an avatar of that race is added.";
            add.AddToClassList("rb-small-button");
            add.SetEnabled(blocked == null);
            add.clicked += () => ShowAddHideMenu(recipe, wearers, add);
            titleRow.Add(add);
            var copyFrom = new Button { text = "Copy from\u2026", name = "copyHidesFrom" };
            copyFrom.tooltip = asset == null ? "The recipe is not saved yet: press Process first, so the mesh hides have a recipe to go on."
                : "Lists the recipes of the list that have a Mesh Hide Asset this recipe does not have. Choosing one puts its mesh hides on this recipe as well and saves this recipe. " +
                  "No new files are made, so the hides are shared with that recipe; Clone gives this recipe a copy of its own.";
            copyFrom.AddToClassList("rb-small-button");
            copyFrom.SetEnabled(asset != null);
            copyFrom.clicked += () => ShowCopyHidesMenu(recipe, copyFrom);
            titleRow.Add(copyFrom);
            var findHides = new Button { text = "Find mesh hides by recipe", name = "findHides" };
            findHides.tooltip = asset == null ? "The recipe is not saved yet: press Process first, so the mesh hides have a recipe to go on."
                : "Looks through the whole project for Mesh Hide Assets that were made for this recipe and are not on it: those that have the recipe noted on them (Made For Recipes, in their Inspector), " +
                  "and older ones whose file is named after the recipe. Choose one, or all, to put them back on the recipe. The recipe is saved.";
            findHides.AddToClassList("rb-small-button");
            findHides.SetEnabled(asset != null);
            findHides.clicked += () => ShowFindHidesMenu(recipe, findHides);
            titleRow.Add(findHides);

            if (blocked != null) box.Add(Text(blocked, "rb-detail-note"));
            if (hides.Count == 0)
            {
                box.Add(Text("This recipe has no Mesh Hide Asset: the body under it is not hidden.", "rb-detail-note"));
            }
            if (asset != null && asset.declinedMeshHideSlots != null)
            {
                foreach (string declined in new List<string>(asset.declinedMeshHideSlots))
                {
                    string slotName = declined;
                    if (hides.Exists(h => IsOwnHide(asset, h) && UMAMeshHideAutoGenerator.BaseSlotName(h.AssetSlotName) == slotName)) continue;
                    SlotDataAsset slotAsset = UMAAssetIndexer.Instance != null ? UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(slotName) : null;
                    string slotLabel = UMAMeshHideAutoGenerator.SlotLabel(slotAsset);
                    var removedRow = Row(box, "rb-field-row");
                    removedRow.name = "removedHideRow";
                    removedRow.Add(Text(slotLabel.Length > 0 ? slotLabel : slotName, "rb-hide-label"));
                    AddHideRaceCell(removedRow, recipe, slotName);
                    Label what = Text("removed: no shared mesh hide", "rb-grow");
                    what.AddToClassList("rb-hide-info");
                    what.tooltip = "The shared Mesh Hide Asset for " + slotName + " was removed from this recipe. Process and the Global Library do not add it again.";
                    removedRow.Add(what);
                    var restore = new Button(() => RestoreHideSlot(recipe, slotName)) { text = "Restore", name = "restoreHide", tooltip = "Puts the shared Mesh Hide Asset for this body slot back on the recipe. The recipe is saved." };
                    restore.AddToClassList("rb-small-button");
                    removedRow.Add(restore);
                }
            }
            foreach (MeshHideAsset hide in hides)
            {
                MeshHideAsset current = hide;
                bool own = IsOwnHide(asset, current);
                bool pending = asset.MeshHideAssets == null || !asset.MeshHideAssets.Contains(current);
                string label = UMAMeshHideAutoGenerator.SlotLabel(UMAMeshHideAutoGenerator.SlotOf(current));
                var row = Row(box, "rb-field-row");
                row.name = "meshHideRow";
                row.AddToClassList("rb-hide-row");
                // A click on the row (not on one of its buttons) shows the asset.
                row.RegisterCallback<ClickEvent>(e =>
                {
                    for (VisualElement at = e.target as VisualElement; at != null && at != row; at = at.parent)
                    {
                        if (at is Button || at is Toggle) return;
                    }
                    PingHide(current);
                });
                row.Add(Text(label.Length > 0 ? label : current.AssetSlotName, "rb-hide-label"));
                AddHideRaceCell(row, recipe, current.AssetSlotName);
                Label name = Text(current.name, "rb-grow");
                name.tooltip = AssetDatabase.GetAssetPath(current) + "\nActs on the slot " + current.AssetSlotName + HideRaceNote(recipe, current) +
                               ".\nClick the row to show it in the Project window.";
                row.Add(name);
                row.Add(Text(current.HiddenCount + " hidden" + (pending ? "  ·  added by Process" : own ? string.Empty : "  ·  shared"), "rb-hide-info"));
                bool ignored = IsHideIgnored(recipe, current);
                row.EnableInClassList("rb-hide-ignored", ignored);
                var ignore = new Toggle("Ignore") { name = "ignoreHide" };
                ignore.SetValueWithoutNotify(ignored);
                ignore.AddToClassList("rb-hide-ignore");
                ignore.tooltip = "Ticked: the test avatars wear this recipe without this Mesh Hide Asset, so the body it hides shows again. " +
                                 "The avatars are built again when you change it. For testing only: the recipe is not changed, and Process writes it with all its mesh hides.";
                ignore.RegisterValueChangedCallback(e => SetHideIgnored(recipe, current, e.newValue));
                row.Add(ignore);
                var convert = new Button(() => UMARecipeBuilderConvertHideWindow.Open(this, recipe, current))
                {
                    text = "Convert to",
                    name = "convertHide",
                    tooltip = "Makes Mesh Hide Assets for other races from this one, by matching triangles that lie in the same place of the texture, and adds them to the recipe. " +
                              "Opens a dialog to choose the races and how strictly triangles are matched.",
                };
                convert.AddToClassList("rb-small-button");
                convert.SetEnabled(!Application.isPlaying);
                row.Add(convert);
                var edit = new Button(() =>
                {
                    if (own) EditHide(recipe, current);
                    else CloneHideAndEdit(recipe, current);
                })
                {
                    text = own ? "Edit" : "Clone",
                    name = "editHide",
                    tooltip = blocked ?? (own
                        ? "Opens this Mesh Hide Asset, which is this recipe's own, in the Mesh Hide Editor on a test avatar."
                        : "Clone and edit. This Mesh Hide Asset is shared with other recipes: saves a copy in the recipe's folder, puts the copy on the recipe in place of this one and opens it in the Mesh Hide Editor, so a change shows on this recipe only. The recipe is saved.")
                };
                edit.AddToClassList("rb-small-button");
                edit.SetEnabled(blocked == null);
                row.Add(edit);
                var remove = new Button(() => RemoveHide(recipe, current))
                {
                    text = "\u00d7",
                    name = "removeHide",
                    tooltip = (pending ? "Keeps this shared Mesh Hide Asset off the recipe: Process and the Global Library will not add it."
                        : own ? "Takes this Mesh Hide Asset off the recipe. The asset file stays in the recipe's folder."
                        : "Takes this shared Mesh Hide Asset off the recipe, and keeps it off.") + " The recipe is saved."
                };
                remove.AddToClassList("rb-small-button");
                row.Add(remove);
            }
            AddCopyHidesDrop(box, recipe);
        }

        /// <summary>One entry under "Empty, for" in the Add new menu of the Mesh hides box: a body slot of one race.</summary>
        internal sealed class EmptyHideChoice
        {
            public string race;
            public UMAMeshHideAutoGenerator.BodySlot body;
            /// <summary>True when the recipe has a Mesh Hide Asset of its own for the slot already: choosing it opens that one.</summary>
            public bool hasOne;
            /// <summary>The menu path: "Empty, for/HumanFemale/Torso  (FemaleTorso)".</summary>
            public string path;
        }

        /// <summary>
        /// The body slots an empty Mesh Hide Asset can be added for: every slot of the body of every race the
        /// recipe is for (after Process), race by race. Nothing is left out: a slot is a race's own, so the torso
        /// of one race is offered whatever the recipe has for another, and a slot the recipe has a hide of its
        /// own for is marked and opens that hide.
        /// </summary>
        internal List<EmptyHideChoice> EmptyHideChoices(RecipeBuilderRecipe recipe, List<DynamicCharacterAvatar> wearers)
        {
            var choices = new List<EmptyHideChoice>();
            List<MeshHideAsset> hides = HidesOf(recipe);
            var races = new List<RaceData>();
            // The races on the test avatars first: their bodies are taken as built.
            var built = new HashSet<RaceData>();
            foreach (DynamicCharacterAvatar dca in wearers ?? new List<DynamicCharacterAvatar>())
            {
                RaceData race = UMARigProfileAvatars.RaceOf(dca);
                if (race != null && !races.Contains(race))
                {
                    races.Add(race);
                    built.Add(race);
                }
            }
            foreach (string raceName in plan.RacesAfterProcess(recipe))
            {
                RaceData race = string.IsNullOrEmpty(raceName) ? null : plan.Races.Find(raceName);
                if (race != null && !races.Contains(race)) races.Add(race);
            }
            foreach (RaceData race in races)
            {
                var seen = new HashSet<SlotDataAsset>();
                foreach (UMAMeshHideAutoGenerator.BodySlot body in BodySlotsOf(race, built.Contains(race)))
                {
                    if (body.BaseSlot == null || !seen.Add(body.BaseSlot)) continue;
                    string slotName = body.BaseSlot.slotName;
                    string label = UMAMeshHideAutoGenerator.SlotLabel(body.BaseSlot);
                    bool hasOne = hides.Exists(h => IsOwnHide(recipe.asset, h) && UMAMeshHideAutoGenerator.BaseSlotName(h.AssetSlotName) == slotName);
                    choices.Add(new EmptyHideChoice
                    {
                        race = race.raceName, body = body, hasOne = hasOne,
                        path = "Empty, for/" + race.raceName + "/" + (label != slotName ? label + "  (" + slotName + ")" : slotName) + (hasOne ? "  -  has one: opens it" : string.Empty),
                    });
                }
            }
            return choices;
        }

        /// <summary>The menu path of a body slot under "Completely hidden, for": as under "Empty, for", and a slot the recipe has a hide for says that hide is changed.</summary>
        internal static string FullHidePath(EmptyHideChoice choice)
        {
            const string emptyGroup = "Empty, for/";
            const string hasOne = "  -  has one: opens it";
            string path = choice.path.StartsWith(emptyGroup, StringComparison.Ordinal) ? choice.path.Substring(emptyGroup.Length) : choice.path;
            if (path.EndsWith(hasOne, StringComparison.Ordinal)) path = path.Substring(0, path.Length - hasOne.Length);
            return "Completely hidden, for/" + path + (choice.hasOne ? "  -  has one: hides all of it" : string.Empty);
        }

        // A race's body slots: as a character of the race is built (a test avatar's race), or straight from the
        // race's base recipe, which needs no character and is enough to size an empty hide.
        private static List<UMAMeshHideAutoGenerator.BodySlot> BodySlotsOf(RaceData race, bool asBuilt)
        {
            if (asBuilt && UMARigRestPose.TryFromRace(race, out UMARigRestPose rig, out _))
            {
                List<UMAMeshHideAutoGenerator.BodySlot> fromCharacter = UMAMeshHideAutoGenerator.CollectBodySlots(race, rig);
                if (fromCharacter.Count > 0) return fromCharacter;
            }
            var result = new List<UMAMeshHideAutoGenerator.BodySlot>();
            UMAData.UMARecipe recipe = race.baseRaceRecipe != null ? race.baseRaceRecipe.GetCachedRecipe(true) : null;
            SlotData[] slots = recipe != null ? recipe.GetAllSlots() : null;
            for (int i = 0; slots != null && i < slots.Length; i++)
            {
                SlotDataAsset slot = slots[i] != null ? slots[i].asset : null;
                if (slot == null || UMAMeshData.IsNullOrEmptyMeshData(slot.meshData)) continue;
                int submeshCount = slot.meshData.submeshes != null ? slot.meshData.submeshes.Length : 0;
                var triangles = new int[submeshCount][];
                for (int s = 0; s < submeshCount; s++)
                {
                    triangles[s] = slot.meshData.submeshes[s] != null ? slot.meshData.submeshes[s].getManagedTriangles(0) : null;
                }
                result.Add(new UMAMeshHideAutoGenerator.BodySlot { BaseSlot = slot, BuiltSlotName = slot.slotName, Triangles = triangles });
            }
            return result;
        }

        // Add new: from what the recipe covers on a test avatar, or an empty or a completely hidden hide for one body slot of one of its races.
        private void ShowAddHideMenu(RecipeBuilderRecipe recipe, List<DynamicCharacterAvatar> wearers, VisualElement anchor)
        {
            var menu = new GenericMenu();
            foreach (DynamicCharacterAvatar dca in wearers)
            {
                DynamicCharacterAvatar current = dca;
                menu.AddItem(new GUIContent("From what the recipe covers on/" + current.name + "  (" + RaceOf(current) + ")"), false, () => CreateHideAndEdit(recipe, current));
            }
            foreach (EmptyHideChoice choice in EmptyHideChoices(recipe, wearers))
            {
                EmptyHideChoice current = choice;
                menu.AddItem(new GUIContent(current.path), false, () => AddEmptyHideAndEdit(recipe, current.body));
            }
            foreach (EmptyHideChoice choice in EmptyHideChoices(recipe, wearers))
            {
                EmptyHideChoice current = choice;
                menu.AddItem(new GUIContent(FullHidePath(current)), false, () => AddFullHide(recipe, current.body));
            }
            menu.DropDown(anchor.worldBound);
        }

        // --- add overlays ------------------------------------------------------------------------------

        private const string AddOverlaysTooltip = "Opens a list of the folder's overlays, with a filter and a preview of each. Tick one or more to put them on top of this slot's overlays.";

        /// <summary>The Add Overlays dialog that is open, if any (for tests).</summary>
        internal UMARecipeBuilderAddOverlaysWindow addOverlaysWindow;

        // Opens the Add Overlays dialog for a slot: to add overlays, or with replaceAt to replace the overlay at
        // that place of the slot. One at a time: an open one is closed first.
        private void ShowAddOverlays(RecipeBuilderSlot slot, int replaceAt = -1)
        {
            if (slot == null) return;
            if (addOverlaysWindow != null) addOverlaysWindow.Close();
            addOverlaysWindow = UMARecipeBuilderAddOverlaysWindow.Open(this, slot, replaceAt);
        }

        /// <summary>
        /// Builds the test avatars again with a recipe as it is now, when it is on them (and not in Play mode):
        /// a change to its overlays shows at once. Returns true when they were built again.
        /// </summary>
        internal bool RetestIfTested(RecipeBuilderRecipe recipe)
        {
            return recipe != null && IsTested(recipe) && !Application.isPlaying && Test(recipe, true);
        }

        private static string RebuiltNote(bool rebuilt)
        {
            return rebuilt ? " The test avatars were built again." : string.Empty;
        }

        /// <summary>
        /// Puts another overlay in the place of one of a slot's overlays. One the slot has already is refused.
        /// The test avatars are built again when the recipe is on them. Nothing is written before Process.
        /// </summary>
        internal bool ReplaceOverlay(RecipeBuilderSlot slot, int index, OverlayDataAsset overlay)
        {
            RecipeBuilderRecipe recipe = slot != null ? plan.RecipeOf(slot) : null;
            if (recipe == null || overlay == null || index < 0 || index >= slot.overlays.Count)
            {
                SetStatus("The overlay is no longer on a slot of the list: nothing was replaced.");
                return false;
            }
            if (slot.overlays.Contains(overlay)) return false;
            OverlayDataAsset was = slot.overlays[index];
            slot.overlays[index] = overlay;
            AfterEdit();
            bool rebuilt = RetestIfTested(recipe);
            SetStatus("'" + UMARecipeBuilderPlan.OverlayName(was) + "' was replaced with '" + UMARecipeBuilderPlan.OverlayName(overlay) + "' on '" +
                      (slot.slot != null ? UMARecipeBuilderPlan.SlotName(slot.slot) : "the slot") + "' of '" + recipe.name + "'." + RebuiltNote(rebuilt) + " Nothing is written before Process.");
            return true;
        }

        /// <summary>
        /// Puts overlays on top of a slot's overlays, in the order given. One the slot has already stays where
        /// it is. The test avatars are built again when the recipe is on them. Returns how many were added.
        /// Nothing is written before Process.
        /// </summary>
        internal int AddOverlays(RecipeBuilderSlot slot, IList<OverlayDataAsset> overlays)
        {
            RecipeBuilderRecipe recipe = slot != null ? plan.RecipeOf(slot) : null;
            if (recipe == null || overlays == null)
            {
                SetStatus("The slot is no longer in a recipe of the list: nothing was added.");
                return 0;
            }
            int added = 0;
            foreach (OverlayDataAsset overlay in overlays)
            {
                if (overlay == null || slot.overlays.Contains(overlay)) continue;
                plan.AddOverlay(slot, overlay);
                added++;
            }
            if (added == 0) return 0;
            AfterEdit();
            bool rebuilt = RetestIfTested(recipe);
            SetStatus((added == 1 ? "1 overlay was" : added + " overlays were") + " added to '" + (slot.slot != null ? UMARecipeBuilderPlan.SlotName(slot.slot) : "the slot") +
                      "' of '" + recipe.name + "'." + RebuiltNote(rebuilt) + " Nothing is written before Process.");
            return added;
        }

        // --- copy from another recipe ------------------------------------------------------------------

        /// <summary>One entry of a Copy from menu: a recipe of the list, or one slot of it.</summary>
        internal sealed class CopyChoice
        {
            public RecipeBuilderRecipe recipe;
            /// <summary>The slot whose overlays are copied. Null in the menu of the Mesh hides box.</summary>
            public RecipeBuilderSlot slot;
            /// <summary>How many mesh hides or overlays choosing it adds.</summary>
            public int count;
            /// <summary>The menu path: "Cleric/Female/ClericShirtF  (+3)".</summary>
            public string path;
        }

        // A name as one level of a menu path.
        private static string MenuName(string name)
        {
            return string.IsNullOrEmpty(name) ? "(no name)" : name.Replace('/', '\u2215');
        }

        // Every recipe of the list with the menu path of its set ("Cleric/Female/"), in the order of the list.
        private List<KeyValuePair<RecipeBuilderRecipe, string>> RecipesBySet()
        {
            var found = new List<KeyValuePair<RecipeBuilderRecipe, string>>();
            RecipeBuilderSet root = null;
            try { root = UMARecipeBuilderSets.Build(plan); }
            catch (Exception) { /* no sets: the recipes are listed flat */ }
            var open = new List<RecipeBuilderSet>();
            if (root != null) open.Add(root);
            for (int i = 0; i < open.Count; i++)
            {
                RecipeBuilderSet set = open[i];
                string prefix = string.Empty;
                foreach (string part in (set.path ?? string.Empty).Split('/'))
                {
                    if (part.Trim().Length > 0) prefix += MenuName(part.Trim()) + "/";
                }
                foreach (RecipeBuilderRecipe recipe in set.recipes)
                {
                    if (recipe != null && !found.Exists(f => f.Key == recipe)) found.Add(new KeyValuePair<RecipeBuilderRecipe, string>(recipe, prefix));
                }
                open.InsertRange(i + 1, set.children);
            }
            foreach (RecipeBuilderRecipe recipe in plan.recipes)
            {
                if (!found.Exists(f => f.Key == recipe)) found.Add(new KeyValuePair<RecipeBuilderRecipe, string>(recipe, string.Empty));
            }
            return found;
        }

        /// <summary>
        /// The recipes a saved recipe can copy mesh hides from: every other saved recipe of the list with a Mesh
        /// Hide Asset it does not have (<see cref="HidesToCopy"/>), by set.
        /// </summary>
        internal List<CopyChoice> CopyHideChoices(RecipeBuilderRecipe recipe)
        {
            var choices = new List<CopyChoice>();
            if (recipe == null || recipe.asset == null) return choices;
            foreach (KeyValuePair<RecipeBuilderRecipe, string> entry in RecipesBySet())
            {
                RecipeBuilderRecipe other = entry.Key;
                if (other == recipe || other.asset == null || other.asset == recipe.asset) continue;
                int count = HidesToCopy(recipe, new UMATextRecipe[] { other.asset }).Count;
                if (count == 0) continue;
                choices.Add(new CopyChoice { recipe = other, count = count, path = entry.Value + MenuName(other.name) + "  (+" + count + ")" });
            }
            return choices;
        }

        private void ShowCopyHidesMenu(RecipeBuilderRecipe recipe, VisualElement anchor)
        {
            var menu = new GenericMenu();
            List<CopyChoice> choices = CopyHideChoices(recipe);
            foreach (CopyChoice choice in choices)
            {
                CopyChoice current = choice;
                menu.AddItem(new GUIContent(current.path), false, () => CopyHidesFrom(recipe, new UMATextRecipe[] { current.recipe.asset }));
            }
            if (choices.Count == 0) menu.AddDisabledItem(new GUIContent("No other recipe of the list has a mesh hide this one does not have"));
            menu.DropDown(anchor.worldBound);
        }

        /// <summary>The overlays of a slot that another slot does not have yet, in the order they have on the first.</summary>
        internal static List<OverlayDataAsset> OverlaysToCopy(RecipeBuilderSlot slot, RecipeBuilderSlot source)
        {
            var found = new List<OverlayDataAsset>();
            if (slot == null || source == null || source == slot) return found;
            foreach (OverlayDataAsset overlay in source.overlays)
            {
                if (overlay != null && !slot.overlays.Contains(overlay) && !found.Contains(overlay)) found.Add(overlay);
            }
            return found;
        }

        /// <summary>
        /// The slots a slot can copy overlays from: every other slot of the list's recipes (those of its own
        /// recipe too) with an overlay it does not have, by set and recipe.
        /// </summary>
        internal List<CopyChoice> CopyOverlayChoices(RecipeBuilderSlot slot)
        {
            var choices = new List<CopyChoice>();
            if (slot == null) return choices;
            foreach (KeyValuePair<RecipeBuilderRecipe, string> entry in RecipesBySet())
            {
                RecipeBuilderRecipe other = entry.Key;
                foreach (RecipeBuilderSlot source in other.slots)
                {
                    int count = OverlaysToCopy(slot, source).Count;
                    if (count == 0) continue;
                    // A recipe with one slot is one entry; one with more has an entry for each.
                    string slotName = source.slot != null ? UMARecipeBuilderPlan.SlotName(source.slot) : "(missing slot)";
                    string path = entry.Value + MenuName(other.name) + (other.slots.Count > 1 ? "/" + MenuName(slotName) : string.Empty) + "  (+" + count + ")";
                    choices.Add(new CopyChoice { recipe = other, slot = source, count = count, path = path });
                }
            }
            return choices;
        }

        /// <summary>
        /// Adds the overlays of another slot that a slot does not have, on top of its own and in the order they
        /// have there. Its own overlays are left as they are. Returns how many were added. A change of the plan
        /// only: nothing is written before Process.
        /// </summary>
        internal int CopyOverlaysFrom(RecipeBuilderSlot slot, RecipeBuilderSlot source)
        {
            List<OverlayDataAsset> overlays = OverlaysToCopy(slot, source);
            foreach (OverlayDataAsset overlay in overlays) plan.AddOverlay(slot, overlay);
            return overlays.Count;
        }

        private void ShowCopyOverlaysMenu(RecipeBuilderRecipe recipe, RecipeBuilderSlot slot, VisualElement anchor)
        {
            var menu = new GenericMenu();
            List<CopyChoice> choices = CopyOverlayChoices(slot);
            foreach (CopyChoice choice in choices)
            {
                CopyChoice current = choice;
                menu.AddItem(new GUIContent(current.path), false, () =>
                {
                    int added = CopyOverlaysFrom(slot, current.slot);
                    AfterEdit();
                    bool rebuilt = RetestIfTested(recipe);
                    SetStatus((added == 1 ? "1 overlay was" : added + " overlays were") + " added from '" + current.recipe.name + "'." + RebuiltNote(rebuilt) + " Nothing is written before Process.");
                });
            }
            if (choices.Count == 0) menu.AddDisabledItem(new GUIContent("No other slot has an overlay this one does not have"));
            menu.DropDown(anchor.worldBound);
        }

        // --- drag and drop -----------------------------------------------------------------------------

        /// <summary>What a drag of these tree rows carries, or null when they cannot be dragged together.</summary>
        internal DragPayload BuildPayload(IEnumerable<int> ids)
        {
            if (ids == null) return null;
            var payload = new DragPayload();
            int kinds = 0;
            foreach (int id in ids)
            {
                Node node = NodeFor(id);
                if (node == null) return null;
                switch (node.kind)
                {
                    case NodeKind.Recipe: payload.recipes.Add(node.recipe); kinds |= 1; break;
                    case NodeKind.Slot: payload.slots.Add(node.slot); kinds |= 2; break;
                    case NodeKind.UnusedSlot: payload.unusedSlots.Add(node.slotAsset); kinds |= 2; break;
                    case NodeKind.Overlay: payload.overlays.Add(new KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>(node.slot, node.overlay)); kinds |= 4; break;
                    case NodeKind.UnusedOverlay: payload.overlays.Add(new KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>(null, node.overlay)); kinds |= 4; break;
                    default: return null;
                }
            }
            // One kind at a time: recipes, slots or overlays.
            return kinds == 1 || kinds == 2 || kinds == 4 ? payload : null;
        }

        // ---- Scrolling the list while dragging ----------------------------------------------------
        // A row dragged to a place that is out of view: the list has a strip along its top and one along its
        // bottom, and holding the dragged row over a strip scrolls the list that way. The strips only take the
        // pointer while one of the list's own rows is being dragged, so they never cover a row otherwise.

        private void AddDragScrollStrips()
        {
            dragScrollUp = MakeDragScrollStrip(-1);
            dragScrollDown = MakeDragScrollStrip(1);
            tree.hierarchy.Add(dragScrollUp);
            tree.hierarchy.Add(dragScrollDown);
            tree.RegisterCallback<DragUpdatedEvent>(e => SetDragScrollStripsActive(CurrentDrag() != null), TrickleDown.TrickleDown);
            tree.RegisterCallback<DragPerformEvent>(e => SetDragScrollStripsActive(false), TrickleDown.TrickleDown);
            tree.RegisterCallback<DragExitedEvent>(e => SetDragScrollStripsActive(false), TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<DragExitedEvent>(e => SetDragScrollStripsActive(false), TrickleDown.TrickleDown);
            // Keeps scrolling while the pointer is held still over a strip.
            tree.schedule.Execute(AdvanceDragScroll).Every(16);
        }

        private VisualElement MakeDragScrollStrip(int direction)
        {
            var strip = new VisualElement { name = direction < 0 ? "dragScrollUp" : "dragScrollDown", pickingMode = PickingMode.Ignore };
            strip.AddToClassList("rb-drag-scroll");
            strip.AddToClassList(direction < 0 ? "rb-drag-scroll--up" : "rb-drag-scroll--down");
            strip.style.height = DragScrollStripHeight;
            strip.RegisterCallback<DragEnterEvent>(e => BeginDragScroll(direction));
            strip.RegisterCallback<DragUpdatedEvent>(e =>
            {
                if (CurrentDrag() == null) return;
                BeginDragScroll(direction);
                AdvanceDragScroll();
                DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                e.StopPropagation();
            });
            strip.RegisterCallback<DragLeaveEvent>(e => EndDragScroll());
            strip.RegisterCallback<DragExitedEvent>(e => EndDragScroll());
            // A drop on a strip places nothing.
            strip.RegisterCallback<DragPerformEvent>(e => { EndDragScroll(); e.StopPropagation(); });
            // The pointer moving over a strip without a drag: the drag ended somewhere that did not say so.
            strip.RegisterCallback<PointerMoveEvent>(e => SetDragScrollStripsActive(false));
            return strip;
        }

        /// <summary>Shows the two strips and lets them take the pointer, or puts them away.</summary>
        internal void SetDragScrollStripsActive(bool active)
        {
            if (dragScrollUp == null || dragScrollDown == null) return;
            PickingMode mode = active ? PickingMode.Position : PickingMode.Ignore;
            if (dragScrollUp.pickingMode == mode) return;
            dragScrollUp.pickingMode = mode;
            dragScrollDown.pickingMode = mode;
            dragScrollUp.EnableInClassList("active", active);
            dragScrollDown.EnableInClassList("active", active);
            if (!active) EndDragScroll();
        }

        /// <summary>Starts scrolling the list: -1 up, 1 down. The strip of that side lights up.</summary>
        internal void BeginDragScroll(int direction)
        {
            if (dragScrollDirection != direction)
            {
                dragScrollDirection = direction;
                dragScrollTime = EditorApplication.timeSinceStartup;
            }
            if (dragScrollUp != null) dragScrollUp.EnableInClassList("hover", direction < 0);
            if (dragScrollDown != null) dragScrollDown.EnableInClassList("hover", direction > 0);
        }

        internal void EndDragScroll()
        {
            dragScrollDirection = 0;
            if (dragScrollUp != null) dragScrollUp.RemoveFromClassList("hover");
            if (dragScrollDown != null) dragScrollDown.RemoveFromClassList("hover");
        }

        // Scrolls by the time passed since the last call, so the speed is the same whether the calls come from
        // the drag's own events or from the timer.
        private void AdvanceDragScroll()
        {
            if (dragScrollDirection == 0) return;
            if (CurrentDrag() == null)
            {
                SetDragScrollStripsActive(false);
                return;
            }
            double now = EditorApplication.timeSinceStartup;
            float seconds = Mathf.Clamp((float)(now - dragScrollTime), 0f, 0.1f);
            dragScrollTime = now;
            ScrollTreeBy(dragScrollDirection * DragScrollSpeed * seconds);
        }

        /// <summary>Scrolls the list down by a number of pixels (up when negative), as far as it goes.</summary>
        /// <returns>True when the list moved.</returns>
        internal bool ScrollTreeBy(float pixels)
        {
            ScrollView scroller = tree != null ? tree.Q<ScrollView>() : null;
            if (scroller == null) return false;
            Vector2 offset = scroller.scrollOffset;
            float max = Mathf.Max(0f, scroller.verticalScroller.highValue);
            float y = Mathf.Clamp(offset.y + pixels, 0f, max);
            if (Mathf.Approximately(y, offset.y)) return false;
            scroller.scrollOffset = new Vector2(offset.x, y);
            return true;
        }

        private StartDragArgs SetupDrag(SetupDragAndDropArgs args)
        {
            DragPayload payload = BuildPayload(args.selectedIds) ?? new DragPayload();
            activeDrag = payload;
            var start = new StartDragArgs(payload.Title, DragVisualMode.Move);
            start.SetGenericData(DragKey, payload);
            return start;
        }

        private DragPayload CurrentDrag()
        {
            if (DragAndDrop.GetGenericData(DragKey) is DragPayload payload) return payload;
            // A drag from the Project window carries paths or objects; ours carries neither.
            return DragAndDrop.paths.Length == 0 && DragAndDrop.objectReferences.Length == 0 ? activeDrag : null;
        }

        private DragVisualMode TreeDrag(HandleDragAndDropArgs args, bool drop)
        {
            DragPayload payload = args.dragAndDropData != null ? args.dragAndDropData.GetGenericData(DragKey) as DragPayload : null;
            if (payload == null && args.dragAndDropData != null && (ReferenceEquals(args.dragAndDropData.source, tree) || ReferenceEquals(args.dragAndDropData.source, unusedTree))) payload = activeDrag;
            if (payload == null)
            {
                // Not from this tree: a folder from the Project window.
                string folder = DraggedFolder();
                if (folder == null) return DragVisualMode.Rejected;
                if (drop) SetFolder(folder);
                return DragVisualMode.Copy;
            }

            Node target = args.dropPosition == DragAndDropPosition.OutsideItems ? null : NodeFor(args.parentId);
            Action action = ResolveDrop(payload, args.dropPosition, target, args.childIndex);
            if (!drop) return action != null ? DragVisualMode.Move : DragVisualMode.Rejected;

            activeDrag = null;
            if (action != null) action();
            // Always rebuilt from the plan, so the tree never keeps an order of its own.
            AfterEdit();
            return action != null ? DragVisualMode.Move : DragVisualMode.Rejected;
        }

        /// <summary>
        /// What dropping <paramref name="payload"/> would do, or null when it cannot be dropped there.
        /// <paramref name="target"/> is the row dropped on (OverItem), the row whose children the drop goes
        /// between (BetweenItems; null between recipes), or null outside the rows.
        /// Slots go to the recipe dropped on, to a new recipe when dropped outside the rows or between
        /// recipes, and out of their recipe when dropped on Not used. Overlays go to the slot dropped on (or
        /// the slot of the overlay dropped on). A recipe dropped on another is merged into it.
        /// </summary>
        internal Action ResolveDrop(DragPayload payload, DragAndDropPosition position, Node target, int childIndex)
        {
            if (payload == null) return null;
            bool between = position == DragAndDropPosition.BetweenItems;
            bool onUnused = target != null && (target.kind == NodeKind.UnusedGroup || target.kind == NodeKind.UnusedSlot || target.kind == NodeKind.UnusedOverlay);

            if (payload.recipes.Count > 0)
            {
                if (target == null || target.kind != NodeKind.Recipe || position != DragAndDropPosition.OverItem) return null;
                if (payload.recipes.Contains(target.recipe)) return null;
                RecipeBuilderRecipe into = target.recipe;
                return () =>
                {
                    var all = new List<RecipeBuilderRecipe>(payload.recipes) { into };
                    plan.Merge(all, into);
                    Select(into.id);
                    SetStatus("Merged into '" + into.name + "'.");
                };
            }

            if (payload.HasSlots)
            {
                if (onUnused)
                {
                    if (payload.slots.Count == 0) return null;
                    return () =>
                    {
                        foreach (RecipeBuilderSlot slot in payload.slots) plan.RemoveSlot(slot);
                    };
                }

                // On a set, or between its recipes: a recipe of its own, as outside the rows.
                if (target != null && target.kind == NodeKind.Set) target = null;
                RecipeBuilderRecipe recipe = null;
                int index = -1;
                if (target != null)
                {
                    switch (target.kind)
                    {
                        case NodeKind.Recipe:
                            recipe = target.recipe;
                            if (between) index = childIndex;
                            break;
                        case NodeKind.Slot:
                            recipe = target.recipe;
                            if (!between) index = recipe.slots.IndexOf(target.slot) + 1;
                            break;
                        case NodeKind.Overlay:
                            recipe = target.recipe;
                            break;
                    }
                    if (recipe == null) return null;
                }

                return () =>
                {
                    var moved = new List<int>();
                    foreach (RecipeBuilderSlot slot in payload.slots)
                    {
                        // With no recipe yet (a drop outside the rows), the first slot starts the new recipe.
                        RecipeBuilderRecipe now = plan.MoveSlot(slot, recipe, index);
                        if (now == null) continue;
                        recipe = now;
                        if (index >= 0) index = recipe.slots.IndexOf(slot) + 1;
                        moved.Add(slot.id);
                    }
                    foreach (SlotDataAsset asset in payload.unusedSlots)
                    {
                        RecipeBuilderSlot added = plan.AddSlot(asset, recipe, index);
                        if (added == null) continue;
                        recipe = plan.RecipeOf(added);
                        if (index >= 0) index = recipe.slots.IndexOf(added) + 1;
                        moved.Add(added.id);
                    }
                    Select(moved.ToArray());
                };
            }

            if (payload.overlays.Count > 0)
            {
                if (onUnused)
                {
                    if (!payload.overlays.Exists(o => o.Key != null)) return null;
                    return () =>
                    {
                        foreach (KeyValuePair<RecipeBuilderSlot, OverlayDataAsset> item in payload.overlays)
                        {
                            if (item.Key != null) plan.RemoveOverlay(item.Key, item.Value);
                        }
                    };
                }
                if (target == null) return null;

                RecipeBuilderSlot slot = null;
                int index = -1;
                switch (target.kind)
                {
                    case NodeKind.Slot:
                        slot = target.slot;
                        if (between) index = childIndex;
                        break;
                    case NodeKind.Overlay:
                        slot = target.slot;
                        index = slot.overlays.IndexOf(target.overlay) + 1;
                        break;
                    case NodeKind.Recipe:
                        // A recipe with one slot: no doubt which slot is meant.
                        if (!between && target.recipe.slots.Count == 1) slot = target.recipe.slots[0];
                        break;
                }
                if (slot == null) return null;

                return () =>
                {
                    foreach (KeyValuePair<RecipeBuilderSlot, OverlayDataAsset> item in payload.overlays)
                    {
                        plan.MoveOverlay(item.Key, item.Value, slot, index);
                        if (index >= 0) index = slot.overlays.IndexOf(item.Value) + 1;
                    }
                    Select(slot.id);
                };
            }
            return null;
        }

        // --- detail pane -------------------------------------------------------------------------------

        private void RefreshDetail()
        {
            if (detail == null) return;
            detail.Clear();
            List<RecipeBuilderRecipe> recipes = SelectedRecipes();
            if (recipes.Count == 0 && SelectedSets().Count > 0)
            {
                AddSetDetail(SelectedSets());
                return;
            }
            if (recipes.Count == 0)
            {
                detail.Add(Text(plan.recipes.Count == 0 ? "No recipes yet." : "Select a recipe to change its name, wardrobe slot, races and overlays.", "rb-detail-note"));
                detail.Add(Text("Drag a slot onto another recipe to move it there with its overlays, or onto the strip under the list for a recipe of its own. " +
                                "Drag an overlay onto another slot to move it. Drag a recipe onto another, or select several and press Merge selected, to make one recipe of them.", "rb-detail-note"));
                return;
            }

            if (recipes.Count == 1)
            {
                RecipeBuilderRecipe recipe = recipes[0];
                detail.Add(Text("Recipe", "rb-detail-title"));
                var nameField = new TextField("Name") { value = recipe.name, isDelayed = true, name = "recipeName" };
                nameField.tooltip = "The recipe's asset name. Also the name it has in the Global Library.";
                nameField.RegisterValueChangedCallback(e =>
                {
                    plan.Rename(recipe, e.newValue);
                    AfterEdit();
                });
                detail.Add(nameField);
            }
            else
            {
                detail.Add(Text(recipes.Count + " recipes selected", "rb-detail-title"));
                detail.Add(Text("Changes here apply to all of them.", "rb-detail-note"));
            }

            // Wardrobe slot.
            var allRaces = new List<string>();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                foreach (string race in recipe.races) if (!allRaces.Contains(race)) allRaces.Add(race);
            }
            List<string> wardrobeSlots = plan.Races.WardrobeSlotsFor(allRaces);
            bool sameWardrobeSlot = recipes.TrueForAll(r => r.wardrobeSlot == recipes[0].wardrobeSlot);
            string current = sameWardrobeSlot ? recipes[0].wardrobeSlot : MixedText;
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                if (!wardrobeSlots.Contains(recipe.wardrobeSlot)) wardrobeSlots.Add(recipe.wardrobeSlot);
            }
            var wardrobeField = new DropdownField("Wardrobe slot") { name = "wardrobeSlot", choices = wardrobeSlots };
            wardrobeField.SetValueWithoutNotify(current);
            wardrobeField.tooltip = "Where the recipe is worn. Guessed from the slot's name. Recipes in the same wardrobe slot replace each other on an avatar.";
            wardrobeField.RegisterValueChangedCallback(e =>
            {
                if (e.newValue == MixedText) return;
                foreach (RecipeBuilderRecipe recipe in recipes) recipe.wardrobeSlot = e.newValue;
                AfterEdit();
            });
            detail.Add(wardrobeField);

            // Compatible races.
            var raceRow = Row(detail, "rb-field-row");
            raceRow.Add(Text("Compatible races", "rb-field-label"));
            bool sameRaces = recipes.TrueForAll(r => r.races.Count == recipes[0].races.Count && r.races.TrueForAll(recipes[0].races.Contains));
            var raceButton = new Button { name = "races", text = !sameRaces ? MixedText : recipes[0].races.Count == 0 ? "Any race" : string.Join(", ", recipes[0].races) };
            raceButton.AddToClassList("rb-grow");
            raceButton.AddToClassList("rb-races-button");
            raceButton.tooltip = "The races that can wear the recipe. Content made for a UMA 2 body gets that race and the UMA 3 race that replaces it.";
            raceButton.clicked += () => ShowRaceMenu(recipes, raceButton);
            raceRow.Add(raceButton);
            if (recipes.Count == 1) AddRacesSection(detail, recipes[0]);

            // Suppressed wardrobe slots.
            var suppressRow = Row(detail, "rb-field-row");
            suppressRow.Add(Text("Suppresses", "rb-field-label"));
            List<string> firstSuppressed = UMARecipeBuilderPlan.Suppresses(recipes[0]);
            bool sameSuppressed = recipes.TrueForAll(r =>
            {
                List<string> s = UMARecipeBuilderPlan.Suppresses(r);
                return s.Count == firstSuppressed.Count && s.TrueForAll(firstSuppressed.Contains);
            });
            var suppressButton = new Button { name = "suppresses", text = !sameSuppressed ? MixedText : firstSuppressed.Count == 0 ? "Nothing" : string.Join(", ", firstSuppressed) };
            suppressButton.AddToClassList("rb-grow");
            suppressButton.AddToClassList("rb-races-button");
            suppressButton.tooltip = "The wardrobe slots this recipe suppresses: while it is worn, the recipes in those slots are taken off (a dress that takes off the legs piece, for example). A saved recipe is saved at once; a new one is written by Process.";
            suppressButton.clicked += () => ShowSuppressMenu(recipes, suppressButton);
            suppressRow.Add(suppressButton);
            if (recipes.Count == 1) AddSuppressSection(detail, recipes[0]);
            if (recipes.Count == 1) AddHidesSection(detail, recipes[0]);

            // UMA Material of its own.
            bool sameMaterial = recipes.TrueForAll(r => r.material == recipes[0].material);
            var recipeMaterial = new ObjectField("UMA Material") { name = "recipeMaterial", objectType = typeof(UMAMaterial), allowSceneObjects = false };
            recipeMaterial.SetValueWithoutNotify(sameMaterial ? recipes[0].material : null);
            recipeMaterial.showMixedValue = !sameMaterial;
            recipeMaterial.tooltip = "A UMA Material for the slots of this recipe only. Empty: the UMA Material at the top of the window is used, or, when that is empty too, " +
                                     "the slots keep the materials they have.";
            recipeMaterial.RegisterValueChangedCallback(e =>
            {
                foreach (RecipeBuilderRecipe recipe in recipes) recipe.material = e.newValue as UMAMaterial;
                MaterialChanged();
            });
            detail.Add(recipeMaterial);

            if (recipes.Count == 1)
            {
                AddSingleRecipeDetail(recipes[0]);
            }
            else
            {
                var actions = Row(detail, "rb-actions");
                actions.Add(new Button(MergeSelected) { text = "Merge into one recipe", name = "merge" });
                actions.Add(new Button(() =>
                {
                    foreach (RecipeBuilderRecipe recipe in recipes) plan.RemoveRecipe(recipe);
                    AfterEdit();
                }) { text = "Remove recipes" });
            }
        }

        // The right-hand pane for one or more selected sets.
        private void AddSetDetail(List<RecipeBuilderSet> selected)
        {
            var found = new HashSet<RecipeBuilderRecipe>();
            foreach (RecipeBuilderSet set in selected) found.UnionWith(set.AllRecipes());
            List<RecipeBuilderRecipe> recipes = plan.recipes.Where(found.Contains).ToList();
            string setName = selected.Count == 1 ? selected[0].name : null;

            detail.Add(Text(selected.Count == 1 ? "Set: " + selected[0].name : selected.Count + " sets selected", "rb-detail-title"));
            detail.Add(Text(recipes.Count + " recipes" + (selected.Count == 1 ? " from " + plan.folder + "/" + selected[0].path : string.Empty) + ".", "rb-detail-note"));
            detail.Add(Text("A set is the recipes whose slots are in one folder of the scanned folder. Test all puts them on the test avatars together: " +
                            "each goes on the avatars whose race can wear it, so a set for men and women dresses both.", "rb-detail-note"));

            List<RecipeBuilderRecipe> noSlot = recipes.FindAll(r => UMARecipeBuilderPlan.IsNone(r.wardrobeSlot));
            if (noSlot.Count > 0)
            {
                detail.Add(new HelpBox(Names(noSlot.ConvertAll(r => r.name)) + (noSlot.Count == 1 ? " has" : " have") +
                                       " no wardrobe slot yet, and cannot be tested until one is chosen.", HelpBoxMessageType.Warning) { name = "setNoSlot" });
            }

            var actions = Row(detail, "rb-actions");
            var test = new Button(() => TestAll(recipes, setName, true)) { text = "Test all on avatars", name = "testSet" };
            test.tooltip = HasAvatars ? "Puts every recipe here on the test avatars whose race can wear it. Nothing is saved." : "Add a test avatar first.";
            test.SetEnabled(HasAvatars);
            actions.Add(test);
            if (recipes.Exists(IsTested))
            {
                actions.Add(new Button(() => RemoveTests(recipes, setName))
                {
                    text = "Remove all from avatars",
                    name = "untestSet",
                    tooltip = "Takes these recipes off the test avatars again and rebuilds them."
                });
            }
            actions.Add(new Button(() =>
            {
                Select(recipes.ConvertAll(r => r.id).ToArray());
                tree.SetSelectionByIdWithoutNotify(selectedIds);
                RefreshDetail();
                RefreshButtons();
            })
            {
                text = "Select its recipes",
                name = "selectSet",
                tooltip = "Selects the recipes here, to give all of them a wardrobe slot, races or a UMA Material at once."
            });
        }

        // "'A', 'B' and 3 more"
        private static string Names(List<string> names)
        {
            const int shown = 4;
            string text = string.Join(", ", names.Take(shown).Select(n => "'" + n + "'"));
            return names.Count > shown ? text + " and " + (names.Count - shown) + " more" : text;
        }

        private void AddSingleRecipeDetail(RecipeBuilderRecipe recipe)
        {
            string path = plan.AssetPath(recipe);
            bool exists = recipe.asset != null || AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(path) != null;
            detail.Add(Text((exists ? "Updates " : "Creates ") + path, "rb-detail-note"));

            UMAMaterial newMaterial = plan.MaterialFor(recipe);
            if (newMaterial != null)
            {
                var toChange = new HashSet<OverlayDataAsset>();
                foreach (RecipeBuilderSlot slot in recipe.slots)
                {
                    foreach (OverlayDataAsset overlay in slot.overlays)
                    {
                        if (overlay != null && SavedMaterial(overlay) != newMaterial) toChange.Add(overlay);
                    }
                }
                detail.Add(Text(toChange.Count == 0
                    ? "Its overlays have UMA Material '" + newMaterial.name + "' already."
                    : "Process puts UMA Material '" + newMaterial.name + "' on " + (toChange.Count == 1 ? "1 overlay" : toChange.Count + " overlays") + " of this recipe.", "rb-detail-note"));
            }

            List<string> newRaces = plan.RacesToAdd(recipe);
            string builtFor = plan.LegacyRaceToAdd(recipe);
            if (builtFor != null)
            {
                detail.Add(Text(MissingRaceNote(recipe, builtFor, plan.OwnBodyRaces(recipe, builtFor), newRaces), "rb-detail-note"));
                List<KeyValuePair<string, string>> newHideNames = plan.HidesToAdd(recipe);
                if (newHideNames.Count > 0) detail.Add(Text(HideNamesNote(newHideNames), "rb-detail-note"));
            }
            else if (newRaces.Count > 0)
            {
                detail.Add(Text("Process adds " + string.Join(", ", newRaces) + ": the UMA 3 race that replaces its UMA 2 race.", "rb-detail-note"));
            }
            else if (plan.addUma3Race && UMARecipeBuilderPlan.IsOnLegacyHead(recipe) &&
                     recipe.races.Exists(r => plan.ReplacementsFor(r).Exists(n => !recipe.races.Contains(n))))
            {
                detail.Add(Text("It puts a slot on the UMA 2 head, so the UMA 3 race is not added: on a UMA 3 character it would add a second head.", "rb-detail-note"));
            }

            List<string> retiredRaces = plan.RacesToRemove(recipe);
            if (retiredRaces.Count > 0)
            {
                detail.Add(Text("Process takes off " + string.Join(", ", retiredRaces) + ": the retired name of a UMA 2 race it also lists.", "rb-detail-note"));
            }

            string hideNote = MeshHideNote(recipe);
            if (hideNote.Length > 0) detail.Add(Text(hideNote, "rb-detail-note"));

            List<string> suppressions = plan.SuppressionsToAdd(recipe);
            if (suppressions.Count > 0) detail.Add(Text(SuppressionNote(suppressions), "rb-detail-note"));

            if (UMARecipeBuilderPlan.OnlyWildcardSlots(recipe))
            {
                detail.Add(Text("It has only wildcard slots (" + recipe.wildcardSlots + "), which add overlays to slots of other recipes. They are not shown here and are kept as saved. " +
                                "Their overlays do not get a new UMA Material.", "rb-detail-note"));
            }

            List<string> issues = plan.Issues(recipe);
            if (issues.Count > 0) detail.Add(new HelpBox(string.Join("\n", issues), HelpBoxMessageType.Warning));
            // About the race that replaces its UMA 2 race. The recipe is complete all the same.
            List<string> warnings = plan.Warnings(recipe);
            if (warnings.Count > 0) detail.Add(new HelpBox(string.Join("\n", warnings), HelpBoxMessageType.Warning) { name = "raceWarnings" });

            foreach (RecipeBuilderSlot slot in recipe.slots)
            {
                RecipeBuilderSlot current = slot;
                var box = new VisualElement();
                box.AddToClassList("rb-slot-box");
                detail.Add(box);

                var titleRow = Row(box, "rb-field-row");
                titleRow.Add(Text(current.slot != null ? UMARecipeBuilderPlan.SlotName(current.slot) : "(missing slot)", "rb-slot-title"));
                var locate = new Button(() => { if (current.slot != null) EditorGUIUtility.PingObject(current.slot); }) { text = "Show", tooltip = "Shows the slot asset in the Project window." };
                locate.AddToClassList("rb-small-button");
                titleRow.Add(locate);
                var copyOverlays = new Button { text = "Copy overlays from\u2026", name = "copyOverlaysFrom" };
                copyOverlays.tooltip = "Lists the slots of the other recipes that have an overlay this slot does not have. Choosing one adds those overlays on top of this slot's, " +
                                       "in the order they have there. The overlays this slot has stay as they are. Nothing is written before Process.";
                copyOverlays.AddToClassList("rb-small-button");
                copyOverlays.clicked += () => ShowCopyOverlaysMenu(recipe, current, copyOverlays);
                titleRow.Add(copyOverlays);
                if (recipe.slots.Count > 1)
                {
                    var split = new Button(() =>
                    {
                        RecipeBuilderRecipe created = plan.MoveSlot(current, null);
                        if (created != null) Select(created.id);
                        AfterEdit();
                    }) { text = "Split off", tooltip = "Moves this slot, with its overlays, to a recipe of its own." };
                    split.AddToClassList("rb-small-button");
                    titleRow.Add(split);
                }

                for (int i = 0; i < current.overlays.Count; i++)
                {
                    int index = i;
                    OverlayDataAsset overlay = current.overlays[i];
                    var overlayRow = Row(box, "rb-field-row");
                    overlayRow.Add(Text((i + 1).ToString(), "rb-overlay-index"));
                    var choice = new Button(() => ShowAddOverlays(current, index)) { name = "replaceOverlay", text = OverlayChoice(overlay) };
                    choice.AddToClassList("rb-grow");
                    choice.AddToClassList("rb-add-overlay");
                    choice.tooltip = (i == 0 ? "The base overlay." : "Drawn over the overlays above it in this list.") +
                                     " Click to replace it: opens the list of the folder's overlays, with a filter and a preview of each.";
                    overlayRow.Add(choice);
                    var swatch = new Button();
                    swatch.AddToClassList("rb-swatch");
                    StyleSwatch(swatch, current, overlay);
                    swatch.clicked += () => ShowTestColorPopup(current, overlay, swatch);
                    overlayRow.Add(swatch);
                    AddSmallButton(overlayRow, "↑", "Move down the stack (drawn earlier).", index > 0, () => { plan.AddOverlay(current, overlay, index - 1); AfterEdit(); RetestIfTested(recipe); });
                    AddSmallButton(overlayRow, "↓", "Move up the stack (drawn later).", index < current.overlays.Count - 1, () => { plan.AddOverlay(current, overlay, index + 2); AfterEdit(); RetestIfTested(recipe); });
                    AddSmallButton(overlayRow, "×", "Takes the overlay off this slot.", true, () => { plan.RemoveOverlay(current, overlay); AfterEdit(); RetestIfTested(recipe); });
                }

                for (int i = 1; i < current.overlays.Count; i++)
                {
                    if (UMARecipeBuilderCoverage.DrawsNothing(current.slot, current.overlays[i]))
                    {
                        box.Add(Text(NothingNote(current.overlays[i]), "rb-detail-warning"));
                    }
                }

                var addRow = Row(box, "rb-field-row");
                var add = new Button(() => ShowAddOverlays(current)) { name = "addOverlay", text = current.overlays.Count == 0 ? ChooseOverlayText : AddOverlayText };
                add.AddToClassList("rb-grow");
                add.AddToClassList("rb-add-overlay");
                add.tooltip = AddOverlaysTooltip;
                addRow.Add(add);
            }

            var actions = Row(detail, "rb-actions");
            bool tested = IsTested(recipe);
            var test = new Button(() => Test(recipe, true)) { text = tested ? "Update test" : "Test on avatars", name = "test" };
            test.tooltip = !HasAvatars ? "Add a test avatar first."
                : tested ? "Rebuilds the test avatars with this recipe as it is now."
                : "Puts this recipe on every test avatar whose race can wear it. Nothing is saved.";
            test.SetEnabled(HasAvatars);
            actions.Add(test);
            if (tested)
            {
                actions.Add(new Button(() => RemoveTest(recipe))
                {
                    text = "Remove from avatars",
                    name = "untest",
                    tooltip = "Takes this recipe off the test avatars again and rebuilds them."
                });
            }
            actions.Add(new Button(() => { plan.RemoveRecipe(recipe); AfterEdit(); }) { text = "Remove recipe from list" });
            AddMeshHideSection(detail, recipe);
        }

        // The Races box of a recipe: the races it lists, then each race Process (and the Global Library) will add
        // to it, all with × to take the race off or keep it off, and the races kept off it, with Restore.
        // Nothing for a recipe for any race.
        private void AddRacesSection(VisualElement parent, RecipeBuilderRecipe recipe)
        {
            List<string> toAdd = plan.RacesToAdd(recipe);
            List<string> declined = plan.RacesDeclined(recipe);
            if (recipe.races.Count == 0 && toAdd.Count == 0 && declined.Count == 0) return;
            List<string> retired = plan.RacesToRemove(recipe);
            bool saved = recipe.asset != null;

            var box = new VisualElement { name = "racesToAdd" };
            box.AddToClassList("rb-slot-box");
            parent.Add(box);
            box.Add(Text("Races", "rb-slot-title"));
            string builtFor = plan.LegacyRaceToAdd(recipe);
            foreach (string race in new List<string>(recipe.races))
            {
                string raceName = race;
                var row = Row(box, "rb-field-row");
                row.name = "raceRow";
                row.Add(Text(raceName, "rb-grow"));
                if (retired.Contains(raceName)) row.Add(Text("taken off by Process", "rb-hide-info"));
                var remove = new Button(() => RemoveRace(recipe, raceName))
                {
                    text = "\u00d7",
                    name = "removeRace",
                    tooltip = "Takes " + raceName + " off this recipe, and keeps it off: Process and the Global Library will not add it again."
                };
                remove.AddToClassList("rb-small-button");
                row.Add(remove);
            }
            foreach (string race in toAdd)
            {
                string raceName = race;
                var row = Row(box, "rb-field-row");
                row.name = "raceToAddRow";
                row.Add(Text(raceName, "rb-grow"));
                Label why = Text("added by Process", "rb-hide-info");
                why.tooltip = raceName == builtFor ? "The UMA 2 race the recipe's slots were built for." : "The race that replaces its UMA 2 race.";
                row.Add(why);
                var remove = new Button(() => SetRaceDeclined(recipe, raceName, true))
                {
                    text = "\u00d7",
                    name = "removeRaceToAdd",
                    tooltip = "Keeps " + raceName + " off this recipe: Process and the Global Library will not add it." +
                              (saved ? " The recipe is saved." : " Kept with the list, and written to the recipe by Process.")
                };
                remove.AddToClassList("rb-small-button");
                row.Add(remove);
            }
            foreach (string race in declined)
            {
                string raceName = race;
                var row = Row(box, "rb-field-row");
                row.name = "removedRaceRow";
                row.Add(Text(raceName, "rb-grow"));
                Label what = Text("removed: not added", "rb-hide-info");
                what.tooltip = raceName + " was removed from this recipe. Process and the Global Library do not add it.";
                row.Add(what);
                var restore = new Button(() => SetRaceDeclined(recipe, raceName, false))
                {
                    text = "Restore",
                    name = "restoreRaceToAdd",
                    tooltip = "Lets Process add " + raceName + " to this recipe again." + (saved ? " The recipe is saved." : string.Empty)
                };
                restore.AddToClassList("rb-small-button");
                row.Add(restore);
            }
        }

        /// <summary>
        /// Takes a race off a recipe's compatible races. When Process would add it again (the UMA 3 race of a UMA 2
        /// race the recipe still lists), it is also kept off (<see cref="SetRaceDeclined"/>). As with the Compatible
        /// races menu, the shorter list is kept with the window's list and written to the recipe by Process.
        /// </summary>
        internal void RemoveRace(RecipeBuilderRecipe recipe, string raceName)
        {
            if (recipe == null || !recipe.races.Contains(raceName)) return;
            UMARecipeBuilderPlan.SetRace(recipe, raceName, false);
            if (plan.RacesToAdd(recipe, true).Contains(raceName) && SetRaceDeclined(recipe, raceName, true))
            {
                SetStatus("'" + recipe.name + "' is no longer for " + raceName + ", and Process will not add it again. Press Process to write the recipe.");
                return;
            }
            if (IsTested(recipe) && !Application.isPlaying) Test(recipe, false);
            AfterEdit();
            SetStatus("'" + recipe.name + "' is no longer for " + raceName + ". Press Process to write the recipe.");
        }

        /// <summary>
        /// Keeps a race Process would add off a recipe, or lets it be added again
        /// (<see cref="UMARecipeBuilderPlan.SetDeclinedRace"/>). A saved recipe is saved; the list is kept with the
        /// window's list either way. A recipe that is being tested is put on the avatars again.
        /// </summary>
        internal bool SetRaceDeclined(RecipeBuilderRecipe recipe, string raceName, bool declined)
        {
            if (!UMARecipeBuilderPlan.SetDeclinedRace(recipe, raceName, declined)) return false;
            if (IsTested(recipe) && !Application.isPlaying) Test(recipe, false);
            AfterEdit();
            bool saved = recipe.asset != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(recipe.asset));
            SetStatus(declined
                ? "Process will not add " + raceName + " to '" + recipe.name + "'." + (saved ? " The recipe was saved." : string.Empty)
                : "Process adds " + raceName + " to '" + recipe.name + "' again." + (saved ? " The recipe was saved." : string.Empty));
            return true;
        }

        private static void AddSmallButton(VisualElement parent, string text, string tooltip, bool enabled, Action clicked)
        {
            var button = new Button(clicked) { text = text, tooltip = tooltip };
            button.AddToClassList("rb-small-button");
            button.SetEnabled(enabled);
            parent.Add(button);
        }

        // The race whose base recipe the Hides box offers slots and tags from. Not kept between sessions.
        [NonSerialized] private string hidesRace;

        /// <summary>The slots of a race's base recipe, by name, in order: what a recipe can hide on that race.</summary>
        internal List<string> BaseSlots(string raceName)
        {
            var names = new List<string>();
            if (string.IsNullOrEmpty(raceName)) return names;
            foreach (string slot in plan.LegacyBodies.BodySlots(raceName) ?? new List<string>())
            {
                if (!string.IsNullOrEmpty(slot) && !names.Contains(slot)) names.Add(slot);
            }
            return names;
        }

        /// <summary>A slot's name with what it is, when its name does not say: "UMA30_Body_UDIM1005 (Arms)". The Slot Group, else the first tag.</summary>
        internal static string SlotChoice(string slotName)
        {
            if (string.IsNullOrEmpty(slotName)) return slotName;
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            SlotDataAsset slot = indexer != null ? indexer.GetAsset<SlotDataAsset>(slotName) : null;
            string label = UMAMeshHideAutoGenerator.SlotLabel(slot);
            return string.IsNullOrEmpty(label) || slotName.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0 ? slotName : slotName + " (" + label + ")";
        }

        /// <summary>The tags on the slots of a race's base recipe, sorted: what a recipe can hide by tag on that race.</summary>
        internal List<string> BaseTags(string raceName)
        {
            var tags = new List<string>();
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null) return tags;
            foreach (string slotName in BaseSlots(raceName))
            {
                SlotDataAsset slot = indexer.GetAsset<SlotDataAsset>(slotName);
                if (slot == null || slot.tags == null) continue;
                foreach (string tag in slot.tags)
                {
                    if (!string.IsNullOrEmpty(tag) && !tags.Contains(tag)) tags.Add(tag);
                }
            }
            tags.Sort((a, b) => EditorUtility.NaturalCompare(a, b));
            return tags;
        }

        /// <summary>The races offered in the Hides box: those the recipe has after Process, or every race for a recipe for any race.</summary>
        internal List<string> HideRaces(RecipeBuilderRecipe recipe)
        {
            List<string> races = plan.RacesAfterProcess(recipe).FindAll(r => !string.IsNullOrEmpty(r));
            return races.Count > 0 ? races : plan.Races.AllRaceNames();
        }

        // The Hides box of a recipe: a race to pick from, a dropdown that adds one of the slots of that race's base
        // recipe and one that adds one of their tags, then what the recipe hides, each with × to take it off, the
        // slots Process adds (× keeps one off) and the ones kept off (Restore).
        private void AddHidesSection(VisualElement parent, RecipeBuilderRecipe recipe)
        {
            List<string> hidden = UMARecipeBuilderPlan.Hides(recipe);
            List<string> hiddenTags = UMARecipeBuilderPlan.HideTags(recipe);
            List<KeyValuePair<string, string>> toAdd = plan.HidesToAdd(recipe);
            List<string> declined = recipe.declinedHides == null ? new List<string>()
                : plan.HidesToAdd(recipe, null, true).FindAll(p => recipe.declinedHides.Contains(p.Value)).ConvertAll(p => p.Value);
            bool saved = recipe.asset != null;

            var box = new VisualElement { name = "hides" };
            box.AddToClassList("rb-slot-box");
            parent.Add(box);
            box.Add(Text("Hides", "rb-slot-title"));

            List<string> races = HideRaces(recipe);
            if (string.IsNullOrEmpty(hidesRace) || !races.Contains(hidesRace)) hidesRace = races.Count > 0 ? races[0] : null;
            var raceField = new DropdownField("Race") { name = "hidesRace", choices = races };
            raceField.SetValueWithoutNotify(hidesRace ?? string.Empty);
            raceField.tooltip = "The race whose base recipe the two dropdowns below take their slots and tags from. What is hidden is hidden on every race that has the slot or tag.";
            raceField.RegisterValueChangedCallback(e =>
            {
                hidesRace = e.newValue;
                RefreshDetail();
            });
            box.Add(raceField);

            // Every slot of the base recipe, so the list is the whole body; one the recipe hides already says so.
            List<string> slotChoices = BaseSlots(hidesRace);
            var addSlot = new DropdownField("Hide slot") { name = "addHideSlot", choices = slotChoices };
            addSlot.SetValueWithoutNotify(slotChoices.Count > 0 ? "Choose a slot..." : "The base recipe has no slots");
            addSlot.SetEnabled(slotChoices.Count > 0);
            addSlot.tooltip = "Adds a slot of the race's base recipe to what this recipe hides: while the recipe is worn, that slot of the character is left out. A saved recipe is saved at once; a new one is written by Process.";
            // "UMA30_Body_UDIM1005" says little: the list shows what the slot is, too.
            addSlot.formatListItemCallback = name => SlotChoice(name) + (hidden.Contains(name) ? "   (hidden already)" : string.Empty);
            addSlot.RegisterValueChangedCallback(e => AddHide(recipe, e.newValue, false));
            box.Add(addSlot);

            List<string> tagChoices = BaseTags(hidesRace);
            var addTag = new DropdownField("Hide tag") { name = "addHideTag", choices = tagChoices };
            addTag.SetValueWithoutNotify(tagChoices.Count > 0 ? "Choose a tag..." : "No tag to hide");
            addTag.SetEnabled(tagChoices.Count > 0);
            addTag.tooltip = "Adds a tag to what this recipe hides: while the recipe is worn, every slot of the character that has the tag is left out. The tags are those on the slots of the race's base recipe. A saved recipe is saved at once; a new one is written by Process.";
            addTag.formatListItemCallback = name => name + (hiddenTags.Contains(name) ? "   (hidden already)" : string.Empty);
            addTag.RegisterValueChangedCallback(e => AddHide(recipe, e.newValue, true));
            box.Add(addTag);

            foreach (string slot in hidden)
            {
                string name = slot;
                var row = Row(box, "rb-field-row");
                row.name = "hideRow";
                row.Add(Text("Slot", "rb-hide-label"));
                row.Add(Text(SlotChoice(name), "rb-grow"));
                AddSmallButton(row, "\u00d7", "The recipe no longer hides the slot " + name + ". A saved recipe is saved at once; a new one is written by Process.", true, () => SetHidden(recipe, name, false, false));
            }
            foreach (string tag in hiddenTags)
            {
                string name = tag;
                var row = Row(box, "rb-field-row");
                row.name = "hideTagRow";
                row.Add(Text("Tag", "rb-hide-label"));
                row.Add(Text(name, "rb-grow"));
                AddSmallButton(row, "\u00d7", "The recipe no longer hides the slots tagged " + name + ". A saved recipe is saved at once; a new one is written by Process.", true, () => SetHidden(recipe, name, false, true));
            }
            foreach (KeyValuePair<string, string> pair in toAdd)
            {
                string name = pair.Value;
                var row = Row(box, "rb-field-row");
                row.name = "hideToAddRow";
                row.Add(Text("Slot", "rb-hide-label"));
                row.Add(Text(name, "rb-grow"));
                Label why = Text("added by Process", "rb-hide-info");
                why.tooltip = "The body slot that stands for " + pair.Key + " on the race Process adds to this recipe.";
                row.Add(why);
                AddSmallButton(row, "\u00d7", "Keeps " + name + " off what this recipe hides: Process will not add it." + (saved ? " The recipe is saved." : string.Empty), true,
                    () => SetHideDeclined(recipe, name, true));
            }
            foreach (string slot in declined)
            {
                string name = slot;
                var row = Row(box, "rb-field-row");
                row.name = "removedHideSlotRow";
                row.Add(Text("Slot", "rb-hide-label"));
                row.Add(Text(name, "rb-grow"));
                row.Add(Text("removed: not added", "rb-hide-info"));
                var restore = new Button(() => SetHideDeclined(recipe, name, false)) { text = "Restore", tooltip = "Lets Process add " + name + " to what this recipe hides again." };
                restore.AddToClassList("rb-small-button");
                row.Add(restore);
            }
            if (hidden.Count == 0 && hiddenTags.Count == 0 && toAdd.Count == 0 && declined.Count == 0)
            {
                box.Add(Text("This recipe hides no slot of the character.", "rb-detail-note"));
            }
        }

        // A choice from Hide slot or Hide tag. One the recipe hides already changes nothing: the dropdown goes back to its prompt.
        private void AddHide(RecipeBuilderRecipe recipe, string name, bool tag)
        {
            if (SetHidden(recipe, name, true, tag)) return;
            RefreshDetail();
            SetStatus("'" + recipe.name + "' hides " + (tag ? "the slots tagged " : "the slot ") + name + " already.");
        }

        /// <summary>
        /// Makes a recipe hide a slot, or every slot with a tag (<paramref name="tag"/>), or not. A saved recipe
        /// is saved at once; a new one keeps it with the list for Process. A slot taken off that Process would
        /// add again is kept off too.
        /// </summary>
        internal bool SetHidden(RecipeBuilderRecipe recipe, string name, bool hidden, bool tag)
        {
            bool changed = tag ? UMARecipeBuilderPlan.SetHideTag(recipe, name, hidden) : UMARecipeBuilderPlan.SetHidden(recipe, name, hidden);
            if (!changed) return false;
            if (!tag && !hidden && plan.HidesToAdd(recipe, null, true).Exists(p => p.Value == name)) UMARecipeBuilderPlan.SetDeclinedHide(recipe, name, true);
            if (IsTested(recipe) && !Application.isPlaying) Test(recipe, false);
            AfterEdit();
            SetStatus("'" + recipe.name + "' " + (hidden ? "will hide " : "will no longer hide ") + (tag ? "the slots tagged " : "the slot ") + name + (UMARecipeBuilderPlan.IsSaved(recipe) ? ". The recipe was saved." : ". Press Process to write the recipe."));
            return true;
        }

        /// <summary>Keeps a slot Process would add to a recipe's hides off it, or lets it be added again (<see cref="UMARecipeBuilderPlan.SetDeclinedHide"/>).</summary>
        internal bool SetHideDeclined(RecipeBuilderRecipe recipe, string slotName, bool declined)
        {
            if (!UMARecipeBuilderPlan.SetDeclinedHide(recipe, slotName, declined)) return false;
            if (IsTested(recipe) && !Application.isPlaying) Test(recipe, false);
            AfterEdit();
            SetStatus(declined ? "Process will not make '" + recipe.name + "' hide " + slotName + "." : "Process makes '" + recipe.name + "' hide " + slotName + " again.");
            return true;
        }

        // The Suppresses box of a recipe: each wardrobe slot it suppresses, with × to take it off the list, then
        // the slots Process adds (the UMA 3 underlayers, with Underwear). Nothing for a recipe that suppresses nothing.
        private void AddSuppressSection(VisualElement parent, RecipeBuilderRecipe recipe)
        {
            List<string> suppressed = UMARecipeBuilderPlan.Suppresses(recipe);
            List<string> toAdd = plan.SuppressionsToAdd(recipe);
            List<string> declined = plan.SuppressionsDeclined(recipe);
            if (suppressed.Count == 0 && toAdd.Count == 0 && declined.Count == 0) return;
            bool saved = recipe.asset != null;

            var box = new VisualElement { name = "suppressed" };
            box.AddToClassList("rb-slot-box");
            parent.Add(box);
            box.Add(Text("Suppresses", "rb-slot-title"));
            var one = new List<RecipeBuilderRecipe> { recipe };
            foreach (string slot in suppressed)
            {
                string slotName = slot;
                var row = Row(box, "rb-field-row");
                row.name = "suppressedRow";
                row.Add(Text(slotName, "rb-grow"));
                var remove = new Button(() => SetSuppressed(one, slotName, false))
                {
                    text = "\u00d7",
                    name = "removeSuppressed",
                    tooltip = "The recipe no longer suppresses " + slotName + ". A saved recipe is saved at once; a new one is written by Process."
                };
                remove.AddToClassList("rb-small-button");
                row.Add(remove);
            }
            foreach (string slot in toAdd)
            {
                string slotName = slot;
                var row = Row(box, "rb-field-row");
                row.name = "suppressedToAddRow";
                row.Add(Text(slotName, "rb-grow"));
                Label why = Text("added by Process", "rb-hide-info");
                why.tooltip = "UMA 3 races wear their underwear in " + slotName + ". It is suppressed with " + UMARecipeBuilderPlan.UnderwearSlot + ".";
                row.Add(why);
                var remove = new Button(() => SetSuppressDeclined(recipe, slotName, true))
                {
                    text = "\u00d7",
                    name = "removeSuppressedToAdd",
                    tooltip = "Keeps " + slotName + " off what this recipe suppresses: Process and the Global Library will not add it." +
                              (saved ? " The recipe is saved." : " Kept with the list, and written to the recipe by Process.")
                };
                remove.AddToClassList("rb-small-button");
                row.Add(remove);
            }
            foreach (string slot in declined)
            {
                string slotName = slot;
                var row = Row(box, "rb-field-row");
                row.name = "removedSuppressedRow";
                row.Add(Text(slotName, "rb-grow"));
                Label what = Text("removed: not added", "rb-hide-info");
                what.tooltip = slotName + " was removed from what this recipe suppresses. Process and the Global Library do not add it.";
                row.Add(what);
                var restore = new Button(() => SetSuppressDeclined(recipe, slotName, false))
                {
                    text = "Restore",
                    name = "restoreSuppressed",
                    tooltip = "Lets Process add " + slotName + " to what this recipe suppresses again." + (saved ? " The recipe is saved." : string.Empty)
                };
                restore.AddToClassList("rb-small-button");
                row.Add(restore);
            }
        }

        /// <summary>
        /// Keeps a wardrobe slot Process would add to what a recipe suppresses off it, or lets it be added again
        /// (<see cref="UMARecipeBuilderPlan.SetDeclinedSuppress"/>). A saved recipe is saved; the list is kept with
        /// the window's list either way. A recipe that is being tested is put on the avatars again.
        /// </summary>
        internal bool SetSuppressDeclined(RecipeBuilderRecipe recipe, string wardrobeSlot, bool declined)
        {
            if (!UMARecipeBuilderPlan.SetDeclinedSuppress(recipe, wardrobeSlot, declined)) return false;
            if (IsTested(recipe) && !Application.isPlaying) Test(recipe, false);
            AfterEdit();
            bool saved = recipe.asset != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(recipe.asset));
            SetStatus(declined
                ? "Process will not make '" + recipe.name + "' suppress " + wardrobeSlot + "." + (saved ? " The recipe was saved." : string.Empty)
                : "Process makes '" + recipe.name + "' suppress " + wardrobeSlot + " again." + (saved ? " The recipe was saved." : string.Empty));
            return true;
        }

        /// <summary>The wardrobe slots offered under Suppresses: those of the races the recipes have after Process, and what they suppress now.</summary>
        internal List<string> SuppressChoices(List<RecipeBuilderRecipe> recipes)
        {
            var races = new List<string>();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                foreach (string race in plan.RacesAfterProcess(recipe)) if (!races.Contains(race)) races.Add(race);
            }
            List<string> names = plan.Races.WardrobeSlotsFor(races).FindAll(n => !UMARecipeBuilderPlan.IsNone(n));
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                foreach (string slot in UMARecipeBuilderPlan.Suppresses(recipe)) if (!names.Contains(slot)) names.Add(slot);
            }
            return names;
        }

        /// <summary>Makes recipes suppress a wardrobe slot, or not (the Suppresses menu). Saved recipes are saved at once; new ones keep it with the list for Process.</summary>
        internal void SetSuppressed(List<RecipeBuilderRecipe> recipes, string wardrobeSlot, bool suppressed)
        {
            bool changed = false;
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                if (!UMARecipeBuilderPlan.SetSuppressed(recipe, wardrobeSlot, suppressed)) continue;
                changed = true;
                // Taken off, and Process would add it again (an underlayer, with Underwear): it is kept off too.
                if (!suppressed && plan.SuppressionsToAdd(recipe, null, true).Contains(wardrobeSlot)) UMARecipeBuilderPlan.SetDeclinedSuppress(recipe, wardrobeSlot, true);
            }
            if (!changed) return;
            AfterEdit();
            SetStatus((recipes.Count == 1 ? "'" + recipes[0].name + "'" : recipes.Count + " recipes") + (suppressed ? " will suppress " : " will no longer suppress ") +
                      wardrobeSlot + (recipes.TrueForAll(UMARecipeBuilderPlan.IsSaved) ? (recipes.Count == 1 ? ". The recipe was saved." : ". The recipes were saved.")
                          : ". Press Process to write " + (recipes.Count == 1 ? "the recipe." : "the recipes that are not saved yet.")));
        }

        /// <summary>
        /// Applies the rules of the Add Suppresses dialog to recipes (<see cref="UMARecipeBuilderSuppressRules.Apply"/>):
        /// each recipe in a rule's wardrobe slot suppresses the rule's wardrobe slots too. Recipes that are being
        /// tested are put on the avatars again.
        /// </summary>
        internal RecipeBuilderSuppressResult ApplySuppressRules(IList<RecipeBuilderSuppressRule> rules, IList<RecipeBuilderRecipe> recipes)
        {
            RecipeBuilderSuppressResult result = UMARecipeBuilderSuppressRules.Apply(rules, recipes);
            string keptOff = result.keptOff > 0 ? " " + result.keptOff + (result.keptOff == 1 ? " was left off: it was taken off its recipe and is kept off." : " were left off: they were taken off their recipes and are kept off.") : string.Empty;
            if (result.changed.Count == 0)
            {
                SetStatus("Add suppresses: nothing to add, the recipes suppress all of it already." + keptOff);
                return result;
            }
            if (!Application.isPlaying)
            {
                foreach (RecipeBuilderRecipe recipe in result.changed)
                {
                    if (IsTested(recipe)) Test(recipe, false);
                }
            }
            AfterEdit();
            bool allSaved = result.changed.TrueForAll(UMARecipeBuilderPlan.IsSaved);
            SetStatus("Add suppresses: " + result.added + (result.added == 1 ? " suppressed wardrobe slot was" : " suppressed wardrobe slots were") + " added to " +
                      result.changed.Count + (result.changed.Count == 1 ? " recipe." : " recipes.") + keptOff +
                      (allSaved ? (result.changed.Count == 1 ? " The recipe was saved." : " The recipes were saved.") : " Press Process to write the recipes that are not saved yet."));
            return result;
        }

        private void ShowSuppressMenu(List<RecipeBuilderRecipe> recipes, VisualElement anchor)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Nothing (clear the list)"), recipes.TrueForAll(r => UMARecipeBuilderPlan.Suppresses(r).Count == 0), () =>
            {
                bool changed = false;
                foreach (RecipeBuilderRecipe recipe in recipes) changed |= UMARecipeBuilderPlan.ClearSuppressed(recipe);
                if (!changed) return;
                AfterEdit();
                SetStatus((recipes.Count == 1 ? "'" + recipes[0].name + "' suppresses" : recipes.Count + " recipes suppress") + " nothing now." +
                          (recipes.TrueForAll(UMARecipeBuilderPlan.IsSaved) ? (recipes.Count == 1 ? " The recipe was saved." : " The recipes were saved.") : " Press Process to write the recipes that are not saved yet."));
            });
            menu.AddSeparator(string.Empty);
            foreach (string name in SuppressChoices(recipes))
            {
                string slotName = name;
                bool onAll = recipes.TrueForAll(r => UMARecipeBuilderPlan.Suppresses(r).Contains(slotName));
                menu.AddItem(new GUIContent(slotName.Replace('/', '\u2215')), onAll, () => SetSuppressed(recipes, slotName, !onAll));
            }
            menu.DropDown(anchor.worldBound);
        }

        private void ShowRaceMenu(List<RecipeBuilderRecipe> recipes, VisualElement anchor)
        {
            var names = plan.Races.AllRaceNames();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                foreach (string race in recipe.races) if (!names.Contains(race)) names.Add(race);
            }
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Any race (clear the list)"), recipes.TrueForAll(r => r.races.Count == 0), () =>
            {
                foreach (RecipeBuilderRecipe recipe in recipes) recipe.races.Clear();
                AfterEdit();
            });
            menu.AddSeparator(string.Empty);
            foreach (string name in names)
            {
                string raceName = name;
                bool onAll = recipes.TrueForAll(r => r.races.Contains(raceName));
                menu.AddItem(new GUIContent(raceName.Replace('/', '∕')), onAll, () =>
                {
                    foreach (RecipeBuilderRecipe recipe in recipes) UMARecipeBuilderPlan.SetRace(recipe, raceName, !onAll);
                    AfterEdit();
                });
            }
            menu.DropDown(anchor.worldBound);
        }

        // --- test avatars ------------------------------------------------------------------------------

        // The test avatars that still exist: one that was deleted, or left behind with its scene, drops out.
        // One whose reference was lost while it is still in its scene is found again by its id.
        private List<DynamicCharacterAvatar> Avatars()
        {
            if (avatarIds.Count != avatars.Count) avatarIds = avatars.ConvertAll(AvatarId);
            for (int i = avatars.Count - 1; i >= 0; i--)
            {
                if (avatars[i] != null) continue;
                DynamicCharacterAvatar found = AvatarById(avatarIds[i]);
                if (found != null && !avatars.Contains(found))
                {
                    avatars[i] = found;
                    continue;
                }
                avatars.RemoveAt(i);
                avatarIds.RemoveAt(i);
            }
            return avatars;
        }

        private static string AvatarId(DynamicCharacterAvatar dca)
        {
            if (dca == null) return string.Empty;
            GlobalObjectId id = GlobalObjectId.GetGlobalObjectIdSlow(dca);
            return id.targetObjectId != 0 ? id.ToString() : string.Empty;
        }

        private static DynamicCharacterAvatar AvatarById(string text)
        {
            if (string.IsNullOrEmpty(text) || !GlobalObjectId.TryParse(text, out GlobalObjectId id)) return null;
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as DynamicCharacterAvatar;
        }

        private bool HasAvatars => Avatars().Count > 0;

        /// <summary>The avatars recipes are tried on.</summary>
        internal IReadOnlyList<DynamicCharacterAvatar> TestAvatars => Avatars();

        private static string RaceOf(DynamicCharacterAvatar dca)
        {
            return dca != null && dca.activeRace != null && !string.IsNullOrEmpty(dca.activeRace.name) ? dca.activeRace.name : "no race";
        }

        /// <summary>
        /// The avatars on these objects and on their children, in hierarchy order. Only objects in a scene
        /// count: a prefab asset is not something to test on.
        /// </summary>
        /// <param name="includeInactive">Also avatars on inactive objects (they cannot be built; for tests).</param>
        internal static List<DynamicCharacterAvatar> AvatarsIn(IEnumerable<Object> objects, bool includeInactive = false)
        {
            var found = new List<DynamicCharacterAvatar>();
            if (objects == null) return found;
            foreach (Object o in objects)
            {
                GameObject go = o as GameObject;
                if (go == null && o is Component component) go = component.gameObject;
                if (go == null || !go.scene.IsValid()) continue;
                foreach (DynamicCharacterAvatar dca in go.GetComponentsInChildren<DynamicCharacterAvatar>(includeInactive))
                {
                    if (dca != null && !found.Contains(dca)) found.Add(dca);
                }
            }
            return found;
        }

        /// <summary>The active Dynamic Character Avatars of the open scenes, by name.</summary>
        internal static List<DynamicCharacterAvatar> SceneAvatars()
        {
            var found = new List<DynamicCharacterAvatar>();
            foreach (DynamicCharacterAvatar dca in UMAObjectUtility.FindObjectsByType<DynamicCharacterAvatar>(FindObjectsInactive.Exclude))
            {
                if (dca != null && dca.gameObject.scene.IsValid() && (dca.gameObject.hideFlags & HideFlags.HideInHierarchy) == 0) found.Add(dca);
            }
            found.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
            return found;
        }

        // "Find in scene": one new avatar is added at once; with more, a menu offers all of them or one.
        private void FindInScene()
        {
            List<DynamicCharacterAvatar> all = SceneAvatars();
            List<DynamicCharacterAvatar> found = all.FindAll(a => !Avatars().Contains(a));
            if (found.Count == 0)
            {
                SetStatus(all.Count == 0
                    ? "No Dynamic Character Avatar was found in the open scene."
                    : "Every Dynamic Character Avatar in the scene is a test avatar already.");
                return;
            }
            if (found.Count == 1)
            {
                AddAvatars(found);
                return;
            }
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("All " + found.Count + " avatars"), false, () => AddAvatars(found));
            menu.AddSeparator(string.Empty);
            for (int i = 0; i < found.Count; i++)
            {
                DynamicCharacterAvatar one = found[i];
                string label = (i + 1) + ". " + one.name.Replace('/', '-') + "   (" + RaceOf(one).Replace('/', '-') + ")";
                menu.AddItem(new GUIContent(label), false, () => AddAvatars(new[] { one }));
            }
            menu.DropDown(findButton.worldBound);
        }

        /// <summary>
        /// Adds test avatars. Recipes that are being tested go on the new ones too, where their race can wear
        /// them. Returns how many were new.
        /// </summary>
        internal int AddAvatars(IEnumerable<DynamicCharacterAvatar> toAdd)
        {
            var added = new List<DynamicCharacterAvatar>();
            if (toAdd != null)
            {
                foreach (DynamicCharacterAvatar dca in toAdd)
                {
                    if (dca == null || Avatars().Contains(dca)) continue;
                    avatars.Add(dca);
                    avatarIds.Add(AvatarId(dca));
                    added.Add(dca);
                }
            }
            if (added.Count == 0)
            {
                SetStatus("No new test avatar: what was added is on the list already.");
                return 0;
            }
            if (previews.Count > 0) WearPreviews();
            SetStatus((added.Count == 1 ? "Test avatar added: " : added.Count + " test avatars added: ") +
                      string.Join(", ", added.ConvertAll(a => a.name + " (" + RaceOf(a) + ")")) + "." + (previews.Count > 0 ? BuildFailureNote() : string.Empty));
            RebuildAvatarList();
            RefreshTestState();
            return added.Count;
        }

        /// <summary>Takes an avatar off the list. It gets its own wardrobe back.</summary>
        internal void RemoveAvatar(DynamicCharacterAvatar dca)
        {
            if (!avatars.Contains(dca)) return;
            bool testing = previews.Count > 0;
            if (testing)
            {
                RestoreTestMaterials();
                RestoreOne(dca);
            }
            int at = avatars.IndexOf(dca);
            avatars.RemoveAt(at);
            if (at < avatarIds.Count) avatarIds.RemoveAt(at);
            if (!HasAvatars)
            {
                DestroyPreviews();
            }
            else if (testing)
            {
                // A recipe only that avatar wore is no longer tested.
                List<UMAWardrobeRecipe> unworn = DropUnworn();
                WearPreviews();
                foreach (UMAWardrobeRecipe preview in unworn) DestroyImmediate(preview);
            }
            SetStatus("'" + (dca != null ? dca.name : "The avatar") + "' is no longer a test avatar.");
            RebuildAvatarList();
            RefreshTestState();
        }

        /// <summary>
        /// What a Scene view frames to show a test avatar: the bounds of its renderers, or, for a character that
        /// is not built yet, a box of a person's height standing on its position.
        /// </summary>
        internal static Bounds FrameBounds(DynamicCharacterAvatar avatar)
        {
            bool any = false;
            var bounds = new Bounds();
            foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>())
            {
                if (renderer == null || !renderer.enabled) continue;
                if (!any) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                any = true;
            }
            if (!any || bounds.size.sqrMagnitude < 1e-6f)
            {
                bounds = new Bounds(avatar.transform.position + Vector3.up * 0.9f, new Vector3(1f, 1.8f, 1f));
            }
            return bounds;
        }

        /// <summary>
        /// Shows a test avatar: highlights it in the Hierarchy and frames it in the Scene view (the one last
        /// used). The selection is left as it is. Returns true when a Scene view framed it.
        /// </summary>
        internal static bool ShowAvatar(DynamicCharacterAvatar avatar)
        {
            if (avatar == null) return false;
            EditorGUIUtility.PingObject(avatar);
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) return false;
            view.Frame(FrameBounds(avatar), false);
            return true;
        }

        // The avatars under the settings: a name (click to show it in the Hierarchy and the Scene view), its race and a cross.
        private void RebuildAvatarList()
        {
            if (avatarList == null) return;
            avatarList.Clear();
            foreach (DynamicCharacterAvatar dca in Avatars())
            {
                DynamicCharacterAvatar current = dca;
                var chip = new VisualElement();
                chip.AddToClassList("rb-avatar");
                var show = new Button(() => ShowAvatar(current))
                {
                    text = current.name + "  ·  " + RaceOf(current),
                    tooltip = "A test avatar and its race. Click to show it in the Hierarchy and frame it in the Scene view."
                };
                show.AddToClassList("rb-avatar-name");
                chip.Add(show);
                UMASlotRigConversionProfile rigProfile = UMARigProfileAvatars.ProfileOf(current, out _);
                if (rigProfile != null)
                {
                    var rig = new Button(() => OpenRigProfile(current))
                    {
                        text = "Rig",
                        name = "rig",
                        tooltip = "Opens '" + rigProfile.name + "', the Legacy Rig Profile that fits UMA 2 clothes to this avatar's race, in the Rig Profile Editor, " +
                                  "with this avatar as its character: the editor's preview wears the UMA 2 clothes tested here."
                    };
                    rig.AddToClassList("rb-small-button");
                    chip.Add(rig);
                }
                if (UMARigProfileAvatars.ConvertsLegacySlots(current))
                {
                    var rebuild = new Button(() => RebuildAvatar(current))
                    {
                        text = "↻",
                        name = "rebuild",
                        tooltip = "Builds this avatar again with the tested recipes, its UMA 2 clothes converted with the race's Legacy Rig Profile as it is now. " +
                                  "Press it after changing the profile: a character keeps the conversion it was built with."
                    };
                    rebuild.AddToClassList("rb-small-button");
                    chip.Add(rebuild);
                }
                var remove = new Button(() => RemoveAvatar(current)) { text = "×", tooltip = "Takes this avatar off the list. It gets its own wardrobe back." };
                remove.AddToClassList("rb-small-button");
                chip.Add(remove);
                avatarList.Add(chip);
            }
            avatarList.EnableInClassList("rb-hidden", avatarList.childCount == 0);
        }

        // --- test on avatars ---------------------------------------------------------------------------

        /// <summary>True when the avatar would wear a recipe with that wardrobe slot and those races; otherwise <paramref name="reason"/> says why not.</summary>
        /// <param name="brief">A few words for the reason, to list several avatars with it.</param>
        internal static bool CanWear(DynamicCharacterAvatar dca, string wardrobeSlot, List<string> races, out string reason, bool brief = false)
        {
            reason = null;
            if (UMARecipeBuilderPlan.IsNone(wardrobeSlot))
            {
                reason = "choose a wardrobe slot for it first";
                return false;
            }
            string raceName = dca.activeRace != null ? dca.activeRace.name : null;
            if (string.IsNullOrEmpty(raceName)) return true;
            if (dca.activeRace.racedata == null) dca.activeRace.SetRaceData();
            RaceData race = dca.activeRace.racedata;
            if (race != null && race.wardrobeSlots != null && !race.wardrobeSlots.Contains(wardrobeSlot))
            {
                reason = brief ? "no wardrobe slot '" + wardrobeSlot + "' on the race" : "its race '" + raceName + "' has no wardrobe slot '" + wardrobeSlot + "'";
                return false;
            }
            if (races == null || races.Count == 0 || races.Contains(raceName)) return true;
            if (race != null && race.IsCrossCompatibleWith(races)) return true;
            reason = brief ? "another race" : "its race '" + raceName + "' is not one of the recipe's compatible races (" + string.Join(", ", races) + ")";
            return false;
        }

        // As CanWear, and the avatar can be built here.
        private static bool CanTestOn(DynamicCharacterAvatar dca, string wardrobeSlot, List<string> races, out string reason, bool brief = false)
        {
            if (!CanWear(dca, wardrobeSlot, races, out reason, brief)) return false;
            if (!Application.isPlaying && dca.umaGenerator == null)
            {
                reason = brief ? "no UMA generator" : "the scene has no UMA generator";
                return false;
            }
            return true;
        }

        // What an avatar wears of the tested recipes: in each wardrobe slot, the one tested last that its race
        // can wear. So a male and a female top can be on a male and a female avatar at the same time.
        private List<UMAWardrobeRecipe> WornBy(DynamicCharacterAvatar dca)
        {
            var worn = new List<UMAWardrobeRecipe>();
            for (int i = previews.Count - 1; i >= 0; i--)
            {
                UMAWardrobeRecipe preview = previews[i];
                if (preview == null || worn.Exists(w => w.wardrobeSlot == preview.wardrobeSlot)) continue;
                if (CanTestOn(dca, preview.wardrobeSlot, preview.compatibleRaces, out _)) worn.Add(preview);
            }
            worn.Reverse();
            return worn;
        }

        // Takes out the tested recipes no avatar wears: one replaced in its wardrobe slot on every avatar that
        // could wear it. They are returned, to be destroyed once the avatars are rebuilt without them.
        private List<UMAWardrobeRecipe> DropUnworn()
        {
            var worn = new HashSet<UMAWardrobeRecipe>();
            foreach (DynamicCharacterAvatar dca in Avatars())
            {
                foreach (UMAWardrobeRecipe preview in WornBy(dca)) worn.Add(preview);
            }
            var dropped = new List<UMAWardrobeRecipe>();
            for (int i = previews.Count - 1; i >= 0; i--)
            {
                if (previews[i] != null && worn.Contains(previews[i])) continue;
                if (previews[i] != null) dropped.Add(previews[i]);
                previews.RemoveAt(i);
                previewIds.RemoveAt(i);
            }
            return dropped;
        }

        /// <summary>
        /// Shows a planned recipe on every test avatar whose race can wear it. The recipe is built in memory as
        /// Process will write it (with the UMA 3 race and the mesh hides), nothing is saved, and the avatars'
        /// default wardrobes are not changed. Recipes tested before stay on; on each avatar the one tested last
        /// has the wardrobe slot.
        /// </summary>
        /// <param name="interactive">Ask before adding missing slots and overlays to the Global Library. Without it they are not added and the test fails.</param>
        internal bool Test(RecipeBuilderRecipe recipe, bool interactive)
        {
            if (recipe == null) return false;
            List<DynamicCharacterAvatar> all = Avatars();
            if (all.Count == 0)
            {
                SetStatus("Add a test avatar (a Dynamic Character Avatar in the scene) to try recipes on.");
                return false;
            }
            List<string> races = plan.RacesAfterProcess(recipe);
            var on = new List<DynamicCharacterAvatar>();
            var notOn = new List<KeyValuePair<string, string>>(); // avatar, why not
            bool brief = all.Count > 1;
            foreach (DynamicCharacterAvatar dca in all)
            {
                if (CanTestOn(dca, recipe.wardrobeSlot, races, out string reason, brief)) on.Add(dca);
                else notOn.Add(new KeyValuePair<string, string>(dca.name, reason));
            }
            if (on.Count == 0)
            {
                SetStatus("'" + recipe.name + "' cannot be tested" + (brief ? " on " + NotOnNote(notOn) : ": " + notOn[0].Value) + ".");
                return false;
            }

            List<Object> missing = UMARecipeBuilderPlan.MissingFromLibrary(recipe);
            if (!AddToLibrary(missing, interactive))
            {
                SetStatus("'" + recipe.name + "' was not tested: " + missing.Count + " of its slots and overlays are not in the Global Library.");
                return false;
            }

            var old = new List<UMAWardrobeRecipe>();
            List<string> suppressed = AddPreview(recipe, old);
            // A recipe tested before in the same wardrobe slot stays on the avatars that cannot wear this one.
            old.AddRange(DropUnworn());

            WearPreviews();
            foreach (UMAWardrobeRecipe gone in old) DestroyImmediate(gone);

            SetStatus("Testing '" + recipe.name + "' on " + string.Join(", ", on.ConvertAll(a => a.name)) + " (" + recipe.wardrobeSlot + ")." +
                      (notOn.Count > 0 ? " Not on " + NotOnNote(notOn) + "." : string.Empty) +
                      (suppressed.Count > 0 ? " It suppresses " + string.Join(" and ", suppressed) + " too, as it suppresses Underwear." : string.Empty) +
                      BuildFailureNote() + " Nothing is saved; Remove takes it off again.");
            RefreshTestState();
            return true;
        }

        // Slots and overlays have to be in the Global Library before a character can be built from them: asks,
        // and adds them. False when they were not added.
        private static bool AddToLibrary(List<Object> missing, bool interactive)
        {
            if (missing.Count == 0) return true;
            string list = string.Join("\n", missing.Take(10).Select(o => "  " + o.name)) + (missing.Count > 10 ? "\n  ..." : string.Empty);
            if (!interactive || !EditorUtility.DisplayDialog("Content Doctor",
                    "A character can only be built from slots and overlays that are in the Global Library. These are not:\n\n" + list +
                    "\n\nAdd them to the Global Library now?", "Add and test", "Cancel"))
            {
                return false;
            }
            foreach (Object asset in missing) UMAGlobalLibraryAutoRegistration.AddAndSave(asset);
            return true;
        }

        // Builds a recipe as Process will write it and adds it to the tested recipes, in place of an earlier test
        // of the same recipe. What it replaces goes to old, to be destroyed once the avatars are rebuilt (which
        // is not done here). Returns the wardrobe slots it suppresses on top of its own.
        private List<string> AddPreview(RecipeBuilderRecipe recipe, List<UMAWardrobeRecipe> old)
        {
            // One preview per plan recipe.
            for (int i = previews.Count - 1; i >= 0; i--)
            {
                if (previewIds[i] != recipe.id && previews[i] != null) continue;
                if (previews[i] != null) old.Add(previews[i]);
                previews.RemoveAt(i);
                previewIds.RemoveAt(i);
            }
            UMAWardrobeRecipe preview = UMARecipeBuilderPlan.BuildRecipe(recipe, null, true);
            // As Process will write it: with the UMA 3 race, and the body under the piece hidden on a UMA 3 avatar too.
            foreach (string race in plan.RacesToAdd(recipe)) preview.compatibleRaces.Add(race);
            preview.compatibleRaces.RemoveAll(plan.RacesToRemove(recipe).Contains);
            plan.ApplyHides(recipe, preview);
            plan.ApplyMeshHides(recipe, preview);
            ApplyIgnoredHides(recipe, preview);
            // Its Underwear suppression takes the underwear off a UMA 3 avatar too.
            List<string> suppressed = plan.ApplySuppressions(recipe, preview);
            preview.hideFlags = HideFlags.HideAndDontSave;
            previews.Add(preview);
            previewIds.Add(recipe.id);
            return suppressed;
        }

        /// <summary>
        /// Shows several recipes (a set) on the test avatars at once. Each goes on every avatar whose race can
        /// wear it, and the avatars are built once. Where two of them have the same wardrobe slot on an avatar,
        /// the later one in the list has it. Recipes tested before come off first (unlike <see cref="Test"/>,
        /// which adds to them), so the avatars wear these and nothing else. Returns how many of them are on an
        /// avatar afterwards.
        /// </summary>
        /// <param name="setName">The set's name for the status line, or null for a selection.</param>
        internal int TestAll(IList<RecipeBuilderRecipe> recipes, string setName, bool interactive)
        {
            string lead = string.IsNullOrEmpty(setName) ? string.Empty : "'" + setName + "': ";
            List<DynamicCharacterAvatar> all = Avatars();
            if (all.Count == 0)
            {
                SetStatus("Add a test avatar (a Dynamic Character Avatar in the scene) to try recipes on.");
                return 0;
            }

            // The note at the bottom only gets what went wrong, in numbers; the rows behind View test notes
            // say what happened to each recipe.
            var notes = new List<TestNote>();
            var wearable = new List<RecipeBuilderRecipe>();
            var seen = new List<RecipeBuilderRecipe>();
            int noSlot = 0, noAvatar = 0;
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                if (recipe == null || seen.Contains(recipe)) continue;
                seen.Add(recipe);
                List<string> races = plan.RacesAfterProcess(recipe);
                if (all.Exists(dca => CanTestOn(dca, recipe.wardrobeSlot, races, out _))) wearable.Add(recipe);
                else if (UMARecipeBuilderPlan.IsNone(recipe.wardrobeSlot))
                {
                    noSlot++;
                    notes.Add(new TestNote(recipe.name, string.Empty, "Not tested", "It has no wardrobe slot yet.", TestNote.Warning));
                }
                else
                {
                    noAvatar++;
                    notes.Add(new TestNote(recipe.name, recipe.wardrobeSlot, "Not tested", "No test avatar can wear it.", TestNote.Warning));
                }
            }
            string skipped = (noSlot > 0 ? " " + RecipeCount(noSlot) + " not tested: no wardrobe slot yet." : string.Empty) +
                             (noAvatar > 0 ? " No test avatar can wear " + RecipeCount(noAvatar) + "." : string.Empty);
            const string seeNotes = " View test notes lists them.";
            if (wearable.Count == 0)
            {
                SetTestNotes(notes, lead + "nothing was put on the avatars.");
                SetStatus(lead + "nothing was put on the avatars." + skipped + (notes.Count > 0 ? seeNotes : string.Empty));
                return 0;
            }

            var missing = new List<Object>();
            foreach (RecipeBuilderRecipe recipe in wearable)
            {
                foreach (Object asset in UMARecipeBuilderPlan.MissingFromLibrary(recipe))
                {
                    if (!missing.Contains(asset)) missing.Add(asset);
                }
            }
            if (!AddToLibrary(missing, interactive))
            {
                SetStatus(lead + "not tested: " + missing.Count + " of the slots and overlays are not in the Global Library.");
                return 0;
            }

            var old = new List<UMAWardrobeRecipe>();
            // What was tested before comes off. The avatars are built once, below, with the new ones only; in
            // Play mode that build also gives a wardrobe slot nothing uses any more back what the avatar wore.
            foreach (UMAWardrobeRecipe preview in previews)
            {
                if (preview != null) old.Add(preview);
            }
            previews.Clear();
            previewIds.Clear();
            var suppressed = new List<string>();
            foreach (RecipeBuilderRecipe recipe in TestOrder(wearable))
            {
                foreach (string slot in AddPreview(recipe, old))
                {
                    if (!suppressed.Contains(slot)) suppressed.Add(slot);
                }
            }
            // One that a later one replaces on every avatar is not worn.
            old.AddRange(DropUnworn());
            WearPreviews();
            foreach (UMAWardrobeRecipe gone in old) DestroyImmediate(gone);

            int worn = wearable.FindAll(IsTested).Count;
            foreach (RecipeBuilderRecipe recipe in wearable)
            {
                if (IsTested(recipe))
                {
                    List<string> races = plan.RacesAfterProcess(recipe);
                    List<DynamicCharacterAvatar> on = all.FindAll(dca => CanTestOn(dca, recipe.wardrobeSlot, races, out _));
                    notes.Add(new TestNote(recipe.name, recipe.wardrobeSlot, "Worn", "On " + string.Join(", ", on.ConvertAll(a => a.name)) + ".", TestNote.Info));
                    continue;
                }
                // What another recipe of the same wardrobe slot replaced, with the one that has the slot.
                RecipeBuilderRecipe winner = wearable.Find(r => r != recipe && IsTested(r) && r.wardrobeSlot == recipe.wardrobeSlot);
                notes.Add(new TestNote(recipe.name, recipe.wardrobeSlot, "Not shown",
                    winner != null ? "'" + winner.name + "' has its wardrobe slot." : "Another recipe has its wardrobe slot.", TestNote.Info));
            }
            foreach (string failure in buildFailures)
            {
                notes.Add(new TestNote(failure, string.Empty, "Not built", "This avatar could not be built: see the Console.", TestNote.Error));
            }
            SetTestNotes(notes, lead + (worn == 1 ? "1 recipe is" : worn + " recipes are") + " on " + string.Join(", ", all.ConvertAll(a => a.name)) + "." +
                                (suppressed.Count > 0 ? " " + string.Join(" and ", suppressed) + (suppressed.Count == 1 ? " is" : " are") + " suppressed too, with Underwear." : string.Empty) +
                                " Nothing is saved; Remove all takes them off again.");
            string problems = (skipped + BuildFailureNote()).Trim();
            SetStatus(problems.Length > 0 ? lead + problems + (skipped.Length > 0 ? seeNotes : string.Empty) : string.Empty);
            RefreshTestState();
            return worn;
        }

        /// <summary>
        /// The order in which the recipes of a set go on the avatars. Where two have the same wardrobe slot on an
        /// avatar, the one put on last is worn, so the recipes that are only planned here (made for a slot that
        /// had no recipe) go first and the saved recipes after them: a saved recipe is not replaced by a planned
        /// one. Otherwise the order of the list stands, and of two saved recipes the later one is worn.
        /// </summary>
        internal static List<RecipeBuilderRecipe> TestOrder(IList<RecipeBuilderRecipe> recipes)
        {
            var order = new List<RecipeBuilderRecipe>();
            foreach (RecipeBuilderRecipe recipe in recipes) if (recipe != null && recipe.asset == null) order.Add(recipe);
            foreach (RecipeBuilderRecipe recipe in recipes) if (recipe != null && recipe.asset != null) order.Add(recipe);
            return order;
        }

        /// <summary>Takes several tested recipes (a set) off the avatars again and rebuilds them once, with the others still on.</summary>
        internal int RemoveTests(IList<RecipeBuilderRecipe> recipes, string setName)
        {
            var indices = new List<int>();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                int index = recipe != null ? previewIds.IndexOf(recipe.id) : -1;
                if (index >= 0 && !indices.Contains(index)) indices.Add(index);
            }
            if (indices.Count == 0) return 0;
            int count = indices.Count;
            TakeOff(indices);
            SetStatus((string.IsNullOrEmpty(setName) ? string.Empty : "'" + setName + "': ") + (count == 1 ? "1 recipe is" : count + " recipes are") + " off the " +
                      (avatars.Count == 1 ? "avatar" : "avatars") + " again." + BuildFailureNote());
            RefreshTestState();
            return count;
        }

        /// <summary>Takes every tested recipe off the test avatars again. The list is not changed.</summary>
        internal void RemoveAllTests()
        {
            RestoreAvatar();
            SetTestNotes(null, null);
            RefreshTestState();
        }

        // "A, B (another race); C (no UMA generator)": the avatars a recipe is not on, by reason.
        private static string NotOnNote(List<KeyValuePair<string, string>> notOn)
        {
            var reasons = new List<string>();
            foreach (KeyValuePair<string, string> pair in notOn)
            {
                if (!reasons.Contains(pair.Value)) reasons.Add(pair.Value);
            }
            return string.Join("; ", reasons.ConvertAll(r => string.Join(", ", notOn.FindAll(n => n.Value == r).ConvertAll(n => n.Key)) + " (" + r + ")"));
        }

        /// <summary>True while the recipe is worn on a test avatar.</summary>
        internal bool IsTested(RecipeBuilderRecipe recipe)
        {
            return recipe != null && previewIds.Contains(recipe.id);
        }

        /// <summary>Takes one tested recipe off the avatars again and rebuilds them with the others still on.</summary>
        internal bool RemoveTest(RecipeBuilderRecipe recipe)
        {
            if (recipe == null) return false;
            int index = previewIds.IndexOf(recipe.id);
            if (index < 0) return false;
            TakeOff(new List<int> { index });
            SetStatus("'" + recipe.name + "' is off the " + (avatars.Count == 1 ? "avatar" : "avatars") + " again." + BuildFailureNote());
            RefreshTestState();
            return true;
        }

        // Recipes that are no longer in the list (removed, or merged into another) come off the avatars.
        private void PrunePreviews()
        {
            var gone = new List<int>();
            for (int i = 0; i < previewIds.Count; i++)
            {
                if (plan.FindRecipe(previewIds[i]) == null) gone.Add(i);
            }
            if (gone.Count > 0) TakeOff(gone);
        }

        // Removes the previews at these positions and rebuilds the avatars without them. In Play mode that
        // also gives their wardrobe slots back what they had, before the objects go.
        private void TakeOff(List<int> indices)
        {
            indices.Sort();
            var gone = new List<UMAWardrobeRecipe>();
            for (int n = indices.Count - 1; n >= 0; n--)
            {
                int i = indices[n];
                if (previews[i] != null) gone.Add(previews[i]);
                previews.RemoveAt(i);
                previewIds.RemoveAt(i);
            }
            WearPreviews();
            foreach (UMAWardrobeRecipe preview in gone) DestroyImmediate(preview);
        }

        // Play mode: puts back what an avatar wore in a wardrobe slot before Test replaced it.
        private void PutBack(int record)
        {
            DynamicCharacterAvatar dca = playAvatars[record];
            if (dca != null)
            {
                if (playOriginals[record] != null) dca.SetSlot(playOriginals[record]);
                else dca.ClearSlot(playSlots[record]);
            }
            playAvatars.RemoveAt(record);
            playSlots.RemoveAt(record);
            playOriginals.RemoveAt(record);
        }

        // Gives one avatar its own wardrobe back.
        private void RestoreOne(DynamicCharacterAvatar dca)
        {
            if (dca == null) return;
            if (Application.isPlaying)
            {
                for (int i = playAvatars.Count - 1; i >= 0; i--)
                {
                    if (playAvatars[i] == dca) PutBack(i);
                }
                BuildSafely(dca, () => dca.BuildCharacter(true));
            }
            else if (dca.umaGenerator != null)
            {
                BuildSafely(dca, () => dca.BuildNow());
            }
        }

        // The rows' Test / Remove buttons and the detail pane follow what is on the avatar.
        private void RefreshTestState()
        {
            if (tree != null) tree.RefreshItems();
            RefreshDetail();
            RefreshButtons();
        }

        // --- test colours ------------------------------------------------------------------------------

        /// <summary>The popup with the earthy test colours for one overlay on one slot.</summary>
        internal sealed class TestColorPopup : PopupWindowContent
        {
            private readonly Action<int> choose;
            private readonly string current;

            public TestColorPopup(string currentName, Action<int> onChoose)
            {
                current = currentName;
                choose = onChoose;
            }

            public override Vector2 GetWindowSize()
            {
                return new Vector2(214f, 132f);
            }

            public override VisualElement CreateGUI()
            {
                return BuildContent();
            }

            internal VisualElement BuildContent()
            {
                var root = new VisualElement();
                var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
                if (style != null) root.styleSheets.Add(style);
                root.AddToClassList("rb-tint-popup");
                root.Add(Text("Test colour" + (current != null ? ": " + current : string.Empty), "rb-tint-title"));
                root.Add(Text("Only for Test. Not saved in the recipe.", "rb-detail-note"));
                VisualElement greens = Row(root, "rb-tint-row");
                VisualElement browns = Row(root, "rb-tint-row");
                for (int i = 0; i < RecipeBuilderTestPalette.Colors.Length; i++)
                {
                    int index = i;
                    var swatch = new Button(() => Pick(index)) { tooltip = RecipeBuilderTestPalette.Names[i], name = "color" + i };
                    swatch.AddToClassList("rb-swatch");
                    swatch.AddToClassList("rb-swatch-large");
                    swatch.EnableInClassList("rb-swatch-current", RecipeBuilderTestPalette.Names[i] == current);
                    swatch.style.backgroundColor = (Color)RecipeBuilderTestPalette.Colors[i];
                    (i < RecipeBuilderTestPalette.GreenCount ? greens : browns).Add(swatch);
                }
                root.Add(new Button(() => Pick(-1)) { text = "No colour", name = "none", tooltip = "The overlay as it is, untinted." });
                return root;
            }

            internal void Pick(int index)
            {
                choose(index);
                if (editorWindow != null) editorWindow.Close();
            }
        }

        private void ShowTestColorPopup(RecipeBuilderSlot slot, OverlayDataAsset overlay, VisualElement anchor)
        {
            if (slot == null || overlay == null) return;
            string current = slot.TryGetTestColor(overlay, out Color color) ? RecipeBuilderTestPalette.NameOf(color) : null;
            UnityEditor.PopupWindow.Show(anchor.worldBound, new TestColorPopup(current, index => SetTestColor(slot, overlay, index)));
        }

        /// <summary>
        /// Gives an overlay one of the palette's test colours (-1 for none). A recipe that is on the test
        /// avatar is rebuilt with it right away. The colour is never written to the recipe asset.
        /// </summary>
        internal void SetTestColor(RecipeBuilderSlot slot, OverlayDataAsset overlay, int paletteIndex)
        {
            if (slot == null || overlay == null) return;
            if (paletteIndex >= 0 && paletteIndex < RecipeBuilderTestPalette.Colors.Length) slot.SetTestColor(overlay, RecipeBuilderTestPalette.Colors[paletteIndex]);
            else slot.ClearTestColor(overlay);

            RecipeBuilderRecipe recipe = plan.RecipeOf(slot);
            // A colour on an overlay that draws nothing on the slot cannot show: say so rather than leave it a puzzle.
            bool cannotShow = paletteIndex >= 0 && slot.overlays.IndexOf(overlay) > 0 && UMARecipeBuilderCoverage.DrawsNothing(slot.slot, overlay);
            if (IsTested(recipe) && HasAvatars)
            {
                Test(recipe, false);
                if (cannotShow) SetStatus(NothingNote(overlay));
            }
            else if (cannotShow)
            {
                SetStatus(NothingNote(overlay));
                RefreshTestState();
            }
            else
            {
                SetStatus(!HasAvatars
                    ? "Test colour set. Add a test avatar and press Test to see it."
                    : "Test colour set. Press Test on '" + (recipe != null ? recipe.name : "the recipe") + "' to see it.");
                RefreshTestState();
            }
        }

        private static string NothingNote(OverlayDataAsset overlay)
        {
            return "'" + UMARecipeBuilderPlan.OverlayName(overlay) + "' is transparent over this whole slot, so the overlay under it shows through everywhere, " +
                   "with its own colour, and a colour on this one has nothing to colour.";
        }

        // The swatch shows the overlay's test colour; white is "no colour".
        private static void StyleSwatch(Button swatch, RecipeBuilderSlot slot, OverlayDataAsset overlay)
        {
            bool has = slot.TryGetTestColor(overlay, out Color color);
            swatch.style.backgroundColor = has ? color : Color.white;
            swatch.EnableInClassList("rb-swatch-none", !has);
            string name = has ? RecipeBuilderTestPalette.NameOf(color) : null;
            swatch.tooltip = "Test colour: " + (has ? name ?? "custom" : "none") + ". Click to pick an earthy green or brown to tint this overlay with on the test avatar. " +
                             "Every overlay can have one. An overlay is merged onto the ones under it by its alpha, so where it is opaque its colour is the one that shows. It is not saved in the recipe.";
        }

        /// <summary>Takes the tested recipes off the avatars again.</summary>
        internal void RestoreAvatar()
        {
            RestoreTestMaterials();
            if (previews.Count > 0 && HasAvatars)
            {
                buildFailures.Clear();
                foreach (DynamicCharacterAvatar dca in Avatars()) RestoreOne(dca);
                SetStatus((avatars.Count == 1 ? "The avatar is back to its own wardrobe." : "The avatars are back to their own wardrobes.") + BuildFailureNote());
            }
            DestroyPreviews();
        }

        private void DestroyPreviews()
        {
            RestoreTestMaterials();
            foreach (UMAWardrobeRecipe preview in previews)
            {
                if (preview != null) DestroyImmediate(preview);
            }
            previews.Clear();
            previewIds.Clear();
            playAvatars.Clear();
            playSlots.Clear();
            playOriginals.Clear();
        }

        // --- settings ----------------------------------------------------------------------------------

        /// <summary>
        /// Reads the settings the window had last time (the options, the UMA Material, the folder and where its
        /// recipes are saved) into a new window, which keeps saving them from then on. A window that has them
        /// already is left as it is. The test avatars are not among them: they belong to a scene.
        /// </summary>
        /// <param name="restoreFolder">Scan the folder of last time, when the window has none yet.</param>
        internal void LoadSettings(bool restoreFolder)
        {
            if (usesSettings) return;
            usesSettings = true;
            UMARecipeBuilderSettings.Load(plan, out string folder, out string outputFolder);
            // A folder that was moved since has no list to scan, but the list that was kept for it is still
            // good: its assets are found wherever they are now, and the folder follows them (RefreshAll).
            bool there = !string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder);
            if (restoreFolder && string.IsNullOrEmpty(plan.folder) && !string.IsNullOrEmpty(folder))
            {
                if (UMARecipeBuilderSettings.TryLoadPlan(plan, folder))
                {
                    // The list as it was left, edits and all. Rescan reads the folder again.
                    hideSets.Clear();
                    processed = false;
                    selectedIds.Clear();
                    setPaths.Clear();
                    status = "The list of " + plan.folder + " is as you left it, with your changes to it. Rescan reads the folder again and drops them.";
                }
                else if (there)
                {
                    SetFolder(folder);
                }
                if (!string.IsNullOrEmpty(plan.folder) && IsProjectFolder(outputFolder))
                {
                    plan.outputFolder = outputFolder;
                    SaveSettings();
                }
            }
            RefreshAll(true);
        }

        private void SaveSettings()
        {
            if (usesSettings) UMARecipeBuilderSettings.Save(plan);
        }

        // --- process -----------------------------------------------------------------------------------

        private void OnProcess()
        {
            ProcessWithQuestions(null);
        }

        // Process all below: only the recipes under the selected rows (the selected recipes, and those of the selected sets).
        private void OnProcessBelow()
        {
            List<RecipeBuilderRecipe> below = SelectedWithSets();
            if (below.Count == 0)
            {
                SetStatus("Select a set, or one or more recipes, to process only those.");
                return;
            }
            ProcessWithQuestions(below);
        }

        // Asks what Process asks (recipes that are not complete, files that exist, overlays that get another UMA
        // Material) about the recipes to write, then writes them. only: part of the list, or null for all of it.
        private void ProcessWithQuestions(List<RecipeBuilderRecipe> only)
        {
            if (plan.recipes.Count == 0) return;
            List<RecipeBuilderRecipe> toWrite = only ?? plan.recipes;
            if (!IsProjectFolder(plan.outputFolder))
            {
                EditorUtility.DisplayDialog("Content Doctor", "'Save recipes to' must be a folder inside Assets, for example Assets/MyContent/Recipes.", "OK");
                return;
            }

            var incomplete = new List<string>();
            foreach (RecipeBuilderRecipe recipe in toWrite)
            {
                List<string> issues = plan.Issues(recipe);
                if (issues.Count > 0) incomplete.Add(recipe.name + ": " + issues[0]);
            }
            bool skip = false;
            if (incomplete.Count > 0)
            {
                string list = string.Join("\n", incomplete.Take(12)) + (incomplete.Count > 12 ? "\n..." : string.Empty);
                int choice = EditorUtility.DisplayDialogComplex("Content Doctor",
                    incomplete.Count + " of " + toWrite.Count + " recipes are not complete:\n\n" + list, "Create all anyway", "Cancel", "Skip those");
                if (choice == 1) return;
                skip = choice == 2;
            }

            List<RecipeBuilderRecipe> existing = plan.RecipesThatExist().FindAll(r => r.asset == null && toWrite.Contains(r));
            if (existing.Count > 0)
            {
                string list = string.Join("\n", existing.Take(12).Select(r => plan.AssetPath(r))) + (existing.Count > 12 ? "\n..." : string.Empty);
                if (!EditorUtility.DisplayDialog("Content Doctor",
                        existing.Count + " recipes already exist and will be updated (their slots, overlays, wardrobe slot and races are replaced):\n\n" + list,
                        "Update them", "Cancel"))
                {
                    return;
                }
            }

            // Tested recipes carry their new material in memory; what is saved counts here.
            bool testing = testOverlays.Count > 0;
            RestoreTestMaterials();
            List<KeyValuePair<OverlayDataAsset, UMAMaterial>> materials = plan.MaterialChanges(only);
            if (materials.Count > 0)
            {
                int outside = materials.FindAll(m => !plan.allOverlays.Contains(m.Key)).Count;
                string list = string.Join("\n", materials.Take(12).Select(m =>
                    UMARecipeBuilderPlan.OverlayName(m.Key) + ":  " + (m.Key.material != null ? m.Key.material.name : "none") + " → " + m.Value.name)) +
                    (materials.Count > 12 ? "\n..." : string.Empty);
                if (!EditorUtility.DisplayDialog("Content Doctor",
                        (materials.Count == 1 ? "1 overlay asset gets" : materials.Count + " overlay assets get") +
                        " another UMA Material (a slot takes its UMA Material from its overlays):\n\n" + list +
                        (outside > 0 ? "\n\n" + (outside == 1 ? "1 of them is" : outside + " of them are") + " outside " + plan.folder + "." : string.Empty) +
                        "\n\nOther recipes that use these overlays get it too.",
                        "Set the material", "Cancel"))
                {
                    if (testing) ApplyTestMaterials();
                    return;
                }
            }
            RecipeBuilderResult result = RunProcess(skip, only);
            if (result != null) ShowResults(result);
            // Cleanup looks at the whole folder: it waits for a Process of the whole list.
            if (result != null && plan.cleanupFiles && only == null) OfferCleanup();
        }

        /// <summary>Brings the list of the last Process run back. Null when there is none.</summary>
        internal UMARecipeBuilderResultsWindow ShowLastResults()
        {
            UMARecipeBuilderResultsWindow window = UMARecipeBuilderResultsWindow.OpenLast();
            if (window == null) SetStatus("There is no list of processed recipes yet: press Process first.");
            RefreshButtons();
            return window;
        }

        /// <summary>Opens the list of the recipes a Process run wrote, each with Ping and Edit.</summary>
        internal UMARecipeBuilderResultsWindow ShowResults(RecipeBuilderResult result)
        {
            if (result == null || result.Recipes.Count == 0) return null;
            return UMARecipeBuilderResultsWindow.Open(result);
        }

        /// <summary>
        /// Selects a saved recipe in the list, scrolls to it and puts it on the test avatars that can wear it, ready
        /// to be fine-tuned on the Recipe Detail tab, which it shows. False when the recipe is not in the list.
        /// </summary>
        internal bool EditRecipe(UMAWardrobeRecipe asset)
        {
            RecipeBuilderRecipe entry = asset != null ? plan.recipes.Find(r => r.asset == asset) : null;
            if (entry == null)
            {
                SetStatus("'" + (asset != null ? asset.name : "The recipe") + "' is not in the list: Rescan, or choose the folder it is in.");
                return false;
            }
            if (HasAvatars && !Application.isPlaying && !IsTested(entry)) Test(entry, false);
            if (tree != null)
            {
                Select(entry.id);
                tree.SetSelectionByIdWithoutNotify(selectedIds);
                tree.ScrollToItemById(entry.id);
                RefreshDetail();
                RefreshButtons();
                SelectTab(1);
            }
            Focus();
            return true;
        }

        /// <summary>Finds the files of the folder that UMA does not need and opens the Cleanup dialog for them.</summary>
        internal void OfferCleanup()
        {
            List<RecipeBuilderCleanupItem> found = UMARecipeBuilderCleanup.Find(plan.folder);
            if (found == null)
            {
                SetStatus("Cleanup was cancelled.");
                return;
            }
            if (found.Count == 0)
            {
                Debug.Log("[UMA] Content Doctor cleanup: no unnecessary files in " + plan.folder + ".");
                return;
            }
            if (cleanupWindow != null) cleanupWindow.Close();
            cleanupWindow = UMARecipeBuilderCleanupWindow.Open(plan.folder, found, r => SetStatus("Cleanup: " + r.Summary()));
        }

        private static bool IsProjectFolder(string path)
        {
            return !string.IsNullOrEmpty(path) && (path == "Assets" || path.StartsWith("Assets/", StringComparison.Ordinal)) && !path.Contains("..");
        }

        /// <summary>Writes the recipes (no questions asked) and reports in the status line and the Console.</summary>
        /// <param name="only">The recipes to write, or null for the whole list.</param>
        internal RecipeBuilderResult RunProcess(bool skipIncomplete, List<RecipeBuilderRecipe> only = null)
        {
            RecipeBuilderResult result;
            // What a test put on the overlays in memory goes first, so Process sees what is saved.
            RestoreTestMaterials();
            try
            {
                result = plan.Process(skipIncomplete, only);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                SetStatus("Failed: " + ex.GetType().Name + ": " + ex.Message);
                return null;
            }
            processed = true;
            Debug.Log("[UMA] Content Doctor: " + result.Summary());
            SetStatus((only != null ? only.Count + " of " + plan.recipes.Count + " recipes processed: " : "Recipes: ") + result.Counts() +
                      (result.Skipped.Count > 0 ? " (see the Console)" : string.Empty) + ". Process again after more changes to update them.");
            if (result.Recipes.Count > 0) EditorGUIUtility.PingObject(result.Recipes[0]);
            // A tested recipe that was skipped still needs its material for the avatar it is on.
            ApplyTestMaterials();
            AfterEdit();
            return result;
        }
    }

    /// <summary>
    /// The Content Doctor's settings that are kept between sessions: its options, the UMA Material, the folder
    /// and where that folder's recipes are saved. They are kept per project, in the Editor's preferences of
    /// this computer, so nothing is written to the project.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal static class UMARecipeBuilderSettings
    {
        /// <summary>Tests set this, so they read and write keys of their own.</summary>
        internal static string Scope = string.Empty;

        private static readonly string[] Names = { "AddToLibrary", "AddUma3Race", "RemoveRetired", "RacePairs", "MeshHides", "Cleanup", "Material", "Folder", "OutputFolder", "Collapsed" };

        private static string Key(string name)
        {
            return "UMA_RecipeBuilder_" + name + "_" + Scope + Application.dataPath.GetHashCode();
        }

        public static void Save(UMARecipeBuilderPlan plan)
        {
            EditorPrefs.SetBool(Key("AddToLibrary"), plan.addToGlobalLibrary);
            EditorPrefs.SetBool(Key("AddUma3Race"), plan.addUma3Race);
            EditorPrefs.SetBool(Key("RemoveRetired"), plan.removeRetiredRaces);
            // One pair per line, the two race names with a tab between them. Unfinished pairs are not kept.
            var pairs = new List<string>();
            foreach (RecipeBuilderRacePair pair in plan.racePairs)
            {
                if (pair != null && pair.IsComplete) pairs.Add(pair.legacyRace + "\t" + pair.newRace);
            }
            EditorPrefs.SetString(Key("RacePairs"), string.Join("\n", pairs));
            EditorPrefs.SetBool(Key("MeshHides"), plan.applyMeshHides);
            EditorPrefs.SetBool(Key("Cleanup"), plan.cleanupFiles);
            string materialPath = plan.material != null ? AssetDatabase.GetAssetPath(plan.material) : null;
            EditorPrefs.SetString(Key("Material"), string.IsNullOrEmpty(materialPath) ? string.Empty : AssetDatabase.AssetPathToGUID(materialPath));
            EditorPrefs.SetString(Key("Folder"), plan.folder ?? string.Empty);
            EditorPrefs.SetString(Key("OutputFolder"), plan.outputFolder ?? string.Empty);
        }

        /// <summary>Sets the plan's options and UMA Material. The folder is returned, for the window to scan.</summary>
        public static void Load(UMARecipeBuilderPlan plan, out string folder, out string outputFolder)
        {
            plan.addToGlobalLibrary = EditorPrefs.GetBool(Key("AddToLibrary"), plan.addToGlobalLibrary);
            plan.addUma3Race = EditorPrefs.GetBool(Key("AddUma3Race"), plan.addUma3Race);
            plan.removeRetiredRaces = EditorPrefs.GetBool(Key("RemoveRetired"), plan.removeRetiredRaces);
            if (EditorPrefs.HasKey(Key("RacePairs")))
            {
                plan.racePairs.Clear();
                foreach (string line in EditorPrefs.GetString(Key("RacePairs"), string.Empty).Split('\n'))
                {
                    string[] names = line.Split('\t');
                    var pair = new RecipeBuilderRacePair();
                    if (names.Length == 2)
                    {
                        pair.legacyRace = names[0];
                        pair.newRace = names[1];
                    }
                    if (pair.IsComplete) plan.racePairs.Add(pair);
                }
            }
            plan.applyMeshHides = EditorPrefs.GetBool(Key("MeshHides"), plan.applyMeshHides);
            plan.cleanupFiles = EditorPrefs.GetBool(Key("Cleanup"), plan.cleanupFiles);
            string guid = EditorPrefs.GetString(Key("Material"), string.Empty);
            if (!string.IsNullOrEmpty(guid))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                UMAMaterial material = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<UMAMaterial>(path);
                if (material != null) plan.material = material;
            }
            folder = EditorPrefs.GetString(Key("Folder"), string.Empty);
            outputFolder = EditorPrefs.GetString(Key("OutputFolder"), string.Empty);
        }

        // The list as it stands, in the project's Library folder (not an asset, not in version control).
        private static string PlanPath()
        {
            return "Library/UMA/ContentDoctorList" + (Scope.Length > 0 ? "_" + Scope.TrimEnd('_') : string.Empty) + ".json";
        }

        /// <summary>Keeps the list as it stands: the recipes with their slots and overlays, as edited.</summary>
        public static void SavePlan(UMARecipeBuilderPlan plan)
        {
            try
            {
                string path = PlanPath();
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                string json = EditorJsonUtility.ToJson(plan);
                if (!System.IO.File.Exists(path) || System.IO.File.ReadAllText(path) != json) System.IO.File.WriteAllText(path, json);
            }
            catch (Exception)
            {
                // The list is still in the window; it is only not kept for the next one.
            }
        }

        /// <summary>
        /// Puts the list that was kept for <paramref name="folder"/> into the plan. The plan's options are left as
        /// they are. False, and the plan untouched, when there is none for that folder.
        /// </summary>
        public static bool TryLoadPlan(UMARecipeBuilderPlan plan, string folder)
        {
            try
            {
                string path = PlanPath();
                if (!System.IO.File.Exists(path)) return false;
                var kept = new UMARecipeBuilderPlan();
                EditorJsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(path), kept);
                string wanted = (folder ?? string.Empty).Replace('\\', '/').TrimEnd('/');
                if (kept.folder != wanted || kept.recipes.Count + kept.allSlots.Count == 0) return false;
                // Assets that were deleted since: the slot or overlay is gone from the list too.
                kept.allSlots.RemoveAll(a => a == null);
                kept.allOverlays.RemoveAll(a => a == null);
                foreach (RecipeBuilderRecipe recipe in kept.recipes)
                {
                    recipe.slots.RemoveAll(sl => sl == null || sl.slot == null);
                    foreach (RecipeBuilderSlot slot in recipe.slots) slot.overlays.RemoveAll(o => o == null);
                }
                string json = EditorJsonUtility.ToJson(kept);
                var options = new UMARecipeBuilderPlan();
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(plan), options);
                EditorJsonUtility.FromJsonOverwrite(json, plan);
                plan.addToGlobalLibrary = options.addToGlobalLibrary;
                plan.addUma3Race = options.addUma3Race;
                plan.removeRetiredRaces = options.removeRetiredRaces;
                plan.applyMeshHides = options.applyMeshHides;
                plan.cleanupFiles = options.cleanupFiles;
                plan.material = options.material;
                plan.racePairs = options.racePairs;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Keeps which folders and recipes are collapsed in the list.</summary>
        public static void SaveCollapsed(IList<string> keys)
        {
            EditorPrefs.SetString(Key("Collapsed"), keys == null ? string.Empty : string.Join("\n", keys));
        }

        /// <summary>The folders and recipes that were left collapsed in the list.</summary>
        public static List<string> LoadCollapsed()
        {
            var keys = new List<string>();
            foreach (string line in EditorPrefs.GetString(Key("Collapsed"), string.Empty).Split('\n'))
            {
                if (line.Length > 0 && !keys.Contains(line)) keys.Add(line);
            }
            return keys;
        }

        /// <summary>Forgets the settings (of the current <see cref="Scope"/>).</summary>
        public static void Clear()
        {
            foreach (string name in Names) EditorPrefs.DeleteKey(Key(name));
            try { if (System.IO.File.Exists(PlanPath())) System.IO.File.Delete(PlanPath()); } catch (Exception) { }
        }
    }
}
