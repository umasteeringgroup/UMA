using System;
using System.Collections.Generic;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Saving in the Vertex Editor. Every way of saving is in the Save panel of the Vertex Editor
    /// window (the floating window), each with what it writes; the left panel only says what is not
    /// saved yet. Leaving with unsaved work asks how to save it.
    /// </summary>
    /// <remarks>
    /// A save into a slot asset writes the sculpt into that asset, so the sculpt's starting point
    /// moves to what was written (a later save adds only what was sculpted since). Saves that keep
    /// the whole sculpt somewhere else (a Mesh Modifier, a blendshape, a new slot) remember the
    /// sculpt as saved, so leaving does not ask about it again until it changes.
    /// </remarks>
    public partial class VertexEditorStage
    {
        internal enum SaveMethod
        {
            MeshModifier,
            BaseSlot,
            NewSlot,
            Blendshape,
            BlendshapeEdit,
            ColorsToSlot,
            Selection,
        }

        /// <summary>
        /// When set, Save as Mesh Modifier writes everything changed into one Mesh Modifier and offers to add it to
        /// this wardrobe recipe, whichever recipes the changed slots belong to. A recipe applies its modifiers only to
        /// slots the character has, so the changes apply only while the recipe is worn together with them. The Clothes
        /// Designer's Publish and Sculpt Under Layer sets it to the new clothes' recipe, so the clothes worn under them
        /// are pushed in only when both are worn. Null (the default) saves one Mesh Modifier per recipe, as before.
        /// </summary>
        public UMAWardrobeRecipe ModifierRecipe;

        /// <summary>The folder Save as Mesh Modifier opens in; null or missing for the last folder used.</summary>
        public string ModifierFolder;

        /// <summary>The suggested name of the Mesh Modifier (and of the sculpt modifiers in it), as the Save panel's Name.</summary>
        public string SculptModifierName
        {
            get => sculptModifierName;
            set => sculptModifierName = value ?? string.Empty;
        }

        /// <summary>
        /// The trims (zippers, stitching, piping) that Publish and Paint hands to the Overlay Painter with the slot, as
        /// editable path layers. Set by tools that open Sculpt on something they made and know the trims of, such as the
        /// Clothes Designer's Publish and Sculpt. When null, the trims kept with the slot asset are used
        /// (<see cref="UMA.Editors.UMATrimPainting.StoredTrims"/>; the Clothes Designer's bake keeps them). Publish and Paint works without any.
        /// </summary>
        public IReadOnlyList<UMA.Editors.UMATrimPath> PaintTrims;

        /// <summary>The work that no save has kept yet.</summary>
        internal sealed class UnsavedWork
        {
            public readonly List<string> sculptSlots = new List<string>();
            public readonly List<string> paintSlots = new List<string>();
            public bool blendshapeEdit;
            public string blendshapeName;
            public bool advanced;
            public bool selection;

            public bool Any => sculptSlots.Count > 0 || paintSlots.Count > 0 || blendshapeEdit || advanced || selection;

            public string Describe()
            {
                var parts = new List<string>();
                if (blendshapeEdit) parts.Add("changes to the blendshape '" + blendshapeName + "'");
                else if (sculptSlots.Count > 0) parts.Add("sculpt, normals or UVs on " + ListNames(sculptSlots));
                if (paintSlots.Count > 0) parts.Add("vertex colors on " + ListNames(paintSlots));
                if (advanced) parts.Add("Advanced adjustments or vertex-set modifiers");
                if (selection) parts.Add("the vertex selection");
                return parts.Count == 0 ? "Everything is saved." : "Not saved: " + string.Join("; ", parts) + ".";
            }

            private static string ListNames(List<string> names)
            {
                if (names.Count <= 3) return string.Join(", ", names);
                return string.Join(", ", names.GetRange(0, 3)) + " and " + (names.Count - 3) + " more";
            }
        }

        [NonSerialized] private string saveStatusMessage = string.Empty;
        [NonSerialized] private MessageType saveStatusType = MessageType.Info;
        [NonSerialized] private UnityEngine.Object saveStatusAsset;
        [NonSerialized] private UnsavedWork unsavedWorkCache;
        [NonSerialized] private double unsavedWorkNextRefresh;

        private void SetSaveStatus(string message, MessageType type, UnityEngine.Object asset = null)
        {
            saveStatusMessage = message ?? string.Empty;
            saveStatusType = type;
            saveStatusAsset = asset;
            unsavedWorkCache = null;
            sculptChangesUiDirty = true;
            RepaintLinkedEditors();
        }

        // ---- What is not saved --------------------------------------------------

        /// <summary>
        /// What no save has kept yet. Comparing every slot is too slow for every GUI event, so the
        /// answer is reused for half a second unless <paramref name="refresh"/> is set.
        /// </summary>
        internal UnsavedWork GetUnsavedWork(bool refresh = false)
        {
            if (!refresh && unsavedWorkCache != null && EditorApplication.timeSinceStartup < unsavedWorkNextRefresh)
            {
                return unsavedWorkCache;
            }
            var work = new UnsavedWork();
            if (BakedMesh != null)
            {
                BakedMesh.GetVertices(sculptChangeVertices);
                List<Vector3> normals = GetSculptChangeNormals();
                List<Vector2> uvs = GetSculptChangeUVs();
                foreach (SculptSlotEditState state in sculptSlotStates.Values)
                {
                    if (state != null && state.slot != null && IsSculptStateUnsaved(state, sculptChangeVertices, normals, uvs))
                    {
                        work.sculptSlots.Add(state.slot.slotName);
                    }
                }
            }
            work.sculptSlots.Sort(StringComparer.Ordinal);
            if (IsEditingBlendshape)
            {
                work.blendshapeName = editBlendshapeName;
                work.blendshapeEdit = unsavedShapes.Count > 0 || work.sculptSlots.Count > 0;
            }
            if (vertexPaintDirty)
            {
                work.paintSlots.AddRange(vertexPaintDirtySlots);
                if (work.paintSlots.Count == 0) work.paintSlots.Add(vertexPaintSlot != null ? vertexPaintSlot.slotName : "a slot");
                work.paintSlots.Sort(StringComparer.Ordinal);
            }
            work.advanced = modifierEditor != null && modifierEditor.HasUnsavedModifierEdits();
            work.selection = HasUnsavedSelectionChanges();
            unsavedWorkCache = work;
            unsavedWorkNextRefresh = EditorApplication.timeSinceStartup + 0.5;
            return work;
        }

        private bool IsSculptStateUnsaved(SculptSlotEditState state, List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs)
        {
            if (!HasSculptChanges(state, vertices, normals, uvs))
            {
                return false;
            }
            return !state.hasSavedChecksum || SculptStateChecksum(state, vertices, normals, uvs) != state.savedChecksum;
        }

        private static long SculptStateChecksum(SculptSlotEditState state, List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs)
        {
            unchecked
            {
                long hash = (long)14695981039346656037UL;
                int end = Mathf.Min(state.start + state.count, vertices.Count);
                for (int i = state.start; i < end; i++)
                {
                    hash = (hash ^ vertices[i].GetHashCode()) * 1099511628211L;
                }
                if (state.normalsEdited && normals != null)
                {
                    end = Mathf.Min(state.start + state.count, normals.Count);
                    for (int i = state.start; i < end; i++)
                    {
                        hash = (hash ^ normals[i].GetHashCode()) * 1099511628211L;
                    }
                }
                if (state.uvEdited && uvs != null)
                {
                    end = Mathf.Min(state.start + state.count, uvs.Count);
                    for (int i = state.start; i < end; i++)
                    {
                        hash = (hash ^ uvs[i].GetHashCode()) * 1099511628211L;
                    }
                }
                return hash;
            }
        }

        /// <summary>Remembers these slots' sculpt as saved: leaving does not ask about it until it changes.</summary>
        private void MarkSculptStatesSaved(IEnumerable<SculptSlotEditState> states)
        {
            if (BakedMesh == null || states == null)
            {
                return;
            }
            BakedMesh.GetVertices(sculptChangeVertices);
            BakedMesh.GetNormals(sculptChangeNormals);
            BakedMesh.GetUVs(0, sculptChangeUVs);
            foreach (SculptSlotEditState state in states)
            {
                if (state == null) continue;
                state.savedChecksum = SculptStateChecksum(state, sculptChangeVertices, sculptChangeNormals, sculptChangeUVs);
                state.hasSavedChecksum = true;
            }
            unsavedWorkCache = null;
            sculptChangesUiDirty = true;
        }

        /// <summary>
        /// After the sculpt was written into the slot's asset: the slot as it is now is the starting
        /// point, so a later save adds only what is sculpted from here on.
        /// </summary>
        private void RebaseSculptState(SculptSlotEditState state)
        {
            if (state == null || BakedMesh == null || state.start < 0 || state.start + state.count > BakedMesh.vertexCount)
            {
                return;
            }
            Array.Copy(BakedMesh.vertices, state.start, state.originalVertices, 0, state.count);
            Vector3[] normals = BakedMesh.normals;
            if (state.originalNormals != null && normals != null && state.start + state.count <= normals.Length)
            {
                Array.Copy(normals, state.start, state.originalNormals, 0, state.count);
                state.hasOriginalNormals = true;
            }
            state.normalsEdited = false;
            Vector2[] uvs = BakedMesh.uv;
            if (state.originalUVs != null && uvs != null && state.start + state.count <= uvs.Length)
            {
                Array.Copy(uvs, state.start, state.originalUVs, 0, state.count);
            }
            Vector4[] tangents = BakedMesh.tangents;
            if (state.originalTangents != null && tangents != null && state.start + state.count <= tangents.Length)
            {
                Array.Copy(tangents, state.start, state.originalTangents, 0, state.count);
            }
            state.uvEdited = false;
            state.hasSavedChecksum = false;
            unsavedWorkCache = null;
            sculptChangesUiDirty = true;
        }

        /// <summary>Called by the Vertex Editor window after it saved a Mesh Modifier with everything in it.</summary>
        internal void NoteMeshModifierSaved(MeshModifier asset)
        {
            MarkSculptStatesSaved(sculptSlotStates.Values);
            MarkVertexPaintSaved();
            SetSaveStatus("Saved the Mesh Modifier '" + (asset != null ? asset.name : "?") + "'" +
                          (asset != null ? " at " + AssetDatabase.GetAssetPath(asset) : string.Empty) + ".",
                MessageType.Info, asset);
        }

        /// <summary>
        /// Called by the Vertex Editor window after it saved the session as one Mesh Modifier per wardrobe
        /// recipe (and one for slots no recipe has): everything is in them.
        /// </summary>
        internal void NoteMeshModifiersSaved(List<MeshModifier> assets, bool addedToRecipes)
        {
            if (assets == null || assets.Count == 0)
            {
                return;
            }
            if (assets.Count == 1 && !addedToRecipes)
            {
                NoteMeshModifierSaved(assets[0]);
                return;
            }
            MarkSculptStatesSaved(sculptSlotStates.Values);
            MarkVertexPaintSaved();
            var names = new List<string>();
            foreach (MeshModifier asset in assets)
            {
                if (asset != null) names.Add("'" + asset.name + "'");
            }
            SetSaveStatus("Saved the Mesh Modifier" + (names.Count == 1 ? " " : "s ") + string.Join(", ", names) +
                          (addedToRecipes ? " and added each to its wardrobe recipe. The character wears them through the recipes when you leave the editor." : "."),
                MessageType.Info, assets[0]);
        }

        // ---- Save methods -----------------------------------------------------------

        private bool HasMeshModifierContent()
        {
            return HasSculptChanges() || vertexPaintDirty ||
                   (modifierEditor != null && modifierEditor.HasModifierContent());
        }

        /// <summary>
        /// Call after writing a slot asset. The Global Library lets go of what it holds for the slot
        /// and drops the slot's race-baked copies, which were made from the slot as it was, so the next
        /// character build uses the slot as saved. Without this a race with prebaked blendshapes keeps
        /// wearing the old mesh until the Editor restarts.
        /// </summary>
        private static void ReleaseSlotFromLibrary(SlotDataAsset slot)
        {
            // A copy that only exists in memory has nothing behind it to load again.
            if (slot == null || !EditorUtility.IsPersistent(slot))
            {
                return;
            }
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer != null)
            {
                indexer.ReleaseReference(slot);
            }
        }

        /// <summary>Whether a way of saving can be used now, and if not, why.</summary>
        internal bool CanSave(SaveMethod method, out string reason)
        {
            reason = null;
            switch (method)
            {
                case SaveMethod.MeshModifier:
                    if (modifierEditor == null) { reason = "The Vertex Editor window is not open."; return false; }
                    if (!HasMeshModifierContent()) { reason = "Nothing to save yet."; return false; }
                    return true;

                case SaveMethod.BaseSlot:
                case SaveMethod.NewSlot:
                    if (IsEditingBlendshape) { reason = "A blendshape is loaded: its strokes are saved to the blendshape."; return false; }
                    // Outside Sculpt nothing keeps the sculpt session in step with the Slots panel, and
                    // these saves work on its slot.
                    EnsureSculptSession();
                    if (IsSculptMultiSlotMode) { reason = "Solo one slot in the Slots panel (S): this saves one slot."; return false; }
                    if (activeSculptState == null || sculptSlot == null || !HasSculptChanges(activeSculptState))
                    {
                        reason = sculptSlot != null ? "Nothing has been sculpted on '" + sculptSlot.slotName + "'." : "No slot is editable.";
                        return false;
                    }
                    if (method == SaveMethod.NewSlot && string.IsNullOrWhiteSpace(sculptNewSlotName)) { reason = "Enter a name for the new slot."; return false; }
                    return true;

                case SaveMethod.Blendshape:
                    if (string.IsNullOrWhiteSpace(sculptBlendshapeName)) { reason = "Enter a blendshape name."; return false; }
                    if (!HasSculptChanges()) { reason = "Nothing has been sculpted."; return false; }
                    if (!HasSculptPositionChanges()) { reason = "No vertex has moved. A blendshape holds movement, not UV or normal changes."; return false; }
                    return true;

                case SaveMethod.BlendshapeEdit:
                    if (!IsEditingBlendshape) { reason = "No blendshape is loaded (Edit Blendshape, in Sculpt)."; return false; }
                    if (!HasBlendshapeEditChanges()) { reason = "Nothing has changed since '" + editBlendshapeName + "' was loaded or saved."; return false; }
                    return true;

                case SaveMethod.ColorsToSlot:
                    if (!vertexPaintDirty) { reason = "No vertex colors have been painted."; return false; }
                    if (IsVertexPaintAllSlotsMode || vertexPaintSlot == null) { reason = "Solo the painted slot in the Slots panel (S): this saves one slot."; return false; }
                    if (!vertexPaintDirtySlots.Contains(GetVertexPaintSlotKey())) { reason = "'" + vertexPaintSlot.slotName + "' has no unsaved colors; solo the painted slot."; return false; }
                    return true;

                case SaveMethod.Selection:
                    if (SelectedVertexes == null || SelectedVertexes.Count == 0) { reason = "No vertices are selected."; return false; }
                    return true;
            }
            return false;
        }

        /// <summary>Runs one way of saving. Returns true when something was saved.</summary>
        internal bool RunSave(SaveMethod method)
        {
            if (!CanSave(method, out string reason))
            {
                SetSaveStatus(reason, MessageType.Warning);
                return false;
            }
            EndSculptStroke(true);
            EndVertexPaintStroke(true);
            bool saved;
            // What is saved is for the character's own pose: a pose set with the Pose tool is put aside meanwhile.
            using (SuspendStagePose())
            {
                saved = RunSaveInOwnPose(method);
            }
            unsavedWorkCache = null;
            RepaintLinkedEditors();
            SceneView.RepaintAll();
            return saved;
        }

        private bool RunSaveInOwnPose(SaveMethod method)
        {
            bool saved;
            switch (method)
            {
                case SaveMethod.MeshModifier: saved = SaveSculptModifier(); break;
                case SaveMethod.BaseSlot: saved = SaveSculptToBaseSlot(); break;
                case SaveMethod.NewSlot:
                    IReadOnlyList<UMA.Editors.UMATrimPath> trims = TrimsForPainter();
                    saved = SaveSculptToNewSlot();
                    // A copy with the same UVs: it keeps the trims, for Publish and Paint on it later.
                    if (saved && saveStatusAsset is SlotDataAsset newSlot) UMA.Editors.UMATrimPainting.StoreTrims(newSlot, trims);
                    break;
                case SaveMethod.Blendshape:
                    saved = SaveSculptAsBlendshape();
                    SetSaveStatus(sculptBlendshapeStatusMessage, sculptBlendshapeStatusType);
                    break;
                case SaveMethod.BlendshapeEdit:
                    saved = SaveBlendshapeEdit() > 0;
                    SetSaveStatus(blendshapeEditStatus, saved ? MessageType.Info : MessageType.Warning);
                    break;
                case SaveMethod.ColorsToSlot: saved = SaveVertexPaintToSlotDataAsset(); break;
                case SaveMethod.Selection:
                    saved = TrySaveSelectionsForClose();
                    if (saved) SetSaveStatus("Saved the vertex selection.", MessageType.Info);
                    break;
                default: saved = false; break;
            }
            return saved;
        }

        // A shorthand used by "Export all blendshapes from all slots" button
        public bool RunMeshModifierSaveWithBlendShapeName(string blendShapeName) {
            sculptModifierName = blendShapeName;
            return RunSave(SaveMethod.MeshModifier);
        }

        private bool SaveSculptModifier()
        {
            if (modifierEditor == null)
            {
                EditorUtility.DisplayDialog("Save as Mesh Modifier", "The Vertex Editor window is not available.", "OK");
                return false;
            }
            string defaultName = !string.IsNullOrWhiteSpace(sculptModifierName) && HasSculptChanges() ? sculptModifierName
                : !string.IsNullOrWhiteSpace(vertexPaintModifierName) && vertexPaintDirty ? vertexPaintModifierName
                : !string.IsNullOrWhiteSpace(sculptModifierName) ? sculptModifierName
                : "MeshModifier";
            return modifierEditor.SaveToAsset(defaultName, "Save as Mesh Modifier");
        }

        // ---- Publish and Paint ----------------------------------------------------------

        /// <summary>Whether Publish and Paint can run now, and if not, why.</summary>
        internal bool CanPublishAndPaint(out string reason)
        {
            reason = null;
            if (UMA.Editors.UMATrimPainting.Painter == null) { reason = "The Overlay Painter is not installed: install it from Welcome to UMA > Plugins."; return false; }
            if (IsEditingBlendshape) { reason = "A blendshape is loaded: save its strokes to the blendshape first."; return false; }
            EnsureSculptSession();
            if (IsSculptMultiSlotMode || sculptSlot == null || sculptSlot.asset == null) { reason = "Solo one slot in the Slots panel (S): this paints one slot."; return false; }
            return true;
        }

        /// <summary>
        /// Publish and Paint: writes the sculpt of the one editable slot into its slot asset (as Save to Base Slot, which asks
        /// first; nothing is written when nothing was sculpted), then, on the next editor update, closes the Vertex Editor and
        /// opens the Overlay Painter on that slot, drawn with the overlay the character wears it with, and with
        /// <see cref="PaintTrims"/> as editable path layers. Other unsaved work is asked about as the editor closes, as usual.
        /// Returns false, with the reason in the save status, when it stays.
        /// </summary>
        internal bool PublishAndPaint()
        {
            if (!CanPublishAndPaint(out string reason))
            {
                SetSaveStatus(reason, MessageType.Warning);
                return false;
            }
            EndSculptStroke(true);
            EndVertexPaintStroke(true);
            SlotDataAsset slot;
            if (activeSculptState != null && HasSculptChanges(activeSculptState))
            {
                bool wrote;
                using (SuspendStagePose())
                {
                    wrote = SaveSculptToBaseSlot();
                }
                if (!wrote)
                {
                    return false;
                }
                // Save to Base Slot names what it wrote: the slot asset in the project, behind a race-baked copy.
                slot = saveStatusAsset as SlotDataAsset;
            }
            else
            {
                slot = ProjectSlotAsset(sculptSlot.asset);
            }
            if (slot == null)
            {
                SetSaveStatus("'" + sculptSlot.asset.slotName + "' is not a slot asset in the project, so the Overlay Painter cannot open it.", MessageType.Warning);
                return false;
            }
            OverlayData overlayData = sculptSlot.OverlayCount > 0 ? sculptSlot.GetOverlay(0) : null;
            OverlayDataAsset overlay = overlayData != null ? overlayData.asset : null;
            IReadOnlyList<UMA.Editors.UMATrimPath> trims = PaintTrims ?? UMA.Editors.UMATrimPainting.StoredTrims(slot) ?? new List<UMA.Editors.UMATrimPath>();
            EditorApplication.CallbackFunction once = null;
            once = () =>
            {
                EditorApplication.update -= once;
                OpenOverlayPainterAfterSculpt(slot, overlay, trims);
            };
            EditorApplication.update += once;
            return true;
        }

        /// <summary>
        /// Closes the open Vertex Editor and opens the Overlay Painter on the slot. False, with the reason in
        /// <paramref name="message"/>, when the editor stayed open or the painter could not open the slot.
        /// </summary>
        public static bool OpenOverlayPainterAfterSculpt(SlotDataAsset slot, OverlayDataAsset overlay, IReadOnlyList<UMA.Editors.UMATrimPath> trims, out string message)
        {
            message = null;
            UMA.Editors.IUMATrimPainter painter = UMA.Editors.UMATrimPainting.Painter;
            if (painter == null) { message = "The Overlay Painter is not installed."; return false; }
            if (slot == null) { message = "There is no slot to paint."; return false; }
            if (!CloseOpenVertexEditor()) { message = "The Vertex Editor was kept open."; return false; }
            return painter.PaintTrims(slot, overlay, trims ?? new List<UMA.Editors.UMATrimPath>(), out message);
        }

        private static void OpenOverlayPainterAfterSculpt(SlotDataAsset slot, OverlayDataAsset overlay, IReadOnlyList<UMA.Editors.UMATrimPath> trims)
        {
            bool opened = OpenOverlayPainterAfterSculpt(slot, overlay, trims, out string message);
            if (!opened)
            {
                // Kept open by the artist's own choice: nothing to report.
                if (UnityEditor.SceneManagement.StageUtility.GetCurrentStage() is VertexEditorStage) return;
                EditorUtility.DisplayDialog("Publish and Paint", "The slot was saved, but the Overlay Painter could not open it: " + message, "OK");
            }
            else if (!string.IsNullOrEmpty(message))
            {
                Debug.LogWarning("[UMA] Publish and Paint: " + message);
            }
        }

        /// <summary>
        /// The slot asset in the project for a slot the character wears: the slot itself when it is an asset, otherwise the
        /// Global Library's slot of that name (a race-baked copy is named after its base slot plus "_baked_" and the race).
        /// </summary>
        private static SlotDataAsset ProjectSlotAsset(SlotDataAsset worn)
        {
            if (worn == null) return null;
            if (EditorUtility.IsPersistent(worn)) return worn;
            string name = worn.slotName ?? string.Empty;
            int baked = name.IndexOf("_baked_", StringComparison.Ordinal);
            if (baked > 0) name = name.Substring(0, baked);
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            SlotDataAsset found = indexer != null ? indexer.GetAsset<SlotDataAsset>(name) : null;
            return found != null && EditorUtility.IsPersistent(found) ? found : null;
        }

        // The slot whose kept trims were last looked up, and what was found: the left panel asks every repaint.
        private SlotDataAsset storedTrimsWorn;
        private List<UMA.Editors.UMATrimPath> storedTrims;

        /// <summary>
        /// The trims Publish and Paint hands over for the one editable slot: <see cref="PaintTrims"/> when a tool handed
        /// some over, otherwise those kept with the slot asset (<see cref="UMA.Editors.UMATrimPainting.StoredTrims"/>), or null.
        /// </summary>
        private IReadOnlyList<UMA.Editors.UMATrimPath> TrimsForPainter()
        {
            if (PaintTrims != null) return PaintTrims;
            SlotDataAsset worn = sculptSlot != null ? sculptSlot.asset : null;
            if (worn == null) return null;
            if (!ReferenceEquals(worn, storedTrimsWorn))
            {
                storedTrimsWorn = worn;
                storedTrims = UMA.Editors.UMATrimPainting.StoredTrims(ProjectSlotAsset(worn));
            }
            return storedTrims;
        }

        // ---- The Save panel (drawn in the Vertex Editor window) -----------------------

        private static GUIStyle saveTitleStyle;

        /// <summary>Starts the help of the saves that need exactly one editable (soloed) slot.</summary>
        private const string SoloSlotsOnly = "Available for solo slots only. ";

        private const string PublishAndPaintHelp =
            "Writes the sculpt into the slot's asset (as Save to Base Slot; nothing is written when nothing was sculpted), then closes the Vertex Editor " +
            "and opens the slot in the Overlay Painter to texture it. Clothes from the Clothes Designer bring their trims (zippers, stitching, piping, hems) as editable path layers.";

        /// <summary>Every way of saving, each with what it writes. Drawn by the Vertex Editor window.</summary>
        internal void DrawSavePanel()
        {
            if (saveTitleStyle == null)
            {
                saveTitleStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft };
            }
            UnsavedWork work = GetUnsavedWork();
            EditorGUILayout.HelpBox(work.Describe(), work.Any ? MessageType.Warning : MessageType.None);
            if (ModifierRecipe != null)
            {
                EditorGUILayout.HelpBox("Save as Mesh Modifier writes one Mesh Modifier and offers to add it to '" + ModifierRecipe.name +
                    "', so the changes apply only on characters that wear it together with the slots you changed.", MessageType.Info);
            }
            if (!string.IsNullOrEmpty(saveStatusMessage))
            {
                GUILayout.BeginHorizontal();
                EditorGUILayout.HelpBox(saveStatusMessage, saveStatusType);
                if (saveStatusAsset != null && GUILayout.Button(new GUIContent("Show", "Show the saved asset in the Project window."), GUILayout.Width(44f), GUILayout.Height(38f)))
                {
                    EditorGUIUtility.PingObject(saveStatusAsset);
                }
                GUILayout.EndHorizontal();
            }

            if (UMA.Editors.UMATrimPainting.Painter != null)
            {
                GUILayout.Space(6f);
                GUILayout.Label("Publish and Paint", saveTitleStyle);
                EditorGUILayout.HelpBox(SoloSlotsOnly + PublishAndPaintHelp, MessageType.None);
                bool canPaint = CanPublishAndPaint(out string paintReason);
                using (new EditorGUI.DisabledScope(!canPaint))
                {
                    if (GUILayout.Button("Publish and Paint"))
                    {
                        PublishAndPaint();
                        GUIUtility.ExitGUI();
                    }
                }
                if (!canPaint && !string.IsNullOrEmpty(paintReason))
                {
                    EditorGUILayout.LabelField(paintReason, EditorStyles.wordWrappedMiniLabel);
                }
            }

            DrawSaveEntry(
                "Save as Mesh Modifier",
                "Writes a MeshModifier asset with everything changed in this session: sculpted positions, changed normals and UVs, painted vertex colors, and the Advanced adjustments and vertex-set modifiers. " +
                "It covers every slot you changed, also slots you have since locked. When the changed slots belong to wardrobe recipes the character wears, there is one Mesh Modifier per recipe " +
                "(named after the file you choose, plus the recipe's name), and you are asked whether to add each to its recipe. Slots no wardrobe recipe has (the body) go in the file you choose.",
                SaveMethod.MeshModifier, "Save as Mesh Modifier...",
                () =>
                {
                    sculptModifierName = EditorGUILayout.TextField(
                        new GUIContent("Name", "The asset's suggested name, and the name of the sculpt modifiers in it."), sculptModifierName);
                    if (vertexPaintDirty)
                    {
                        vertexPaintModifierName = EditorGUILayout.TextField(
                            new GUIContent("Paint Name", "The name of the vertex color modifier in the asset."), vertexPaintModifierName);
                    }
                });

            if (IsEditingBlendshape)
            {
                DrawSaveEntry(
                    "Save to '" + editBlendshapeName + "'",
                    "Adds the strokes made since the blendshape was loaded (or last saved) to it, on every slot they touched, with normal and tangent changes worked out again. " +
                    "A slot that did not have the shape gets it. The slot assets are changed; Undo puts them back.",
                    SaveMethod.BlendshapeEdit, "Save to '" + editBlendshapeName + "'");
            }

            DrawSaveEntry(
                "Save to Base Slot",
                SoloSlotsOnly + "Writes the sculpt (positions, normals and UVs) of the one editable slot into its SlotDataAsset in the project: the base slot behind a race-baked copy, the original behind a slot worn through legacy rig conversion. " +
                "Every character wearing the slot changes. Undo puts it back. The editor stays open; later saves add only what you sculpt after this.",
                SaveMethod.BaseSlot, "Save to Base Slot");

            DrawSaveEntry(
                "Save as New Slot",
                SoloSlotsOnly + "Creates a new SlotDataAsset: a copy of the one editable slot, as the character wears it, with the sculpt. The original slot is not changed. Add the new slot to a recipe to use it.",
                SaveMethod.NewSlot, "Save as New Slot...",
                () => sculptNewSlotName = EditorGUILayout.TextField(new GUIContent("New Slot Name", "The new slot's name and suggested file name."), sculptNewSlotName));

            DrawSaveEntry(
                "Save as Blendshape",
                "Adds the sculpt as a blendshape at 100% on every slot asset it changed, or replaces a blendshape of that name. The rest shape of the slots is not changed. " +
                "A blendshape holds movement only: UV changes are not in it. " +
                "Regenerate the character to dial the blendshape in.",
                SaveMethod.Blendshape, "Save as Blendshape",
                () => sculptBlendshapeName = EditorGUILayout.TextField(new GUIContent("Blendshape Name", "The blendshape to add or replace."), sculptBlendshapeName));

            DrawSaveEntry(
                "Save Vertex Colors to Slot",
                SoloSlotsOnly + "Writes the painted vertex colors of the one editable slot (including Hair Root to Tip) into its SlotDataAsset. Positions and other mesh data are not changed. " +
                "The colors are then taken out of this session's Mesh Modifier, so they are not applied twice.",
                SaveMethod.ColorsToSlot, "Save Vertex Colors to Slot");

            DrawSaveEntry(
                "Save Vertex Selection",
                "Writes the selected vertices (Advanced) to a JSON file, to load again later with Load in the Advanced panel. Nothing in the project changes.",
                SaveMethod.Selection, "Save Vertex Selection...");
        }

        private void DrawSaveEntry(string title, string help, SaveMethod method, string buttonLabel, Action drawFields = null)
        {
            GUILayout.Space(6f);
            GUILayout.Label(title, saveTitleStyle);
            EditorGUILayout.HelpBox(help, MessageType.None);
            drawFields?.Invoke();
            bool can = CanSave(method, out string reason);
            using (new EditorGUI.DisabledScope(!can))
            {
                if (GUILayout.Button(buttonLabel))
                {
                    RunSave(method);
                    GUIUtility.ExitGUI();
                }
            }
            if (!can && !string.IsNullOrEmpty(reason))
            {
                EditorGUILayout.LabelField(reason, EditorStyles.wordWrappedMiniLabel);
            }
        }

        /// <summary>
        /// The left panel's last line: what is not saved, and a button to the Save panel. The saves
        /// themselves are all in the Vertex Editor window.
        /// </summary>
        private void DrawSaveStatusBar()
        {
            GUILayout.Space(2f);
            UnsavedWork work = GetUnsavedWork();
            GUILayout.BeginHorizontal();
            GUILayout.Label(
                new GUIContent(work.Any ? "Unsaved changes" : "Everything is saved", work.Describe()),
                work.Any ? EditorStyles.boldLabel : EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(modifierEditor == null))
            {
                if (GUILayout.Button(new GUIContent("Save...", "Open the Save panel in the Vertex Editor window. Every way of saving is there."), GUILayout.Width(70f)))
                {
                    modifierEditor.ShowSavePanel();
                }
            }
            GUILayout.EndHorizontal();
            // Handed over by the Clothes Designer, or a slot with trims kept: the next step is painting, so it is here too.
            if (UMA.Editors.UMATrimPainting.Painter != null && (PaintTrims != null || (!IsSculptMultiSlotMode && TrimsForPainter() != null)))
            {
                bool canPaint = CanPublishAndPaint(out string paintReason);
                using (new EditorGUI.DisabledScope(!canPaint))
                {
                    if (GUILayout.Button(new GUIContent("Publish and Paint", canPaint ? PublishAndPaintHelp : paintReason)))
                    {
                        PublishAndPaint();
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        // ---- Leaving --------------------------------------------------------------------

        /// <summary>
        /// Asks how to save the work that is not saved yet, until it is all saved or the user chooses to
        /// leave without saving. Returns false when the user chose to stay.
        /// </summary>
        internal bool ResolveUnsavedWorkBeforeLeaving(bool canStay)
        {
            EndSculptStroke(true);
            EndVertexPaintStroke(true);
            if (!ResolveWorkflowUnsavedWork(canStay))
            {
                return false;
            }
            for (int round = 0; round < 12; round++)
            {
                UnsavedWork work = GetUnsavedWork(true);
                if (!work.Any)
                {
                    return true;
                }
                List<VertexEditorLeaveDialog.Option> options = BuildLeaveOptions(work);
                int choice = VertexEditorLeaveDialog.Ask(work.Describe(), options, canStay);
                if (choice == VertexEditorLeaveDialog.Stay)
                {
                    return false;
                }
                if (choice == VertexEditorLeaveDialog.LeaveWithoutSaving)
                {
                    return true;
                }
                // Whatever the save did, ask again about what is left.
                RunSave((SaveMethod)choice);
            }
            return true;
        }

        /// <summary>The ways of saving that fit the unsaved work, for the leave dialog.</summary>
        internal List<VertexEditorLeaveDialog.Option> BuildLeaveOptions(UnsavedWork work)
        {
            var options = new List<VertexEditorLeaveDialog.Option>();
            void Add(SaveMethod method, string label, string help)
            {
                bool can = CanSave(method, out string reason);
                options.Add(new VertexEditorLeaveDialog.Option { id = (int)method, label = label, help = help, enabled = can, reason = reason });
            }
            if (work.blendshapeEdit)
            {
                Add(SaveMethod.BlendshapeEdit, "Save to '" + work.blendshapeName + "'", "Add the strokes to the loaded blendshape on the slot assets.");
            }
            if (work.sculptSlots.Count > 0 || work.paintSlots.Count > 0 || work.advanced)
            {
                Add(SaveMethod.MeshModifier, "Save as Mesh Modifier...", "MeshModifier assets, one per wardrobe recipe whose slots changed, which can be added to those recipes. The slots are not changed.");
            }
            if (work.sculptSlots.Count > 0 && !work.blendshapeEdit)
            {
                Add(SaveMethod.BaseSlot, "Save to Base Slot", "Write the sculpt into the soloed slot's SlotDataAsset.");
                Add(SaveMethod.NewSlot, "Save as New Slot ('" + sculptNewSlotName + "')...", "A copy of the soloed slot with the sculpt.");
                Add(SaveMethod.Blendshape, "Save as Blendshape ('" + sculptBlendshapeName + "')", "The sculpt as a blendshape on the slots it changed.");
            }
            if (work.paintSlots.Count > 0)
            {
                Add(SaveMethod.ColorsToSlot, "Save Vertex Colors to Slot", "Write the painted colors into the soloed slot's SlotDataAsset.");
            }
            if (work.selection)
            {
                Add(SaveMethod.Selection, "Save Vertex Selection...", "The selected vertices, to a JSON file.");
            }
            return options;
        }
    }
}
