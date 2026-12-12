using System;
using System.Collections.Generic;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UMA
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal class UmaTouchupWeightsWindow : EditorWindow
    {
        private const float BonePanelWidth = 250f;

        private VertexEditorStage stage;
        private List<SlotData> slots = new List<SlotData>();
        private List<VertexEditorStage.TouchupBoneInfo> bones = new List<VertexEditorStage.TouchupBoneInfo>();
        private List<VertexEditorStage.VertexWeightEntry> editableWeights = new List<VertexEditorStage.VertexWeightEntry>();
        private readonly Dictionary<int, float> referenceWeights = new Dictionary<int, float>();
        private Vector2 boneScroll;
        private Vector2 weightScroll;
        private int slotIndex;
        private int selectedBoneHash;
        private string boneFilter = string.Empty;
        private bool weightedBonesOnly;
        private bool showHelp;
        private string statusMessage = string.Empty;
        private MessageType statusType = MessageType.Info;
        private int selectionSignature = int.MinValue;
        /// <summary>The numbers were changed and are previewed on the mesh, but not applied to the vertices yet.</summary>
        private bool weightsDirty;
        /// <summary>The slot and bone last worked on are chosen again once the stage has picked its first slot.</summary>
        [NonSerialized] private bool pendingRestore;

        private static GUIStyle boneButtonStyle;
        private static GUIStyle boneButtonBoldStyle;
        private static GUIStyle boneWeightStyle;
        private static GUIStyle lockStyle;

        private const string PrefsPrefix = "UMA.TouchupWeights.";

        internal static UmaTouchupWeightsWindow Open(VertexEditorStage stage)
        {
            bool existed = HasOpenInstances<UmaTouchupWeightsWindow>();
            UmaTouchupWeightsWindow window = GetWindow<UmaTouchupWeightsWindow>(false, "Touchup Weights", true);
            window.minSize = new Vector2(660f, 520f);
            window.Initialize(stage);
            window.Show();
            if (!existed) UmaEditorWindowPlacement.Restore(window, PrefsPrefix + "Window", new Vector2(660f, 760f));
            window.Focus();
            return window;
        }

        private void Initialize(VertexEditorStage owner)
        {
            stage = owner;
            titleContent = new GUIContent("Touchup Weights", EditorGUIUtility.IconContent("SkinnedMeshRenderer Icon").image);
            boneFilter = EditorPrefs.GetString(PrefsPrefix + "BoneFilter", string.Empty);
            weightedBonesOnly = EditorPrefs.GetBool(PrefsPrefix + "WeightedBonesOnly", false);
            showHelp = EditorPrefs.GetBool(PrefsPrefix + "ShowHelp", false);
            pendingRestore = true;
            RefreshSlots();
            RefreshSelection(true);
        }

        private void OnDisable()
        {
            UmaEditorWindowPlacement.Save(this, PrefsPrefix + "Window");
            SaveChoices();
        }

        private void OnDestroy()
        {
            // Numbers that were only being previewed go with the window that held them.
            if (stage != null && stage.IsTouchupWeightsMode)
            {
                stage.ClearTouchupWeightPreview();
            }
            // Copy Weights from the Body works on this window's stage: it goes with it.
            UmaTouchupCopyWeightsWindow.CloseIfOpen();
        }

        /// <summary>Remembers the slot and the bone being weighted, by name, for the next time Touchup Weights opens.</summary>
        private void SaveChoices()
        {
            if (stage == null || !stage.IsTouchupWeightsMode || stage.TouchupWeightSlot == null)
            {
                return;
            }
            EditorPrefs.SetString(PrefsPrefix + "Slot", stage.TouchupWeightSlot.slotName);
            for (int i = 0; i < bones.Count; i++)
            {
                if (bones[i].option.boneHash == selectedBoneHash)
                {
                    EditorPrefs.SetString(PrefsPrefix + "Bone", bones[i].option.boneName);
                    return;
                }
            }
        }

        /// <summary>
        /// Chooses the slot worked on last time, when this character has it, and then the bone weighted last time on
        /// it, when there is one of that name. Otherwise the stage's own choice (its first slot, the dominant bone) stays.
        /// </summary>
        private void RestoreChoices()
        {
            string lastSlot = EditorPrefs.GetString(PrefsPrefix + "Slot", string.Empty);
            if (string.IsNullOrEmpty(lastSlot) || stage.HasPendingTouchupPaintWeights)
            {
                return;
            }
            bool restored = stage.TouchupWeightSlot != null && stage.TouchupWeightSlot.slotName == lastSlot;
            if (!restored)
            {
                foreach (SlotData slot in stage.GetTouchupWeightSlots())
                {
                    if (slot != null && slot.slotName == lastSlot)
                    {
                        stage.SetTouchupWeightSlot(slot);
                        restored = true;
                        break;
                    }
                }
            }
            if (!restored)
            {
                return;
            }
            string lastBone = EditorPrefs.GetString(PrefsPrefix + "Bone", string.Empty);
            if (!string.IsNullOrEmpty(lastBone))
            {
                foreach (VertexEditorStage.BoneOption bone in stage.GetTouchupBoneOptions())
                {
                    if (bone.boneName == lastBone)
                    {
                        stage.TouchupWeightBoneHash = bone.boneHash;
                        break;
                    }
                }
            }
            editableWeights.Clear();
            selectionSignature = int.MinValue;
            RefreshSlots();
        }

        private void OnInspectorUpdate()
        {
            Repaint();
        }

        private static void EnsureStyles()
        {
            if (boneButtonStyle != null)
            {
                return;
            }
            boneButtonStyle = new GUIStyle(EditorStyles.miniButton) { alignment = TextAnchor.MiddleLeft };
            boneButtonBoldStyle = new GUIStyle(boneButtonStyle) { fontStyle = FontStyle.Bold };
            boneWeightStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            lockStyle = GUI.skin.FindStyle("IN LockButton") ?? EditorStyles.toggle;
        }

        private void OnGUI()
        {
            if (stage == null || !stage.IsTouchupWeightsMode)
            {
                EditorGUILayout.HelpBox("The Touchup Weights stage is no longer available.", MessageType.Warning);
                if (GUILayout.Button("Close"))
                {
                    Close();
                }
                return;
            }

            EnsureStyles();
            if (pendingRestore)
            {
                pendingRestore = false;
                RestoreChoices();
            }
            RefreshSlots();
            RefreshSelection(false);

            DrawHelp();
            DrawSlotPicker();
            DrawSelectionSummary();

            EditorGUILayout.Space(3f);
            EditorGUILayout.BeginHorizontal();
            DrawBonePanel();
            DrawWeightPanel();
            EditorGUILayout.EndHorizontal();

            DrawCopyFromBodyButton();

            if (!string.IsNullOrEmpty(statusMessage))
            {
                EditorGUILayout.HelpBox(statusMessage, statusType);
            }

            DrawFooter();
        }

        private void DrawHelp()
        {
            bool show = EditorGUILayout.Foldout(showHelp, "How this works", true);
            if (show != showHelp)
            {
                showHelp = show;
                EditorPrefs.SetBool(PrefsPrefix + "ShowHelp", showHelp);
            }
            if (!showHelp)
            {
                return;
            }
            EditorGUILayout.HelpBox(
                "1. Choose the slot to weight. Only that slot is selected and painted.\n" +
                "2. In the Scene view panel choose Paint to paint one bone's weight with a brush, Select to pick vertices, " +
                "or Pose to turn bones and see how the weights deform.\n" +
                "3. With vertices selected, their weights show here as numbers. Change them and press Apply: every selected " +
                "vertex gets the same set of weights (the first selected vertex supplies the starting values).\n" +
                "4. Painted, smoothed, copied and applied weights are kept as unsaved changes. Undo steps back through them, " +
                "Revert drops them all, and Save Weights writes them to the slot.\n" +
                "A locked bone keeps its weight while you paint or smooth other bones.",
                MessageType.Info);
        }

        private void DrawSlotPicker()
        {
            if (slots.Count == 0)
            {
                EditorGUILayout.HelpBox("This character has no visible slots with editable mesh data.", MessageType.Warning);
                return;
            }

            string[] labels = new string[slots.Count];
            for (int i = 0; i < slots.Count; i++)
            {
                SlotData slot = slots[i];
                string assetName = slot.asset != null ? slot.asset.name : "Missing Asset";
                labels[i] = slot.slotName + "  [" + assetName + "]";
            }

            bool blocked = stage.HasPendingTouchupPaintWeights || weightsDirty;
            using (new EditorGUI.DisabledScope(blocked))
            {
                EditorGUI.BeginChangeCheck();
                slotIndex = EditorGUILayout.Popup(
                    new GUIContent(
                        "Slot",
                        blocked
                            ? "Save or revert the unsaved weight changes before changing slots."
                            : "Only this slot can be selected and painted."),
                    slotIndex, labels);
                if (EditorGUI.EndChangeCheck())
                {
                    stage.SetTouchupWeightSlot(slots[slotIndex]);
                    selectedBoneHash = stage.TouchupWeightBoneHash;
                    bones = stage.GetTouchupBoneInfos();
                    editableWeights.Clear();
                    selectionSignature = int.MinValue;
                    weightsDirty = false;
                    statusMessage = string.Empty;
                    SaveChoices();
                }
            }
            if (blocked)
            {
                EditorGUILayout.LabelField(
                    "Save or revert the unsaved weight changes before changing slots.",
                    EditorStyles.miniLabel);
            }
        }

        private string GetSelectedBoneName()
        {
            for (int i = 0; i < bones.Count; i++)
            {
                VertexEditorStage.BoneOption bone = bones[i].option;
                if (bone.boneHash == selectedBoneHash)
                {
                    return bone.boneName;
                }
            }
            return selectedBoneHash != 0 ? "Hash " + selectedBoneHash : "None";
        }

        private void DrawSelectionSummary()
        {
            int count = stage.TouchupSelectionCount;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Selected Vertices", count.ToString(), GUILayout.MaxWidth(240f));
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(count == 0))
            {
                if (GUILayout.Button("Clear Selection", GUILayout.Width(120f)))
                {
                    stage.ClearTouchupSelection();
                    RefreshSelection(true);
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawBonePanel()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(BonePanelWidth));
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Bones", EditorStyles.boldLabel, GUILayout.Width(60f));
            GUILayout.FlexibleSpace();
            int lockedCount = stage.TouchupLockedBoneCount;
            using (new EditorGUI.DisabledScope(lockedCount == 0))
            {
                if (GUILayout.Button(
                        new GUIContent(lockedCount > 0 ? "Unlock All (" + lockedCount + ")" : "Unlock All", "Unlock every bone."),
                        EditorStyles.miniButton, GUILayout.Width(100f)))
                {
                    stage.ClearTouchupBoneLocks();
                }
            }
            EditorGUILayout.EndHorizontal();

            float previousLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 50f;
            string filter = EditorGUILayout.TextField(new GUIContent("Search"), boneFilter);
            EditorGUIUtility.labelWidth = previousLabelWidth;
            if (filter != boneFilter)
            {
                boneFilter = filter;
                EditorPrefs.SetString(PrefsPrefix + "BoneFilter", boneFilter ?? string.Empty);
            }
            bool weightedOnly = EditorGUILayout.ToggleLeft(
                new GUIContent("Weighted Only", "List only the bones this slot has weight on, and the bone being painted."),
                weightedBonesOnly);
            if (weightedOnly != weightedBonesOnly)
            {
                weightedBonesOnly = weightedOnly;
                EditorPrefs.SetBool(PrefsPrefix + "WeightedBonesOnly", weightedBonesOnly);
            }
            VertexEditorStage.DrawTouchupWeightLegend();

            bool hasReference = stage.GetFirstTouchupSelectedVertex() != null;
            string trimmedFilter = string.IsNullOrWhiteSpace(boneFilter) ? null : boneFilter.Trim();
            boneScroll = EditorGUILayout.BeginScrollView(boneScroll);
            bool foundBone = false;
            bool drewOthersHeading = false;
            for (int i = 0; i < bones.Count; i++)
            {
                VertexEditorStage.TouchupBoneInfo info = bones[i];
                VertexEditorStage.BoneOption bone = info.option;
                bool selected = bone.boneHash == selectedBoneHash;
                bool weighted = info.weightedVertexCount > 0;
                if (trimmedFilter != null && bone.displayName.IndexOf(trimmedFilter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                if (weightedBonesOnly && !weighted && !selected)
                {
                    continue;
                }
                if (!weighted && !drewOthersHeading)
                {
                    drewOthersHeading = true;
                    if (foundBone)
                    {
                        GUILayout.Space(3f);
                    }
                    EditorGUILayout.LabelField("No weight on this slot", EditorStyles.centeredGreyMiniLabel);
                }

                foundBone = true;
                EditorGUILayout.BeginHorizontal();
                bool locked = stage.IsTouchupBoneLocked(bone.boneHash);
                bool wantLocked = GUILayout.Toggle(
                    locked,
                    new GUIContent(string.Empty, "Locked: painting and smoothing other bones leaves this bone's weight as it is, and it cannot be painted."),
                    lockStyle, GUILayout.Width(16f));
                if (wantLocked != locked)
                {
                    stage.SetTouchupBoneLocked(bone.boneHash, wantLocked);
                }

                Color previousBackground = GUI.backgroundColor;
                Color previousContent = GUI.contentColor;
                if (selected)
                {
                    GUI.backgroundColor = new Color(0.45f, 0.72f, 1f);
                }
                if (!weighted && !selected)
                {
                    GUI.contentColor = new Color(previousContent.r, previousContent.g, previousContent.b, 0.6f);
                }
                string tooltip = bone.displayName + (weighted
                    ? "\nWeighted on " + info.weightedVertexCount + (info.weightedVertexCount == 1 ? " vertex" : " vertices") + " of this slot."
                    : "\nThis slot has no weight on it yet.");
                if (GUILayout.Button(new GUIContent(bone.boneName, tooltip), weighted ? boneButtonBoldStyle : boneButtonStyle))
                {
                    selectedBoneHash = bone.boneHash;
                    stage.TouchupWeightBoneHash = selectedBoneHash;
                    SaveChoices();
                    GUI.FocusControl(null);
                }
                GUI.backgroundColor = previousBackground;
                GUI.contentColor = previousContent;

                if (hasReference)
                {
                    referenceWeights.TryGetValue(bone.boneHash, out float referenceWeight);
                    GUILayout.Label(
                        new GUIContent(referenceWeight > 0f ? referenceWeight.ToString("0.00") : string.Empty, "This bone's weight on the reference vertex."),
                        boneWeightStyle, GUILayout.Width(30f));
                }
                EditorGUILayout.EndHorizontal();
            }
            if (!foundBone)
            {
                EditorGUILayout.HelpBox(
                    trimmedFilter != null ? "No bones match the search." : "This slot has no weighted bones.",
                    MessageType.Info);
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawWeightPanel()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("Weights of the Selected Vertices", EditorStyles.boldLabel);

            VertexEditorStage.VertexSelection first = stage.GetFirstTouchupSelectedVertex();
            if (first == null)
            {
                EditorGUILayout.HelpBox(
                    "No vertex is selected. To edit weights as numbers, choose Select in the Scene view panel and drag over the slot. " +
                    "Shift adds and Ctrl removes.\n\nTo paint instead, choose Paint and a bone on the left.",
                    MessageType.Info);
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndVertical();
                return;
            }

            int selectionCount = stage.TouchupSelectionCount;
            EditorGUILayout.LabelField("Reference Vertex", first.vertexIndexOnSlot.ToString());
            if (selectionCount > 1)
            {
                EditorGUILayout.HelpBox(
                    "These are the first selected vertex's weights. Apply gives this same set of weights to all " +
                    selectionCount + " selected vertices.",
                    MessageType.None);
            }

            weightScroll = EditorGUILayout.BeginScrollView(weightScroll);
            int removeIndex = -1;
            for (int i = 0; i < editableWeights.Count; i++)
            {
                VertexEditorStage.VertexWeightEntry entry = editableWeights[i];
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(
                    new GUIContent(entry.boneName, stage.IsTouchupBoneLocked(entry.boneHash) ? "Locked for the brushes. Numbers typed here are not held back by locks." : entry.boneName),
                    entry.boneHash == selectedBoneHash ? EditorStyles.boldLabel : EditorStyles.label,
                    GUILayout.MinWidth(120f));
                EditorGUI.BeginChangeCheck();
                float newWeight = EditorGUILayout.Slider(entry.weight, 0f, 1f);
                if (EditorGUI.EndChangeCheck())
                {
                    entry.weight = newWeight;
                    PreviewEditedWeights();
                }
                if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("Toolbar Minus").image, "Take this bone off the selected vertices."), GUILayout.Width(28f)))
                {
                    removeIndex = i;
                }
                EditorGUILayout.EndHorizontal();
            }
            if (removeIndex >= 0)
            {
                editableWeights.RemoveAt(removeIndex);
                PreviewEditedWeights();
            }

            if (editableWeights.Count == 0)
            {
                EditorGUILayout.HelpBox("This vertex has no weights. Select a bone on the left and add it below.", MessageType.Warning);
            }
            EditorGUILayout.EndScrollView();

            float total = GetWeightTotal();
            bool totalIsOne = Mathf.Abs(total - 1f) <= 0.0005f;
            EditorGUILayout.LabelField(
                new GUIContent("Total", "A vertex's weights always add up to 1. Apply scales them to 1 when they do not."),
                new GUIContent(totalIsOne || editableWeights.Count == 0 ? total.ToString("0.0000") : total.ToString("0.0000") + "   (scaled to 1 when applied)"));
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(selectedBoneHash == 0))
            {
                if (GUILayout.Button(new GUIContent("Add '" + GetSelectedBoneName() + "'", "Add the bone chosen on the left to these weights.")))
                {
                    AddSelectedBone();
                }
            }
            using (new EditorGUI.DisabledScope(total <= Mathf.Epsilon || totalIsOne))
            {
                if (GUILayout.Button(new GUIContent("Normalize", "Scale the weights so they add up to 1."), GUILayout.Width(90f)))
                {
                    NormalizeWeights(total);
                }
            }
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(4f);
            bool canApply = weightsDirty && stage.HasTouchupWeightPreview;
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!canApply))
            {
                Color previousBackground = GUI.backgroundColor;
                if (canApply)
                {
                    GUI.backgroundColor = new Color(0.55f, 0.85f, 0.55f);
                }
                if (GUILayout.Button(
                        new GUIContent(
                            selectionCount == 1 ? "Apply to 1 Vertex" : "Apply to " + selectionCount + " Vertices",
                            "Give these weights to every selected vertex. They are then unsaved changes: Undo, Revert and Save Weights work on them."),
                        GUILayout.Height(24f)))
                {
                    ApplyEditedWeights();
                }
                GUI.backgroundColor = previousBackground;
            }
            using (new EditorGUI.DisabledScope(!weightsDirty))
            {
                if (GUILayout.Button(new GUIContent("Discard", "Drop the changed numbers and show the vertices' own weights again."), GUILayout.Height(24f), GUILayout.Width(72f)))
                {
                    DiscardEditedWeights();
                    statusMessage = "Discarded the numeric edits.";
                    statusType = MessageType.Info;
                }
            }
            EditorGUILayout.EndHorizontal();
            if (weightsDirty)
            {
                EditorGUILayout.LabelField(
                    canApply
                        ? "The mesh shows these numbers as a preview. They are not on the vertices until you apply them."
                        : "The weights add up to nothing, so there is nothing to apply.",
                    EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.EndVertical();
        }

        private void PreviewEditedWeights()
        {
            weightsDirty = true;
            stage.SetTouchupWeightPreview(editableWeights);
            RebuildReferenceWeights();
        }

        private bool ApplyEditedWeights()
        {
            bool applied = stage.ApplyTouchupWeightPreview(out statusMessage);
            statusType = applied ? MessageType.Info : MessageType.Error;
            if (applied)
            {
                weightsDirty = false;
                RefreshSelection(true);
            }
            return applied;
        }

        private void DiscardEditedWeights()
        {
            stage.ClearTouchupWeightPreview();
            weightsDirty = false;
            RefreshSelection(true);
        }

        private void DrawFooter()
        {
            EditorGUILayout.BeginHorizontal();
            bool hasPendingWeights = stage.HasPendingTouchupPaintWeights;
            int pendingCount = stage.TouchupPendingVertexCount;
            using (new EditorGUI.DisabledScope(!hasPendingWeights || weightsDirty))
            {
                string saveTooltip = weightsDirty
                    ? "Apply or discard the numeric edits first."
                    : hasPendingWeights
                        ? "Write the changed weights of " + pendingCount + " vertex(es) to the slot's asset."
                        : "There are no unsaved weight changes.";
                if (GUILayout.Button(
                        new GUIContent(hasPendingWeights ? "Save Weights (" + pendingCount + ")" : "Save Weights", saveTooltip),
                        GUILayout.Height(26f)))
                {
                    bool saved = stage.TrySavePendingTouchupPaintWeights(out statusMessage);
                    statusType = saved ? MessageType.Info : MessageType.Error;
                    if (saved)
                    {
                        RefreshSelection(true);
                    }
                }
            }
            using (new EditorGUI.DisabledScope(!weightsDirty && !hasPendingWeights))
            {
                if (GUILayout.Button(
                        new GUIContent("Revert", "Put back the weights as they were last saved, and drop numeric edits that were not applied. Undo brings reverted changes back."),
                        GUILayout.Height(26f), GUILayout.Width(72f)))
                {
                    bool hadDirty = weightsDirty;
                    if (hadDirty)
                    {
                        stage.ClearTouchupWeightPreview();
                        weightsDirty = false;
                    }
                    if (hasPendingWeights)
                    {
                        stage.RevertPendingTouchupPaintWeights();
                    }
                    RefreshSelection(true);
                    statusMessage = hasPendingWeights
                        ? "Reverted the unsaved weight changes."
                        : "Discarded the numeric edits.";
                    statusType = MessageType.Info;
                }
            }
            if (GUILayout.Button("Close Touchup Weights", GUILayout.Height(26f), GUILayout.Width(170f)))
            {
                if (TryResolveUnsavedChangesBeforeClose())
                {
                    StageUtility.GoBackToPreviousStage();
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        internal bool TryResolveUnsavedChangesBeforeClose()
        {
            if (stage == null)
            {
                return true;
            }
            bool unapplied = weightsDirty && stage.HasTouchupWeightPreview;
            bool pending = stage.HasPendingTouchupPaintWeights;
            if (!unapplied && !pending)
            {
                if (weightsDirty)
                {
                    stage.ClearTouchupWeightPreview();
                    weightsDirty = false;
                }
                return true;
            }

            string message;
            if (unapplied && pending)
            {
                message = "Numeric edits have not been applied, and " + stage.TouchupPendingVertexCount + " vertex(es) have weight changes that are not saved.";
            }
            else if (unapplied)
            {
                message = "Numeric edits to the selected vertices have not been applied or saved.";
            }
            else
            {
                message = stage.TouchupPendingVertexCount + " vertex(es) have weight changes that are not saved.";
            }
            int choice = EditorUtility.DisplayDialogComplex(
                "Unsaved Touchup Weights",
                message,
                unapplied ? "Apply and Save" : "Save",
                "Discard",
                "Cancel");
            if (choice == 2)
            {
                return false;
            }

            if (choice == 1)
            {
                stage.ClearTouchupWeightPreview();
                if (stage.HasPendingTouchupPaintWeights)
                {
                    stage.RevertPendingTouchupPaintWeights();
                }
                weightsDirty = false;
                return true;
            }

            if (unapplied && !ApplyEditedWeights())
            {
                return false;
            }
            if (!stage.HasPendingTouchupPaintWeights)
            {
                return true;
            }
            bool saved = stage.TrySavePendingTouchupPaintWeights(out statusMessage);
            statusType = saved ? MessageType.Info : MessageType.Error;
            return saved;
        }

        private void RefreshSlots()
        {
            if (stage == null)
            {
                return;
            }

            List<SlotData> available = stage.GetTouchupWeightSlots();
            slots = available;
            if (slots.Count == 0)
            {
                slotIndex = 0;
                bones = new List<VertexEditorStage.TouchupBoneInfo>();
                return;
            }

            SlotData active = stage.TouchupWeightSlot;
            slotIndex = Mathf.Clamp(slotIndex, 0, slots.Count - 1);
            for (int i = 0; i < slots.Count; i++)
            {
                if (ReferenceEquals(slots[i], active))
                {
                    slotIndex = i;
                    break;
                }
            }

            bones = stage.GetTouchupBoneInfos();
            selectedBoneHash = stage.TouchupWeightBoneHash;
        }

        private void RefreshSelection(bool force)
        {
            if (stage == null)
            {
                return;
            }

            List<VertexEditorStage.VertexSelection> selected = stage.GetTouchupSelectedVertices();
            int signature = 17;
            unchecked
            {
                signature = signature * 31 + stage.TouchupWeightsRevision;
            }
            for (int i = 0; i < selected.Count; i++)
            {
                unchecked
                {
                    signature = signature * 31 + selected[i].vertexIndexOnSlot;
                    signature = signature * 31 + (selected[i].slot != null ? selected[i].slot.slotName.GetHashCode() : 0);
                }
            }

            if (!force && signature == selectionSignature)
            {
                return;
            }

            if (!force && weightsDirty)
            {
                // The selection or the weights changed under numbers that were only being previewed.
                statusMessage = "The numeric edits were not applied and have been dropped, because the selection or the weights changed.";
                statusType = MessageType.Warning;
            }
            selectionSignature = signature;
            stage.ClearTouchupWeightPreview();
            editableWeights.Clear();
            VertexEditorStage.VertexSelection first = stage.GetFirstTouchupSelectedVertex();
            if (first != null)
            {
                List<VertexEditorStage.VertexWeightEntry> source = stage.GetSlotAssetVertexWeights(first, out string message);
                for (int i = 0; i < source.Count; i++)
                {
                    editableWeights.Add(source[i].Clone());
                }
                if (!string.IsNullOrEmpty(message))
                {
                    statusMessage = message;
                    statusType = MessageType.Info;
                }
            }
            weightsDirty = false;
            RebuildReferenceWeights();
        }

        /// <summary>The weights shown beside the bones: the reference vertex's, with the numbers being edited.</summary>
        private void RebuildReferenceWeights()
        {
            referenceWeights.Clear();
            for (int i = 0; i < editableWeights.Count; i++)
            {
                referenceWeights[editableWeights[i].boneHash] = editableWeights[i].weight;
            }
        }

        private void AddSelectedBone()
        {
            for (int i = 0; i < editableWeights.Count; i++)
            {
                if (editableWeights[i].boneHash == selectedBoneHash)
                {
                    editableWeights[i].weight = Mathf.Max(editableWeights[i].weight, 0.1f);
                    PreviewEditedWeights();
                    return;
                }
            }

            for (int i = 0; i < bones.Count; i++)
            {
                VertexEditorStage.BoneOption bone = bones[i].option;
                if (bone.boneHash != selectedBoneHash)
                {
                    continue;
                }
                editableWeights.Add(new VertexEditorStage.VertexWeightEntry
                {
                    boneIndex = bone.boneIndex,
                    boneHash = bone.boneHash,
                    boneName = bone.boneName,
                    weight = 0.1f
                });
                PreviewEditedWeights();
                return;
            }
        }

        // --- Copy Weights from the Body ----------------------------------------------------------------

        /// <summary>Opens Copy Weights from the Body in its own window, and says what the last copy did.</summary>
        private void DrawCopyFromBodyButton()
        {
            EditorGUILayout.Space(2f);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(stage.TouchupWeightSlot == null || weightsDirty))
            {
                if (GUILayout.Button(new GUIContent("Copy Weights from the Body...", "Give this slot (or the selected vertices) new weights from the character's other slots, by one of the weighting methods, in a window of its own. The result is kept as unsaved changes like painted weights: Undo, Revert and Save work as usual. Bone locks do not hold it back."), GUILayout.Height(22f), GUILayout.Width(220f)))
                {
                    UmaTouchupCopyWeightsWindow.Open(stage);
                }
            }
            UMA.Editors.Weighting.UMAWeightReport report = stage.LastTouchupCopyReport;
            if (report != null) EditorGUILayout.LabelField(new GUIContent(report.Summary(), report.Summary()), EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
        }

        private float GetWeightTotal()
        {
            float total = 0f;
            for (int i = 0; i < editableWeights.Count; i++)
            {
                total += Mathf.Clamp01(editableWeights[i].weight);
            }
            return total;
        }

        private void NormalizeWeights(float total)
        {
            if (total <= Mathf.Epsilon)
            {
                return;
            }
            for (int i = 0; i < editableWeights.Count; i++)
            {
                editableWeights[i].weight = Mathf.Clamp01(editableWeights[i].weight) / total;
            }
            PreviewEditedWeights();
        }
    }
}
