using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace UMA.Editors
{
	[CustomEditor(typeof(SharedColorTable))]
	public class SharedColorTableEditor : Editor 
	{
        private readonly UMAInspectorView inspectorView =
            new UMAInspectorView(typeof(SharedColorTable));
        private class DonorMaterialPropertySelection
        {
            public string Name;
            public ShaderPropertyType Type;
            public bool Selected;
        }

        private Material donorMaterial;
        private SkinnedMeshRenderer donorRenderer;
        private int donorRendererMaterialIndex;
        private static void DeleteColor(SharedColorTable table, int index)
        {
            Undo.RecordObject(table, "Delete Shared Color");
            if (table.defaultColorIndex == index)
                table.defaultColorIndex = -1;
            else if (table.defaultColorIndex > index)
                table.defaultColorIndex--;
            table.colors = RemoveColorAt(table.colors, index);
            EditorUtility.SetDirty(table);
        }

        private void DrawDefaultColor()
        {
            var colors = serializedObject.FindProperty("colors");
            var defaultIndex = serializedObject.FindProperty("defaultColorIndex");
            var labels = new GUIContent[colors.arraySize + 1];
            labels[0] = new GUIContent("None");
            for (int i = 0; i < colors.arraySize; i++)
            {
                string name = colors.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue;
                labels[i + 1] = new GUIContent($"{i + 1}: {(string.IsNullOrEmpty(name) ? "Unnamed Color" : name.Replace('/', '\u2215'))}");
            }
            int selected = defaultIndex.intValue >= 0 && defaultIndex.intValue < colors.arraySize
                ? defaultIndex.intValue + 1 : 0;
            using (new EditorGUI.DisabledScope(colors.arraySize == 0))
            {
                EditorGUI.BeginChangeCheck();
                int choice = EditorGUILayout.Popup(new GUIContent("Default Color",
                    "Choose the palette entry to use when initializing this color. None leaves the default unset."), selected, labels);
                if (EditorGUI.EndChangeCheck()) defaultIndex.intValue = choice - 1;
            }
            if (colors.arraySize == 0)
                EditorGUILayout.HelpBox("Add a color below to choose a default.", MessageType.Info);
        }
            private static OverlayColorData[] RemoveColorAt(OverlayColorData[] colors, int indexToRemove)
            {
                OverlayColorData[] result = new OverlayColorData[colors.Length - 1];
                int resultIndex = 0;
                for (int colorIndex = 0; colorIndex < colors.Length; colorIndex++)
                {
                    if (colorIndex == indexToRemove)
                    {
                        continue;
                    }

                    result[resultIndex++] = colors[colorIndex];
                }

                return result;
            }

            private static OverlayColorData[] AppendColor(OverlayColorData[] colors, OverlayColorData color)
            {
                OverlayColorData[] result = new OverlayColorData[colors.Length + 1];
                for (int colorIndex = 0; colorIndex < colors.Length; colorIndex++)
                {
                    result[colorIndex] = colors[colorIndex];
                }

                result[colors.Length] = color;
                return result;
            }
        private bool donorPropertiesFoldout;
        private bool applyMaterialsFoldout;
        private bool mainDonorFoldout;
        private List<DonorMaterialPropertySelection> donorPropertySelections = new List<DonorMaterialPropertySelection>();
        private List<int> applyMaterialIndices = new List<int>();

        public override void OnInspectorGUI()
        {
            bool changed = GUI.changed;
            GUI.changed = false;
            try
            {
                bool advanced = inspectorView.DrawSelector();
                SharedColorLiveUpdate.DrawTableToggle(target as SharedColorTable);
                if (advanced) DrawAdvancedInspector();
                else DrawStandardInspector();
            }
            finally
            {
                // Live color updates: show the color that was just edited on the avatar whose Table button opened
                // this table. In a finally, so it also runs for a button that leaves the GUI early (Paste as New).
                if (target is SharedColorTable table) SharedColorLiveUpdate.instance.TableDrawn(table, GUI.changed);
                GUI.changed |= changed;
            }
        }

        private void DrawStandardInspector()
        {
            SharedColorTable table = target as SharedColorTable;
            if (table == null) return;
            serializedObject.Update();
            if (table.colors == null) table.colors = new OverlayColorData[0];
            using (inspectorView.Section("Table and channels",
                "Table Name identifies this reusable palette. Channel Count is the number of material color/property channels stored by every entry; it must match the materials and overlays that consume the table."))
            {
                inspectorView.Field(serializedObject, "sharedColorName",
                    "Table Name");
                EditorGUILayout.PropertyField(serializedObject.FindProperty("AlsoAppliesTo"), true);
                inspectorView.Field(serializedObject, "channelCount",
                    "Channel Count");
                DrawDefaultColor();
            }
            using (inspectorView.Section("Shared colors",
                "Each color is a named value that overlays can share. Expand an entry to edit its tint and property channels. Base Color identifies the entry used as the principal tint. Names should be unique so recipes can resolve them predictably."))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Add Color")) AddNewColor(table);
                    using (new EditorGUI.DisabledScope(
                        GetSelectedOverlayColorData(table) == null))
                        if (GUILayout.Button("Duplicate Selected"))
                            DuplicateSelectedColor(table);
                }
                DrawClipboardControls(table);
                var colors = serializedObject.FindProperty("colors");
                for (int i = 0; i < colors.arraySize; i++)
                    colors.GetArrayElementAtIndex(i).FindPropertyRelative("showSelected").boolValue = true;
                EditorGUILayout.PropertyField(colors, true);
            }
            using (inspectorView.Section("Utilities",
                "Bulk base-color flags are safe palette utilities. Donor-material property discovery, renderer preview and applying values to selected materials are available in Advanced View."))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Set All As Base Color"))
                        SetAllBaseColorFlags(table, true);
                    if (GUILayout.Button("Clear Base Color Flags"))
                        SetAllBaseColorFlags(table, false);
                }
                if (GUILayout.Button(new GUIContent("Fill White Multipliers From Display Color",
                        "For colors that set a color shader parameter and leave the multiplier white: sets the multiplier to the display color, so overlays that are colored by the multiplier (brows, stubble) are tinted too. Materials with Parameters Replace Color Multiplier on are not tinted twice.")))
                {
                    serializedObject.ApplyModifiedProperties();
                    int filled = UMAColorTintTools.FillTable(table);
                    int avatars = filled > 0 ? UMAColorTintTools.FillSceneAvatars(table.sharedColorName).Count : 0;
                    serializedObject.Update();
                    Debug.Log("UMA: gave " + filled + " color(s) of '" + table.name + "' a multiplier from their display color" +
                              (avatars > 0 ? ", and updated " + avatars + " avatar(s) in the open scenes (rebuild them to see the change)." : "."), table);
                }
            }
            serializedObject.ApplyModifiedProperties();
            ProcessStandardColorCommands(table);
        }

        private void ProcessStandardColorCommands(SharedColorTable table)
        {
            if (table.colors == null) return;
            for (int i = 0; i < table.colors.Length; i++)
            {
                OverlayColorData color = table.colors[i];
                if (color == null) continue;
                if (color.deleteThis)
                {
                    DeleteColor(table, i);
                    serializedObject.Update();
                    return;
                }
                if (color.moveUpThis && i > 0)
                {
                    MoveColor(table, i, i - 1);
                    serializedObject.Update();
                    return;
                }
                if (color.moveDownThis && i < table.colors.Length - 1)
                {
                    MoveColor(table, i, i + 1);
                    serializedObject.Update();
                    return;
                }
            }
        }

        private void DrawAdvancedInspector()
        {
            SharedColorTable sct = target as SharedColorTable;
            if (sct == null)
            {
                return;
            }

            serializedObject.Update();

            using (inspectorView.Section("Table and channels",
                "Table Name identifies this reusable palette. Channel Count establishes the number of color/property channels stored by every entry and must match consuming materials."))
            {
            if (sct.colors == null)
            {
                sct.colors = new OverlayColorData[0];
            }
            EditorGUILayout.PropertyField(serializedObject.FindProperty("sharedColorName"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("AlsoAppliesTo"), true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("channelCount"));
            DrawDefaultColor();
            }
            using (inspectorView.Section("Donor material and shader properties",
                "The donor material discovers compatible color, float, integer and range shader properties and previews the selected palette entry. Donor selections are editor-only authoring state and are not serialized into the color table."))
            {
            mainDonorFoldout = EditorGUILayout.Foldout(mainDonorFoldout, "Donor Material / Preview", true);
            if (mainDonorFoldout)
            {
                GUIHelper.BeginVerticalPadded(10, new Color(0.75f, 0.85f, 1f), EditorStyles.helpBox);
                DrawDonorMaterialSection(sct);
                GUIHelper.EndVerticalPadded();
            }
            }

            using (inspectorView.Section("Preview materials",
                "Choose renderer materials that should receive the selected shared-color values for preview. This modifies preview material values; it does not add material references to the color table."))
            {
            applyMaterialsFoldout = EditorGUILayout.Foldout(applyMaterialsFoldout, "Apply to these materials", true);
            if (applyMaterialsFoldout)
            {
                GUIHelper.BeginVerticalPadded(10, new Color(0.75f, 0.85f, 1f), EditorStyles.helpBox);
                if (donorRenderer != null)
                {
                    DrawApplyMaterialsSection(sct);
                }
                else
                {
                    EditorGUILayout.HelpBox("Assign a Source Renderer to select materials to apply colors to.", MessageType.Info);
                }
                GUIHelper.EndVerticalPadded();
            }
            }

            using (inspectorView.Section("Colors and utilities",
                "Author, select, duplicate, reorder and delete shared colors. Expand/Collapse changes only inspector presentation. Base Color flags identify principal tint entries and can be changed in bulk."))
            {
            EditorGUILayout.LabelField("Shared Color Table", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Expand All"))
            {
                ExpandAllColors(serializedObject.FindProperty("colors"));
            }
            if (GUILayout.Button("Collapse All"))
            {
                CollapseAllColors(serializedObject.FindProperty("colors"));
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Add New Color"))
            {
                AddNewColor(sct);
            }

            using (new EditorGUI.DisabledScope(GetSelectedOverlayColorData(sct) == null))
            {
                if (GUILayout.Button("Duplicate Selected Color"))
                {
                    DuplicateSelectedColor(sct);
                }
            }
            EditorGUILayout.EndHorizontal();
            DrawClipboardControls(sct);
            DrawBulkClipboardControls(sct);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Set all as base color"))
            {
                SetAllBaseColorFlags(sct, true);
            }
            if (GUILayout.Button("Clear base color flags"))
            {
                SetAllBaseColorFlags(sct, false);
            }
            EditorGUILayout.EndHorizontal();

            SerializedProperty colorsProperty = serializedObject.FindProperty("colors");
            bool hasDeletes = false;
            int moveUpIndex = -1;
            int moveDownIndex = -1;
            for (int i = 0; i < sct.colors.Length; i++)
            {
                var c = colorsProperty.GetArrayElementAtIndex(i);
                var showSelected = c.FindPropertyRelative("showSelected");
                showSelected.boolValue = true;
                EditorGUILayout.PropertyField(c, true);

                var deleteThis = c.FindPropertyRelative("deleteThis");
                var moveUpThis = c.FindPropertyRelative("moveUpThis");
                var moveDownThis = c.FindPropertyRelative("moveDownThis");
                if (deleteThis.boolValue == true)
                {
                    hasDeletes = true;
                }

                if (moveUpThis.boolValue)
                {
                    moveUpIndex = i;
                }

                if (moveDownThis.boolValue)
                {
                    moveDownIndex = i;
                }
            }

            serializedObject.ApplyModifiedProperties();

            bool movedColor = false;
            if (moveUpIndex > 0)
            {
                MoveColor(sct, moveUpIndex, moveUpIndex - 1);
                movedColor = true;
            }
            else if (moveDownIndex >= 0 && moveDownIndex < sct.colors.Length - 1)
            {
                MoveColor(sct, moveDownIndex, moveDownIndex + 1);
                movedColor = true;
            }

            if (movedColor)
            {
                serializedObject.Update();
            }

            if (hasDeletes)
            {
                for (int i = sct.colors.Length - 1; i >= 0; i--)
                {
                    if (sct.colors[i] != null && sct.colors[i].deleteThis)
                    {
                        DeleteColor(sct, i);
                    }
                }
                serializedObject.Update();
            }
            }
        }

        private void DrawBulkClipboardControls(SharedColorTable table)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(GetSelectedOverlayColorData(table) == null))
                    if (GUILayout.Button(new GUIContent("Copy All Checked", "Copy every checked color, including its name, channels and material parameters.")))
                    {
                        serializedObject.ApplyModifiedProperties();
                        SharedColorClipboard.instance.CopyChecked(table.colors);
                    }
                using (new EditorGUI.DisabledScope(!SharedColorClipboard.instance.HasNamedColors))
                    if (GUILayout.Button(new GUIContent("Paste/Update", "Paste the copied checked colors. Update matching names (case-sensitive) and add missing names.")))
                    {
                        PasteOrUpdateColors(table);
                        GUIUtility.ExitGUI();
                    }
            }
        }

        private void PasteOrUpdateColors(SharedColorTable table)
        {
            if (this == null || table == null || target != table || !SharedColorClipboard.instance.HasNamedColors) return;
            serializedObject.ApplyModifiedProperties();
            var copies = SharedColorClipboard.instance.GetNamedColors();
            Undo.RegisterCompleteObjectUndo(table, "Paste/Update Shared Colors");
            var colors = new List<OverlayColorData>(table.colors ?? System.Array.Empty<OverlayColorData>());
            foreach (var copy in copies)
            {
                // Match all existing duplicates as well, without adding more entries of that name.
                bool found = false;
                foreach (var color in colors)
                {
                    if (color == null || !string.Equals(color.name, copy.name, System.StringComparison.Ordinal)) continue;
                    SharedColorClipboard.CopyValues(copy, color);
                    found = true;
                }
                if (!found)
                {
                    copy.showSelected = true;
                    colors.Add(copy);
                }
                table.channelCount = Mathf.Max(table.channelCount, copy.channelMask.Length, copy.channelAdditiveMask.Length);
            }
            table.colors = colors.ToArray();
            foreach (var color in table.colors)
                color?.EnsureChannelsExact(table.channelCount);
            EditorUtility.SetDirty(table);
            serializedObject.Update();
            serializedObject.FindProperty("colors").isExpanded = true;
            Repaint();
        }

        private void DrawClipboardControls(SharedColorTable table)
        {
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(!SharedColorClipboard.instance.HasColor))
            {
                using (new EditorGUI.DisabledScope(table.colors == null || table.colors.Length == 0))
                {
                    if (GUILayout.Button(new GUIContent("Paste Values...", "Choose an existing color to replace its settings, keeping its name.")))
                    {
                        serializedObject.ApplyModifiedProperties();
                        var menu = new GenericMenu();
                        for (int i = 0; i < table.colors.Length; i++)
                        {
                            if (table.colors[i] == null) continue;
                            int index = i;
                            string label = string.IsNullOrEmpty(table.colors[i].name) ? "Unnamed Color" : table.colors[i].name.Replace('/', '\u2215');
                            menu.AddItem(new GUIContent($"{i + 1}: {label}"), false, () => PasteColor(table, index));
                        }
                        menu.ShowAsContext();
                    }
                }
                if (GUILayout.Button(new GUIContent("Paste as New", "Add a new color with the copied channels and material parameters. The source color's name is excluded.")))
                {
                    PasteColor(table, -1);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void PasteColor(SharedColorTable table, int index)
        {
            if (this == null || table == null || target != table || !SharedColorClipboard.instance.HasColor) return;
            serializedObject.ApplyModifiedProperties();
            if (index < -1 || (index >= 0 && (table.colors == null || index >= table.colors.Length || table.colors[index] == null))) return;

            Undo.RegisterCompleteObjectUndo(table, index < 0 ? "Paste New Shared Color" : "Paste Shared Color Values");
            OverlayColorData color;
            if (index < 0)
            {
                var names = new HashSet<string>(System.StringComparer.Ordinal);
                foreach (var entry in table.colors ?? System.Array.Empty<OverlayColorData>())
                    if (entry != null) names.Add(entry.name);
                string name = "New Color";
                for (int suffix = 2; names.Contains(name); suffix++) name = "New Color " + suffix;
                color = new OverlayColorData { name = name, showSelected = true, isSelected = true };
                foreach (var entry in table.colors ?? System.Array.Empty<OverlayColorData>())
                    if (entry != null) entry.isSelected = false;
                table.colors = AppendColor(table.colors ?? System.Array.Empty<OverlayColorData>(), color);
                index = table.colors.Length - 1;
            }
            else color = table.colors[index];

            SharedColorClipboard.instance.PasteValues(color);
            // Tables normalize every entry on serialization. Grow, never truncate copied channels
            // or shrink other entries when the source has fewer channels than the table.
            table.channelCount = Mathf.Max(table.channelCount, SharedColorClipboard.instance.ChannelCount);
            foreach (var entry in table.colors)
                entry?.EnsureChannelsExact(table.channelCount);
            EditorUtility.SetDirty(table);
            serializedObject.Update();
            serializedObject.FindProperty("colors").isExpanded = true;
            serializedObject.FindProperty("colors").GetArrayElementAtIndex(index).FindPropertyRelative("name").isExpanded = true;
            Repaint();
        }

        private void MoveColor(SharedColorTable sharedColorTable, int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || toIndex < 0 || fromIndex >= sharedColorTable.colors.Length || toIndex >= sharedColorTable.colors.Length || fromIndex == toIndex)
            {
                return;
            }

            Undo.RecordObject(sharedColorTable, "Move Shared Color");

            OverlayColorData movingColor = sharedColorTable.colors[fromIndex];
            OverlayColorData targetColor = sharedColorTable.colors[toIndex];
            sharedColorTable.colors[fromIndex] = targetColor;
            sharedColorTable.colors[toIndex] = movingColor;
            if (sharedColorTable.defaultColorIndex == fromIndex)
                sharedColorTable.defaultColorIndex = toIndex;
            else if (sharedColorTable.defaultColorIndex == toIndex)
                sharedColorTable.defaultColorIndex = fromIndex;

#if UNITY_EDITOR
            if (movingColor != null)
            {
                movingColor.moveUpThis = false;
                movingColor.moveDownThis = false;
            }

            if (targetColor != null)
            {
                targetColor.moveUpThis = false;
                targetColor.moveDownThis = false;
            }
#endif

            EditorUtility.SetDirty(sharedColorTable);
        }

        private void SetAllBaseColorFlags(SharedColorTable sharedColorTable, bool isBaseColor)
        {
            if (sharedColorTable == null || sharedColorTable.colors == null)
            {
                return;
            }

            serializedObject.ApplyModifiedProperties();
            Undo.RecordObject(sharedColorTable, isBaseColor ? "Set Shared Colors As Base Color" : "Clear Shared Color Base Flags");

            for (int colorIndex = 0; colorIndex < sharedColorTable.colors.Length; colorIndex++)
            {
                OverlayColorData color = sharedColorTable.colors[colorIndex];
                if (color != null)
                {
                    color.isBaseColor = isBaseColor;
                }
            }

            EditorUtility.SetDirty(sharedColorTable);
            serializedObject.Update();
        }

        private void AddNewColor(SharedColorTable sharedColorTable)
        {
            serializedObject.ApplyModifiedProperties();
            Undo.RecordObject(sharedColorTable, "Add Shared Color");

            OverlayColorData newColor = new OverlayColorData(sharedColorTable.channelCount);
            newColor.name = "New Color";
                sharedColorTable.colors = AppendColor(sharedColorTable.colors, newColor);

            serializedObject.Update();
            CollapseColorsExcept(serializedObject.FindProperty("colors"), -1);
        }

        private void DuplicateSelectedColor(SharedColorTable sharedColorTable)
        {
            serializedObject.ApplyModifiedProperties();
            OverlayColorData selectedColor = GetSelectedOverlayColorData(sharedColorTable);
            if (selectedColor == null)
            {
                return;
            }

            Undo.RecordObject(sharedColorTable, "Duplicate Shared Color");

            OverlayColorData duplicatedColor = selectedColor.Clone();
#if UNITY_EDITOR
            duplicatedColor.isSelected = true;
            duplicatedColor.showSelected = true;
            duplicatedColor.deleteThis = false;
#endif
            sharedColorTable.colors = AppendColor(sharedColorTable.colors, duplicatedColor);

            serializedObject.Update();
            SerializedProperty colorsProperty = serializedObject.FindProperty("colors");
            int duplicatedIndex = colorsProperty.arraySize - 1;
            SetExclusiveSelectedColor(colorsProperty, duplicatedIndex);
            CollapseColorsExcept(colorsProperty, duplicatedIndex);
        }

        private void DrawDonorMaterialSection(SharedColorTable sharedColorTable)
        {
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Select a donor material from the scene to copy material parameters. You can drag a Material directly into Donor Material, or assign a SkinnedMeshRenderer from the scene and pick one of its shared material slots. When a source renderer is assigned, use Apply to these materials to add or remove renderer materials that should receive the selected color's parameters.", MessageType.Info);

            SkinnedMeshRenderer newDonorRenderer = (SkinnedMeshRenderer)EditorGUILayout.ObjectField("Source Renderer", donorRenderer, typeof(SkinnedMeshRenderer), true);
            if (newDonorRenderer != donorRenderer)
            {
                donorRenderer = newDonorRenderer;
                donorRendererMaterialIndex = 0;
                applyMaterialIndices.Clear();
                SyncDonorMaterialFromRenderer();
            }

            DrawDonorRendererMaterialPicker();

            Material newDonorMaterial = (Material)EditorGUILayout.ObjectField("Donor Material", donorMaterial, typeof(Material), true);
            if (newDonorMaterial != donorMaterial)
            {
                donorMaterial = newDonorMaterial;
            }

            SyncDonorPropertySelections(donorMaterial);

            donorPropertiesFoldout = EditorGUILayout.Foldout(donorPropertiesFoldout, "Select donor properties", true);
            if (donorPropertiesFoldout)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Select All"))
                {
                    for (int i = 0; i < donorPropertySelections.Count; i++)
                    {
                        donorPropertySelections[i].Selected = true;
                    }
                }
                if (GUILayout.Button("Clear Selection"))
                {
                    for (int i = 0; i < donorPropertySelections.Count; i++)
                    {
                        donorPropertySelections[i].Selected = false;
                    }
                }
                GUILayout.EndHorizontal();
                using (new EditorGUI.DisabledScope(donorMaterial == null || donorPropertySelections.Count == 0))
                {
                    for (int i = 0; i < donorPropertySelections.Count; i++)
                    {
                        DonorMaterialPropertySelection selection = donorPropertySelections[i];
                        selection.Selected = EditorGUILayout.ToggleLeft($"{selection.Name} ({selection.Type})", selection.Selected);
                    }
                }

                if (donorMaterial != null && donorPropertySelections.Count == 0)
                {
                    EditorGUILayout.HelpBox("The donor material shader does not expose any supported Color, Float, or Int properties.", MessageType.Warning);
                }
            }



            using (new EditorGUI.DisabledScope(!CanCopySelected(sharedColorTable)))
            {
                if (GUILayout.Button("Copy Material Parameters to selected"))
                {
                    CopySelectedMaterialParameters(sharedColorTable, false);
                }
                if (GUILayout.Button("Copy Material Parameters to All"))
                {
                    CopySelectedMaterialParameters(sharedColorTable, true);
                }
            }

            EditorGUILayout.Space();
        }

        private void DrawApplyMaterialsSection(SharedColorTable sharedColorTable)
        {

            if (!applyMaterialsFoldout)
            {
                return;
            }

            Material[] rendererMaterials = donorRenderer.sharedMaterials;
            PruneApplyMaterialIndices(rendererMaterials);

            if (rendererMaterials == null || rendererMaterials.Length == 0 || !HasSelectableRendererMaterials(rendererMaterials))
            {
                EditorGUILayout.HelpBox("The selected renderer has no usable shared materials.", MessageType.Warning);
                return;
            }

            for (int i = 0; i < applyMaterialIndices.Count; i++)
            {
                DrawApplyMaterialEntry(rendererMaterials, i);
            }

            using (new EditorGUI.DisabledScope(applyMaterialIndices.Count >= GetSelectableRendererMaterialCount(rendererMaterials)))
            {
                if (GUILayout.Button("Add Material"))
                {
                    AddFirstAvailableApplyMaterial(rendererMaterials);
                }
            }

            using (new EditorGUI.DisabledScope(!CanApplySelectedColorToMaterials(sharedColorTable)))
            {
                if (GUILayout.Button("Apply parameters from selected color to materials"))
                {
                    ApplySelectedColorParametersToMaterials(sharedColorTable, rendererMaterials);
                }
            }
        }

        private void DrawApplyMaterialEntry(Material[] rendererMaterials, int listIndex)
        {
            int currentMaterialIndex = applyMaterialIndices[listIndex];
            List<int> availableIndices = GetAvailableApplyMaterialIndices(rendererMaterials, currentMaterialIndex);
            string[] options = new string[availableIndices.Count];
            int selectedOptionIndex = 0;

            for (int i = 0; i < availableIndices.Count; i++)
            {
                int materialIndex = availableIndices[i];
                Material material = rendererMaterials[materialIndex];
                options[i] = $"{materialIndex}: {material.name}";
                if (materialIndex == currentMaterialIndex)
                {
                    selectedOptionIndex = i;
                }
            }

            EditorGUILayout.BeginHorizontal();
            int newOptionIndex = EditorGUILayout.Popup($"Material {listIndex + 1}", selectedOptionIndex, options);
            if (newOptionIndex >= 0 && newOptionIndex < availableIndices.Count)
            {
                applyMaterialIndices[listIndex] = availableIndices[newOptionIndex];
            }

            if (GUILayout.Button("X", GUILayout.Width(24)))
            {
                applyMaterialIndices.RemoveAt(listIndex);
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawDonorRendererMaterialPicker()
        {
            Material[] rendererMaterials = donorRenderer != null ? donorRenderer.sharedMaterials : null;
            bool hasRendererMaterials = rendererMaterials != null && rendererMaterials.Length > 0;

            using (new EditorGUI.DisabledScope(!hasRendererMaterials))
            {
                if (!hasRendererMaterials)
                {
                    EditorGUILayout.Popup("Renderer Material", 0, new[] { "No materials available" });
                    return;
                }

                if (donorRendererMaterialIndex >= rendererMaterials.Length)
                {
                    donorRendererMaterialIndex = 0;
                }

                string[] materialOptions = new string[rendererMaterials.Length];
                for (int i = 0; i < rendererMaterials.Length; i++)
                {
                    Material material = rendererMaterials[i];
                    materialOptions[i] = material != null ? $"{i}: {material.name}" : $"{i}: <None>";
                }

                int newIndex = EditorGUILayout.Popup("Renderer Material", donorRendererMaterialIndex, materialOptions);
                if (newIndex != donorRendererMaterialIndex)
                {
                    donorRendererMaterialIndex = newIndex;
                    SyncDonorMaterialFromRenderer();
                }
            }
        }

        private void SyncDonorMaterialFromRenderer()
        {
            if (donorRenderer == null)
            {
                donorMaterial = null;
                applyMaterialIndices.Clear();
                return;
            }

            Material[] rendererMaterials = donorRenderer.sharedMaterials;
            if (rendererMaterials == null || rendererMaterials.Length == 0)
            {
                donorMaterial = null;
                donorRendererMaterialIndex = 0;
                return;
            }

            if (donorRendererMaterialIndex < 0 || donorRendererMaterialIndex >= rendererMaterials.Length)
            {
                donorRendererMaterialIndex = 0;
            }

            donorMaterial = rendererMaterials[donorRendererMaterialIndex];
        }

        private void SetExclusiveSelectedColor(SerializedProperty colorsProperty, int selectedIndexToKeep)
        {
            if (selectedIndexToKeep < 0)
            {
                return;
            }

            for (int i = 0; i < colorsProperty.arraySize; i++)
            {
                SerializedProperty colorProperty = colorsProperty.GetArrayElementAtIndex(i);
                SerializedProperty isSelected = colorProperty.FindPropertyRelative("isSelected");
                isSelected.boolValue = i == selectedIndexToKeep;
            }
        }

        private void CollapseColorsExcept(SerializedProperty colorsProperty, int expandedIndexToKeep)
        {
            for (int i = 0; i < colorsProperty.arraySize; i++)
            {
                SerializedProperty colorProperty = colorsProperty.GetArrayElementAtIndex(i);
                SerializedProperty nameProperty = colorProperty.FindPropertyRelative("name");
                nameProperty.isExpanded = i == expandedIndexToKeep;
            }
        }

        private void ExpandAllColors(SerializedProperty colorsProperty)
        {
            if (colorsProperty == null)
            {
                return;
            }

            for (int i = 0; i < colorsProperty.arraySize; i++)
            {
                SerializedProperty colorProperty = colorsProperty.GetArrayElementAtIndex(i);
                SerializedProperty nameProperty = colorProperty.FindPropertyRelative("name");
                nameProperty.isExpanded = true;
            }
        }

        private void CollapseAllColors(SerializedProperty colorsProperty)
        {
            CollapseColorsExcept(colorsProperty, -1);
        }

        private void SyncDonorPropertySelections(Material material)
        {
            Dictionary<string, bool> previousSelections = new Dictionary<string, bool>();
            for (int i = 0; i < donorPropertySelections.Count; i++)
            {
                DonorMaterialPropertySelection selection = donorPropertySelections[i];
                previousSelections[BuildSelectionKey(selection.Name, selection.Type)] = selection.Selected;
            }

            donorPropertySelections.Clear();

            if (material == null || material.shader == null)
            {
                return;
            }

            Shader shader = material.shader;
            int propertyCount = shader.GetPropertyCount();
            for (int i = 0; i < propertyCount; i++)
            {
                ShaderPropertyType propertyType = shader.GetPropertyType(i);
                if (!IsSupportedPropertyType(propertyType))
                {
                    continue;
                }

                string propertyName = shader.GetPropertyName(i);
                string key = BuildSelectionKey(propertyName, propertyType);
                donorPropertySelections.Add(new DonorMaterialPropertySelection
                {
                    Name = propertyName,
                    Type = propertyType,
                    Selected = previousSelections.TryGetValue(key, out bool selected) ? selected : true
                });
            }
        }

        private bool CanCopySelected(SharedColorTable sharedColorTable)
        {
            if (donorMaterial == null || donorPropertySelections.Count == 0)
            {
                return false;
            }

            bool hasSelectedProperties = false;
            for (int i = 0; i < donorPropertySelections.Count; i++)
            {
                if (donorPropertySelections[i].Selected)
                {
                    hasSelectedProperties = true;
                    break;
                }
            }

            if (!hasSelectedProperties || sharedColorTable.colors == null)
            {
                return false;
            }

            for (int i = 0; i < sharedColorTable.colors.Length; i++)
            {
                OverlayColorData color = sharedColorTable.colors[i];
                if (color != null && color.isSelected)
                {
                    return true;
                }
            }

            return false;
        }

        private void CopySelectedMaterialParameters(SharedColorTable sharedColorTable, bool CopyToAll)
        {
            Undo.RecordObject(sharedColorTable, "Copy Shared Color Material Parameters");

            for (int i = 0; i < sharedColorTable.colors.Length; i++)
            {
                OverlayColorData overlayColorData = sharedColorTable.colors[i];
                if (overlayColorData == null || (!overlayColorData.isSelected && !CopyToAll))
                {
                    continue;
                }

                if (overlayColorData.PropertyBlock == null)
                {
                    overlayColorData.PropertyBlock = new UMAMaterialPropertyBlock();
                }

                for (int j = 0; j < donorPropertySelections.Count; j++)
                {
                    DonorMaterialPropertySelection selection = donorPropertySelections[j];
                    if (!selection.Selected || !donorMaterial.HasProperty(selection.Name))
                    {
                        continue;
                    }

                    switch (selection.Type)
                    {
                        case ShaderPropertyType.Color:
                            overlayColorData.PropertyBlock.SetProperty(new UMAColorProperty { name = selection.Name, Value = donorMaterial.GetColor(selection.Name) });
                            break;
                        case ShaderPropertyType.Float:
                        case ShaderPropertyType.Range:
                            overlayColorData.PropertyBlock.SetProperty(new UMAFloatProperty { name = selection.Name, Value = donorMaterial.GetFloat(selection.Name) });
                            break;
                        case ShaderPropertyType.Int:
                            overlayColorData.PropertyBlock.SetProperty(new UMAIntProperty { name = selection.Name, Value = donorMaterial.GetInt(selection.Name) });
                            break;
                    }
                }
            }

            EditorUtility.SetDirty(sharedColorTable);
            AssetDatabase.SaveAssets();
            serializedObject.Update();
        }

        private bool CanApplySelectedColorToMaterials(SharedColorTable sharedColorTable)
        {
            OverlayColorData selectedColor = GetSelectedOverlayColorData(sharedColorTable);
            return selectedColor != null
                && selectedColor.PropertyBlock != null
                && selectedColor.PropertyBlock.shaderProperties != null
                && selectedColor.PropertyBlock.shaderProperties.Count > 0
                && applyMaterialIndices.Count > 0;
        }

        private OverlayColorData GetSelectedOverlayColorData(SharedColorTable sharedColorTable)
        {
            if (sharedColorTable.colors == null)
            {
                return null;
            }

            for (int i = 0; i < sharedColorTable.colors.Length; i++)
            {
                OverlayColorData color = sharedColorTable.colors[i];
                if (color != null && color.isSelected)
                {
                    return color;
                }
            }

            return null;
        }

        private void ApplySelectedColorParametersToMaterials(SharedColorTable sharedColorTable, Material[] rendererMaterials)
        {
            OverlayColorData selectedColor = GetSelectedOverlayColorData(sharedColorTable);
            if (selectedColor == null || selectedColor.PropertyBlock == null || selectedColor.PropertyBlock.shaderProperties == null)
            {
                return;
            }

            List<Object> materialsToUpdate = new List<Object>();
            for (int i = 0; i < applyMaterialIndices.Count; i++)
            {
                int materialIndex = applyMaterialIndices[i];
                if (materialIndex < 0 || materialIndex >= rendererMaterials.Length)
                {
                    continue;
                }

                Material material = rendererMaterials[materialIndex];
                if (material != null)
                {
                    materialsToUpdate.Add(material);
                }
            }

            if (materialsToUpdate.Count == 0)
            {
                return;
            }

            Undo.RecordObjects(materialsToUpdate.ToArray(), "Apply Shared Color Parameters To Materials");
            for (int i = 0; i < materialsToUpdate.Count; i++)
            {
                Material material = materialsToUpdate[i] as Material;
                if (material == null)
                {
                    continue;
                }

                for (int j = 0; j < selectedColor.PropertyBlock.shaderProperties.Count; j++)
                {
                    UMAProperty property = selectedColor.PropertyBlock.shaderProperties[j];
                    if (property != null)
                    {
                        property.Apply(material, -1);
                    }
                }

                EditorUtility.SetDirty(material);
            }

            AssetDatabase.SaveAssets();
        }

        private void PruneApplyMaterialIndices(Material[] rendererMaterials)
        {
            HashSet<int> seen = new HashSet<int>();
            for (int i = applyMaterialIndices.Count - 1; i >= 0; i--)
            {
                int materialIndex = applyMaterialIndices[i];
                if (rendererMaterials == null
                    || materialIndex < 0
                    || materialIndex >= rendererMaterials.Length
                    || rendererMaterials[materialIndex] == null
                    || !seen.Add(materialIndex))
                {
                    applyMaterialIndices.RemoveAt(i);
                }
            }
        }

        private void AddFirstAvailableApplyMaterial(Material[] rendererMaterials)
        {
            for (int i = 0; i < rendererMaterials.Length; i++)
            {
                if (rendererMaterials[i] != null && !applyMaterialIndices.Contains(i))
                {
                    applyMaterialIndices.Add(i);
                    return;
                }
            }
        }

        private List<int> GetAvailableApplyMaterialIndices(Material[] rendererMaterials, int currentMaterialIndex)
        {
            List<int> availableIndices = new List<int>();
            for (int i = 0; i < rendererMaterials.Length; i++)
            {
                if (rendererMaterials[i] == null)
                {
                    continue;
                }

                if (i == currentMaterialIndex || !applyMaterialIndices.Contains(i))
                {
                    availableIndices.Add(i);
                }
            }

            return availableIndices;
        }

        private bool HasSelectableRendererMaterials(Material[] rendererMaterials)
        {
            return GetSelectableRendererMaterialCount(rendererMaterials) > 0;
        }

        private int GetSelectableRendererMaterialCount(Material[] rendererMaterials)
        {
            int count = 0;
            for (int i = 0; i < rendererMaterials.Length; i++)
            {
                if (rendererMaterials[i] != null)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsSupportedPropertyType(ShaderPropertyType propertyType)
        {
            bool supported = propertyType == ShaderPropertyType.Color
                || propertyType == ShaderPropertyType.Float
                || propertyType == ShaderPropertyType.Int
                || propertyType == ShaderPropertyType.Range;
            return supported;
        }

        private static string BuildSelectionKey(string propertyName, ShaderPropertyType propertyType)
        {
            return propertyName + ":" + propertyType;
        }
    }
}
