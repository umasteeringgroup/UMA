#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UMA;
using UnityEditor;
using UnityEngine;

namespace UMA
{

    [CustomEditor(typeof(IconCreator))]
    public class IconCreatorEditor : Editor
    {
        private SerializedProperty racesToRenderProperty;
        private SerializedProperty rootFolderProperty;
        private SerializedProperty recipeFolderProperty;
        private SerializedProperty includeRecipeSubfoldersProperty;
        private SerializedProperty regionToCameraListProperty;
        private readonly List<bool> cameraRegionFoldouts = new List<bool>();
        private string countedRecipeFolder;
        private bool countedIncludeSubfolders;
        private int countedRecipeTotal = -1;

        private string[] libraryRaceNames;
        private double libraryRaceNamesTime = -1d;

        private void OnEnable()
        {
            racesToRenderProperty = serializedObject.FindProperty("racesToRender");
            rootFolderProperty = serializedObject.FindProperty("rootFolder");
            recipeFolderProperty = serializedObject.FindProperty("recipeFolder");
            includeRecipeSubfoldersProperty = serializedObject.FindProperty("includeRecipeSubfolders");
            regionToCameraListProperty = serializedObject.FindProperty("regionToCameraList");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawRootFolder();
            EditorGUILayout.Space();
            DrawRecipeFolder();
            EditorGUILayout.Space();
            DrawRacesToRender();
            EditorGUILayout.Space();
            DrawCameraRegions();
            EditorGUILayout.Space();
            DrawPropertiesExcluding(serializedObject, "m_Script", "rootFolder", "recipeFolder", "includeRecipeSubfolders", "racesToRender", "regionToCameraList");
            EditorGUILayout.Space();
            DrawSpriteAtlasControls();

            serializedObject.ApplyModifiedProperties();
        }

        // Race names from the Global Library, sorted; refreshed every few seconds rather than on every repaint.
        private string[] GetLibraryRaceNames()
        {
            if (libraryRaceNames == null || EditorApplication.timeSinceStartup - libraryRaceNamesTime > 5d)
            {
                var names = new List<string>();
                RaceData[] races = UMAAssetIndexer.Instance != null ? UMAAssetIndexer.Instance.GetAllRaces() : null;
                if (races != null)
                {
                    foreach (RaceData race in races)
                    {
                        if (race != null && !string.IsNullOrEmpty(race.raceName) && !names.Contains(race.raceName))
                        {
                            names.Add(race.raceName);
                        }
                    }
                }
                names.Sort(StringComparer.OrdinalIgnoreCase);
                libraryRaceNames = names.ToArray();
                libraryRaceNamesTime = EditorApplication.timeSinceStartup;
            }
            return libraryRaceNames;
        }

        private void DrawRacesToRender()
        {
            EditorGUILayout.LabelField("Races To Render", EditorStyles.boldLabel);
            string[] raceNames = GetLibraryRaceNames();
            var iconCreator = (IconCreator)target;
            string activeRace = iconCreator.avatar != null && iconCreator.avatar.activeRace != null
                ? iconCreator.avatar.activeRace.name
                : string.Empty;

            int removeIndex = -1;
            for (int i = 0; i < racesToRenderProperty.arraySize; i++)
            {
                SerializedProperty entry = racesToRenderProperty.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    int current = Array.IndexOf(raceNames, entry.stringValue);
                    if (current < 0)
                    {
                        // Keep a name that is not in the library visible, so it can be seen and removed.
                        var options = new List<string>(raceNames);
                        options.Insert(0, entry.stringValue + " (not in the library)");
                        int picked = EditorGUILayout.Popup(0, options.ToArray());
                        if (picked > 0)
                        {
                            entry.stringValue = raceNames[picked - 1];
                        }
                    }
                    else
                    {
                        int picked = EditorGUILayout.Popup(current, raceNames);
                        if (picked != current && picked >= 0)
                        {
                            entry.stringValue = raceNames[picked];
                        }
                    }
                    if (GUILayout.Button("Up", GUILayout.Width(36f)) && i > 0)
                    {
                        racesToRenderProperty.MoveArrayElement(i, i - 1);
                    }
                    if (GUILayout.Button("X", GUILayout.Width(24f)))
                    {
                        removeIndex = i;
                    }
                }
            }
            if (removeIndex >= 0)
            {
                racesToRenderProperty.DeleteArrayElementAtIndex(removeIndex);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(raceNames.Length == 0))
                {
                    if (GUILayout.Button("Add Race"))
                    {
                        string next = !string.IsNullOrEmpty(activeRace) && !ContainsRace(activeRace) ? activeRace : FirstRaceNotListed(raceNames);
                        if (!string.IsNullOrEmpty(next))
                        {
                            AddRace(next);
                        }
                    }
                    if (GUILayout.Button("Add All Races"))
                    {
                        foreach (string raceName in raceNames)
                        {
                            if (!ContainsRace(raceName))
                            {
                                AddRace(raceName);
                            }
                        }
                    }
                }
                using (new EditorGUI.DisabledScope(racesToRenderProperty.arraySize == 0))
                {
                    if (GUILayout.Button("Clear"))
                    {
                        racesToRenderProperty.ClearArray();
                    }
                }
            }

            EditorGUILayout.HelpBox(
                racesToRenderProperty.arraySize == 0
                    ? "Empty: only the avatar's active race" + (string.IsNullOrEmpty(activeRace) ? string.Empty : " ('" + activeRace + "')") + " is rendered."
                    : "'Render Now' and 'Generate All Icons' change the avatar to each race in this order, wait for it to build, render it, then go on to the next. The avatar is changed back to its race at the end.",
                MessageType.Info);
        }

        private bool ContainsRace(string raceName)
        {
            for (int i = 0; i < racesToRenderProperty.arraySize; i++)
            {
                if (racesToRenderProperty.GetArrayElementAtIndex(i).stringValue == raceName)
                {
                    return true;
                }
            }
            return false;
        }

        private string FirstRaceNotListed(string[] raceNames)
        {
            foreach (string raceName in raceNames)
            {
                if (!ContainsRace(raceName))
                {
                    return raceName;
                }
            }
            return null;
        }

        private void AddRace(string raceName)
        {
            int index = racesToRenderProperty.arraySize;
            racesToRenderProperty.InsertArrayElementAtIndex(index);
            racesToRenderProperty.GetArrayElementAtIndex(index).stringValue = raceName;
        }

        private void DrawSpriteAtlasControls()
        {
            EditorGUILayout.LabelField("Thumbnail Sprite Atlases", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Optional. Rebuilds Sprite Atlas V2 assets from the Sprites referenced by wardrobe recipes, " +
                "grouped by race and wardrobe region.",
                MessageType.Info);

            if (!IconCreatorSpriteAtlasUtility.IsSpriteAtlasV2Enabled())
            {
                EditorGUILayout.HelpBox(
                    IconCreatorSpriteAtlasUtility.SpriteAtlasV2RequiredMessage,
                    MessageType.Info);
            }

            string atlasFolder;
            try
            {
                atlasFolder = IconCreatorSpriteAtlasUtility.GetAtlasFolder(rootFolderProperty.stringValue);
            }
            catch (ArgumentException exception)
            {
                EditorGUILayout.HelpBox(exception.Message, MessageType.Error);
                return;
            }
            EditorGUILayout.LabelField("Output Folder", atlasFolder);

            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Rebuild Thumbnail Atlases"))
                {
                    serializedObject.ApplyModifiedProperties();
                    RebuildThumbnailAtlases(rootFolderProperty.stringValue);
                }
            }
        }

        private static void RebuildThumbnailAtlases(string rootFolder)
        {
            if (!IconCreatorSpriteAtlasUtility.IsSpriteAtlasV2Enabled())
            {
                Debug.LogError(
                    "[IconCreator] " +
                    IconCreatorSpriteAtlasUtility.SpriteAtlasV2RequiredMessage);
                EditorUtility.DisplayDialog(
                    "Sprite Atlas V2 Required",
                    IconCreatorSpriteAtlasUtility.SpriteAtlasV2RequiredMessage,
                    "OK");
                return;
            }

            try
            {
                IconCreatorSpriteAtlasUtility.RebuildResult result =
                    IconCreatorSpriteAtlasUtility.Rebuild(rootFolder);
                string message =
                    "Rebuilt " + result.AtlasCount + " atlases from " + result.SpriteCount +
                    " referenced Sprites across " + result.RecipeCount + " wardrobe recipes.";
                if (result.ClearedAtlasCount > 0)
                {
                    message += "\n\nCleared packables from " + result.ClearedAtlasCount + " obsolete atlases.";
                }
                if (result.WarningCount > 0)
                {
                    message += "\n\n" + result.WarningCount + " conflicts were logged as warnings.";
                }
                message += "\n\nOutput: " + result.OutputFolder;
                EditorUtility.DisplayDialog("Thumbnail Sprite Atlases", message, "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Thumbnail Sprite Atlases", exception.Message, "OK");
            }
        }

        private void DrawRootFolder()
        {
            EditorGUILayout.LabelField("Root Folder");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(rootFolderProperty, GUIContent.none);
                if (GUILayout.Button("Browse", GUILayout.Width(70f)))
                {
                    string selectedFolder = EditorUtility.OpenFolderPanel("Select Root Folder", GetInitialFolder(rootFolderProperty.stringValue), string.Empty);
                    if (!string.IsNullOrEmpty(selectedFolder))
                    {
                        rootFolderProperty.stringValue = selectedFolder;
                    }
                }
            }
        }

        private void DrawRecipeFolder()
        {
            EditorGUILayout.LabelField(
                new GUIContent("Recipe Folder", recipeFolderProperty.tooltip),
                EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(recipeFolderProperty, GUIContent.none);
                if (GUILayout.Button("Browse", GUILayout.Width(70f)))
                {
                    string selectedFolder = EditorUtility.OpenFolderPanel("Select Recipe Folder", GetInitialFolder(recipeFolderProperty.stringValue), string.Empty);
                    if (!string.IsNullOrEmpty(selectedFolder))
                    {
                        string assetFolder = IconCreator.ToProjectFolderAssetPath(selectedFolder);
                        if (string.IsNullOrEmpty(assetFolder))
                        {
                            EditorUtility.DisplayDialog(
                                "Recipe Folder",
                                "The recipe folder must be inside this project's Assets or Packages folder.",
                                "OK");
                        }
                        else
                        {
                            recipeFolderProperty.stringValue = assetFolder;
                        }
                    }
                }
            }
            EditorGUILayout.PropertyField(includeRecipeSubfoldersProperty, new GUIContent("Include Subfolders"));

            string recipeFolder = recipeFolderProperty.stringValue;
            if (string.IsNullOrWhiteSpace(recipeFolder))
            {
                EditorGUILayout.HelpBox(
                    "Optional. Set a folder and 'Render Now' and 'Generate All Icons' render only the wardrobe recipes in it. Empty: every recipe the race can wear is rendered.",
                    MessageType.Info);
                return;
            }

            string folderAssetPath = IconCreator.ToProjectFolderAssetPath(recipeFolder);
            if (string.IsNullOrEmpty(folderAssetPath))
            {
                EditorGUILayout.HelpBox("This is not a folder in the project.", MessageType.Warning);
                return;
            }

            bool includeSubfolders = includeRecipeSubfoldersProperty.boolValue;
            if (countedRecipeTotal < 0 ||
                countedRecipeFolder != folderAssetPath ||
                countedIncludeSubfolders != includeSubfolders)
            {
                countedRecipeFolder = folderAssetPath;
                countedIncludeSubfolders = includeSubfolders;
                countedRecipeTotal = IconCreator.FindWardrobeRecipePathsInFolder(folderAssetPath, includeSubfolders).Count;
            }
            EditorGUILayout.HelpBox(
                countedRecipeTotal + " wardrobe recipe(s) found. Recipes not available to the avatar's active race are skipped and listed in the Console.",
                countedRecipeTotal > 0 ? MessageType.Info : MessageType.Warning);

            string iconFolder = ((IconCreator)target).GetRecipeFolderIconAssetFolder();
            EditorGUILayout.HelpBox(
                string.IsNullOrEmpty(iconFolder)
                    ? "Icons for a folder outside Assets cannot be written there; they go to the Root Folder."
                    : "Icons are written to " + iconFolder + "/<Region>/<Race>, not to the Root Folder.",
                MessageType.Info);
        }

        private void DrawCameraRegions()
        {
            EditorGUILayout.LabelField("Camera Regions", EditorStyles.boldLabel);
            EnsureFoldoutState();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Expand All", GUILayout.Width(100f)))
            {
                for (int i = 0; i < cameraRegionFoldouts.Count; i++)
                {
                    cameraRegionFoldouts[i] = true;
                }
            }
            if (GUILayout.Button("Collapse All", GUILayout.Width(100f)))
            {
                for (int i = 0; i < cameraRegionFoldouts.Count; i++)
                {
                    cameraRegionFoldouts[i] = false;
                }
            }
            if (GUILayout.Button("Validate Regions", GUILayout.Width(120f)))
            {
                ValidateRegions();
            }
            GUILayout.EndHorizontal();
            for (int i = 0; i < regionToCameraListProperty.arraySize; i++)
            {
                SerializedProperty elementProperty = regionToCameraListProperty.GetArrayElementAtIndex(i);
                SerializedProperty cameraProperty = elementProperty.FindPropertyRelative("camera");
                SerializedProperty regionsProperty = elementProperty.FindPropertyRelative("regions");
                string cameraName = cameraProperty.objectReferenceValue != null ? cameraProperty.objectReferenceValue.name : "Unassigned";

                using (new EditorGUILayout.VerticalScope(GUI.skin.box))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        cameraRegionFoldouts[i] = EditorGUILayout.Foldout(cameraRegionFoldouts[i], $"Camera {i + 1}: {cameraName}", true);
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button("Remove", GUILayout.Width(70f)))
                        {
                            regionToCameraListProperty.DeleteArrayElementAtIndex(i);
                            cameraRegionFoldouts.RemoveAt(i);
                            break;
                        }
                    }

                    if (cameraRegionFoldouts[i])
                    {
                        EditorGUILayout.PropertyField(cameraProperty);
                        DrawAssignedRegions(regionsProperty);
                        DrawAddRegionButton(i, regionsProperty);
                    }
                }
            }

            if (GUILayout.Button("Add Camera Region"))
            {
                AddCameraRegion();
            }
        }

        private void ValidateRegions()
        {
            IconCreator iconCreator = (IconCreator)target;
            List<string> rRegions = GetRaceRegions();
            List<string> raceRegions = new List<string>(rRegions);

            if (raceRegions == null)
            {
                EditorUtility.DisplayDialog("Validation Result", "No race regions found.", "OK");
                return;
            }
            IconCreator ic = target as IconCreator;
            foreach (var cmregion in ic.regionToCameraList)
            {
                foreach (var region in cmregion.regions)
                {
                    raceRegions.Remove(region);
                }
            }
            // notify that the remaining regions are not assigned to any camera
            string message = raceRegions.Count > 0 ? $"The following regions are not assigned to any camera:\n- {string.Join("\n- ", raceRegions)}" : "All regions are assigned to cameras.";
            EditorUtility.DisplayDialog("Validation Result", message, "OK");
        }

        private void DrawAssignedRegions(SerializedProperty regionsProperty)
        {
            EditorGUILayout.LabelField("Regions");

            if (regionsProperty.arraySize == 0)
            {
                EditorGUILayout.HelpBox("No regions assigned.", MessageType.Info);
                return;
            }

            for (int i = 0; i < regionsProperty.arraySize; i++)
            {
                SerializedProperty regionProperty = regionsProperty.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(regionProperty.stringValue);
                    if (GUILayout.Button("X", GUILayout.Width(24f)))
                    {
                        regionsProperty.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
            }
        }

        private void DrawAddRegionButton(int cameraIndex, SerializedProperty regionsProperty)
        {
            List<string> availableRegions = GetAvailableRegions(regionsProperty);
            string unavailableMessage = GetUnavailableRegionsMessage();

            using (new EditorGUI.DisabledScope(availableRegions.Count == 0))
            {
                if (GUILayout.Button(availableRegions.Count == 0 ? "No Regions Available" : "Add Region"))
                {
                    GenericMenu menu = new GenericMenu();
                    for (int i = 0; i < availableRegions.Count; i++)
                    {
                        string regionName = availableRegions[i];
                        menu.AddItem(new GUIContent(regionName), false, OnAddRegionSelected, new AddRegionSelection(cameraIndex, regionName));
                    }

                    menu.ShowAsContext();
                }
            }

            if (availableRegions.Count == 0)
            {
                EditorGUILayout.HelpBox(unavailableMessage, MessageType.Info);
            }
        }

        private List<string> GetAvailableRegions(SerializedProperty regionsProperty)
        {
            HashSet<string> assignedRegions = new HashSet<string>();
            List<string> availableRegions = new List<string>();
            List<string> raceRegions = GetRaceRegions();

            for (int i = 0; i < regionsProperty.arraySize; i++)
            {
                string regionName = regionsProperty.GetArrayElementAtIndex(i).stringValue;
                if (!string.IsNullOrEmpty(regionName))
                {
                    assignedRegions.Add(regionName);
                }
            }

            if (raceRegions == null)
            {
                return availableRegions;
            }

            for (int i = 0; i < raceRegions.Count; i++)
            {
                string regionName = raceRegions[i];
                if (string.IsNullOrEmpty(regionName) || assignedRegions.Contains(regionName) || availableRegions.Contains(regionName))
                {
                    continue;
                }

                availableRegions.Add(regionName);
            }

            return availableRegions;
        }

        private List<string> GetRaceRegions()
        {
            IconCreator iconCreator = (IconCreator)target;
            RaceData raceData = iconCreator.avatar != null ? iconCreator.avatar.activeRace.data : null;
            if (raceData != null)
            {
                return new List<string>(raceData.Regions);
            }
            else
            {
                return null;
            }
        }

        private string GetUnavailableRegionsMessage()
        {
            IconCreator iconCreator = (IconCreator)target;
            if (iconCreator.avatar == null)
            {
                return "Assign an Avatar to load regions from its race data.";
            }

            if (iconCreator.avatar.activeRace.data == null)
            {
                return "The assigned Avatar does not have active race data yet.";
            }

            return "All race regions are already assigned to this camera.";
        }

        private void AddCameraRegion()
        {
            int newIndex = regionToCameraListProperty.arraySize;
            regionToCameraListProperty.InsertArrayElementAtIndex(newIndex);

            SerializedProperty elementProperty = regionToCameraListProperty.GetArrayElementAtIndex(newIndex);
            elementProperty.FindPropertyRelative("camera").objectReferenceValue = null;
            elementProperty.FindPropertyRelative("regions").ClearArray();
            cameraRegionFoldouts.Add(true);
        }

        private void EnsureFoldoutState()
        {
            while (cameraRegionFoldouts.Count < regionToCameraListProperty.arraySize)
            {
                cameraRegionFoldouts.Add(true);
            }

            while (cameraRegionFoldouts.Count > regionToCameraListProperty.arraySize)
            {
                cameraRegionFoldouts.RemoveAt(cameraRegionFoldouts.Count - 1);
            }
        }

        private void OnAddRegionSelected(object userData)
        {
            AddRegionSelection selection = (AddRegionSelection)userData;

            serializedObject.Update();

            if (selection.CameraIndex < 0 || selection.CameraIndex >= regionToCameraListProperty.arraySize)
            {
                return;
            }

            SerializedProperty elementProperty = regionToCameraListProperty.GetArrayElementAtIndex(selection.CameraIndex);
            SerializedProperty regionsProperty = elementProperty.FindPropertyRelative("regions");
            int newIndex = regionsProperty.arraySize;

            regionsProperty.InsertArrayElementAtIndex(newIndex);
            regionsProperty.GetArrayElementAtIndex(newIndex).stringValue = selection.RegionName;

            serializedObject.ApplyModifiedProperties();
        }

        private static string GetInitialFolder(string currentFolder)
        {
            if (!string.IsNullOrEmpty(currentFolder))
            {
                if (Directory.Exists(currentFolder))
                {
                    return currentFolder;
                }

                string projectFolder = Directory.GetParent(Application.dataPath)?.FullName;
                if (!string.IsNullOrEmpty(projectFolder))
                {
                    string combinedPath = Path.GetFullPath(Path.Combine(projectFolder, currentFolder));
                    if (Directory.Exists(combinedPath))
                    {
                        return combinedPath;
                    }
                }
            }

            return Application.dataPath;
        }

        private class AddRegionSelection
        {
            public int CameraIndex { get; }
            public string RegionName { get; }

            public AddRegionSelection(int cameraIndex, string regionName)
            {
                CameraIndex = cameraIndex;
                RegionName = regionName;
            }
        }
    }
}
#endif
