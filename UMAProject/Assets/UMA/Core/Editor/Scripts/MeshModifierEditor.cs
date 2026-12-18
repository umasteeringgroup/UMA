using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.UIElements;
using UMA;
using UMA.CharacterSystem;
using UMA.Editors;
using System;
using System.Xml.Serialization;
using UnityEditor.Embree;

#if UMA_BURSTCOMPILE
using Unity.Burst;
#endif

namespace UMA
{
    public class MeshModifierEditor : EditorWindow
    {
        public bool RebuildOnChanges = false;
        public List<MeshModifier.Modifier> Modifiers = new List<MeshModifier.Modifier>();
        public List<string> BlendShapes = new List<string>();
        public string[] strBlendShapes = new string[0];
        public List<string> blendShapeSlots = new List<string>();
        public List<bool> blendShapeSlotSelected = new List<bool>();

        bool wasAnimatorEnabled;
        bool wasKeepAnimator;
        bool wasRaceFixup;
        Quaternion wasGlobalRotation = Quaternion.identity;
        Quaternion wasRootRotation = Quaternion.identity;



        /// <summary>
        /// The window's title. It is the Vertex Editor's companion window: the workflows, the Save panel,
        /// the build options, and the Advanced and Blendshapes editors.
        /// </summary>
        internal const string WindowTitle = "Vertex Editor";

        public static MeshModifierEditor GetOrCreateWindow(DynamicCharacterAvatar DCA, VertexEditorStage vstage)
        {
            MeshModifierEditor wnd = GetWindow<MeshModifierEditor>(true, WindowTitle, true);
            wnd.Setup(DCA, vstage, null);
            wnd.titleContent = new GUIContent(WindowTitle);
            return wnd;
        }

        public static MeshModifierEditor GetOrCreateWindowFromModifier(MeshModifier modifier, DynamicCharacterAvatar DCA, VertexEditorStage vstage)
        {
            MeshModifierEditor wnd = GetWindow<MeshModifierEditor>(true, WindowTitle, true);
            wnd.Setup(DCA, vstage, modifier);
            wnd.titleContent = new GUIContent(WindowTitle);
            return wnd;
        }

        [SerializeField] private bool showSavePanel = true;
        [NonSerialized] private string savedModifierSignature = string.Empty;
        private Vector2 windowScroll;

        /// <summary>Opens the Save panel and brings the window to the front.</summary>
        internal void ShowSavePanel()
        {
            showSavePanel = true;
            windowScroll = Vector2.zero;
            Focus();
            Repaint();
        }

        /// <summary>True when there are modifiers or Advanced adjustments to save.</summary>
        internal bool HasModifierContent()
        {
            return (Modifiers != null && Modifiers.Count > 0) ||
                   (vertexEditorStage != null && vertexEditorStage.GetVertexAdjustments().Count > 0);
        }

        /// <summary>
        /// True when the modifiers or Advanced adjustments changed since the editor opened or last saved.
        /// Vertex colors are left out: Vertex Paint keeps track of its own.
        /// </summary>
        internal bool HasUnsavedModifierEdits()
        {
            return CurrentModifierSignature() != savedModifierSignature;
        }

        private string CurrentModifierSignature()
        {
            List<MeshModifier.Modifier> snapshot = BuildEditorModifierSnapshot(includeBulkModifiers: true, includeAdHocModifiers: true, onlyActiveBulkModifier: false);
            foreach (MeshModifier.Modifier modifier in snapshot)
            {
                if (modifier != null && modifier.adjustments != null && modifier.adjustments.vertexAdjustments != null)
                {
                    modifier.adjustments.vertexAdjustments.RemoveAll(adjustment => adjustment is VertexColorAdjustment);
                }
            }
            snapshot.RemoveAll(modifier => modifier == null || modifier.adjustments == null ||
                                           modifier.adjustments.vertexAdjustments == null ||
                                           modifier.adjustments.vertexAdjustments.Count == 0);
            return BuildModifierSignature(snapshot);
        }

        public DynamicCharacterAvatar thisDCA;
        [System.NonSerialized]
        public Dictionary<string, MeshModifier> SlotNameToModifiers = new Dictionary<string, MeshModifier>();
        public bool ShowVisibleSlots = false;
        public bool ShowOptions = false;
        public VertexEditorStage vertexEditorStage;
        public int currentModifierIndex = 0;
        public Type[] ModifierTypes = new Type[0];
        public string[] ModifierTypeNames = new string[0];
        public int selectedType = 0;
        //public VertexAdjustment templateAdjustment = null;
        public VertexAdjustmentCollection templateVertexAdjustmentCollection = null;
        public GUIStyle centeredLabel = new GUIStyle();
        public Color backColor = Color.cyan;
        public bool editingCurrent = false;
        public GUIStyle selectedButton;
        public GUIStyle unselectedButton;
        public enum EditorMode { MeshModifiers, VertexAdjustments, Blendshapes }
        public EditorMode editorMode = EditorMode.MeshModifiers;

        internal enum AuthoringWorkflow
        {
            Sculpt,
            VertexPaint,
            AdvancedVertexAdjustments,
            BlendshapeExtraction
        }

        [SerializeField] private AuthoringWorkflow authoringWorkflow = AuthoringWorkflow.Sculpt;
        [SerializeField] private EditorMode advancedEditorMode = EditorMode.VertexAdjustments;
        [SerializeField] private bool showBuildOptions = true;

        private bool suppressUndoRebuild = false;

        // Undo and the character build. An undo step needs the character rebuilt only when it changed
        // what the character is built from: the modifiers, or which kind of build was asked for.
        // Sculpt, mask and paint strokes undo on the stage's own mesh, and a rebuild would replace
        // that mesh and drop every stroke made so far.
        private enum CharacterBuildKind { Normal, TPose, Reset }
        // Serialized, so Undo restores the kind of build the editor state asks for.
        [SerializeField] private CharacterBuildKind characterBuildKind = CharacterBuildKind.Normal;
        // Not serialized, so Undo leaves them alone: what the character was last built as.
        [NonSerialized] private CharacterBuildKind builtCharacterKind = CharacterBuildKind.Normal;
        [NonSerialized] private string builtModifierSignature;

        /// <summary>The character is about to be built from <paramref name="modifiers"/>.</summary>
        private void NoteCharacterBuilt(CharacterBuildKind kind, List<MeshModifier.Modifier> modifiers)
        {
            builtCharacterKind = kind;
            builtModifierSignature = BuildModifierSignature(modifiers);
        }

        /// <summary>
        /// Everything in a modifier list that changes the built mesh, as text. The Active flag of an
        /// adjustment is selection state in this editor and is left out.
        /// </summary>
        private static string BuildModifierSignature(List<MeshModifier.Modifier> modifiers)
        {
            var text = new System.Text.StringBuilder();
            if (modifiers == null)
            {
                return string.Empty;
            }
            foreach (MeshModifier.Modifier modifier in modifiers)
            {
                if (modifier == null)
                {
                    continue;
                }
                text.Append('[').Append(modifier.SlotName).Append('|').Append(modifier.DNAName).Append('|')
                    .Append(modifier.Scale.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
                    .Append(modifier.adjustments != null ? modifier.adjustments.GetType().FullName : "none");
                if (modifier.adjustments != null && modifier.adjustments.vertexAdjustments != null)
                {
                    foreach (VertexAdjustment adjustment in modifier.adjustments.vertexAdjustments)
                    {
                        if (adjustment == null)
                        {
                            continue;
                        }
                        text.Append('\n').Append(adjustment.GetType().FullName).Append(':')
                            .Append(JsonUtility.ToJson(adjustment).Replace("\"active\":true", "\"active\":false"));
                    }
                }
                text.Append(']');
            }
            return text.ToString();
        }

        /// <summary>True when the character already shows what the editor state asks for.</summary>
        private bool CharacterMatchesEditorState()
        {
            if (builtModifierSignature == null || builtCharacterKind != characterBuildKind)
            {
                return false;
            }
            List<MeshModifier.Modifier> wanted = characterBuildKind == CharacterBuildKind.Reset
                ? new List<MeshModifier.Modifier>()
                : DoModifierSplit(true);
            return builtModifierSignature == BuildModifierSignature(wanted);
        }
        private bool activeAdjustmentInteractiveUndoArmed = false;
        private bool bulkModifierInteractiveUndoArmed = false;

        private UnityEngine.Object[] GetUndoTargets(bool includeCharacterState = false)
        {
            List<UnityEngine.Object> targets = new List<UnityEngine.Object>();
            targets.Add(this);

            if (vertexEditorStage != null)
            {
                targets.Add(vertexEditorStage);
                if (vertexEditorStage.BakedMesh != null)
                {
                    targets.Add(vertexEditorStage.BakedMesh);
                }
            }

            if (includeCharacterState && thisDCA != null)
            {
                targets.Add(thisDCA);
                if (thisDCA.umaData != null)
                {
                    targets.Add(thisDCA.umaData);
                }
            }

            return targets.ToArray();
        }

        private void RegisterUndoSnapshot(string actionName, bool includeCharacterState = false)
        {
            Undo.RegisterCompleteObjectUndo(GetUndoTargets(includeCharacterState), actionName);
        }

        private void MarkEditorStateDirty(bool includeCharacterState = false)
        {
            EditorUtility.SetDirty(this);
            if (vertexEditorStage != null)
            {
                EditorUtility.SetDirty(vertexEditorStage);
                if (vertexEditorStage.BakedMesh != null)
                {
                    EditorUtility.SetDirty(vertexEditorStage.BakedMesh);
                }
            }
            if (includeCharacterState && thisDCA != null)
            {
                EditorUtility.SetDirty(thisDCA);
                if (thisDCA.umaData != null)
                {
                    EditorUtility.SetDirty(thisDCA.umaData);
                }
            }
        }

        private void HandleInteractiveUndoCapture(ref bool isArmed, string actionName)
        {
            if (Event.current == null)
            {
                return;
            }

            EventType type = Event.current.type;
            EventType rawType = Event.current.rawType;

            if (rawType == EventType.MouseUp || type == EventType.MouseUp || type == EventType.Ignore)
            {
                isArmed = false;
                return;
            }

            if (!isArmed && (type == EventType.MouseDown || type == EventType.KeyDown || type == EventType.ScrollWheel))
            {
                RegisterUndoSnapshot(actionName);
                isArmed = true;
            }

            if (type == EventType.Repaint && GUIUtility.hotControl == 0)
            {
                isArmed = false;
            }
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
        }

        private void OnUndoRedoPerformed()
        {
            if (suppressUndoRebuild)
            {
                return;
            }

            Repaint();
            SceneView.RepaintAll();

            if (thisDCA == null || vertexEditorStage == null)
            {
                return;
            }

            // A stroke on the stage's mesh (sculpt, mask, paint) changes nothing the character is built
            // from: Undo has already put the mesh back, and a rebuild would throw the other strokes away.
            if (CharacterMatchesEditorState())
            {
                return;
            }

            suppressUndoRebuild = true;
            try
            {
                switch (characterBuildKind)
                {
                    case CharacterBuildKind.TPose:
                        DoCharacterRebuild(true);
                        break;
                    case CharacterBuildKind.Reset:
                        DoCharacterReset();
                        break;
                    default:
                        DoCharacterRebuild();
                        break;
                }
            }
            finally
            {
                suppressUndoRebuild = false;
            }
        }

        public void Setup(DynamicCharacterAvatar DCA, VertexEditorStage vstage, MeshModifier modifier)
        {
            thisDCA = DCA;
            authoringWorkflow = AuthoringWorkflow.Sculpt;
            editorMode = EditorMode.MeshModifiers;
            wasKeepAnimator = DCA.KeepAnimatorController;
            wasAnimatorEnabled = DCA.gameObject.GetComponent<Animator>().enabled;
            wasRaceFixup = DCA.activeRace.data.FixupRotations;

            Transform rootTransform = DCA.umaData.skeleton.GetRootTransform();
            Transform globalTransform = DCA.umaData.skeleton.GetGlobalTransform();

            wasGlobalRotation = globalTransform.localRotation;
            wasRootRotation = rootTransform.localRotation;

            SlotNameToModifiers.Clear();
            vertexEditorStage = vstage;
            vertexEditorStage.ActivateSculptAuthoringMode();
            vertexEditorStage.editorMode = editorMode;
            ModifierTypes = AppDomain.CurrentDomain.GetAllDerivedTypes(typeof(VertexAdjustmentCollection));
            ModifierTypeNames = new string[ModifierTypes.Length];
            for (int i = 0; i < ModifierTypes.Length; i++)
            {
                ModifierTypeNames[i] = ObjectNames.NicifyVariableName(ModifierTypes[i].Name); 
                ModifierTypeNames[i] = ModifierTypeNames[i].Replace(" Collection", "");
                if (ModifierTypes[i] == typeof(VertexDeltaAdjustmentCollection) ||
                    ModifierTypes[i] == typeof(VertexColorAdjustmentCollection))
                {
                    ModifierTypeNames[i] += " (Precision)";
                }
            }

            if (modifier == null)
            {
                Debug.Log("[MeshModifierEditor.Setup] modifier is null, creating empty list");
                // create a new modifier?
                Modifiers = new List<MeshModifier.Modifier>();
            }
            else
            {
                currentModifierIndex = 0;

                // Debug: Log the state of the incoming modifier
                int editorCount = modifier.EditorModifiers != null ? modifier.EditorModifiers.Count : -1;
                int runtimeCount = modifier.RuntimeModifiers != null ? modifier.RuntimeModifiers.Count : -1;
                int editorAdjustments = 0;
                if (modifier.EditorModifiers != null)
                {
                    foreach (var m in modifier.EditorModifiers)
                    {
                        if (m != null && m.adjustments != null && m.adjustments.vertexAdjustments != null)
                        {
                            editorAdjustments += m.adjustments.vertexAdjustments.Count;
                        }
                    }
                }
                Debug.Log($"[MeshModifierEditor.Setup] Incoming modifier: EditorModifiers={editorCount}, RuntimeModifiers={runtimeCount}, Total EditorAdjustments={editorAdjustments}");

                if (modifier.EditorModifiers != null && modifier.EditorModifiers.Count > 0)
                {
                    Modifiers = CloneModifierListForEditing(modifier.EditorModifiers);
                    Debug.Log($"[MeshModifierEditor.Setup] Using EditorModifiers, copied {Modifiers.Count} modifiers");
                }
                else if (modifier.RuntimeModifiers != null)
                {
                    Modifiers = CloneModifierListForEditing(modifier.RuntimeModifiers);
                    Debug.Log($"[MeshModifierEditor.Setup] Using RuntimeModifiers, copied {Modifiers.Count} modifiers");
                }
                else
                {
                    Debug.Log("[MeshModifierEditor.Setup] Both EditorModifiers and RuntimeModifiers are null/empty");
                    Modifiers = new List<MeshModifier.Modifier>();
                }

                NormalizeLoadedModifiersToSourceSlots();
                HydrateAdHocAdjustmentsFromEditorModifiers();
                NormalizeLoadedModifiersToSourceSlots();

                // Debug: Log state after hydration
                Debug.Log($"[MeshModifierEditor.Setup] After hydration: Modifiers.Count={Modifiers.Count}");
            }
            // vertexEditorStage = VertexEditorStage.ShowStage(DCA);
            // A copy: changing EditorStyles.boldLabel itself centred every bold label in the Editor.
            centeredLabel = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
            selectedButton = new GUIStyle(EditorStyles.miniButton);
            unselectedButton = new GUIStyle(EditorStyles.miniButton);
            selectedButton.normal.textColor = Color.white;
            selectedButton.normal.background = new Texture2D(1, 1);
            selectedButton.normal.background.SetPixel(0, 0, Color.blue);
            selectedButton.normal.background.Apply();
            unselectedButton.normal.textColor = Color.black;
            unselectedButton.normal.background = new Texture2D(1, 1);
            unselectedButton.normal.background.SetPixel(0, 0, Color.white);
            unselectedButton.normal.background.Apply();

            // The character as it stands is what this editor state asks for: Undo rebuilds it only
            // when a step changes that.
            characterBuildKind = CharacterBuildKind.Normal;
            NoteCharacterBuilt(CharacterBuildKind.Normal, DoModifierSplit(true));
            // What was loaded is saved already; leaving asks only about changes from here on.
            savedModifierSignature = CurrentModifierSignature();
        }

        private string GetModifierSlotKey(SlotData slot)
        {
            if (slot == null)
            {
                return string.Empty;
            }

            if (slot.asset != null && !string.IsNullOrEmpty(slot.asset.sourceSlot))
            {
                return slot.asset.sourceSlot;
            }

            return slot.slotName;
        }

        private string NormalizeModifierSlotKey(string slotKey)
        {
            if (string.IsNullOrEmpty(slotKey))
            {
                return string.Empty;
            }

            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return slotKey;
            }

            for (int i = 0; i < thisDCA.umaData.umaRecipe.slotDataList.Length; i++)
            {
                SlotData slot = thisDCA.umaData.umaRecipe.slotDataList[i];
                if (slot == null || slot.asset == null)
                {
                    continue;
                }

                string sourceSlot = slot.asset.sourceSlot;
                if (string.Equals(sourceSlot, slotKey, StringComparison.OrdinalIgnoreCase))
                {
                    return sourceSlot;
                }

                if (string.Equals(slot.slotName, slotKey, StringComparison.OrdinalIgnoreCase))
                {
                    return sourceSlot;
                }

                // Modifiers saved before October 2026 name the slot by its asset name ("..._slot").
                if (MeshModifier.IsLegacySlotKey(slotKey, slot.asset))
                {
                    return sourceSlot;
                }
            }

            return slotKey;
        }

        private SlotData FindSlotByModifierSlotKey(string slotKey)
        {
            if (string.IsNullOrEmpty(slotKey) || thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return null;
            }

            string normalizedKey = NormalizeModifierSlotKey(slotKey);
            for (int i = 0; i < thisDCA.umaData.umaRecipe.slotDataList.Length; i++)
            {
                SlotData slot = thisDCA.umaData.umaRecipe.slotDataList[i];
                if (slot == null)
                {
                    continue;
                }

                string slotSource = GetModifierSlotKey(slot);
                if (string.Equals(slotSource, normalizedKey, StringComparison.OrdinalIgnoreCase))
                {
                    return slot;
                }
            }

            return null;
        }

        private void NormalizeLoadedModifiersToSourceSlots()
        {
            if (Modifiers == null)
            {
                return;
            }

            for (int i = 0; i < Modifiers.Count; i++)
            {
                MeshModifier.Modifier modifier = Modifiers[i];
                if (modifier == null)
                {
                    continue;
                }

                modifier.SlotName = NormalizeModifierSlotKey(modifier.SlotName);
                if (modifier.adjustments == null || modifier.adjustments.vertexAdjustments == null)
                {
                    continue;
                }

                for (int j = 0; j < modifier.adjustments.vertexAdjustments.Count; j++)
                {
                    VertexAdjustment adjustment = modifier.adjustments.vertexAdjustments[j];
                    if (adjustment == null)
                    {
                        continue;
                    }

                    NormalizeAdjustmentSlotName(adjustment, modifier.SlotName);
                }
            }
        }

        private List<MeshModifier.Modifier> CloneModifierListForEditing(List<MeshModifier.Modifier> sourceModifiers)
        {
            List<MeshModifier.Modifier> clones = new List<MeshModifier.Modifier>();
            if (sourceModifiers == null)
            {
                return clones;
            }

            for (int i = 0; i < sourceModifiers.Count; i++)
            {
                MeshModifier.Modifier clone = CloneModifierForEditing(sourceModifiers[i]);
                if (clone != null)
                {
                    clones.Add(clone);
                }
            }

            return clones;
        }

        private MeshModifier.Modifier CloneModifierForEditing(MeshModifier.Modifier source)
        {
            if (source == null)
            {
                return null;
            }

            string normalizedSlot = NormalizeModifierSlotKey(source.SlotName);
            MeshModifier.Modifier clone = new MeshModifier.Modifier();
            clone.ModifierName = source.ModifierName;
            clone.isTemporary = source.isTemporary;
            clone.manuallyModified = source.manuallyModified;
            clone.keepAsIs = source.keepAsIs;
            clone.SlotName = normalizedSlot;
            clone.DNAName = source.DNAName;
            clone.Scale = source.Scale;
            clone.adjustments = CloneAdjustmentCollectionForEditing(source.adjustments, normalizedSlot);
            clone.TemplateAdjustment = CloneTemplateAdjustmentForEditing(source.TemplateAdjustment, clone.adjustments);
            return clone;
        }

        private VertexAdjustmentCollection CloneAdjustmentCollectionForEditing(VertexAdjustmentCollection source, string parentSlotName)
        {
            if (source == null)
            {
                return null;
            }

            VertexAdjustmentCollection clone = (VertexAdjustmentCollection)Activator.CreateInstance(source.GetType());
            if (clone.vertexAdjustments == null)
            {
                clone.vertexAdjustments = new List<VertexAdjustment>();
            }
            else
            {
                clone.vertexAdjustments.Clear();
            }

            if (source.vertexAdjustments == null)
            {
                return clone;
            }

            for (int i = 0; i < source.vertexAdjustments.Count; i++)
            {
                VertexAdjustment copiedAdjustment = CloneVertexAdjustmentForEditing(source.vertexAdjustments[i], parentSlotName);
                if (copiedAdjustment != null)
                {
                    clone.vertexAdjustments.Add(copiedAdjustment);
                }
            }

            return clone;
        }

        private VertexAdjustment CloneVertexAdjustmentForEditing(VertexAdjustment source, string parentSlotName)
        {
            if (source == null)
            {
                return null;
            }

            VertexAdjustment clone = source.ShallowCopy();
            if (clone == null)
            {
                return null;
            }

            NormalizeAdjustmentSlotName(clone, parentSlotName);
            return clone;
        }

        private VertexAdjustment CloneTemplateAdjustmentForEditing(VertexAdjustment source, VertexAdjustmentCollection adjustmentCollection)
        {
            VertexAdjustment clone = source != null ? source.ShallowCopy() : null;
            if (clone != null)
            {
                return clone;
            }

            Type adjustmentType = adjustmentCollection != null ? adjustmentCollection.AdjustmentType : null;
            return adjustmentType != null ? (VertexAdjustment)Activator.CreateInstance(adjustmentType) : null;
        }

        private void NormalizeAdjustmentSlotName(VertexAdjustment adjustment, string parentSlotName)
        {
            if (adjustment == null)
            {
                return;
            }

            string slotKey = string.IsNullOrEmpty(adjustment.slotName) ? parentSlotName : adjustment.slotName;
            adjustment.slotName = NormalizeModifierSlotKey(slotKey);
        }
        
        private bool IncludeAdHocAdjustments = true;
        private bool IncludeActiveOnlyBulk = true;
        private bool IncludeBulkModifiers = true;

        public void OnGUI()
        {
            if (thisDCA == null)
            {
                EditorGUILayout.LabelField("No DCA selected");
                return;
            }

            SyncWorkflowFromSceneTool();
            windowScroll = EditorGUILayout.BeginScrollView(windowScroll);
            DrawWorkflowNavigation();
            if (vertexEditorStage != null && vertexEditorStage.ActiveWorkflow != null)
            {
                // A plugin workflow is active: the window's body is the plugin's.
                vertexEditorStage.DrawActiveWorkflowWindow();
                EditorGUILayout.EndScrollView();
                return;
            }
            DrawSavePanel();
            DrawAssetControls();

            switch (authoringWorkflow)
            {
                case AuthoringWorkflow.Sculpt:
                    EditorGUILayout.HelpBox(
                        "Sculpt changes vertex positions and normals with brushes in the Scene view. Choose the slots, brush, falloff and symmetry in the Scene view's panel; save in the Save panel above.",
                        MessageType.Info);
                    break;
                case AuthoringWorkflow.VertexPaint:
                    EditorGUILayout.HelpBox(
                        "Vertex Paint changes vertex colors with a brush in the Scene view. Save them in the Save panel above: in a Mesh Modifier (as Set Color adjustments) or into the slot.",
                        MessageType.Info);
                    break;
                case AuthoringWorkflow.AdvancedVertexAdjustments:
                    DrawAdvancedVertexAdjustments();
                    break;
                case AuthoringWorkflow.BlendshapeExtraction:
                    DrawBlendshapeExtractor();
                    break;
            }
            EditorGUILayout.EndScrollView();

            vertexEditorStage.editorMode = editorMode;
        }

        /// <summary>Every way of saving the Vertex Editor's work, in one place.</summary>
        private void DrawSavePanel()
        {
            if (vertexEditorStage == null)
            {
                return;
            }
            GUIHelper.BeginVerticalPadded(8, new Color(0.75f, 0.875f, 1f));
            showSavePanel = EditorGUILayout.Foldout(showSavePanel, "Save", true, EditorStyles.foldoutHeader);
            if (showSavePanel)
            {
                vertexEditorStage.DrawSavePanel();
            }
            GUIHelper.EndVerticalPadded(8);
        }

        private void SyncWorkflowFromSceneTool()
        {
            if (vertexEditorStage == null)
            {
                return;
            }

            if (vertexEditorStage.IsSculptAuthoringMode)
            {
                authoringWorkflow = AuthoringWorkflow.Sculpt;
                editorMode = EditorMode.MeshModifiers;
            }
            else if (vertexEditorStage.IsVertexPaintAuthoringMode)
            {
                authoringWorkflow = AuthoringWorkflow.VertexPaint;
                editorMode = EditorMode.MeshModifiers;
            }
            else if (authoringWorkflow == AuthoringWorkflow.Sculpt || authoringWorkflow == AuthoringWorkflow.VertexPaint)
            {
                authoringWorkflow = AuthoringWorkflow.AdvancedVertexAdjustments;
                editorMode = advancedEditorMode;
            }
        }

        private void DrawWorkflowNavigation()
        {
            if (vertexEditorStage != null && vertexEditorStage.WorkflowBarsHidden)
            {
                // The active plugin workflow is a tool of its own, left by closing the Vertex Editor.
                return;
            }
            GUILayout.Label("Authoring Workflow", centeredLabel);
            // While a plugin workflow is active none of the built-in buttons is lit.
            bool pluginWorkflowActive = vertexEditorStage != null && vertexEditorStage.ActiveWorkflow != null;
            int shownWorkflow = pluginWorkflowActive ? -1 : (int)authoringWorkflow;
            int selectedWorkflow = GUILayout.Toolbar(
                shownWorkflow,
                new[] { "Sculpt", "Vertex Paint", "Advanced", "Blendshapes" });
            if (selectedWorkflow != shownWorkflow)
            {
                SwitchAuthoringWorkflow((AuthoringWorkflow)selectedWorkflow);
            }
            if (vertexEditorStage != null)
            {
                vertexEditorStage.DrawWorkflowExtensionBar();
            }
        }

        private void SwitchAuthoringWorkflow(AuthoringWorkflow workflow)
        {
            RegisterUndoSnapshot("Switch Mesh Modifier Workflow");
            ApplyAuthoringWorkflow(workflow);
            MarkEditorStateDirty();
        }

        /// <summary>
        /// Puts the window and the stage in a workflow without recording an Undo step: used when the
        /// Vertex Editor opens on the workflow the user last chose, and when another tool asks for one.
        /// </summary>
        internal void SetAuthoringWorkflowWithoutUndo(AuthoringWorkflow workflow)
        {
            if (vertexEditorStage == null || workflow == authoringWorkflow)
            {
                return;
            }
            ApplyAuthoringWorkflow(workflow);
        }

        internal AuthoringWorkflow CurrentAuthoringWorkflow => authoringWorkflow;

        /// <summary>
        /// The Advanced workflow's tab: Per-Vertex Precision (VertexAdjustments) or Vertex Sets / Bulk
        /// (MeshModifiers). Setting it records no Undo step; other values are ignored.
        /// </summary>
        internal EditorMode AdvancedEditorMode
        {
            get => advancedEditorMode;
            set
            {
                if (value != EditorMode.VertexAdjustments && value != EditorMode.MeshModifiers)
                {
                    return;
                }
                advancedEditorMode = value;
                if (authoringWorkflow == AuthoringWorkflow.AdvancedVertexAdjustments)
                {
                    editorMode = value;
                    if (vertexEditorStage != null)
                    {
                        vertexEditorStage.editorMode = value;
                    }
                }
            }
        }

        private void ApplyAuthoringWorkflow(AuthoringWorkflow workflow)
        {
            authoringWorkflow = workflow;
            bulkModifierInteractiveUndoArmed = false;
            activeAdjustmentInteractiveUndoArmed = false;

            if (workflow == AuthoringWorkflow.Sculpt)
            {
                editorMode = EditorMode.MeshModifiers;
                ClearActiveAdjustmentForWorkflowChange();
                vertexEditorStage.ActivateSculptAuthoringMode();
            }
            else if (workflow == AuthoringWorkflow.VertexPaint)
            {
                editorMode = EditorMode.MeshModifiers;
                ClearActiveAdjustmentForWorkflowChange();
                vertexEditorStage.ActivateVertexPaintAuthoringMode();
            }
            else if (workflow == AuthoringWorkflow.AdvancedVertexAdjustments)
            {
                editorMode = advancedEditorMode;
                vertexEditorStage.ActivateSelectionAuthoringMode();
            }
            else
            {
                editorMode = EditorMode.Blendshapes;
                ClearActiveAdjustmentForWorkflowChange();
                vertexEditorStage.ActivateSelectionAuthoringMode();
            }

            vertexEditorStage.editorMode = editorMode;
        }

        internal bool IsAdvancedVertexAdjustmentWorkflow =>
            authoringWorkflow == AuthoringWorkflow.AdvancedVertexAdjustments;

        internal bool IsBlendshapeExtractionWorkflow =>
            authoringWorkflow == AuthoringWorkflow.BlendshapeExtraction;

        internal void SelectSculptWorkflowFromStage()
        {
            SwitchAuthoringWorkflow(AuthoringWorkflow.Sculpt);
        }

        internal void SelectVertexPaintWorkflowFromStage()
        {
            SwitchAuthoringWorkflow(AuthoringWorkflow.VertexPaint);
        }

        internal void SelectAdvancedWorkflowFromStage()
        {
            SwitchAuthoringWorkflow(AuthoringWorkflow.AdvancedVertexAdjustments);
        }

        internal void SelectBlendshapeWorkflowFromStage()
        {
            SwitchAuthoringWorkflow(AuthoringWorkflow.BlendshapeExtraction);
        }

        private void ClearActiveAdjustmentForWorkflowChange()
        {
            deActivateCurrentSelection();
            vertexEditorStage.SetActive(null);
            activeAdjustment = null;
        }

        private void DrawAssetControls()
        {
            GUIHelper.BeginVerticalPadded(8, new Color(0.82f, 0.86f, 0.9f));
            showBuildOptions = EditorGUILayout.Foldout(showBuildOptions, "Build and Preview Options", true, EditorStyles.foldoutHeader);
            if (showBuildOptions)
            {
                bool newIncludeAdHocAdjustments = GUILayout.Toggle(IncludeAdHocAdjustments, "Include Advanced Per-Vertex Adjustments");
                if (newIncludeAdHocAdjustments != IncludeAdHocAdjustments)
                {
                    RegisterUndoSnapshot("Toggle Include Per-Vertex Adjustments");
                    IncludeAdHocAdjustments = newIncludeAdHocAdjustments;
                    MarkEditorStateDirty();
                }

                bool newIncludeBulkModifiers = GUILayout.Toggle(IncludeBulkModifiers, "Include Advanced Vertex-Set Modifiers");
                if (newIncludeBulkModifiers != IncludeBulkModifiers)
                {
                    RegisterUndoSnapshot("Toggle Include Vertex-Set Modifiers");
                    IncludeBulkModifiers = newIncludeBulkModifiers;
                    if (!IncludeBulkModifiers)
                    {
                        IncludeActiveOnlyBulk = false;
                    }
                    MarkEditorStateDirty();
                }

                using (new EditorGUI.DisabledScope(!IncludeBulkModifiers))
                {
                    bool newIncludeActiveOnlyBulk = GUILayout.Toggle(IncludeActiveOnlyBulk, "Only Active Vertex-Set Modifier");
                    if (newIncludeActiveOnlyBulk != IncludeActiveOnlyBulk)
                    {
                        RegisterUndoSnapshot("Toggle Include Active Vertex-Set Modifier");
                        IncludeActiveOnlyBulk = newIncludeActiveOnlyBulk;
                        MarkEditorStateDirty();
                    }
                }

                bool newRebuildOnChanges = GUILayout.Toggle(RebuildOnChanges, "Rebuild on changes");
                if (newRebuildOnChanges != RebuildOnChanges)
                {
                    RegisterUndoSnapshot("Toggle Rebuild On Changes");
                    RebuildOnChanges = newRebuildOnChanges;
                    MarkEditorStateDirty();
                }

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Rebuild Now"))
                {
                    RegisterUndoSnapshot("Rebuild Character", true);
                    DoCharacterRebuild();
                    MarkEditorStateDirty(true);
                }
                if (GUILayout.Button("Rebuild to T-Pose"))
                {
                    RegisterUndoSnapshot("Rebuild Character To T-Pose", true);
                    DoCharacterRebuild(true);
                    MarkEditorStateDirty(true);
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Reset Build"))
                {
                    RegisterUndoSnapshot("Reset Character Build", true);
                    DoCharacterReset();
                    MarkEditorStateDirty(true);
                }
                if (GUILayout.Button(new GUIContent(
                        "Recalculate Normals",
                        "Work out the editable slots' normals again from their current shape. Vertices at one position (UV seams, slot connections) get one normal. " +
                        "The change is an edit like a sculpt: Save as Mesh Modifier, Save to Base Slot and Save as New Slot keep it.")))
                {
                    RegisterUndoSnapshot("Recalculate Normals");
                    // The same edit as Normals > Recalculate in Sculpt, so it can be saved. The stage's
                    // RecalculateNormals only changes the preview mesh and leaves nothing to save.
                    vertexEditorStage.RecalculateEditableSlotNormals();
                    MarkEditorStateDirty();
                }
                GUILayout.EndHorizontal();
            }

            GUIHelper.EndVerticalPadded(8);
        }

        private void DrawAdvancedVertexAdjustments()
        {
            EditorGUILayout.Space(4f);
            GUILayout.Label("Advanced Vertex Adjustments", centeredLabel);
            EditorGUILayout.HelpBox(
                "Use these precision tools for exact values, isolated repairs, normals, UVs, resets, blendshape data, or one identical adjustment across an explicit vertex set. Sculpt and Vertex Paint are the preferred brush workflows for position and color authoring.",
                MessageType.Info);

            int selectedAdvancedMode = advancedEditorMode == EditorMode.VertexAdjustments ? 0 : 1;
            int newAdvancedMode = GUILayout.Toolbar(
                selectedAdvancedMode,
                new[] { "Per-Vertex Precision", "Vertex Sets / Bulk" });
            EditorMode requestedMode = newAdvancedMode == 0 ? EditorMode.VertexAdjustments : EditorMode.MeshModifiers;
            if (requestedMode != advancedEditorMode)
            {
                RegisterUndoSnapshot("Switch Advanced Adjustment Mode");
                advancedEditorMode = requestedMode;
                editorMode = requestedMode;
                bulkModifierInteractiveUndoArmed = false;
                activeAdjustmentInteractiveUndoArmed = false;
                if (requestedMode == EditorMode.MeshModifiers)
                {
                    ClearActiveAdjustmentForWorkflowChange();
                }
                MarkEditorStateDirty();
            }

            editorMode = advancedEditorMode;
            vertexEditorStage.editorMode = editorMode;
            if (advancedEditorMode == EditorMode.VertexAdjustments)
            {
                DrawAdHocAdjustments();
            }
            else
            {
                DrawMeshModifiers();
            }
        }

        private static string MeshModifierSaveFolderKey => $"UMA_MeshModifierSaveFolder_{Application.dataPath.GetHashCode()}";

        public bool SaveToAsset(string defaultName = "MeshModifier", string dialogTitle = "Save MeshModifier")
        {
            // Get the last used folder for this project, default to "Assets"
            string lastFolder = EditorPrefs.GetString(MeshModifierSaveFolderKey, "Assets");
            if (vertexEditorStage != null && !string.IsNullOrEmpty(vertexEditorStage.ModifierFolder) && AssetDatabase.IsValidFolder(vertexEditorStage.ModifierFolder))
            {
                lastFolder = vertexEditorStage.ModifierFolder;
            }

            // Ensure the folder still exists, otherwise fall back to Assets
            if (!AssetDatabase.IsValidFolder(lastFolder))
            {
                lastFolder = "Assets";
            }

            string suggestedName = string.IsNullOrWhiteSpace(defaultName) ? "MeshModifier" : defaultName;
            string path = EditorUtility.SaveFilePanelInProject(dialogTitle, suggestedName, "asset", "Save current MeshModifier to project", lastFolder);
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            // Remember the folder for next time
            string folder = System.IO.Path.GetDirectoryName(path);
            EditorPrefs.SetString(MeshModifierSaveFolderKey, folder);

            vertexEditorStage?.PrepareVertexPaintAdjustmentsForSave();
            // Build the data before touching the asset: overwriting an existing modifier resets it in place.
            List<MeshModifier.Modifier> editorSnapshot = BuildEditorModifierSnapshot(includeBulkModifiers: true, includeAdHocModifiers: true, onlyActiveBulkModifier: false);
            vertexEditorStage?.AppendPendingSculptModifier(editorSnapshot);

            List<MeshModifierRecipeSavePlanner.Plan> plans;
            if (vertexEditorStage != null && vertexEditorStage.Currentmodifier != null)
            {
                // Opened on an existing Mesh Modifier: it stays one asset, as it was, and no recipe changes.
                // Recipes that use it keep it. Splitting it by the recipes of the slots it changes broke
                // modifiers that one recipe carries for other recipes' slots (a hair's scalp shading on the
                // body): the body's part left the hair recipe.
                var whole = new MeshModifierRecipeSavePlanner.Plan { path = path };
                whole.modifiers.AddRange(editorSnapshot);
                plans = new List<MeshModifierRecipeSavePlanner.Plan> { whole };
            }
            else if (vertexEditorStage != null && vertexEditorStage.ModifierRecipe != null)
            {
                // The stage names the recipe that carries the changes (clothes pushing in what is worn under them).
                plans = MeshModifierRecipeSavePlanner.PlanForRecipe(editorSnapshot, vertexEditorStage.ModifierRecipe, path);
            }
            else
            {
                // A new modifier: one per worn wardrobe recipe whose slots were edited, so each recipe can
                // carry the changes to its own slots, plus one for slots no worn wardrobe recipe has (the body).
                Func<string, UMAWardrobeRecipe> ownerOf = MeshModifierRecipeSavePlanner.SlotOwnerLookup(
                    thisDCA != null && thisDCA.WardrobeRecipes != null ? thisDCA.WardrobeRecipes.Values : null);
                plans = MeshModifierRecipeSavePlanner.PlanSaves(editorSnapshot, ownerOf, path);
            }
            bool addToRecipes = false;
            if (plans.Exists(p => p.recipe != null))
            {
                int choice = EditorUtility.DisplayDialogComplex(dialogTitle, DescribeRecipeSavePlans(plans),
                    "Save and Add to Recipes", "Cancel", "Save Only");
                if (choice == 1)
                {
                    return false;
                }
                addToRecipes = choice == 0;
            }

            var saved = new List<MeshModifier>();
            foreach (MeshModifierRecipeSavePlanner.Plan plan in plans)
            {
                MeshModifier meshModifier = WriteModifierAsset(plan.path, plan.modifiers);
                saved.Add(meshModifier);
                if (addToRecipes && plan.recipe != null)
                {
                    AddSavedModifierToRecipe(plan.recipe, meshModifier);
                }
            }
            // Characters already wearing these modifiers rebuild with the new data.
            UMAResourceReuse.InvalidateMeshInputs();
            savedModifierSignature = CurrentModifierSignature();
            // The sculpt and the vertex colors are in the assets too.
            vertexEditorStage?.NoteMeshModifiersSaved(saved, addToRecipes);
            Selection.objects = saved.ToArray();
            return true;
        }

        /// <summary>
        /// Writes one Mesh Modifier asset and saves only it. Overwriting keeps the existing asset (and its GUID),
        /// so recipes that use it stay linked.
        /// </summary>
        private MeshModifier WriteModifierAsset(string path, List<MeshModifier.Modifier> modifiers)
        {
            MeshModifier meshModifier = CustomAssetUtility.ReplaceAsset<MeshModifier>(path, false);
            meshModifier.EditorModifiers = new List<MeshModifier.Modifier>(modifiers);
            meshModifier.RuntimeModifiers = SplitModifierStacksBySlot(meshModifier.EditorModifiers);
            EditorUtility.SetDirty(meshModifier);
            AssetDatabase.SaveAssetIfDirty(meshModifier);
            return meshModifier;
        }

        /// <summary>The blendshape names of every renderer of the character, each once, in renderer order.</summary>
        private List<string> CollectRendererBlendshapeNames()
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (thisDCA == null || thisDCA.umaData == null)
            {
                return names;
            }
            for (int r = 0; r < thisDCA.umaData.RendererCount; r++)
            {
                SkinnedMeshRenderer renderer = thisDCA.umaData.GetRenderer(r);
                Mesh mesh = renderer != null ? renderer.sharedMesh : null;
                if (mesh == null)
                {
                    continue;
                }
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    string name = mesh.GetBlendShapeName(i);
                    if (!string.IsNullOrEmpty(name) && seen.Add(name))
                    {
                        names.Add(name);
                    }
                }
            }
            return names;
        }

        /// <summary>The modifier key of every slot the character wears, each once, in recipe order.</summary>
        private List<string> CollectRecipeSlotKeys()
        {
            var keys = new List<string>();
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return keys;
            }
            foreach (SlotData slot in thisDCA.umaData.umaRecipe.slotDataList)
            {
                string key = slot != null ? GetModifierSlotKey(slot) : null;
                if (!string.IsNullOrEmpty(key) && !keys.Contains(key))
                {
                    keys.Add(key);
                }
            }
            return keys;
        }

        private const string ExportAllBlendshapesTitle = "Export All Blendshapes";

        /// <summary>
        /// Exports every blendshape on the character's renderers as its own Mesh Modifier asset, one file per
        /// blendshape named after it, covering every slot that has the blendshape. Asks for the folder and confirms
        /// once, then writes all files with a progress bar. The editor's own modifiers, sculpt and save state are not
        /// touched, and no recipe is changed: the modifiers are driven by "Manual", so a recipe that carried them
        /// would apply each blendshape at full strength.
        /// </summary>
        internal void ExportAllBlendshapes()
        {
            List<string> shapeNames = CollectRendererBlendshapeNames();
            if (shapeNames.Count == 0)
            {
                EditorUtility.DisplayDialog(ExportAllBlendshapesTitle,
                    "The character's renderers have no blendshapes. Turn on blendshapes and rebuild the character.", "OK");
                return;
            }

            string startFolder = EditorPrefs.GetString(MeshModifierSaveFolderKey, "Assets");
            if (vertexEditorStage != null && !string.IsNullOrEmpty(vertexEditorStage.ModifierFolder) && AssetDatabase.IsValidFolder(vertexEditorStage.ModifierFolder))
            {
                startFolder = vertexEditorStage.ModifierFolder;
            }
            if (!AssetDatabase.IsValidFolder(startFolder))
            {
                startFolder = "Assets";
            }
            string projectRoot = System.IO.Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
            string picked = EditorUtility.OpenFolderPanel(ExportAllBlendshapesTitle + ": choose a folder", projectRoot + "/" + startFolder, "");
            if (string.IsNullOrEmpty(picked))
            {
                return;
            }
            string folder = ProjectRelativeFolder(picked, projectRoot);
            if (folder == null || !AssetDatabase.IsValidFolder(folder))
            {
                EditorUtility.DisplayDialog(ExportAllBlendshapesTitle, "Choose a folder inside this project's Assets folder.", "OK");
                return;
            }
            EditorPrefs.SetString(MeshModifierSaveFolderKey, folder);

            List<string> slots = CollectRecipeSlotKeys();
            var shapes = new List<KeyValuePair<string, List<MeshModifier.Modifier>>>();
            var unmoved = new List<string>();
            try
            {
                for (int i = 0; i < shapeNames.Count; i++)
                {
                    if (EditorUtility.DisplayCancelableProgressBar(ExportAllBlendshapesTitle,
                        "Reading " + shapeNames[i] + " (" + (i + 1) + " of " + shapeNames.Count + ")", (float)i / shapeNames.Count))
                    {
                        return;
                    }
                    List<MeshModifier.Modifier> mods = BuildBlendshapeModifiers(shapeNames[i], "Manual", slots);
                    if (mods.Count == 0)
                    {
                        unmoved.Add(shapeNames[i]);
                    }
                    shapes.Add(new KeyValuePair<string, List<MeshModifier.Modifier>>(shapeNames[i], mods));
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            List<MeshModifierRecipeSavePlanner.Plan> plans = MeshModifierRecipeSavePlanner.PlanBlendshapeExport(shapes, folder,
                // A file that is not a Mesh Modifier is never overwritten: that shape gets the next free name.
                path => System.IO.File.Exists(projectRoot + "/" + path) && !(AssetDatabase.LoadMainAssetAtPath(path) is MeshModifier));
            if (plans.Count == 0)
            {
                EditorUtility.DisplayDialog(ExportAllBlendshapesTitle,
                    "None of the " + shapeNames.Count + " blendshapes moves a vertex of a slot the character wears, so there is nothing to export.", "OK");
                return;
            }

            int replacing = plans.FindAll(p => AssetDatabase.LoadAssetAtPath<MeshModifier>(p.path) != null).Count;
            var question = new System.Text.StringBuilder();
            question.Append("Write ").Append(plans.Count).Append(plans.Count == 1 ? " Mesh Modifier" : " Mesh Modifiers")
                .Append(", one per blendshape, to ").Append(folder).Append("?\n");
            if (replacing > 0)
            {
                question.Append("\n").Append(replacing).Append(replacing == 1 ? " file already exists and is replaced." : " files already exist and are replaced.")
                    .Append(" Recipes that use them keep them.");
            }
            if (unmoved.Count > 0)
            {
                question.Append("\n").Append(unmoved.Count).Append(unmoved.Count == 1 ? " blendshape moves" : " blendshapes move")
                    .Append(" no vertex and ").Append(unmoved.Count == 1 ? "is" : "are").Append(" left out.");
            }
            question.Append("\n\nEach modifier is driven by \"Manual\" and no recipe is changed. Add a modifier to a wardrobe recipe only after giving it a DNA: a Manual modifier applies the blendshape at full strength.");
            if (!EditorUtility.DisplayDialog(ExportAllBlendshapesTitle, question.ToString(), "Export", "Cancel"))
            {
                return;
            }

            int written = 0;
            bool cancelled = false;
            try
            {
                for (int i = 0; i < plans.Count; i++)
                {
                    if (EditorUtility.DisplayCancelableProgressBar(ExportAllBlendshapesTitle,
                        "Writing " + System.IO.Path.GetFileName(plans[i].path) + " (" + (i + 1) + " of " + plans.Count + ")", (float)i / plans.Count))
                    {
                        cancelled = true;
                        break;
                    }
                    WriteModifierAsset(plans[i].path, plans[i].modifiers);
                    written++;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (written > 0)
                {
                    // Characters already wearing replaced modifiers rebuild with the new data.
                    UMAResourceReuse.InvalidateMeshInputs();
                }
            }

            var summary = new System.Text.StringBuilder();
            summary.Append("Wrote ").Append(written).Append(written == 1 ? " Mesh Modifier" : " Mesh Modifiers").Append(" to ").Append(folder).Append(".");
            if (cancelled)
            {
                summary.Append("\n\nCancelled: ").Append(plans.Count - written).Append(" were not written.");
            }
            if (unmoved.Count > 0)
            {
                summary.Append("\n\nLeft out (they move no vertex):\n").Append(string.Join("\n", unmoved.GetRange(0, Math.Min(unmoved.Count, 20))));
                if (unmoved.Count > 20)
                {
                    summary.Append("\n... and ").Append(unmoved.Count - 20).Append(" more");
                }
            }
            EditorUtility.DisplayDialog(ExportAllBlendshapesTitle, summary.ToString(), "OK");
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folder));
        }

        /// <summary>"Assets/..." for a folder inside this project's Assets folder; null for any other folder.</summary>
        internal static string ProjectRelativeFolder(string absoluteFolder, string projectRoot)
        {
            if (string.IsNullOrEmpty(absoluteFolder) || string.IsNullOrEmpty(projectRoot))
            {
                return null;
            }
            string folder = absoluteFolder.Replace('\\', '/').TrimEnd('/');
            string root = projectRoot.Replace('\\', '/').TrimEnd('/') + "/";
            if (!folder.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            string relative = folder.Substring(root.Length);
            return relative.Equals("Assets", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                ? "Assets" + relative.Substring("Assets".Length)
                : null;
        }

        /// <summary>The question asked before a save that touches wardrobe recipes' slots.</summary>
        private string DescribeRecipeSavePlans(List<MeshModifierRecipeSavePlanner.Plan> plans)
        {
            int recipeCount = plans.FindAll(p => p.recipe != null).Count;
            var text = new System.Text.StringBuilder();
            UMAWardrobeRecipe carrier = vertexEditorStage != null ? vertexEditorStage.ModifierRecipe : null;
            if (carrier != null && plans.Count == 1 && ReferenceEquals(plans[0].recipe, carrier))
            {
                text.Append("Save the Mesh Modifier and add it to '" + carrier.name + "'?\n\n");
                text.Append("The recipe then carries these changes. They apply only on characters that wear it together with the slots you changed.\n");
                text.Append("\n• ").Append(System.IO.Path.GetFileName(plans[0].path)).Append(" → ").Append(carrier.name);
                if (AssetDatabase.LoadAssetAtPath<MeshModifier>(plans[0].path) != null)
                {
                    text.Append(" (replaces the existing file)");
                }
                text.Append("\n\nSave Only writes the file and changes no recipe.");
                return text.ToString();
            }
            text.Append(recipeCount == 1
                ? "The changes are on slots of a wardrobe recipe the character wears. Save the Mesh Modifier and add it to that recipe?"
                : "The changes are on slots of " + recipeCount + " wardrobe recipes the character wears. Save one Mesh Modifier for each, and add each to its recipe?");
            text.Append("\n");
            foreach (MeshModifierRecipeSavePlanner.Plan plan in plans)
            {
                text.Append("\n• ").Append(System.IO.Path.GetFileName(plan.path));
                text.Append(plan.recipe != null ? " → " + plan.recipe.name : " → no wardrobe recipe (not added to one)");
                if (AssetDatabase.LoadAssetAtPath<MeshModifier>(plan.path) != null)
                {
                    text.Append(" (replaces the existing file)");
                }
            }
            text.Append("\n\nSave Only writes the files and changes no recipe.");
            return text.ToString();
        }

        /// <summary>
        /// Adds a just-saved modifier to the wardrobe recipe whose slots it changes, and saves the recipe.
        /// Only for a new modifier: one the Vertex Editor opened on is saved whole and changes no recipe.
        /// </summary>
        private void AddSavedModifierToRecipe(UMAWardrobeRecipe recipe, MeshModifier saved)
        {
            if (recipe == null || saved == null)
            {
                return;
            }
            Undo.RecordObject(recipe, "Add Mesh Modifier to Recipe");
            if (recipe.MeshModifiers == null)
            {
                recipe.MeshModifiers = new List<MeshModifier>();
            }
            if (!recipe.MeshModifiers.Contains(saved))
            {
                recipe.MeshModifiers.Add(saved);
            }
            EditorUtility.SetDirty(recipe);
            AssetDatabase.SaveAssetIfDirty(recipe);
            // This session already applies these edits; the recipe applies them once the editor closes.
            if (thisDCA != null && thisDCA.umaData != null && !thisDCA.umaData.EditorSessionMeshModifiers.Contains(saved))
            {
                thisDCA.umaData.EditorSessionMeshModifiers.Add(saved);
            }
        }

        private void HydrateAdHocAdjustmentsFromEditorModifiers()
        {
            if (vertexEditorStage == null)
            {
                Debug.Log("[HydrateAdHoc] vertexEditorStage is null, skipping");
                return;
            }

            List<VertexAdjustment> adHocAdjustments = vertexEditorStage.GetVertexAdjustments();
            adHocAdjustments.Clear();

            if (Modifiers == null)
            {
                Debug.Log("[HydrateAdHoc] Modifiers is null, skipping");
                return;
            }

            Debug.Log($"[HydrateAdHoc] Processing {Modifiers.Count} modifiers...");

            int totalAdjustmentsExtracted = 0;
            int modifiersKept = 0;
            int modifiersExtracted = 0;

            for (int i = Modifiers.Count - 1; i >= 0; i--)
            {
                MeshModifier.Modifier mod = Modifiers[i];
                if (mod == null)
                {
                    Debug.Log($"[HydrateAdHoc] Modifier {i} is null, skipping");
                    continue;
                }

                int adjustmentCount = mod.adjustments != null && mod.adjustments.vertexAdjustments != null 
                    ? mod.adjustments.vertexAdjustments.Count : 0;

                if (mod.manuallyModified == false)
                {
                    Debug.Log($"[HydrateAdHoc] Modifier {i} '{mod.ModifierName}' has manuallyModified=false, keeping as bulk modifier ({adjustmentCount} adjustments)");
                    modifiersKept++;
                    continue;
                }

                Debug.Log($"[HydrateAdHoc] Modifier {i} '{mod.ModifierName}' has manuallyModified=true, extracting {adjustmentCount} adjustments to ad-hoc");
                modifiersExtracted++;

                if (mod.adjustments != null && mod.adjustments.vertexAdjustments != null)
                {
                    foreach (VertexAdjustment adjustment in mod.adjustments.vertexAdjustments)
                    {
                        VertexAdjustment copiedAdjustment = CloneVertexAdjustmentForEditing(adjustment, mod.SlotName);
                        if (copiedAdjustment != null)
                        {
                            adHocAdjustments.Add(copiedAdjustment);
                            totalAdjustmentsExtracted++;
                        }
                    }
                }

                Modifiers.RemoveAt(i);
            }

            Debug.Log($"[HydrateAdHoc] Done: {modifiersKept} bulk modifiers kept, {modifiersExtracted} extracted to ad-hoc, {totalAdjustmentsExtracted} total adjustments extracted");
        }

        private List<MeshModifier.Modifier> BuildEditorModifierSnapshot(bool includeBulkModifiers, bool includeAdHocModifiers, bool onlyActiveBulkModifier)
        {
            List<MeshModifier.Modifier> snapshot = new List<MeshModifier.Modifier>();

            if (includeBulkModifiers && Modifiers != null)
            {
                if (onlyActiveBulkModifier)
                {
                    if (currentModifierIndex >= 0 && currentModifierIndex < Modifiers.Count)
                    {
                        MeshModifier.Modifier copiedModifier = CloneModifierForEditing(Modifiers[currentModifierIndex]);
                        if (copiedModifier != null)
                        {
                            snapshot.Add(copiedModifier);
                        }
                    }
                }
                else
                {
                    snapshot.AddRange(CloneModifierListForEditing(Modifiers));
                }
            }

            if (includeAdHocModifiers && vertexEditorStage != null)
            {
                Dictionary<string, MeshModifier.Modifier> adHocStacks = new Dictionary<string, MeshModifier.Modifier>();
                foreach (VertexAdjustment adjustment in vertexEditorStage.GetVertexAdjustments())
                {
                    if (adjustment == null || string.IsNullOrEmpty(adjustment.slotName))
                    {
                        continue;
                    }

                    string normalizedSlot = NormalizeModifierSlotKey(adjustment.slotName);
                    if (string.IsNullOrEmpty(normalizedSlot))
                    {
                        continue;
                    }

                    VertexAdjustment copiedAdjustment = CloneVertexAdjustmentForEditing(adjustment, normalizedSlot);
                    if (copiedAdjustment == null)
                    {
                        continue;
                    }

                    string key = normalizedSlot + ":" + adjustment.GetType().AssemblyQualifiedName;
                    if (!adHocStacks.ContainsKey(key))
                    {
                        MeshModifier.Modifier adHocModifier = new MeshModifier.Modifier();
                        adHocModifier.manuallyModified = true;
                        adHocModifier.keepAsIs = false;
                        adHocModifier.SlotName = normalizedSlot;
                        adHocModifier.ModifierName = "Ad-hoc " + adjustment.Name;
                        adHocModifier.DNAName = string.Empty;
                        adHocModifier.Scale = 1.0f;
                        adHocModifier.TemplateAdjustment = (VertexAdjustment)Activator.CreateInstance(adjustment.GetType());
                        adHocModifier.adjustments = (VertexAdjustmentCollection)Activator.CreateInstance(adjustment.VertexAdjustmentCollection.GetType());
                        adHocStacks.Add(key, adHocModifier);
                    }

                    adHocStacks[key].adjustments.Add(copiedAdjustment);
                }

                foreach (var stack in adHocStacks.Values)
                {
                    snapshot.Add(stack);
                }
            }

            return snapshot;
        }

        private List<MeshModifier.Modifier> SplitModifierStacksBySlot(List<MeshModifier.Modifier> sourceModifiers)
        {
            List<MeshModifier.Modifier> result = new List<MeshModifier.Modifier>();
            if (sourceModifiers == null)
            {
                return result;
            }

            foreach (MeshModifier.Modifier mod in sourceModifiers)
            {
                SplitModifiersBySlot(result, mod);
            }

           

            return result;
        }

        VertexAdjustment activeAdjustment = null;
        public void SetActive(VertexAdjustment va, bool activeState = true, bool registerUndo = false)
        {
            if (registerUndo)
            {
                RegisterUndoSnapshot(activeState ? "Activate Vertex Adjustment" : "Deactivate Vertex Adjustment");
            }
            deActivateCurrentSelection();
            
            va.active = activeState;
            if (activeState)
            {
                vertexEditorStage.SetActive(va);
                activeAdjustment = va;
            }
            else
            {
                vertexEditorStage.SetActive(null);
                activeAdjustment = null;
            }
            if (registerUndo)
            {
                MarkEditorStateDirty();
            }
        }

        private List<bool> ExpandList(List<bool> theList, int newSize)
        {
            if (theList.Count < newSize)
            {
                while (theList.Count < newSize)
                {
                    theList.Add(false);
                }
            }
            return theList;
        }

        public void SetExpanded(List<bool> theList, int active)
        {
            for (int i = 0; i < theList.Count; i++)
            {
                theList[i] = false;
            }
            theList[active] = true;
        }
        //public Dictionary<int, bool> VertexFoldouts = new Dictionary<int, bool>();

        private Vector2 vertexScrollPos = new Vector2();

        public List<bool> FoldOuts = new List<bool>();
        private VertexAdjustmentCollection templateCollection = null;
        private int currentBlendshape = 0;
        private string[] dnaNames = new string[0];
        private int currentDNA = 0;

        private void DrawBlendshapeExtractor()
        {
            // Allow to select the blendshape
            // Allow to select the slots to add.
            // Allow to select the DNA to drive it (or use "Manual").
            // foreach slot, 
            //    extract Blendshape
            //    create a modifier for it.
            //    add all the vertexes which have changes from the base.
            EditorGUILayout.HelpBox("Blendshape Extraction allows you to create a MeshModifier that acts as a Blendshape. You can assign it to DNA to vary the blendshape value", MessageType.Info);
            if (BlendShapes.Count == 0)
            {
                var Renderer = thisDCA.umaData.GetRenderer(0);
                if (Renderer == null)
                {
                    EditorGUILayout.HelpBox("No Renderer was found on this character", MessageType.Warning);
                    return;
                }
                if (Renderer.sharedMesh.blendShapeCount < 1)
                {
                    EditorGUILayout.HelpBox("No blendshapes were found on this renderer! Please turn on blendshapes and reconstruct character", MessageType.Warning);
                }
                for (int i = 0; i < Renderer.sharedMesh.blendShapeCount; i++)
                {
                    string blShape = Renderer.sharedMesh.GetBlendShapeName(i);
                    BlendShapes.Add(blShape);
                }
                strBlendShapes = BlendShapes.ToArray();

                blendShapeSlots = new List<string>();
                blendShapeSlotSelected = new List<bool>();
                foreach (var slot in thisDCA.umaData.umaRecipe.slotDataList)
                {
                    if (slot != null)
                    {
                        string slotKey = GetModifierSlotKey(slot);
                        if (!blendShapeSlots.Contains(slotKey))
                        {
                            blendShapeSlots.Add(slotKey);
                            blendShapeSlotSelected.Add(false);
                        }
                    }
                }
                var dnaList = thisDCA.activeRace.data.GetDNANames();
                dnaList.Insert(0, "Manual");
                dnaNames = dnaList.ToArray();
            }
            
            int newCurrentBlendshape = EditorGUILayout.Popup("Select Blendshape", currentBlendshape, strBlendShapes);
            if (newCurrentBlendshape != currentBlendshape)
            {
                RegisterUndoSnapshot("Select Blendshape");
                currentBlendshape = newCurrentBlendshape;
                MarkEditorStateDirty();
            }

            int newCurrentDNA = EditorGUILayout.Popup("Select DNA", currentDNA, dnaNames);
            if (newCurrentDNA != currentDNA)
            {
                RegisterUndoSnapshot("Select Blendshape DNA");
                currentDNA = newCurrentDNA;
                MarkEditorStateDirty();
            }

            GUIHelper.BeginVerticalPadded();
            GUILayout.Label("Select Slots to extract blendshapes",centeredLabel);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Select All"))
            {
                RegisterUndoSnapshot("Select All Blendshape Slots");
                for (int i = 0; i < blendShapeSlotSelected.Count; i++)
                {
                    blendShapeSlotSelected[i] = true;
                }
                MarkEditorStateDirty();
            }
            if (GUILayout.Button("Clear Selection"))
            {
                RegisterUndoSnapshot("Clear Blendshape Slot Selection");
                for (int i = 0; i < blendShapeSlotSelected.Count; i++)
                {
                    blendShapeSlotSelected[i] = false;
                }
                MarkEditorStateDirty();
            }
            GUILayout.EndHorizontal();
            for (int i = 0; i < blendShapeSlots.Count; i++)
            {
                bool newSelectedState = EditorGUILayout.ToggleLeft(blendShapeSlots[i], blendShapeSlotSelected[i]);
                if (newSelectedState != blendShapeSlotSelected[i])
                {
                    RegisterUndoSnapshot("Toggle Blendshape Slot");
                    blendShapeSlotSelected[i] = newSelectedState;
                    MarkEditorStateDirty();
                }
            }
            GUIHelper.EndVerticalPadded();
            if (GUILayout.Button(new GUIContent("Export All Blendshapes...",
                    "Write every blendshape of the character to its own Mesh Modifier file, one per blendshape, covering every slot that has it. " +
                    "Asks for a folder once. The modifiers listed below, and the selections above, are not used or changed.")))
            {
                ExportAllBlendshapes();
                // The dialogs and progress bars break this frame's layout: end it here.
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button("Extract Blendshapes"))
            {
                RegisterUndoSnapshot("Extract Blendshapes");
                var slotsNotMoved = new List<string>();
                ExtractBlendshapes(strBlendShapes[currentBlendshape],dnaNames[currentDNA],blendShapeSlotSelected,blendShapeSlots,slotsNotMoved);
                MarkEditorStateDirty();
                if (slotsNotMoved.Count > 0)
                {
                    EditorUtility.DisplayDialog("Extract Blendshapes",
                        "The blendshape '" + strBlendShapes[currentBlendshape] + "' moves no vertex of these slots, so no modifier was made for them:\n\n"
                        + string.Join("\n", slotsNotMoved), "OK");
                }
            }
            GUIHelper.BeginVerticalPadded();
            foreach(var mod in Modifiers)
            {
                if (mod == null || mod.TemplateAdjustment == null)
                {
                    continue;
                }
                if (mod.TemplateAdjustment.GetType() == typeof(VertexBlendshapeAdjustment))
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"Blendshape: {mod.ModifierName} Slot: {mod.SlotName}");
                    if (GUILayout.Button("\u0078", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        RegisterUndoSnapshot("Remove Extracted Blendshape Modifier");
                        Modifiers.Remove(mod);
                        MarkEditorStateDirty();
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUIHelper.EndVerticalPadded();
        }

        /// <summary>
        /// Makes a blendshape modifier for each selected slot that has the blendshape. A slot the blendshape moves
        /// no vertex of gets no modifier; its name is added to <paramref name="slotsNotMoved"/> when a list is given.
        /// </summary>
        public void ExtractBlendshapes(string blendShapeName, string dnaName, List<bool> selected, List<string> slots, List<string> slotsNotMoved = null)
        {
            var chosen = new List<string>();
            for (int i = 0; i < slots.Count; i++)
            {
                if (i < selected.Count && selected[i] && !chosen.Contains(slots[i]))
                {
                    chosen.Add(slots[i]);
                }
            }

            var notMoved = new List<string>();
            List<MeshModifier.Modifier> built = BuildBlendshapeModifiers(blendShapeName, dnaName, chosen, notMoved);

            // A slot that has the blendshape replaces the modifier it had for it, even when the blendshape
            // now moves none of its vertices.
            var replaced = new List<string>(notMoved);
            foreach (MeshModifier.Modifier mod in built)
            {
                replaced.Add(mod.SlotName);
            }
            foreach (string slot in replaced)
            {
                string key = NormalizeModifierSlotKey(slot);
                Modifiers.RemoveAll(m => m != null && m.ModifierName == blendShapeName &&
                    (m.SlotName == slot || m.SlotName == key));
            }

            foreach (MeshModifier.Modifier mod in built)
            {
                Modifiers.Add(mod);
                currentModifierIndex = Modifiers.Count - 1;
            }
            slotsNotMoved?.AddRange(notMoved);
        }

        /// <summary>
        /// The blendshape modifiers for one blendshape: one for each of <paramref name="slots"/> that has the
        /// blendshape and whose vertices its last frame moves. Slots that have it but are not moved are added to
        /// <paramref name="slotsNotMoved"/> when a list is given. The editor's own modifiers are not touched.
        /// </summary>
        internal List<MeshModifier.Modifier> BuildBlendshapeModifiers(string blendShapeName, string dnaName, IList<string> slots, List<string> slotsNotMoved = null)
        {
            var result = new List<MeshModifier.Modifier>();
            if (slots == null || thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null)
            {
                return result;
            }
            foreach (var strSlot in slots)
            {
                SlotData sd = thisDCA.umaData.umaRecipe.GetSlot(strSlot);
                if (sd == null)
                {
                    sd = FindSlotByModifierSlotKey(strSlot);
                }
                if (sd == null || sd.asset == null || sd.asset.meshData == null)
                {
                    continue;
                }
                if (sd.asset.meshData.blendShapes == null)
                {
                    continue;
                }
                if (sd.asset.meshData.blendShapes.Length == 0)
                {
                    continue;
                }
                UMABlendShape foundShape = null;

                foreach (var bs in sd.asset.meshData.blendShapes)
                {
                    if (bs != null && bs.shapeName == blendShapeName)
                    {
                        foundShape = bs;
                        break;
                    }
                }
                if (foundShape == null || foundShape.frames == null || foundShape.frames.Length == 0)
                {
                    continue;
                }

                int maxFrame = foundShape.frames.Length - 1;
                UMABlendFrame frame = foundShape.frames[maxFrame];
                if (frame != null)
                {
                    // create the new modifier
                    MeshModifier.Modifier newMod = new MeshModifier.Modifier();
                    newMod.ModifierName = blendShapeName;
                    newMod.DNAName = dnaName;
                    newMod.Scale = 1.0f;
                    newMod.SlotName = NormalizeModifierSlotKey(strSlot);
                    newMod.keepAsIs = true;
                    newMod.adjustments = new VertexBlendshapeAdjustmentCollection();
                    newMod.TemplateAdjustment = new VertexBlendshapeAdjustment();
                    for (int i = 0; i < frame.deltaVertices.Length; i++)
                    {
                        if (frame.deltaVertices[i] != Vector3.zero)
                        {
                            VertexBlendshapeAdjustment vba = new VertexBlendshapeAdjustment();
                            vba.vertexIndex = i;
                            vba.slotName = NormalizeModifierSlotKey(strSlot);
                            vba.vertexIndex = i;
                            vba.delta = frame.deltaVertices[i];

                            if (frame.HasTangents())
                            {
                                vba.tangent = frame.deltaTangents[i];
                            }
                            else
                            {
                                vba.tangent = Vector3.zero;
                            }
                            if (frame.HasNormals())
                            {
                                vba.normal = frame.deltaNormals[i];
                            }
                            else
                            {
                                vba.normal = Vector3.zero;
                            }
                            newMod.adjustments.Add(vba);
                        }
                    }

                    if (newMod.adjustments.Count() == 0)
                    {
                        // A modifier without vertices would do nothing.
                        slotsNotMoved?.Add(strSlot);
                        continue;
                    }

                    result.Add(newMod);
                }
            }
            return result;
        }


        private void DrawAdHocAdjustments()
        {
            int activeCount = 0;
            bool allowAdd = true;

            if (vertexEditorStage.CurrentSelected < 0 && allowAdd)
            {
                //Debug.Log("No vertexes selected. CurrentSelect <= 0");
                EditorGUILayout.LabelField("No Current Vertex", centeredLabel);
                EditorGUILayout.HelpBox("Please click one of the selected vertexes in the scene view to edit it. The vertex can be active or inactive.", MessageType.Info);
                allowAdd = false;
                //return;
            }
            
            VertexEditorStage.VertexSelection selectedVertex = vertexEditorStage.GetSelectedVertex();
            if (selectedVertex == null && allowAdd)
            {
                EditorGUILayout.LabelField("No Current Vertex", centeredLabel);
                EditorGUILayout.HelpBox("Please click one of the selected vertexes in the scene view to edit it. The vertex can be active or inactive.", MessageType.Info);
                //return;
                allowAdd = false;
            }
            if (selectedVertex != null && selectedVertex.suppressed && allowAdd)
            {
                EditorGUILayout.LabelField("Vertex is suppressed", centeredLabel);
                EditorGUILayout.HelpBox("This vertex is suppressed and cannot be edited. A vertex is suppressed when the slot it is on is hidden.", MessageType.Info);
                allowAdd = false;
                // return;
            }

            /* GUILayout.BeginHorizontal();
              if (GUILayout.Button("Show All", (showFiltered == false? unselectedButton:selectedButton)))
              {
                  showFiltered = false;
                  Repaint();
              }
              if (GUILayout.Button("Show Filtered", (showFiltered == true ? unselectedButton : selectedButton)))
              {
                  showFiltered = true;
                  Repaint();
              }

              GUILayout.EndHorizontal();
            */
            if (allowAdd)
            {
                EditorGUILayout.LabelField("Add Precision Adjustment", centeredLabel);

                GUIHelper.BeginVerticalPadded(10, new Color(0.75f, 0.875f, 1f));

                GUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Type", GUILayout.Width(60));
                int newSelectedType = EditorGUILayout.Popup(selectedType, ModifierTypeNames, GUILayout.Width(180));
                if (newSelectedType != selectedType)
                {
                    RegisterUndoSnapshot("Change Adjustment Type");
                    selectedType = newSelectedType;
                    MarkEditorStateDirty();
                }
                if (selectedType >= 0)
                {
                    if (templateCollection == null || templateCollection.GetType() != ModifierTypes[selectedType])
                    {
                        templateCollection = (VertexAdjustmentCollection)Activator.CreateInstance(ModifierTypes[selectedType]);
                    }
                }

                if (templateVertexAdjustmentCollection == null || ModifierTypes[selectedType] != templateVertexAdjustmentCollection.GetType() && selectedType < ModifierTypes.Length)
                {
                    templateVertexAdjustmentCollection = (VertexAdjustmentCollection)Activator.CreateInstance(ModifierTypes[selectedType]);
                }
                if (GUILayout.Button("Add"))
                {
                    RegisterUndoSnapshot("Add Vertex Adjustment");
                    VertexAdjustment va = CreateVertexAdjustment(selectedVertex, templateVertexAdjustmentCollection);
                    int newSize = vertexEditorStage.GetVertexAdjustments().Count + 1;
                    FoldOuts = ExpandList(FoldOuts, newSize);
                    SetExpanded(FoldOuts, newSize - 1);
                    vertexEditorStage.AddVertexAdjustment(va);
                    SetActive(va);
                    MarkEditorStateDirty();
                }
                GUILayout.EndHorizontal();
                if (templateCollection != null)
                {
                    EditorGUILayout.HelpBox(templateCollection.Help, MessageType.Info);
                }

                GUIHelper.EndVerticalPadded(10);
            }

            GUILayout.Label("Per-Vertex Adjustments", centeredLabel);

            vertexScrollPos = EditorGUILayout.BeginScrollView(vertexScrollPos);

            VertexAdjustment RemoveMe = null;
            int pos = 0;
            var adjustments = vertexEditorStage.GetVertexAdjustments();
            //FoldOuts = ExpandList(FoldOuts, adjustments.Count);

            if (activeAdjustment != null)
            {
                ShowActiveAdjustment(activeCount, activeAdjustment);
            }
            else
            {

            }

            foreach (VertexAdjustment va in adjustments)
            {
                //if (showFiltered && (selectedVertex.vertexIndexOnSlot != va.vertexIndex || selectedVertex.slot.slotName != va.slotName))
                //{
                //    continue;
                //}
                //FoldOuts[pos] = GUIHelper.FoldoutBarWithDelete(FoldOuts[pos], $"{va.slotName},{va.vertexIndex},{va.Name}", out delme);
                GUILayout.BeginHorizontal();
                if (va == activeAdjustment)
                {
                    GUILayout.Label("(edit)", GUILayout.Width(64));
                }
                else
                {
                    GUILayout.Label(" ", GUILayout.Width(64));
                }
                if(GUILayout.Button($"{va.slotName},{va.vertexIndex},{va.Name}", EditorStyles.miniButtonMid, GUILayout.ExpandWidth(true)))
                {
                    SetActive(va, true, true);
                }
                bool delme = GUILayout.Button("\u0078", EditorStyles.miniButton, GUILayout.ExpandWidth(false));
                GUILayout.EndHorizontal();

                if (delme)
                {
                    RemoveMe = va;
                    if (activeAdjustment == va)
                    {
                        SetActive(va,false);
                    }

                }

                //if (FoldOuts[pos])
                //{
                //    activeCount = ShowActiveAdjustment(activeCount, va);
                //}
                pos++;
            }
            //if (activeCount == 0)
            //{
            //    vertexEditorStage.SetActive(null);
            //}
            if (RemoveMe != null)
            {
                RegisterUndoSnapshot("Remove Vertex Adjustment");
                vertexEditorStage.RemoveVertexAdjustment(RemoveMe);
                if (RebuildOnChanges)
                {
                    DoCharacterRebuild();
                    //DoCharacterRebuildWithUpdates();
                }
                MarkEditorStateDirty(true);
            }
            EditorGUILayout.EndScrollView();
        }

        private VertexAdjustment CreateVertexAdjustment(VertexEditorStage.VertexSelection selectedVertex, VertexAdjustmentCollection collection)
        {
            VertexAdjustment va = collection.Create();
            va.vertexIndex = selectedVertex.vertexIndexOnSlot;
            va.slotName = GetModifierSlotKey(selectedVertex.slot);
            va.active = true;
            va.Init(selectedVertex.slot.asset.meshData);
            return va;
        }


        public List<MeshModifier.Modifier> DoModifierSplit(bool useBuildOptions)
        {
            bool includeBulk = useBuildOptions ? IncludeBulkModifiers : true;
            bool includeAdHoc = useBuildOptions ? IncludeAdHocAdjustments : true;
            bool onlyActiveBulk = useBuildOptions && IncludeActiveOnlyBulk;

            List<MeshModifier.Modifier> sourceModifiers = BuildEditorModifierSnapshot(includeBulk, includeAdHoc, onlyActiveBulk);
            List<MeshModifier.Modifier> result = SplitModifierStacksBySlot(sourceModifiers);

            ValidateSplitAccounting(result, useBuildOptions);
            return result; 
        }

        private List<VertexAdjustment> GetSourceAdjustmentsForSplit(bool useBuildOptions)
        {
            bool includeBulk = useBuildOptions ? IncludeBulkModifiers : true;
            bool includeAdHoc = useBuildOptions ? IncludeAdHocAdjustments : true;
            bool onlyActiveBulk = useBuildOptions && IncludeActiveOnlyBulk;

            List<MeshModifier.Modifier> sourceStacks = BuildEditorModifierSnapshot(includeBulk, includeAdHoc, onlyActiveBulk);
            List<VertexAdjustment> sourceAdjustments = new List<VertexAdjustment>();
            foreach (MeshModifier.Modifier stack in sourceStacks)
            {
                AddModifierAdjustments(sourceAdjustments, stack);
            }
            return sourceAdjustments;
        }

        private static void AddModifierAdjustments(List<VertexAdjustment> buffer, MeshModifier.Modifier modifier)
        {
            if (buffer == null || modifier == null || modifier.adjustments == null || modifier.adjustments.vertexAdjustments == null)
            {
                return;
            }

            buffer.AddRange(modifier.adjustments.vertexAdjustments);
        }

        private static string BuildAdjustmentAccountingKey(VertexAdjustment adjustment)
        {
            return adjustment.slotName + "|" + adjustment.vertexIndex + "|" + adjustment.GetType().FullName;
        }

        private static Dictionary<string, int> BuildAdjustmentCountMap(List<VertexAdjustment> adjustments)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>();
            if (adjustments == null)
            {
                return counts;
            }

            foreach (VertexAdjustment adjustment in adjustments)
            {
                if (adjustment == null || string.IsNullOrEmpty(adjustment.slotName))
                {
                    continue;
                }

                string key = BuildAdjustmentAccountingKey(adjustment);
                if (counts.ContainsKey(key))
                {
                    counts[key]++;
                }
                else
                {
                    counts.Add(key, 1);
                }
            }
            return counts;
        }

        private void ValidateSplitAccounting(List<MeshModifier.Modifier> result, bool useBuildOptions)
        {
            List<VertexAdjustment> sourceAdjustments = GetSourceAdjustmentsForSplit(useBuildOptions);
            List<VertexAdjustment> resultAdjustments = new List<VertexAdjustment>();
            if (result != null)
            {
                foreach (MeshModifier.Modifier modifier in result)
                {
                    AddModifierAdjustments(resultAdjustments, modifier);
                }
            }

            Dictionary<string, int> sourceCounts = BuildAdjustmentCountMap(sourceAdjustments);
            Dictionary<string, int> resultCounts = BuildAdjustmentCountMap(resultAdjustments);

            int sourceTotal = 0;
            foreach (var kvp in sourceCounts)
            {
                sourceTotal += kvp.Value;
            }

            int resultTotal = 0;
            foreach (var kvp in resultCounts)
            {
                resultTotal += kvp.Value;
            }

            if (sourceTotal != resultTotal)
            {
                Debug.LogError($"MeshModifier split validation mismatch. Source adjustments: {sourceTotal}, Result adjustments: {resultTotal}");
            }

            foreach (var kvp in sourceCounts)
            {
                int resultCount = resultCounts.ContainsKey(kvp.Key) ? resultCounts[kvp.Key] : 0;
                if (resultCount != kvp.Value)
                {
                    Debug.LogError($"MeshModifier split lost or duplicated adjustments for key '{kvp.Key}'. Source: {kvp.Value}, Result: {resultCount}");
                }
            }

            foreach (var kvp in resultCounts)
            {
                if (!sourceCounts.ContainsKey(kvp.Key))
                {
                    Debug.LogError($"MeshModifier split produced unexpected adjustment key '{kvp.Key}' ({kvp.Value} entries)");
                }
            }
        }

#if UMA_BURSTCOMPILE
        [BurstCompile(CompileSynchronously = true)]
#endif
        public void DoCharacterRebuild(bool forceTPose = false, bool buildCollisionMesh=true, bool LoadMeshModifiers = true)
        {
            if (forceTPose)
            {
                thisDCA.GetComponent<Animator>().enabled = false;
                thisDCA.KeepAnimatorController = true;
                /*thisDCA.activeRace.data.FixupRotations = false;
                Transform rootTransform = thisDCA.umaData.skeleton.GetRootTransform();
                Transform globalTransform = thisDCA.umaData.skeleton.GetGlobalTransform();

                globalTransform.localRotation = Quaternion.identity;
                rootTransform.localRotation = Quaternion.identity; */
            }
            else
            {
                thisDCA.GetComponent<Animator>().enabled = wasAnimatorEnabled;
                thisDCA.KeepAnimatorController = wasKeepAnimator;
                /*thisDCA.activeRace.data.FixupRotations = wasRaceFixup;
                Transform rootTransform = thisDCA.umaData.skeleton.GetRootTransform();
                Transform globalTransform = thisDCA.umaData.skeleton.GetGlobalTransform();
                globalTransform.localRotation = wasGlobalRotation;
                rootTransform.localRotation = wasRootRotation;*/
            }
            thisDCA.umaData.ManualMeshModifiers = new List<MeshModifier.Modifier>();
            if (LoadMeshModifiers)
            {
                thisDCA.umaData.ManualMeshModifiers = DoModifierSplit(true);
            }
            CharacterBuildKind kind = forceTPose ? CharacterBuildKind.TPose : CharacterBuildKind.Normal;
            if (LoadMeshModifiers)
            {
                // A build without the modifiers is a step inside a larger action, not a state to return to.
                characterBuildKind = kind;
            }
            NoteCharacterBuilt(kind, thisDCA.umaData.ManualMeshModifiers);
            vertexEditorStage.RebuildMesh(forceTPose,buildCollisionMesh);
        }

        public void DoCharacterReset()
        {
            thisDCA.umaData.ManualMeshModifiers = new List<MeshModifier.Modifier>();
            characterBuildKind = CharacterBuildKind.Reset;
            NoteCharacterBuilt(CharacterBuildKind.Reset, thisDCA.umaData.ManualMeshModifiers);
            vertexEditorStage.RebuildMesh(false);
        }

        /*
        public void DoCharacterRebuildWithUpdates()
        {
            Dictionary<string, MeshModifier.Modifier> testModifiers = new Dictionary<string, MeshModifier.Modifier>();

            foreach (VertexAdjustment va in vertexEditorStage.GetVertexAdjustments())
            {
                string key = va.Name + ":" + va.slotName;
                if (!testModifiers.ContainsKey(key))
                {
                    MeshModifier.Modifier newMod = new MeshModifier.Modifier();
                    newMod.adjustments = va.VertexAdjustmentCollection;
                    newMod.SlotName = va.slotName;
                    newMod.ModifierName = va.Name;
                    testModifiers.Add(key, newMod);
                }
                testModifiers[key].adjustments.Add(va);
            }

            List<MeshModifier.Modifier> NewMods = new List<MeshModifier.Modifier>();
            // convert dictionary to a list of modifiers
            foreach (KeyValuePair<string, MeshModifier.Modifier> kvp in testModifiers)
            {
                NewMods.Add(kvp.Value);
            }

            thisDCA.umaData.manualMeshModifiers = NewMods;
            vertexEditorStage.RebuildMesh(false);
        }

        public void DoCharacterRebuildWithCurrentBulkModifiers()
        {
            thisDCA.umaData.manualMeshModifiers = new List<MeshModifier.Modifier>();
            foreach(MeshModifier.Modifier mod in Modifiers)
            {
                SplitModifiersBySlot(thisDCA.umaData.manualMeshModifiers, mod);
            }
            vertexEditorStage.RebuildMesh(false);
        } */

#if UMA_BURSTCOMPILE
        [BurstCompile(CompileSynchronously = true)]
#endif
        public void SplitModifiersBySlot(List<MeshModifier.Modifier> target, MeshModifier.Modifier activeModifier)
        {
            if (target == null || activeModifier == null)
            {
                return;
            }

            if (activeModifier.keepAsIs)
            {
                MeshModifier.Modifier copiedModifier = CloneModifierForEditing(activeModifier);
                if (copiedModifier != null)
                {
                    target.Add(copiedModifier);
                }
                return;
            }

            if (activeModifier.adjustments == null || activeModifier.adjustments.vertexAdjustments == null)
            {
                return;
            }

            foreach (VertexAdjustment va in activeModifier.adjustments.vertexAdjustments)
            {
                if (va == null || string.IsNullOrEmpty(va.slotName))
                {
                    continue;
                }

                string key = NormalizeModifierSlotKey(va.slotName);
                VertexAdjustment copiedAdjustment = CloneVertexAdjustmentForEditing(va, key);
                if (copiedAdjustment == null)
                {
                    continue;
                }

                MeshModifier.Modifier newMod = null;
                foreach (MeshModifier.Modifier mod in target)
                {
                    if (mod == null || mod.keepAsIs)
                    {
                        continue;
                    }

                    if (mod.adjustments == null)
                    {
                        continue;
                    }

                    Type modType = mod.adjustments.AdjustmentType;

                    if (mod.SlotName == key && modType == va.GetType())
                    {
                        bool sameDNA = mod.DNAName == activeModifier.DNAName;
                        bool sameScale = Mathf.Approximately(mod.Scale, activeModifier.Scale);
                        if (sameDNA && sameScale)
                        {
                            newMod = mod;
                            break;
                        }
                    }
                }
                if (newMod == null)
                {
                    newMod = new MeshModifier.Modifier();
                    newMod.keepAsIs = false;
                    newMod.SlotName = key;
                    newMod.ModifierName = activeModifier.ModifierName;
                    newMod.DNAName = activeModifier.DNAName;
                    newMod.Scale = activeModifier.Scale;
                    newMod.adjustments = (VertexAdjustmentCollection)Activator.CreateInstance(activeModifier.adjustments.GetType());
                    newMod.TemplateAdjustment = CloneTemplateAdjustmentForEditing(activeModifier.TemplateAdjustment, newMod.adjustments);
                    target.Add(newMod);
                }
                newMod.adjustments.Add(copiedAdjustment);
            }
        }

        public void DoCharacterRebuildWithActiveBulkModifier(MeshModifier.Modifier activeModifier)
        {
            thisDCA.umaData.ManualMeshModifiers = new List<MeshModifier.Modifier>();
            SplitModifiersBySlot(thisDCA.umaData.ManualMeshModifiers, activeModifier);
            NoteCharacterBuilt(CharacterBuildKind.Normal, thisDCA.umaData.ManualMeshModifiers);
            vertexEditorStage.RebuildMesh(false);
        }

        private int ShowActiveAdjustment(int activeCount, VertexAdjustment va)
        {
            if (va.active)
            {
                GUIHelper.BeginVerticalPadded(10, new Color(0.9f, 0.9f, 1f));
                GUILayout.Label("Editor Active", centeredLabel);
                SetActive(va, true);
                activeCount++;
            }
            else
            {
                GUIHelper.BeginVerticalPadded(10, new Color(0.3f, 0.3f, 0.4f));
            }

            HandleInteractiveUndoCapture(ref activeAdjustmentInteractiveUndoArmed, "Edit Vertex Adjustment");

            if (va.DoGUI())
            {
                if (RebuildOnChanges)
                {
                    DoCharacterRebuild();
                }
            }
            if (va.Gizmo != VertexAdjustmentGizmo.None)
            {
                if (va.active)
                {
                    if (GUILayout.Button("Stop Editing"))
                    {
                        SetActive(va, false);
                    }
                }
                else
                {

                    if (GUILayout.Button("Edit in scene"))
                    {
                        SetActive(va);
                    }
                }
            }
            else
            {
                GUILayout.Label("No gizmo for this adjustment");
            }
            GUIHelper.EndVerticalPadded(10);
            return activeCount;
        }

        private void deActivateCurrentSelection()
        {
            VertexEditorStage.VertexSelection vs = vertexEditorStage.GetSelectedVertex();
            foreach (VertexAdjustment va in vertexEditorStage.GetVertexAdjustments())
            {
                if (va == null || vs == null || vs.slot == null)
                {
                    continue;
                }
                if (va.slotName == GetModifierSlotKey(vs.slot) && va.vertexIndex == vs.vertexIndexOnSlot)
                {
                    va.active = false;
                }
            }
        }


 
        public string FindNameForModifier(string typeName)
        {
            int maxNumber = 1;
            foreach (MeshModifier.Modifier mod in Modifiers)
            {
                if (mod.TemplateAdjustment.Name == typeName)
                {
                    string name = mod.ModifierName;
                    if (name.StartsWith(typeName))
                    {
                        string number = name.Substring(typeName.Length);
                        number = number.Replace("(", "");
                        number = number.Replace(")", "");

                        int num = 0;
                        if (int.TryParse(number, out num))
                        {
                            if (num >= maxNumber)
                            {
                                maxNumber = num+1;
                            }
                        }
                    }
                }
            }
            return $"{typeName} ({maxNumber})";
        }

        private void AddActiveVertexesToCollection(MeshModifier.Modifier meshModifier)
        {
            var SelectedVertexes = vertexEditorStage.GetActiveSelectedVertexes();

            foreach (var se in SelectedVertexes)
            {
                VertexAdjustment va = CreateVertexAdjustment(se, meshModifier.adjustments);
                meshModifier.adjustments.Add(va);
            }
        }
        private void AddAllVertexesToCollection(MeshModifier.Modifier meshModifier)
        {
            vertexEditorStage.SelectAll();
            var SelectedVertexes = vertexEditorStage.GetVertexSelections();

            foreach (var se in SelectedVertexes)
            {
                VertexAdjustment va = CreateVertexAdjustment(se, meshModifier.adjustments);
                meshModifier.adjustments.Add(va);
            }
        }

        private bool ContainsVertex(MeshModifier.Modifier modifier, string slotKey, int vertexIndex)
        {
            if (modifier == null || modifier.adjustments == null || modifier.adjustments.vertexAdjustments == null)
            {
                return false;
            }

            string normalizedSlot = NormalizeModifierSlotKey(slotKey);
            for (int i = 0; i < modifier.adjustments.vertexAdjustments.Count; i++)
            {
                VertexAdjustment existing = modifier.adjustments.vertexAdjustments[i];
                if (existing == null)
                {
                    continue;
                }

                if (existing.vertexIndex == vertexIndex && string.Equals(existing.slotName, normalizedSlot, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void EditCurrentModifier(MeshModifier.Modifier modifier)
        {
            if (modifier == null || modifier.adjustments == null || modifier.adjustments.vertexAdjustments == null || vertexEditorStage == null)
            {
                return;
            }

            List<VertexEditorStage.VertexSelection> selections = new List<VertexEditorStage.VertexSelection>();
            for (int i = 0; i < modifier.adjustments.vertexAdjustments.Count; i++)
            {
                VertexAdjustment adjustment = modifier.adjustments.vertexAdjustments[i];
                if (adjustment == null || string.IsNullOrEmpty(adjustment.slotName))
                {
                    continue;
                }

                SlotData slot = FindSlotByModifierSlotKey(adjustment.slotName);
                if (slot == null)
                {
                    continue;
                }

                selections.Add(new VertexEditorStage.VertexSelection()
                {
                    slot = slot,
                    vertexIndexOnSlot = adjustment.vertexIndex,
                    WorldPosition = vertexEditorStage.GetWorldPosition(slot, adjustment.vertexIndex),
                    isActive = true,
                    suppressed = false
                });
            }

            vertexEditorStage.SetVertexSelections(selections);
            SceneView.RepaintAll();
            FocusCurrentModifier(modifier);
        }

        private void FocusCurrentModifier(MeshModifier.Modifier modifier)
        {
            if (modifier == null || modifier.adjustments == null || modifier.adjustments.vertexAdjustments == null || vertexEditorStage == null)
            {
                return;
            }

            SceneView sceneView = vertexEditorStage.openedSceneView;
            if (sceneView == null)
            {
                sceneView = SceneView.lastActiveSceneView;
            }
            if (sceneView == null)
            {
                return;
            }

            Vector3 centroid = Vector3.zero;
            int count = 0;
            float maxDistance = 0f;
            List<Vector3> positions = new List<Vector3>();

            for (int i = 0; i < modifier.adjustments.vertexAdjustments.Count; i++)
            {
                VertexAdjustment adjustment = modifier.adjustments.vertexAdjustments[i];
                if (adjustment == null || string.IsNullOrEmpty(adjustment.slotName))
                {
                    continue;
                }

                SlotData slot = FindSlotByModifierSlotKey(adjustment.slotName);
                if (slot == null)
                {
                    continue;
                }

                Vector3 worldPosition = vertexEditorStage.GetWorldPosition(slot, adjustment.vertexIndex);
                positions.Add(worldPosition);
                centroid += worldPosition;
                count++;
            }

            if (count == 0)
            {
                return;
            }

            centroid /= count;
            for (int i = 0; i < positions.Count; i++)
            {
                float distance = Vector3.Distance(centroid, positions[i]);
                if (distance > maxDistance)
                {
                    maxDistance = distance;
                }
            }

            sceneView.pivot = centroid;
            if (maxDistance > 0f)
            {
                sceneView.size = Mathf.Max(maxDistance * 2.5f, 0.05f);
            }
            sceneView.Repaint();
            SceneView.RepaintAll();
        }

        private int AddActiveVerticesToCurrentModifier(MeshModifier.Modifier modifier)
        {
            if (modifier == null || modifier.adjustments == null || vertexEditorStage == null)
            {
                return 0;
            }

            int added = 0;
            List<VertexEditorStage.VertexSelection> selectedVertexes = vertexEditorStage.GetActiveSelectedVertexes();
            for (int i = 0; i < selectedVertexes.Count; i++)
            {
                VertexEditorStage.VertexSelection selection = selectedVertexes[i];
                if (selection == null || selection.slot == null)
                {
                    continue;
                }

                string slotKey = GetModifierSlotKey(selection.slot);
                if (ContainsVertex(modifier, slotKey, selection.vertexIndexOnSlot))
                {
                    continue;
                }

                VertexAdjustment adjustment = CreateVertexAdjustment(selection, modifier.adjustments);
                if (modifier.TemplateAdjustment != null)
                {
                    adjustment.CopyFrom(modifier.TemplateAdjustment);
                }
                adjustment.active = false;
                modifier.adjustments.Add(adjustment);
                added++;
            }

            return added;
        }

        private void ClearCurrentModifier(MeshModifier.Modifier modifier)
        {
            if (modifier == null || modifier.adjustments == null || modifier.adjustments.vertexAdjustments == null)
            {
                return;
            }

            modifier.adjustments.vertexAdjustments.Clear();
        }


        private Vector2 ModifierScrollPos = Vector2.zero;

        private void OpenModifierInspector(int modifierIndex)
        {
            ModifierInspectWindow.ShowWindow(this, modifierIndex);
        }

        private void DrawMeshModifiers()
        {
            EditorGUILayout.LabelField("Vertex-Set Modifiers", centeredLabel);
            EditorGUILayout.HelpBox(
                "Vertex-set modifiers apply one exact adjustment to every Active vertex in the current selection. Use Select or Select Brush in the Scene view to define the set. Recalculate Normals to Reset Modifier creates a normal-rotation baseline and should be run before other mesh adjustments when that workflow is required.",
                MessageType.Info);
            if (GUILayout.Button("Recalculate Normals to Reset Modifier"))
            {
                RegisterUndoSnapshot("Create Reset Normals Modifier", true);
                DoCharacterRebuild(true, false, false);
                // Get normals from "fresh" mesh.
                // Now recalculate normals and tangents.
                // then get the new normals.
                // go through the normals, and extract the rotation from/to.
                List<Vector3> oldNormals = new List<Vector3>(vertexEditorStage.BakedMesh.normals);
                vertexEditorStage.RecalculateNormals();
                List<Vector3> newNormals = new List<Vector3>(vertexEditorStage.BakedMesh.normals);



                var saveSelections = new List<VertexEditorStage.VertexSelection>();
                saveSelections.AddRange(vertexEditorStage.GetVertexSelections());
                MeshModifier.Modifier newMod = new MeshModifier.Modifier();
                newMod.EditorInitialize(typeof(VertexNormalAdjustmentCollection));

                // newMod.EditorInitialize(typeof(VertexResetAdjustmentCollection));
                newMod.ModifierName = FindNameForModifier("Extracted recalculated normals");
                Modifiers.Add(newMod);
                newMod.adjustments = new VertexNormalAdjustmentCollection();
                // newMod.adjustments = new VertexResetAdjustmentCollection();
                AddAllVertexesToCollection(newMod);

                VertexNormalAdjustmentCollection theCollection = (VertexNormalAdjustmentCollection)newMod.adjustments;
                for (int i = 0; i < theCollection.vertexAdjustments.Count; i++)
                {
                    SlotData slot = thisDCA.umaData.umaRecipe.GetSlot(theCollection.vertexAdjustments[i].slotName);
                    if (slot == null)
                    {
                        slot = FindSlotByModifierSlotKey(theCollection.vertexAdjustments[i].slotName);
                    }
                    if (slot == null)
                    {
                        continue;
                    }

                    if (!vertexEditorStage.TryGetVisibleBakedVertexIndex(slot, theCollection.vertexAdjustments[i].vertexIndex, out int vertPos))
                    {
                        continue;
                    }

                    VertexNormalAdjustment var = theCollection.vertexAdjustments[i] as VertexNormalAdjustment;
                    var.rotation = Quaternion.FromToRotation(oldNormals[vertPos], newNormals[vertPos]);
                    //var.initialNormal = normals[vertPos];
                    //var.initialTangent = tangents[vertPos];
                }
                currentModifierIndex = Modifiers.Count - 1;
                ModifierScrollPos.y = 100000;
                vertexEditorStage.SetVertexSelections(saveSelections);
                MarkEditorStateDirty(true);
            }

            EditorGUILayout.LabelField("Adjustment Type");
            int newSelectedType = EditorGUILayout.Popup(selectedType, ModifierTypeNames);
            if (newSelectedType != selectedType)
            {
                RegisterUndoSnapshot("Change Bulk Modifier Type");
                selectedType = newSelectedType;
                MarkEditorStateDirty();
            }

            int activeCount = vertexEditorStage.GetActiveSelectedVertexCount();
            if (activeCount == 0)
            {
                EditorGUILayout.LabelField("No active vertices selected", centeredLabel);
                EditorGUILayout.HelpBox("Select vertices in the Scene view and mark them Active to create a vertex-set modifier.", MessageType.Info);
            }
            else
            {
                if (GUILayout.Button("Create Modifier From Active Vertices"))
                {
                    RegisterUndoSnapshot("Add Bulk Modifier Collection");
                    MeshModifier.Modifier newMod = new MeshModifier.Modifier();
                    newMod.EditorInitialize(ModifierTypes[selectedType]);
                    newMod.ModifierName = FindNameForModifier(newMod.TemplateAdjustment.Name);
                    Modifiers.Add(newMod);
                    AddActiveVertexesToCollection(newMod);
                    currentModifierIndex = Modifiers.Count - 1;
                    ModifierScrollPos.y = 100000;
                    MarkEditorStateDirty();
                }
            }
            if (currentModifierIndex < 0 || currentModifierIndex >= Modifiers.Count)
            {
                return;
            }

            MeshModifier.Modifier currentModifier = Modifiers[currentModifierIndex];
            if (currentModifier == null)
            {
                return;
            }

            // Ensure template state is initialized for the CURRENT modifier, without overwriting its saved adjustments.
            // The previous logic used the global `selectedType`, which can differ from the modifier's actual collection type.
            // That could result in EditorInitialize creating a new collection and implicitly losing the loaded vertices.
            if (currentModifier.adjustments == null)
            {
                // No collection loaded; initialize from the currently selected type as a fallback.
                if (selectedType < 0 || selectedType >= ModifierTypes.Length)
                {
                    return;
                }
                currentModifier.EditorInitialize(ModifierTypes[selectedType]);
            }

            if (currentModifier.TemplateAdjustment == null)
            {
                Type adjustmentType = currentModifier.adjustments.AdjustmentType;
                currentModifier.TemplateAdjustment = adjustmentType != null
                    ? (VertexAdjustment)Activator.CreateInstance(adjustmentType)
                    : null;
            }

            // Keep the UI "Extract Bulk Modifier of Type" dropdown aligned with the current modifier's collection type.
            if (currentModifier.adjustments != null)
            {
                Type currentType = currentModifier.adjustments.GetType();
                for (int t = 0; t < ModifierTypes.Length; t++)
                {
                    if (ModifierTypes[t] == currentType)
                    {
                        selectedType = t;
                        break;
                    }
                }
            }

            if (currentModifier.TemplateAdjustment == null)
            {
                EditorGUILayout.HelpBox("Unable to initialize template adjustment for this modifier.", MessageType.Warning);
                return;
            }
            GUIHelper.BeginVerticalPadded(10, new Color(0.75f, 0.875f, 1f));
            EditorGUILayout.LabelField($"{currentModifier.TemplateAdjustment.Name} {currentModifier.ModifierName}" , centeredLabel);
            EditorGUILayout.LabelField($"{currentModifier.adjustments.vertexAdjustments.Count} vertexes",centeredLabel);
            HandleInteractiveUndoCapture(ref bulkModifierInteractiveUndoArmed, "Edit Bulk Modifier");
            bool changed = currentModifier.TemplateAdjustment.DoGUI();
            // RebuildOnChanges = EditorGUILayout.Toggle("Rebuild on changes", RebuildOnChanges);

            if (changed)
            {
                // update all vertexes on the current modifier
                // with the new values.
                foreach (VertexAdjustment va in currentModifier.adjustments.vertexAdjustments)
                {
                    va.CopyFrom(currentModifier.TemplateAdjustment);
                }
                if (RebuildOnChanges)
                {
                    DoCharacterRebuildWithActiveBulkModifier(currentModifier);
                }
                MarkEditorStateDirty(true);
            }

          /*  if (GUILayout.Button("Rebuild with this adjustment"))
            {
                if (currentModifierIndex < Modifiers.Count)
                {
                    DoCharacterRebuildWithActiveBulkModifier(currentModifier);
                }
            }
            if (GUILayout.Button("Rebuild with all adjustments"))
            {
                DoCharacterRebuildWithCurrentBulkModifiers();
            } */

            GUIHelper.EndVerticalPadded(10);

            if (currentModifierIndex >= 0 && currentModifierIndex < Modifiers.Count)
            {
                // DrawCurrentModifier();
            }

            EditorGUILayout.LabelField("Vertex-Set Modifier Collections", centeredLabel);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(currentModifier == null || currentModifier.adjustments == null))
            {
                if (GUILayout.Button("Edit Current"))
                {
                    RegisterUndoSnapshot("Edit Current Modifier Vertices");
                    EditCurrentModifier(currentModifier);
                    MarkEditorStateDirty();
                }
                if (GUILayout.Button("Focus"))
                {
                    FocusCurrentModifier(currentModifier);
                }
                if (GUILayout.Button("Add to Current"))
                {
                    RegisterUndoSnapshot("Add Active Vertices To Current Modifier");
                    if (AddActiveVerticesToCurrentModifier(currentModifier) > 0)
                    {
                        MarkEditorStateDirty(true);
                        if (RebuildOnChanges)
                        {
                            DoCharacterRebuildWithActiveBulkModifier(currentModifier);
                        }
                    }
                }
                if (GUILayout.Button("Replace Current"))
                {
                    RegisterUndoSnapshot("Replace Current Modifier Vertices");
                    ClearCurrentModifier(currentModifier);
                    AddActiveVerticesToCurrentModifier(currentModifier);
                    MarkEditorStateDirty(true);
                    if (RebuildOnChanges)
                    {
                        DoCharacterRebuildWithActiveBulkModifier(currentModifier);
                    }
                }
                if (GUILayout.Button("Clear Current"))
                {
                    RegisterUndoSnapshot("Clear Current Modifier Vertices");
                    ClearCurrentModifier(currentModifier);
                    MarkEditorStateDirty(true);
                    if (RebuildOnChanges)
                    {
                        DoCharacterRebuildWithActiveBulkModifier(currentModifier);
                    }
                }
            }
            EditorGUILayout.EndHorizontal();

            ModifierScrollPos = EditorGUILayout.BeginScrollView(ModifierScrollPos);
            int deleteMe = -1;
            for (int i = 0; i < Modifiers.Count; i++)
            {
                MeshModifier.Modifier mod = Modifiers[i];
                if (mod == null)
                {
                    GUILayout.Label("<Null>", GUILayout.Width(64));
                    continue;
                }
                if (mod.TemplateAdjustment == null)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("<Null Tmp>", GUILayout.Width(64));
                    GUILayout.Label(mod.ModifierName ?? "<Null Name>", EditorStyles.miniButtonMid, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button("\u0078", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        RegisterUndoSnapshot("Remove Bulk Modifier");
                        deleteMe = i;
                    }
                    GUILayout.EndHorizontal();
                    continue;
                }
                if (mod.ModifierName == null)
                {
                    mod.ModifierName = "Unnamed Modifier";
                }
                GUILayout.BeginHorizontal();
                if (i == currentModifierIndex)
                {
                    GUILayout.Label("(edit)", GUILayout.Width(64));
                }
                else
                {
                    GUILayout.Label(" ", GUILayout.Width(64));
                }

                    if (GUILayout.Button($"{mod.TemplateAdjustment.Name}:{mod.ModifierName}", EditorStyles.miniButtonMid, GUILayout.ExpandWidth(true)))
                    {
                    // todo: Transfer all of these vertexes to the current selection in the vertex editor stage
                    RegisterUndoSnapshot("Select Bulk Modifier");
                        currentModifierIndex = i;
                        MarkEditorStateDirty();
                        Repaint();
                    }
                if (GUILayout.Button("Inspect", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    OpenModifierInspector(i);
                }
                if(GUILayout.Button("\u0078", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    RegisterUndoSnapshot("Remove Bulk Modifier");
                    deleteMe = i;
                }
                GUILayout.EndHorizontal();
                /*
                if (i != currentModifierIndex)
                {
                    //GUIHelper.BeginVerticalPadded(10, new Color(0.7f, 0.8f, 1f));
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Edit", GUILayout.Width(32)))
                    {
                        currentModifierIndex = i;
                    }
                    string type = mod.adjustments.GetType().Name;
                    EditorGUILayout.LabelField($"{i} - {mod.ModifierName}");
                    if (GUILayout.Button("\u0078", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        deleteMe = i;
                    }
                    GUILayout.EndHorizontal();
                    // GUIHelper.EndVerticalPadded(10);
                }
                else
                {
                    DrawCurrentModifier(false);
                } */
            }
            EditorGUILayout.EndScrollView();
            if (deleteMe >= 0)
            {
                Modifiers.RemoveAt(deleteMe);
                if (currentModifierIndex >= Modifiers.Count)
                {
                    currentModifierIndex = Modifiers.Count - 1;
                }
                MarkEditorStateDirty();
            }
        }

        private void DrawCurrentModifier()
        {
            MeshModifier.Modifier mod = Modifiers[currentModifierIndex];
            GUIHelper.BeginVerticalPadded(10, backColor);
            GUILayout.Label("Type: "+ mod.TemplateAdjustment.Name, centeredLabel);
            GUILayout.Label("Vertex count: " + mod.adjustments.Count());
            mod.ModifierName = EditorGUILayout.TextField("Modifier Name", mod.ModifierName);
            mod.DNAName = EditorGUILayout.TextField("DNA Name", mod.DNAName);
            mod.Scale = EditorGUILayout.FloatField("Scale", mod.Scale);
             
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Select Vertexes"))
            {
                vertexEditorStage.SelectVertexes(mod.adjustments);
            }
            if (GUILayout.Button("Edit active"))
            {
                editingCurrent = true;
            }
            if (GUILayout.Button("Delete"))
            {
                Modifiers.RemoveAt(currentModifierIndex);
                if (currentModifierIndex >= Modifiers.Count)
                {
                    currentModifierIndex = Modifiers.Count - 1;
                }
            }
            GUILayout.EndHorizontal();
            // TODO: 
            // Add a way to add and remove vertex adjustments
            // Add a way to edit the vertex adjustments (display the active ones). 
            // Add a button to select all the adjusted vertexes on the character.
            // Add the ability to edit/filter to the "active" vertexes.
            // The currently selected vertex to edit should be selected and flashing or something on the character.
            GUIHelper.EndVerticalPadded(10);
        }

        private class ModifierInspectWindow : EditorWindow
        {
            private MeshModifierEditor owner;
            private int modifierIndex = -1;
            private Vector2 vertexScroll;
            private List<SlotData> addSlots = new List<SlotData>();
            private string[] addSlotNames = new string[0];
            private int addSlotIndex = 0;
            private int addVertexIndex = 0;

            public static void ShowWindow(MeshModifierEditor owner, int modifierIndex)
            {
                ModifierInspectWindow wnd = GetWindow<ModifierInspectWindow>(true, "Modifier Inspector", true);
                wnd.minSize = new Vector2(640, 420);
                wnd.Initialize(owner, modifierIndex);
                wnd.Show();
            }

            private void Initialize(MeshModifierEditor modifierEditor, int index)
            {
                owner = modifierEditor;
                modifierIndex = index;
                RefreshSlotCache();
            }

            private MeshModifier.Modifier GetModifier()
            {
                if (owner == null || owner.Modifiers == null)
                {
                    return null;
                }
                if (modifierIndex < 0 || modifierIndex >= owner.Modifiers.Count)
                {
                    return null;
                }
                return owner.Modifiers[modifierIndex];
            }

            private void RefreshSlotCache()
            {
                addSlots = new List<SlotData>();
                if (owner == null || owner.thisDCA == null || owner.thisDCA.umaData == null || owner.thisDCA.umaData.umaRecipe == null || owner.thisDCA.umaData.umaRecipe.slotDataList == null)
                {
                    addSlotNames = new string[0];
                    addSlotIndex = 0;
                    return;
                }

                foreach (var slot in owner.thisDCA.umaData.umaRecipe.slotDataList)
                {
                    if (slot != null && slot.asset != null && !UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData))
                    {
                        string slotKey = owner.GetModifierSlotKey(slot);
                        bool exists = false;
                        for (int i = 0; i < addSlots.Count; i++)
                        {
                            if (owner.GetModifierSlotKey(addSlots[i]) == slotKey)
                            {
                                exists = true;
                                break;
                            }
                        }
                        if (!exists)
                        {
                            addSlots.Add(slot);
                        }
                    }
                }

                addSlotNames = new string[addSlots.Count];
                for (int i = 0; i < addSlots.Count; i++)
                {
                    addSlotNames[i] = owner.GetModifierSlotKey(addSlots[i]);
                }

                if (addSlotIndex >= addSlotNames.Length)
                {
                    addSlotIndex = Mathf.Max(0, addSlotNames.Length - 1);
                }
            }

            private bool ContainsVertex(MeshModifier.Modifier modifier, string slotName, int vertexIndex)
            {
                string normalizedSlot = owner.NormalizeModifierSlotKey(slotName);
                for (int i = 0; i < modifier.adjustments.vertexAdjustments.Count; i++)
                {
                    VertexAdjustment existing = modifier.adjustments.vertexAdjustments[i];
                    if (existing.slotName == normalizedSlot && existing.vertexIndex == vertexIndex)
                    {
                        return true;
                    }
                }
                return false;
            }

            private bool TryAddVertex(MeshModifier.Modifier modifier, SlotData slot, int vertexIndex)
            {
                if (modifier == null || modifier.adjustments == null || slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData))
                {
                    return false;
                }

                if (vertexIndex < 0 || vertexIndex >= slot.asset.meshData.vertexCount)
                {
                    return false;
                }

                string slotKey = owner.GetModifierSlotKey(slot);
                if (ContainsVertex(modifier, slotKey, vertexIndex))
                {
                    return false;
                }

                VertexAdjustment newAdjustment = modifier.adjustments.Create();
                newAdjustment.slotName = slotKey;
                newAdjustment.vertexIndex = vertexIndex;
                newAdjustment.active = false;
                newAdjustment.Init(slot.asset.meshData);

                if (modifier.TemplateAdjustment != null)
                {
                    newAdjustment.CopyFrom(modifier.TemplateAdjustment);
                }

                modifier.adjustments.Add(newAdjustment);
                return true;
            }

            private void OnGUI()
            {
                MeshModifier.Modifier modifier = GetModifier();
                if (modifier == null)
                {
                    EditorGUILayout.HelpBox("This modifier is no longer available.", MessageType.Info);
                    if (GUILayout.Button("Close"))
                    {
                        Close();
                    }
                    return;
                }

                EditorGUILayout.LabelField($"Modifier: {modifier.ModifierName}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"Type: {(modifier.TemplateAdjustment != null ? modifier.TemplateAdjustment.Name : "Unknown")}");
                EditorGUILayout.LabelField($"Slot: {modifier.SlotName}");
                EditorGUILayout.LabelField($"DNA: {modifier.DNAName}");
                EditorGUILayout.LabelField($"Scale: {modifier.Scale}");
                EditorGUILayout.LabelField($"Keep As Is: {modifier.keepAsIs}");
                EditorGUILayout.LabelField($"Vertex Count: {(modifier.adjustments != null ? modifier.adjustments.vertexAdjustments.Count : 0)}");

                GUILayout.Space(6);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Select Modifier Vertices"))
                {
                    owner.vertexEditorStage.SelectVertexes(modifier.adjustments);
                    SceneView.RepaintAll();
                }

                if (GUILayout.Button("Add Active Scene Selection"))
                {
                    owner.RegisterUndoSnapshot("Inspect Add Active Vertices");
                    int added = 0;
                    var selected = owner.vertexEditorStage.GetActiveSelectedVertexes();
                    for (int i = 0; i < selected.Count; i++)
                    {
                        if (TryAddVertex(modifier, selected[i].slot, selected[i].vertexIndexOnSlot))
                        {
                            added++;
                        }
                    }

                    if (added > 0)
                    {
                        owner.MarkEditorStateDirty(true);
                        if (owner.RebuildOnChanges)
                        {
                            owner.DoCharacterRebuild();
                        }
                        owner.Repaint();
                        Repaint();
                    }
                }
                GUILayout.EndHorizontal();

                RefreshSlotCache();
                GUILayout.Space(4);
                GUILayout.Label("Add Vertex", EditorStyles.boldLabel);
                if (addSlotNames.Length == 0)
                {
                    EditorGUILayout.HelpBox("No valid slots found on this character.", MessageType.Warning);
                }
                else
                {
                    addSlotIndex = EditorGUILayout.Popup("Slot", addSlotIndex, addSlotNames);
                    addVertexIndex = EditorGUILayout.IntField("Vertex Index", addVertexIndex);
                    if (GUILayout.Button("Add Vertex"))
                    {
                        SlotData slot = addSlots[addSlotIndex];
                        owner.RegisterUndoSnapshot("Inspect Add Vertex");
                        if (TryAddVertex(modifier, slot, addVertexIndex))
                        {
                            owner.MarkEditorStateDirty(true);
                            if (owner.RebuildOnChanges)
                            {
                                owner.DoCharacterRebuild();
                            }
                            owner.Repaint();
                        }
                        else
                        {
                            EditorUtility.DisplayDialog("Add Vertex", "Could not add vertex. Verify slot, vertex index range, and duplicate state.", "OK");
                        }
                    }
                }

                GUILayout.Space(8);
                GUILayout.Label("Vertices", EditorStyles.boldLabel);
                vertexScroll = EditorGUILayout.BeginScrollView(vertexScroll);
                int removeIndex = -1;
                if (modifier.adjustments != null)
                {
                    for (int i = 0; i < modifier.adjustments.vertexAdjustments.Count; i++)
                    {
                        VertexAdjustment va = modifier.adjustments.vertexAdjustments[i];
                        if (va == null)
                        {
                            continue;
                        }

                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"{i}: {va.slotName} / {va.vertexIndex}", GUILayout.ExpandWidth(true));
                        if (GUILayout.Button("Delete", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        {
                            removeIndex = i;
                        }
                        GUILayout.EndHorizontal();
                    }
                }
                EditorGUILayout.EndScrollView();

                if (removeIndex >= 0)
                {
                    owner.RegisterUndoSnapshot("Inspect Remove Vertex");
                    modifier.adjustments.vertexAdjustments.RemoveAt(removeIndex);
                    owner.MarkEditorStateDirty(true);
                    if (owner.RebuildOnChanges)
                    {
                        owner.DoCharacterRebuild();
                    }
                    owner.Repaint();
                }
            }
        }

        private void OnDestroy()
        {
            // The window was closed while the Vertex Editor is still open: leaving it closes the
            // editor too, so ask how to save what is not saved (the window cannot stay open now).
            // When the editor is closing already it has asked, and closes this window itself.
            if (vertexEditorStage != null)
            {
                if (!vertexEditorStage.closing)
                {
                    vertexEditorStage.ResolveUnsavedWorkBeforeLeaving(canStay: false);
                }
                vertexEditorStage.hasSaved = true;
                vertexEditorStage.CloseStage();
            }
        }
    }
}
