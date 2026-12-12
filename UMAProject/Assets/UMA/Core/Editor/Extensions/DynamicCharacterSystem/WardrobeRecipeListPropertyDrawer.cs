#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System;

namespace UMA.CharacterSystem.Editors
{
    [CustomPropertyDrawer(typeof(DynamicCharacterAvatar.WardrobeRecipeList))]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class WardrobeRecipeListPropertyDrawer : PropertyDrawer
    {
        public List<string> recipes = new List<string>();
        public List<string> recipeMenu = new List<string>();
        public List<string> recipeSlots = new List<string>();
        public List<bool> recipeMenuIsAddAll = new List<bool>();
        public string LastRace = "";
        private string lastDropdownSignature = string.Empty;
        private bool dropdownInitialized;
        private readonly AvatarInspectorRefreshGate dropdownRefresh = new AvatarInspectorRefreshGate(1.0);
        private DynamicCharacterAvatar dropdownAvatar;
        private RaceData dropdownRace;
        private string[] recipeMenuLabels = Array.Empty<string>();
        private string[] wardrobeSlotLabels = Array.Empty<string>();
        private int dropdownRefreshCount;
        private static readonly Unity.Profiling.ProfilerMarker MenuRefreshMarker = new Unity.Profiling.ProfilerMarker("UMA.DCAInspector.RefreshWardrobeMenu");
        public static int lastAdded = -1;
        public static int selectedSlotIndex = 0;

        public DynamicCharacterAvatar thisDCA;
        public bool changed = false;
        static bool defaultOpen = true;
        Texture warningIcon;
        int wardrobeRecipePickerID = -1;
        bool recipesIndexed = false;
        public static bool ShowOnlyCompatibleRecipes = false;
        public static bool ShowOnlySelectedSlot = false;
        public static bool ShowOnlyActive = false;
        public static bool ToggleAll = false;

        private static bool IsEditorBusy => EditorApplication.isCompiling || EditorApplication.isUpdating;

        private static UMAAssetIndexer TryGetIndexer()
        {
            try { return UMAAssetIndexer.Instance; }
            catch { return null; }
        }

        private void ScheduleRebuildRaceRecipes()
        {
            // Schedule when editor is idle and indexer is available
            EditorApplication.delayCall += () =>
            {
                if (IsEditorBusy) { ScheduleRebuildRaceRecipes(); return; }
                var idx = TryGetIndexer();
                if (idx == null) { ScheduleRebuildRaceRecipes(); return; }
                try { idx.RebuildRaceRecipes(); } catch { }
            };
        }

        private void EnsureDCA(SerializedProperty property)
        {
            if (thisDCA == null)
            {
                try
                {
                    thisDCA = property?.serializedObject?.targetObject as DynamicCharacterAvatar;
                }
                catch { thisDCA = null; }
            }
        }

        private Dictionary<string, List<UMATextRecipe>> GetAvailableRecipesForCurrentRace(
            RaceData raceData)
        {
            if (thisDCA == null)
            {
                return null;
            }

            try
            {
                thisDCA.preloadWardrobeRecipes?.GetRecipesForRace(
                    thisDCA.activeRace.name,
                    raceData);
            }
            catch { }

            Dictionary<string, List<UMATextRecipe>> availableRecipes = null;
            try
            {
                availableRecipes = thisDCA.AvailableRecipes;
            }
            catch { }

            return availableRecipes;
        }

        private string BuildDropdownSignature(
            string race,
            RaceData raceData,
            Dictionary<string, List<UMATextRecipe>> availableRecipes)
        {
            List<string> orderedSlots = new List<string>();
            HashSet<string> seenSlots = new HashSet<string>();

            IList<string> raceSlots = raceData != null ? raceData.wardrobeSlots : null;
            if (raceSlots != null)
            {
                for (int i = 0; i < raceSlots.Count; i++)
                {
                    string slot = raceSlots[i] ?? string.Empty;
                    if (seenSlots.Add(slot))
                    {
                        orderedSlots.Add(slot);
                    }
                }
            }

            if (availableRecipes != null)
            {
                List<string> extraSlots = new List<string>();
                foreach (var kvp in availableRecipes)
                {
                    string slot = kvp.Key ?? string.Empty;
                    if (seenSlots.Add(slot))
                    {
                        extraSlots.Add(slot);
                    }
                }
                extraSlots.Sort(StringComparer.Ordinal);
                orderedSlots.AddRange(extraSlots);
            }

            List<string> slotEntries = new List<string>(orderedSlots.Count);
            for (int i = 0; i < orderedSlots.Count; i++)
            {
                string slot = orderedSlots[i];
                List<string> recipeNames = new List<string>();
                if (availableRecipes != null && availableRecipes.TryGetValue(slot, out var slotRecipes) && slotRecipes != null)
                {
                    for (int recipeIndex = 0; recipeIndex < slotRecipes.Count; recipeIndex++)
                    {
                        var recipe = slotRecipes[recipeIndex];
                        if (recipe != null)
                        {
                            recipeNames.Add(recipe.name);
                        }
                    }
                }
                recipeNames.Sort(StringComparer.Ordinal);
                slotEntries.Add(slot + ":" + string.Join(",", recipeNames));
            }

            return (race ?? string.Empty) + "|" + string.Join(";", slotEntries);
        }

        public void SetupDropdown(string race, RaceData raceData)
        {
            // Public callers explicitly request a refresh (e.g. an index repair).
            EnsureDropdown(race, raceData, true);
        }

        private void EnsureDropdown(string race, RaceData raceData, bool force = false)
        {
            if (!dropdownRefresh.ShouldRefresh(EditorApplication.timeSinceStartup,
                force || !dropdownInitialized || dropdownAvatar != thisDCA || dropdownRace != raceData || LastRace != race))
                return;
            dropdownAvatar = thisDCA;
            dropdownRace = raceData;
            dropdownRefreshCount++;
            using var menuMarker = MenuRefreshMarker.Auto();
            var availableRecipes = GetAvailableRecipesForCurrentRace(raceData);
            string currentSignature = BuildDropdownSignature(
                race,
                raceData,
                availableRecipes);

			// An empty menu is a valid cached result. Rebuild only when its inputs change
            // or an explicit invalidation occurs.
			if (!dropdownInitialized ||
                LastRace != race ||
                lastDropdownSignature != currentSignature)
            {
                dropdownInitialized = true;
                LastRace = race;
                lastDropdownSignature = currentSignature;
                recipes.Clear();
                recipeMenu.Clear();
                recipeSlots.Clear();
                recipeMenuIsAddAll.Clear();
				if (availableRecipes != null && availableRecipes.Count > 0)
                {
                    try
                    {
                        IList<string> slots = raceData != null ? raceData.wardrobeSlots : null;
                        if (slots != null && slots.Count > 0)
                        {
                            for (int si = 0; si < slots.Count; si++)
                            {
                                string slot = slots[si];
                                if (string.IsNullOrEmpty(slot)) continue;
                                if (!availableRecipes.TryGetValue(slot, out var list) || list == null) continue;
                                 int addedForSlot = 0;
                                for (int ri = 0; ri < list.Count; ri++)
                                {
                                    var recipe = list[ri];
                                    if (recipe == null) continue;
                                    recipes.Add(recipe.name);
                                    recipeMenu.Add(slot + "/" + recipe.name);
                                       recipeSlots.Add(slot);
                                        recipeMenuIsAddAll.Add(false);
                                        addedForSlot++;
                                }
                                   if (addedForSlot > 0)
                                    {
                                        recipes.Add(string.Empty);
                                        recipeMenu.Add(slot + "/Add All");
                                        recipeSlots.Add(slot);
                                        recipeMenuIsAddAll.Add(true);
                                    }
                            }
                        }
                        else
                        {
                            foreach (var kvp in availableRecipes)
                            {
                                var list = kvp.Value;
                                if (list == null) continue;
                                 int addedForSlot = 0;
                                for (int ri = 0; ri < list.Count; ri++)
                                {
                                    var recipe = list[ri];
                                    if (recipe == null) continue;
                                    recipes.Add(recipe.name);
                                    recipeMenu.Add(kvp.Key + "/" + recipe.name);
                                       recipeSlots.Add(kvp.Key);
                                        recipeMenuIsAddAll.Add(false);
                                        addedForSlot++;
                                }
                                   if (addedForSlot > 0)
                                    {
                                        recipes.Add(string.Empty);
                                        recipeMenu.Add(kvp.Key + "/Add All");
                                        recipeSlots.Add(kvp.Key);
                                        recipeMenuIsAddAll.Add(true);
                                    }
                            }
                        }
                    }
                    catch { /* ignore during reload */ }
                }
                recipeMenuLabels = recipeMenu.ToArray();
                wardrobeSlotLabels = raceData?.wardrobeSlots?.ToArray() ?? Array.Empty<string>();
            }
        }

        private void AddAllRecipesForSlot(SerializedProperty thisRecipesProp, string slot)
        {
            if (thisRecipesProp == null || thisDCA == null || string.IsNullOrEmpty(slot)) return;

            ToggleAll = true; // keep Toggle checkbox enabled as requested

            var availableRecipes = thisDCA.AvailableRecipes;
            if (availableRecipes == null || !availableRecipes.TryGetValue(slot, out var slotRecipes) || slotRecipes == null || slotRecipes.Count == 0)
            {
                return;
            }

            string firstRecipeName = string.Empty;
            for (int i = 0; i < slotRecipes.Count; i++)
            {
                var recipe = slotRecipes[i];
                if (recipe == null) continue;
                if (string.IsNullOrEmpty(firstRecipeName))
                {
                    firstRecipeName = recipe.name;
                }

                var recipeAsset = TryGetIndexer()?.GetRecipe(recipe.name, false);
                if (recipeAsset != null)
                {
                    AddRecipe(thisRecipesProp, recipeAsset);
                }
            }

            for (int i = 0; i < thisRecipesProp.arraySize; i++)
            {
                SerializedProperty element = thisRecipesProp.GetArrayElementAtIndex(i);
                if (element == null) continue;

                string recipeName = element.FindPropertyRelative("_recipeName").stringValue;
                var recipeAsset = SafeGetRecipeByName(recipeName, i);
                if (recipeAsset == null || recipeAsset.wardrobeSlot != slot) continue;

                bool enabled = !string.IsNullOrEmpty(firstRecipeName) && recipeName == firstRecipeName;
                element.FindPropertyRelative("_enabledInDefaultWardrobe").boolValue = enabled;
            }

            changed = true;
            thisRecipesProp.serializedObject.ApplyModifiedProperties();
        }

        //Make a drop area for wardrobe recipes
        private void DropAreaGUI(Rect dropArea, SerializedProperty thisRecipesProp)
        {
            if (thisRecipesProp == null) return;
            var evt = Event.current;
            // Click-to-pick
            if (evt.type == EventType.MouseUp)
            {
                if (dropArea.Contains(evt.mousePosition))
                {
                    wardrobeRecipePickerID = EditorGUIUtility.GetControlID(new GUIContent("wrObjectPicker"), FocusType.Passive);
                    EditorGUIUtility.ShowObjectPicker<UMAWardrobeRecipe>(null, false, "", wardrobeRecipePickerID);
                    Event.current.Use();//stops the Mismatched LayoutGroup errors
                    return;
                }
            }
            if (evt.commandName == "ObjectSelectorUpdated" && EditorGUIUtility.GetObjectPickerControlID() == wardrobeRecipePickerID)
            {
                if (IsEditorBusy) return;
                UMAWardrobeRecipe uwr = EditorGUIUtility.GetObjectPickerObject() as UMAWardrobeRecipe;
                recipesIndexed = false;
                if (uwr != null && AddRecipe(thisRecipesProp, uwr))
                {
                    if (recipesIndexed)
                    {
                        recipesIndexed = false;
                        var idx = TryGetIndexer();
                        if (idx != null) { try { idx.RebuildRaceRecipes(); } catch { ScheduleRebuildRaceRecipes(); } }
                        else { ScheduleRebuildRaceRecipes(); }
                    }
                }
                if (evt.type != EventType.Layout)
                {
                    Event.current.Use();//stops the Mismatched LayoutGroup errors
                }
                return;
            }

            if (evt.type == EventType.DragUpdated)
            {
                if (dropArea.Contains(evt.mousePosition))
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                }
            }
            if (evt.type == EventType.DragPerform)
            {
                if (dropArea.Contains(evt.mousePosition))
                {
                    DragAndDrop.AcceptDrag();
                    UnityEngine.Object[] draggedObjects = DragAndDrop.objectReferences as UnityEngine.Object[];
                    ProcessDropeedRecipes(thisRecipesProp, draggedObjects);
                }
            }
        }

        private void ProcessDropeedRecipes(SerializedProperty thisRecipesProp, UnityEngine.Object[] draggedObjects)
        {
            if (thisRecipesProp == null || draggedObjects == null) return;
            if (IsEditorBusy) return;

            recipesIndexed = false;
            for (int i = 0; i < draggedObjects.Length; i++)
            {
                if (!draggedObjects[i]) continue;

                var tempRecipeAsset = draggedObjects[i] as UMATextRecipe;
                if (tempRecipeAsset == null)
                {
                    var path = AssetDatabase.GetAssetPath(draggedObjects[i]);
                    if (System.IO.Directory.Exists(path))
                    {
                        RecursiveScanFoldersForAssets(path, thisRecipesProp);
                    }
                    continue;
                }

                if (tempRecipeAsset.recipeType == "Wardrobe" || tempRecipeAsset.recipeType == "WardrobeCollection")
                {
                    AddRecipe(thisRecipesProp, tempRecipeAsset);
                }
            }
            if (recipesIndexed)
            {
                recipesIndexed = false;
                var idx = TryGetIndexer();
                if (idx != null) { try { idx.RebuildRaceRecipes(); } catch { ScheduleRebuildRaceRecipes(); } }
                else { ScheduleRebuildRaceRecipes(); }
            }
        }

        private bool AddRecipe(SerializedProperty thisRecipesProp, UMATextRecipe tempRecipeAsset)
        {
            if (thisRecipesProp == null || tempRecipeAsset == null) return false;

            // A UMA 2 recipe gets its UMA 3 race and mesh hides before its races are copied into the list.
            UMA.Editors.UMALegacyRecipeLibraryHook.ApplyWhenWorn(tempRecipeAsset);

            bool needToAddNew = true;
            for (int ii = 0; ii < thisRecipesProp.arraySize; ii++)
            {
                SerializedProperty thisElement = thisRecipesProp.GetArrayElementAtIndex(ii);
                if (thisElement.FindPropertyRelative("_recipeName").stringValue == tempRecipeAsset.name)
                {
                    int compatibleRacesArraySize = tempRecipeAsset.compatibleRaces.Count;
                    thisRecipesProp.GetArrayElementAtIndex(ii).FindPropertyRelative("_compatibleRaces").arraySize = compatibleRacesArraySize;
                    for (int cr = 0; cr < compatibleRacesArraySize; cr++)
                    {
                        thisRecipesProp.GetArrayElementAtIndex(ii).FindPropertyRelative("_compatibleRaces").GetArrayElementAtIndex(cr).stringValue = tempRecipeAsset.compatibleRaces[cr];
                    }
                    needToAddNew = false;
                }
            }
            if (needToAddNew)
            {
                var idx = TryGetIndexer();
                if (idx != null)
                {
                    try
                    {
                        if (!idx.HasRecipe(tempRecipeAsset.name))
                        {
                            idx.AddRecipe(tempRecipeAsset);
                            recipesIndexed = true;
                        }
                    }
                    catch { /* indexer might be mid-reload */ }
                }
                int newArrayElIndex = thisRecipesProp.arraySize;
                thisRecipesProp.InsertArrayElementAtIndex(newArrayElIndex);
                thisRecipesProp.serializedObject.ApplyModifiedProperties();
                thisRecipesProp.GetArrayElementAtIndex(newArrayElIndex).FindPropertyRelative("_recipeName").stringValue = tempRecipeAsset.name;
                thisRecipesProp.GetArrayElementAtIndex(newArrayElIndex).FindPropertyRelative("_enabledInDefaultWardrobe").boolValue = true;

                int compatibleRacesArraySize = tempRecipeAsset.compatibleRaces.Count;
                thisRecipesProp.GetArrayElementAtIndex(newArrayElIndex).FindPropertyRelative("_compatibleRaces").arraySize = compatibleRacesArraySize;
                for (int cr = 0; cr < compatibleRacesArraySize; cr++)
                {
                    thisRecipesProp.GetArrayElementAtIndex(newArrayElIndex).FindPropertyRelative("_compatibleRaces").GetArrayElementAtIndex(cr).stringValue = tempRecipeAsset.compatibleRaces[cr];
                }
                thisRecipesProp.serializedObject.ApplyModifiedProperties();
                GUI.changed = true;
                changed = true;
                return true;
            }
            return false;
        }

        protected void RecursiveScanFoldersForAssets(string path, SerializedProperty thisRecipesProp)
        {
            if (string.IsNullOrEmpty(path)) return;
            List<UnityEngine.Object> droppedItems = new List<UnityEngine.Object>();

            string[] assetFiles;
            try { assetFiles = System.IO.Directory.GetFiles(path, "*.asset"); }
            catch { return; }

            for (int i = 0; i < assetFiles.Length; i++)
            {
                string assetFile = assetFiles[i];
                var tempRecipe = AssetDatabase.LoadAssetAtPath(assetFile, typeof(UMAWardrobeRecipe)) as UMAWardrobeRecipe;
                if (tempRecipe)
                {
                    droppedItems.Add(tempRecipe);
                }
            }
            if (droppedItems.Count > 0)
            {
                ProcessDropeedRecipes(thisRecipesProp, droppedItems.ToArray());
            }
            string[] subDirs;
            try { subDirs = System.IO.Directory.GetDirectories(path); }
            catch { return; }

            for (int i = 0; i < subDirs.Length; i++)
            {
                string subFolder = subDirs[i];
                RecursiveScanFoldersForAssets(subFolder.Replace('\\', '/'), thisRecipesProp);
            }
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            // Layout is handled by GUILayout; returning 0 keeps the drawer compact.
            return 0;
        }

        private UMATextRecipe SafeGetRecipeByName(string recipeName, int indexFromDca)
        {
            // Prefer the live DCA list if available and aligned
            try
            {
                if (thisDCA?.preloadWardrobeRecipes?.recipes != null &&
                    indexFromDca >= 0 && indexFromDca < thisDCA.preloadWardrobeRecipes.recipes.Count)
                {
                    var item = thisDCA.preloadWardrobeRecipes.recipes[indexFromDca];
                    if (item != null && item._recipe != null) return item._recipe;
                }
            }
            catch { }

            // Fallback to indexer by name
            var idx = TryGetIndexer();
            if (idx != null && !string.IsNullOrEmpty(recipeName))
            {
                try { return idx.GetRecipe(recipeName, false); } catch { }
            }
            return null;
        }

        private struct RecipeCommand
        {
            public string Label;
            public Action Execute;
        }

        private void InvalidateDropdownCache()
        {
            dropdownInitialized = false;
            LastRace = string.Empty;
            lastDropdownSignature = string.Empty;
            recipes.Clear();
            recipeMenu.Clear();
            recipeSlots.Clear();
            recipeMenuIsAddAll.Clear();
        }

        private void RefreshRecipeAvailability(UMATextRecipe recipeAsset)
        {
            try
            {
                UMAUpdateProcessor.UpdateRecipe(recipeAsset);
            }
            catch
            {
                var idx = TryGetIndexer();
                if (idx != null)
                {
                    try { idx.RebuildRaceRecipes(); } catch { ScheduleRebuildRaceRecipes(); }
                }
                else
                {
                    ScheduleRebuildRaceRecipes();
                }
            }

            InvalidateDropdownCache();
        }

        private bool TryGetCurrentRaceName(out string raceName)
        {
            raceName = string.Empty;
            if (thisDCA == null || thisDCA.activeRace == null || string.IsNullOrEmpty(thisDCA.activeRace.name))
            {
                return false;
            }

            raceName = thisDCA.activeRace.name;
            return !string.IsNullOrEmpty(raceName);
        }

        private void SyncElementCompatibleRaces(SerializedProperty recipeElement, UMATextRecipe recipeAsset)
        {
            if (recipeElement == null || recipeAsset == null) return;

            var racesProp = recipeElement.FindPropertyRelative("_compatibleRaces");
            if (racesProp == null) return;

            int count = recipeAsset.compatibleRaces != null ? recipeAsset.compatibleRaces.Count : 0;
            racesProp.arraySize = count;
            for (int i = 0; i < count; i++)
            {
                racesProp.GetArrayElementAtIndex(i).stringValue = recipeAsset.compatibleRaces[i];
            }
        }

        private void ToggleForceByRecipeName(string recipeName)
        {
            if (thisDCA?.preloadWardrobeRecipes?.recipes == null || string.IsNullOrEmpty(recipeName)) return;

            for (int i = 0; i < thisDCA.preloadWardrobeRecipes.recipes.Count; i++)
            {
                var item = thisDCA.preloadWardrobeRecipes.recipes[i];
                if (item == null || item._recipeName != recipeName) continue;
                item.ForceLoad = !item.ForceLoad;
                changed = true;
                break;
            }
        }

        private void ShowCommandsMenu(string recipeName, UMATextRecipe recipeAsset, SerializedProperty recipeElement)
        {
            if (string.IsNullOrEmpty(recipeName)) return;

            List<RecipeCommand> commands = new List<RecipeCommand>();

            commands.Add(new RecipeCommand
            {
                Label = "Ping",
                Execute = () =>
                {
                    if (recipeAsset != null)
                    {
                        EditorGUIUtility.PingObject(recipeAsset);
                    }
                }
            });

            commands.Add(new RecipeCommand
            {
                Label = "Force",
                Execute = () =>
                {
                    ToggleForceByRecipeName(recipeName);
                }
            });

            commands.Add(new RecipeCommand
            {
                Label = "Remove from Current Race",
                Execute = () =>
                {
                    if (recipeAsset == null) return;
                    if (!TryGetCurrentRaceName(out string raceName)) return;
                    if (recipeAsset.compatibleRaces == null) return;
                    if (!recipeAsset.compatibleRaces.Contains(raceName)) return;

                    Undo.RecordObject(recipeAsset, "Remove Race Compatibility");
                    recipeAsset.compatibleRaces.Remove(raceName);
                    EditorUtility.SetDirty(recipeAsset);
                    AssetDatabase.SaveAssets();

                    SyncElementCompatibleRaces(recipeElement, recipeAsset);
                    if (recipeElement != null)
                    {
                        recipeElement.serializedObject.ApplyModifiedProperties();
                    }
                    RefreshRecipeAvailability(recipeAsset);
                    changed = true;
                }
            });

            commands.Add(new RecipeCommand
            {
                Label = "Add to Current Race",
                Execute = () =>
                {
                    if (recipeAsset == null) return;
                    if (!TryGetCurrentRaceName(out string raceName)) return;
                    if (recipeAsset.compatibleRaces == null)
                    {
                        recipeAsset.compatibleRaces = new List<string>();
                    }
                    if (recipeAsset.compatibleRaces.Contains(raceName)) return;

                    Undo.RecordObject(recipeAsset, "Add Race Compatibility");
                    recipeAsset.compatibleRaces.Add(raceName);
                    EditorUtility.SetDirty(recipeAsset);
                    AssetDatabase.SaveAssets();

                    SyncElementCompatibleRaces(recipeElement, recipeAsset);
                    if (recipeElement != null)
                    {
                        recipeElement.serializedObject.ApplyModifiedProperties();
                    }
                    RefreshRecipeAvailability(recipeAsset);
                    changed = true;
                }
            });

            GenericMenu menu = new GenericMenu();
            for (int i = 0; i < commands.Count; i++)
            {
                RecipeCommand cmd = commands[i];
                menu.AddItem(new GUIContent(cmd.Label), false, () =>
                {
                    cmd.Execute?.Invoke();
                });
            }

            menu.ShowAsContext();
        }

        private bool IndexerHasRecipe(string recipeName)
        {
            var idx = TryGetIndexer();
            if (idx == null || string.IsNullOrEmpty(recipeName)) return false;
            try { return idx.HasRecipe(recipeName); } catch { return false; }
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (IsEditorBusy)
            {
                return;
            }

            if (warningIcon == null)
            {
                warningIcon = EditorGUIUtility.FindTexture("console.warnicon.sml");
            }

            changed = false;
            EnsureDCA(property);

            EditorGUI.BeginProperty(position, label, property);

            defaultOpen = EditorGUILayout.Foldout(defaultOpen, "Default Wardrobe Recipes");
            if (defaultOpen)
            {
                using var wardrobeLayout = new UMA.Editors.GUIHelper.PaddedVerticalScope(10, new Color(0.75f, 0.875f, 1f));

                var thisRecipesProp = property.FindPropertyRelative("recipes");
                if (thisRecipesProp == null)
                {
                    EditorGUILayout.HelpBox("Recipes list not found or not serialized.", MessageType.Info);
                    EditorGUI.EndProperty();
                    return;
                }

                GUILayout.Box("Drag Wardrobe Recipes here or click to pick", GUILayout.Height(50), GUILayout.ExpandWidth(true));
                Rect dropArea = GUILayoutUtility.GetLastRect();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Enable All", GUILayout.Width(90)))
                {
                    for (int i = 0; i < thisRecipesProp.arraySize; i++)
                    {
                        SerializedProperty thisElement = thisRecipesProp.GetArrayElementAtIndex(i);
                        thisElement.FindPropertyRelative("_enabledInDefaultWardrobe").boolValue = true;
                        changed = true;
                    }
                    // Commit changes
                    thisRecipesProp.serializedObject.ApplyModifiedProperties();
                }
                if (GUILayout.Button("Disable All", GUILayout.Width(90)))
                {
                    for (int i = 0; i < thisRecipesProp.arraySize; i++)
                    {
                        SerializedProperty thisElement = thisRecipesProp.GetArrayElementAtIndex(i);
                        thisElement.FindPropertyRelative("_enabledInDefaultWardrobe").boolValue = false;
                        changed = true;
                    }
                    // Commit changes
                    thisRecipesProp.serializedObject.ApplyModifiedProperties();
                }
                if (thisDCA != null && GUILayout.Button("Add all", GUILayout.Width(60)))
                {
                    try
                    {
                        var availableRecipes = thisDCA.AvailableRecipes;
                        if (availableRecipes != null)
                        {
                            foreach (var slot in availableRecipes.Keys)
                            {
                                var list = availableRecipes[slot];
                                if (list == null) continue;
                                foreach (var recipe in list)
                                {
                                    if (recipe == null) continue;
                                    var recipeAsset = TryGetIndexer()?.GetRecipe(recipe.name, false);
                                    if (recipeAsset != null)
                                    {
                                        AddRecipe(thisRecipesProp, recipeAsset);
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
                if (GUILayout.Button("Remove disabled", GUILayout.Width(100)))
                {
                    RemoveDisabled(thisRecipesProp);
                    changed = true;
                    // Commit changes
                    thisRecipesProp.serializedObject.ApplyModifiedProperties();
                }
                if (GUILayout.Button("Remove All", GUILayout.Width(90)))
                {
                    RemoveAll(thisRecipesProp);
                    changed = true;
                    thisRecipesProp.serializedObject.ApplyModifiedProperties();
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                ShowOnlyActive = GUILayout.Toggle(ShowOnlyActive, "Active Only", GUILayout.Width(100));
                ShowOnlyCompatibleRecipes = GUILayout.Toggle(ShowOnlyCompatibleRecipes, "Compatible Only", GUILayout.ExpandWidth(true));

                string selectedSlot = "";
                RaceData activeRaceData = null;
                try
                {
                    activeRaceData = thisDCA?.activeRace != null
                        ? thisDCA.activeRace.data
                        : null;
                }
                catch { }
                bool hasRace = activeRaceData != null;
                // Menu discovery (including compatibility refresh) is not drawing work.
                // Keep Layout/Repaint on one snapshot; explicit edits invalidate the next Layout.
                if (Event.current.type == EventType.Layout || !dropdownInitialized)
                    EnsureDropdown(thisDCA?.activeRace?.name, activeRaceData);

                if (!hasRace)
                {
                    ShowOnlySelectedSlot = false;
                    EditorGUILayout.LabelField("Race is not set", GUILayout.Width(120));
                    GUILayout.EndHorizontal();
                }
                else
                {
                    if (selectedSlotIndex >= activeRaceData.wardrobeSlots.Count)
                    {
                        selectedSlotIndex = 0;
                    }
                    GUILayout.Label("Wardrobe Region", GUILayout.Width(85));
                    selectedSlotIndex = EditorGUILayout.Popup(
                        selectedSlotIndex,
                        wardrobeSlotLabels,
                        GUILayout.Width(120));
                    if (selectedSlotIndex >= 0 &&
                        selectedSlotIndex < activeRaceData.wardrobeSlots.Count)
                    {
                        selectedSlot = activeRaceData.wardrobeSlots[selectedSlotIndex];
                    }
                    ShowOnlySelectedSlot = selectedSlotIndex != 0;
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();

                    ToggleAll = GUILayout.Toggle(ToggleAll, "Toggle", GUILayout.ExpandWidth(true));

                    if (GUILayout.Button("Sort by Slot", GUILayout.Width(100)))
                    {
                        SortBySlot(thisRecipesProp);
                    }

                    int added = -1;
                    EditorGUILayout.LabelField("Add Item", GUILayout.Width(60));
                    added = EditorGUILayout.Popup(added, recipeMenuLabels, GUILayout.Width(150));
                    if (added >= 0)
                    {
                        if (added < recipeMenuIsAddAll.Count && recipeMenuIsAddAll[added])
                        {
                            string slot = added < recipeSlots.Count ? recipeSlots[added] : string.Empty;
                            AddAllRecipesForSlot(thisRecipesProp, slot);
                        }
                        else
                        {
                            var recipe = recipes[added];
                            var recipeAsset = TryGetIndexer()?.GetRecipe(recipe, false);
                            if (recipeAsset != null)
                            {
                                AddRecipe(thisRecipesProp, recipeAsset);
                            }
                        }
                    }
                    GUILayout.EndHorizontal();
                }

                for (int i = 0; i < thisRecipesProp.arraySize; i++)
                {
                    SerializedProperty thisElement = thisRecipesProp.GetArrayElementAtIndex(i);
                    if (thisElement == null) continue;

                    string recipeName = thisElement.FindPropertyRelative("_recipeName").stringValue;

                    var recipeAsset = SafeGetRecipeByName(recipeName, i);
                    string recipeslot = recipeAsset != null ? recipeAsset.wardrobeSlot : "unknown";

                    if (ShowOnlySelectedSlot && !string.IsNullOrEmpty(recipeslot) && hasRace)
                    {
                        if (recipeslot != selectedSlot) continue;
                    }

                    bool compatible = false;
                    int compatibleRacesArraySize = thisElement.FindPropertyRelative("_compatibleRaces").arraySize;
                    string compatibleRaces = "";
                    for (int cr = 0; cr < compatibleRacesArraySize; cr++)
                    {
                        string race = thisElement.FindPropertyRelative("_compatibleRaces").GetArrayElementAtIndex(cr).stringValue;
                        if (!string.IsNullOrEmpty(race))
                        {
                            compatibleRaces += race;
                        }
                        if (hasRace)
                        {
                            try
                            {
                                if (activeRaceData.IsCrossCompatibleWith(race) ||
                                    race == thisDCA.activeRace.name)
                                {
                                    compatible = true;
                                }
                            }
                            catch { }
                        }
                        if (cr < compatibleRacesArraySize - 1) compatibleRaces += ", ";
                    }
                    if (ShowOnlyCompatibleRecipes && compatible == false) continue;

                    GUILayout.BeginHorizontal();

                    bool enabledInDefault = thisElement.FindPropertyRelative("_enabledInDefaultWardrobe").boolValue;

                    string prequel = enabledInDefault ? "+" : "-";

                    if (enabledInDefault && thisDCA != null)
                    {
                        try
                        {
                            var currentWardrobe = thisDCA.WardrobeRecipes;
                            if (currentWardrobe != null)
                            {
                                foreach (var rcp in currentWardrobe.Values)
                                {
                                    if (rcp != null && rcp.name == recipeName)
                                    {
                                        prequel = "*";
                                        break;
                                    }
                                }
                            }
                        }
                        catch { }
                    }

                    bool forceLoad = false;
                    try
                    {
                        if (thisDCA?.preloadWardrobeRecipes?.recipes != null &&
                            i >= 0 && i < thisDCA.preloadWardrobeRecipes.recipes.Count &&
                            thisDCA.preloadWardrobeRecipes.recipes[i] != null)
                        {
                            forceLoad = thisDCA.preloadWardrobeRecipes.recipes[i].ForceLoad;
                            if (forceLoad) prequel += "F";
                        }
                    }
                    catch { }

                    EditorGUI.BeginDisabledGroup(!enabledInDefault);
                    EditorGUILayout.TextField($"{prequel}[{recipeslot}] {recipeName}  ({compatibleRaces})", GUILayout.ExpandWidth(true));
                    EditorGUI.EndDisabledGroup();

                    bool recipeIsLive = IndexerHasRecipe(recipeName);
                    if (!recipeIsLive)
                    {
                        var warningGUIContent = new GUIContent("", recipeName + " was not Live. Click this button to add it to the Global Library.");
                        warningGUIContent.image = warningIcon;
                        if (GUILayout.Button(warningGUIContent, GUILayout.Width(20)))
                        {
                            var foundRecipe = FindMissingRecipe(recipeName);
                            var idx = TryGetIndexer();
                            if (foundRecipe != null && idx != null)
                            {
                                try { idx.EvilAddAsset(foundRecipe.GetType(), foundRecipe); } catch { }
                            }
                        }
                    }

                    // Toggle enabled
                    if (GUILayout.Button("0/1", GUILayout.Width(30)))
                    {
                        bool newValue = !enabledInDefault;

                        // ToggleAll by same wardrobe slot when enabling
                        if (newValue && ToggleAll && recipeAsset != null)
                        {
                            string wardrobeSlot = recipeAsset.wardrobeSlot;
                            for (int j = 0; j < thisRecipesProp.arraySize; j++)
                            {
                                SerializedProperty other = thisRecipesProp.GetArrayElementAtIndex(j);
                                string otherName = other.FindPropertyRelative("_recipeName").stringValue;
                                var otherAsset = SafeGetRecipeByName(otherName, j);
                                if (otherAsset != null && otherAsset.wardrobeSlot == wardrobeSlot)
                                {
                                    other.FindPropertyRelative("_enabledInDefaultWardrobe").boolValue = false;
                                }
                            }
                        }

                        thisElement.FindPropertyRelative("_enabledInDefaultWardrobe").boolValue = newValue;
                        changed = true;

                        // Commit changes immediately so the toggle sticks
                        thisRecipesProp.serializedObject.ApplyModifiedProperties();
                    }

                    if (recipeAsset != null)
                    {
                        if (GUILayout.Button("Ping", GUILayout.Width(40)))
                        {
                            EditorGUIUtility.PingObject(recipeAsset);
                        }
                        if (GUILayout.Button("Insp", GUILayout.Width(40)))
                        {
                            // Defer popup to the next editor tick to avoid layout errors from drawers
                            var toInspect = recipeAsset;
                            EditorApplication.delayCall += () =>
                            {
                                try { InspectorUtlity.InspectTarget(toInspect); }
                                catch (Exception ex) { Debug.LogException(ex); }
                            };
                            GUIUtility.ExitGUI();
                        }
                        if (GUILayout.Button("Commands", GUILayout.Width(78)))
                        {
                            ShowCommandsMenu(recipeName, recipeAsset, thisElement);
                        }
                    }

                    if (GUILayout.Button("x", GUILayout.Width(15)))
                    {
                        changed = true;
                        thisRecipesProp.DeleteArrayElementAtIndex(i);
                        thisRecipesProp.serializedObject.ApplyModifiedProperties();
                        GUILayout.EndHorizontal();
                        continue;
                    }
                    GUILayout.EndHorizontal();
                }

                DropAreaGUI(dropArea, thisRecipesProp);
            }

            if (changed) dropdownRefresh.Invalidate();

            try
            {
                EditorGUI.EndProperty();
            }
            catch (System.Exception e)
            {
                Debug.LogError("EditorApplication.isCompiling: " + EditorApplication.isCompiling);
                Debug.LogError("EditorApplication.isUpdating: " + EditorApplication.isUpdating);
                Debug.LogError("EditorApplication.isPlaying: " + EditorApplication.isPlaying);
                Debug.LogError("EditorApplication.isPaused: " + EditorApplication.isPaused);
                Debug.LogError("EditorApplication.isPlayingOrWillChangePlaymode: " + EditorApplication.isPlayingOrWillChangePlaymode);
                Debug.LogException(e);
            }
        }

       
        private void SortBySlot(SerializedProperty thisRecipesProp)
        {
            if (thisDCA?.preloadWardrobeRecipes?.recipes == null || thisRecipesProp == null) return;
            try
            {
                List<DynamicCharacterAvatar.WardrobeRecipeListItem> sortedList = new List<DynamicCharacterAvatar.WardrobeRecipeListItem>();
                for (int i = 0; i < thisRecipesProp.arraySize; i++)
                {
                    if (i < thisDCA.preloadWardrobeRecipes.recipes.Count)
                        sortedList.Add(thisDCA.preloadWardrobeRecipes.recipes[i]);
                }
                sortedList.Sort((x, y) =>
                {
                    string a = x?._recipe != null ? x._recipe.wardrobeSlot : "";
                    string b = y?._recipe != null ? y._recipe.wardrobeSlot : "";
                    return string.Compare(a, b, StringComparison.Ordinal);
                });
                thisDCA.preloadWardrobeRecipes.recipes = sortedList;
                changed = true;
                thisRecipesProp.serializedObject.Update();
            }
            catch { }
        }

        private void RemoveDisabled(SerializedProperty thisRecipesProp)
        {
            if (thisRecipesProp == null) return;
            for (int i = thisRecipesProp.arraySize - 1; i >= 0; i--)
            {
                SerializedProperty thisElement = thisRecipesProp.GetArrayElementAtIndex(i);
                if (thisElement == null) continue;
                if (!thisElement.FindPropertyRelative("_enabledInDefaultWardrobe").boolValue)
                {
                    thisRecipesProp.DeleteArrayElementAtIndex(i);
                    changed = true;
                }
            }
        }

        private void RemoveAll(SerializedProperty thisRecipesProp)
        {
            if (thisRecipesProp == null) return;
            for (int i = thisRecipesProp.arraySize - 1; i >= 0; i--)
            {
                thisRecipesProp.DeleteArrayElementAtIndex(i);
                changed = true;
            }
        }

        private UMARecipeBase FindMissingRecipe(string recipeName)
        {
            UMARecipeBase foundRecipe = null;
            if (string.IsNullOrEmpty(recipeName)) return null;

            try
            {
                var foundWardrobeGUIDS = AssetDatabase.FindAssets("t:UMAWardrobeRecipe " + recipeName);
                if (foundWardrobeGUIDS.Length > 0)
                {
                    for (int i = 0; i < foundWardrobeGUIDS.Length; i++)
                    {
                        string guid = foundWardrobeGUIDS[i];
                        var tempAsset = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(AssetDatabase.GUIDToAssetPath(guid));
                        if (tempAsset != null && tempAsset.name == recipeName)
                        {
                            foundRecipe = tempAsset;
                            break;
                        }
                    }
                }
                //try collections
                if (foundRecipe == null)
                {
                    var foundWardrobeCollectionGUIDS = AssetDatabase.FindAssets("t:UMAWardrobeCollection " + recipeName);
                    if (foundWardrobeCollectionGUIDS.Length > 0)
                    {
                        for (int i = 0; i < foundWardrobeCollectionGUIDS.Length; i++)
                        {
                            string guid = foundWardrobeCollectionGUIDS[i];
                            var tempAsset = AssetDatabase.LoadAssetAtPath<UMAWardrobeCollection>(AssetDatabase.GUIDToAssetPath(guid));
                            if (tempAsset != null && tempAsset.name == recipeName)
                            {
                                foundRecipe = tempAsset;
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
            return foundRecipe;
        }
    }
}
#endif
