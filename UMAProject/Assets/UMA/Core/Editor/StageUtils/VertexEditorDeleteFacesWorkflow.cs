using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace UMA.Editors
{
    /// <summary>
    /// The Vertex Editor's Delete Faces workflow: click faces of a slot to select them, then delete them from
    /// the slot. It is for cleaning up a mesh, for example a hair card whose UVs collapsed when the source was
    /// decimated and that now draws as a wide flat ribbon.
    /// </summary>
    /// <remarks>
    /// Only slots whose Edit box is ticked in the Slots panel can be picked. Deleting writes the slot asset at
    /// once (the character is rebuilt from the asset, so there is no unsaved state to keep), after asking.
    /// Restore Deleted Faces puts every slot changed since the Vertex Editor was opened back as it was.
    /// Vertices are never removed: see <see cref="UMASlotFaceRemoval"/>.
    /// </remarks>
    [InitializeOnLoad]
    public sealed class VertexEditorDeleteFacesWorkflow : VertexEditorWorkflow
    {
        /// <summary>The id to give <c>VertexEditorStage.ActivateWorkflow</c>.</summary>
        public const string WorkflowId = "uma.deletefaces";

        private static readonly VertexEditorDeleteFacesWorkflow instance = new VertexEditorDeleteFacesWorkflow();
        private static readonly GUIContent toolbarContent = new GUIContent(
            "Delete Faces", "Select faces of a slot by clicking them, and delete them from the slot.");
        private static readonly int controlHash = "UMAVertexEditorDeleteFaces".GetHashCode();
        private static readonly Color selectedFill = new Color(1f, 0.15f, 0.1f, 0.45f);
        private static readonly Color selectedLine = new Color(1f, 0.25f, 0.2f, 1f);
        private static readonly Color hoverLine = new Color(1f, 0.9f, 0.2f, 1f);

        private struct Face
        {
            public int a, b, c;        // vertices of the character's mesh
            public string assetPath;   // the slot asset in the project
            public string slotName;
            public int submesh;        // submesh of the slot
            public int face;           // face number in that submesh's LOD 0
        }

        private readonly List<Face> faces = new List<Face>();
        private readonly HashSet<int> selection = new HashSet<int>();
        private readonly Dictionary<string, UMASlotFaceRemoval.SubmeshBackup[]> backups =
            new Dictionary<string, UMASlotFaceRemoval.SubmeshBackup[]>();
        private readonly StringBuilder signatureBuilder = new StringBuilder();
        private Vector3[] vertices;
        private VertexEditorStage pickStage;
        private string pickSignature;
        private bool pickDirty = true;
        private int hover = -1;
        private int slotsNotInProject;
        private string status;
        private MessageType statusType = MessageType.Info;

        static VertexEditorDeleteFacesWorkflow()
        {
            VertexEditorWorkflows.Register(instance);
        }

        public static VertexEditorDeleteFacesWorkflow Instance => instance;

        public override string Id => WorkflowId;
        public override GUIContent ToolbarContent => toolbarContent;
        public override int Order => 50;

        /// <summary>How many faces are selected.</summary>
        public int SelectedCount => selection.Count;

        /// <summary>How many faces can be picked: those of the slots ticked for Edit.</summary>
        public int PickableCount => faces.Count;

        /// <summary>True when faces were deleted since the stage opened and can be put back.</summary>
        public bool CanRestore => backups.Count > 0;

        public override void OnActivate(VertexEditorStage stage)
        {
            selection.Clear();
            hover = -1;
            pickDirty = true;
            status = null;
        }

        public override void OnDeactivate(VertexEditorStage stage)
        {
            selection.Clear();
            hover = -1;
        }

        public override void OnCharacterRebuilt(VertexEditorStage stage)
        {
            selection.Clear();
            hover = -1;
            pickDirty = true;
        }

        public override void OnStageClosing(VertexEditorStage stage)
        {
            selection.Clear();
            faces.Clear();
            backups.Clear();
            vertices = null;
            pickStage = null;
            pickSignature = null;
            pickDirty = true;
            hover = -1;
            status = null;
        }

        // ---- Picking ----------------------------------------------------------------------------

        // The slots that can be picked, as text: when it changes (an Edit box, a hidden slot) the faces are read again.
        private string EditableSignature(VertexEditorStage stage)
        {
            signatureBuilder.Length = 0;
            var character = stage.Character;
            if (character == null || character.umaData == null || character.umaData.umaRecipe == null)
            {
                return string.Empty;
            }
            SlotData[] slots = character.umaData.umaRecipe.slotDataList;
            if (slots == null)
            {
                return string.Empty;
            }
            for (int i = 0; i < slots.Length; i++)
            {
                if (stage.IsSlotEditableByWorkflow(slots[i]))
                {
                    signatureBuilder.Append(slots[i].slotName).Append('|');
                }
            }
            return signatureBuilder.ToString();
        }

        /// <summary>Reads the faces that can be picked from the stage's character. Clears the selection.</summary>
        public void RefreshFaces(VertexEditorStage stage)
        {
            faces.Clear();
            selection.Clear();
            hover = -1;
            vertices = null;
            slotsNotInProject = 0;
            pickStage = stage;
            pickDirty = false;
            pickSignature = stage != null ? EditableSignature(stage) : null;
            if (stage == null)
            {
                return;
            }

            var character = stage.Character;
            SkinnedMeshRenderer renderer = stage.CharacterRenderer;
            if (character == null || character.umaData == null || character.umaData.umaRecipe == null ||
                renderer == null || renderer.sharedMesh == null)
            {
                return;
            }

            // The stage draws its own copy of the body; it has the vertices of the character's mesh, one for one.
            Vector3[] local;
            Matrix4x4 toWorld;
            if (stage.BakedMesh != null && stage.VertexObject != null && stage.BakedMesh.vertexCount == renderer.sharedMesh.vertexCount)
            {
                local = stage.BakedMesh.vertices;
                toWorld = stage.VertexObject.transform.localToWorldMatrix;
            }
            else
            {
                var baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                renderer.BakeMesh(baked, true);
                local = baked.vertices;
                toWorld = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);
                Object.DestroyImmediate(baked);
            }
            vertices = new Vector3[local.Length];
            for (int i = 0; i < local.Length; i++)
            {
                vertices[i] = toWorld.MultiplyPoint3x4(local[i]);
            }

            SlotData[] slots = character.umaData.umaRecipe.slotDataList;
            if (slots == null)
            {
                return;
            }
            for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
            {
                SlotData slot = slots[slotIndex];
                if (!stage.IsSlotEditableByWorkflow(slot))
                {
                    continue;
                }
                // A race with prebaked shapes wears a copy of the slot; the faces are deleted from the slot asset.
                SlotDataAsset project = VertexEditorStage.ProjectSlotAsset(slot.asset);
                string path = project != null ? AssetDatabase.GetAssetPath(project) : null;
                if (string.IsNullOrEmpty(path) || UMAMeshData.IsNullOrEmptyMeshData(project.meshData) ||
                    project.meshData.submeshes == null ||
                    project.meshData.vertexCount != slot.asset.meshData.vertexCount)
                {
                    slotsNotInProject++;
                    continue;
                }
                int offset = slot.vertexOffset;
                int vertexCount = project.meshData.vertexCount;
                if (offset < 0 || offset + vertexCount > vertices.Length)
                {
                    continue;
                }
                for (int submesh = 0; submesh < project.meshData.submeshes.Length; submesh++)
                {
                    SubMeshTriangles triangles = project.meshData.submeshes[submesh];
                    int[] lod0 = triangles != null ? triangles.getManagedTriangles(0) : null;
                    if (lod0 == null)
                    {
                        continue;
                    }
                    for (int i = 0; i + 2 < lod0.Length; i += 3)
                    {
                        int a = lod0[i], b = lod0[i + 1], c = lod0[i + 2];
                        if (a < 0 || b < 0 || c < 0 || a >= vertexCount || b >= vertexCount || c >= vertexCount)
                        {
                            continue;
                        }
                        faces.Add(new Face
                        {
                            a = offset + a,
                            b = offset + b,
                            c = offset + c,
                            assetPath = path,
                            slotName = project.slotName,
                            submesh = submesh,
                            face = i / 3,
                        });
                    }
                }
            }
        }

        private void EnsureFaces(VertexEditorStage stage)
        {
            if (pickDirty || pickStage != stage || vertices == null || pickSignature != EditableSignature(stage))
            {
                RefreshFaces(stage);
            }
        }

        /// <summary>The face a ray hits first, front or back, or -1.</summary>
        public int Pick(Ray ray)
        {
            if (vertices == null)
            {
                return -1;
            }
            int best = -1;
            float bestDistance = float.MaxValue;
            Vector3 origin = ray.origin;
            Vector3 direction = ray.direction;
            for (int i = 0; i < faces.Count; i++)
            {
                Face f = faces[i];
                Vector3 v0 = vertices[f.a];
                Vector3 edge1 = vertices[f.b] - v0;
                Vector3 edge2 = vertices[f.c] - v0;
                Vector3 p = Vector3.Cross(direction, edge2);
                float det = Vector3.Dot(edge1, p);
                if (det > -1e-12f && det < 1e-12f)
                {
                    continue;
                }
                float inv = 1f / det;
                Vector3 t = origin - v0;
                float u = Vector3.Dot(t, p) * inv;
                if (u < 0f || u > 1f)
                {
                    continue;
                }
                Vector3 q = Vector3.Cross(t, edge1);
                float v = Vector3.Dot(direction, q) * inv;
                if (v < 0f || u + v > 1f)
                {
                    continue;
                }
                float distance = Vector3.Dot(edge2, q) * inv;
                if (distance > 0f && distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Selects a pickable face, or takes it out of the selection.</summary>
        public void SetSelected(int pickableFace, bool selected)
        {
            if (pickableFace < 0 || pickableFace >= faces.Count)
            {
                return;
            }
            if (selected)
            {
                selection.Add(pickableFace);
            }
            else
            {
                selection.Remove(pickableFace);
            }
        }

        /// <summary>
        /// Selects the pickable face of a slot by its place in the slot: submesh and LOD 0 face number.
        /// </summary>
        /// <returns>False when the slot has no such face or cannot be picked.</returns>
        public bool SelectSlotFace(string slotName, int submesh, int face)
        {
            for (int i = 0; i < faces.Count; i++)
            {
                if (faces[i].face == face && faces[i].submesh == submesh && faces[i].slotName == slotName)
                {
                    selection.Add(i);
                    return true;
                }
            }
            return false;
        }

        // ---- Scene view -------------------------------------------------------------------------

        public override void OnSceneGUI(VertexEditorStage stage, SceneView sceneView, bool pointerOverPanel)
        {
            Event e = Event.current;
            int controlId = GUIUtility.GetControlID(controlHash, FocusType.Passive);
            sceneView.wantsMouseMove = true;

            switch (e.type)
            {
                case EventType.Layout:
                    EnsureFaces(stage);
                    // Clicks pick faces; they must not select the objects of the stage.
                    HandleUtility.AddDefaultControl(controlId);
                    break;

                case EventType.MouseMove:
                {
                    int now = pointerOverPanel ? -1 : Pick(HandleUtility.GUIPointToWorldRay(e.mousePosition));
                    if (now != hover)
                    {
                        hover = now;
                        sceneView.Repaint();
                    }
                    break;
                }

                case EventType.MouseDown:
                    if (e.button == 0 && !e.alt && !pointerOverPanel)
                    {
                        EnsureFaces(stage);
                        int hit = Pick(HandleUtility.GUIPointToWorldRay(e.mousePosition));
                        if (hit >= 0)
                        {
                            SetSelected(hit, !selection.Contains(hit));
                            status = null;
                        }
                        e.Use();
                        stage.RepaintEditors();
                    }
                    break;

                case EventType.KeyDown:
                    if ((e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) && selection.Count > 0 &&
                        !pointerOverPanel && !EditorGUIUtility.editingTextField)
                    {
                        e.Use();
                        DeleteSelected(stage, true);
                        GUIUtility.ExitGUI();
                    }
                    break;

                case EventType.Repaint:
                    DrawFaces();
                    break;
            }
        }

        private void DrawFaces()
        {
            if (vertices == null || (selection.Count == 0 && hover < 0))
            {
                return;
            }
            CompareFunction oldTest = Handles.zTest;
            Color oldColor = Handles.color;
            Handles.zTest = CompareFunction.Always;
            foreach (int index in selection)
            {
                if (index < 0 || index >= faces.Count)
                {
                    continue;
                }
                Face f = faces[index];
                Vector3 v0 = vertices[f.a], v1 = vertices[f.b], v2 = vertices[f.c];
                Handles.color = selectedFill;
                Handles.DrawAAConvexPolygon(v0, v1, v2);
                Handles.color = selectedLine;
                Handles.DrawAAPolyLine(2f, v0, v1, v2, v0);
            }
            if (hover >= 0 && hover < faces.Count)
            {
                Face f = faces[hover];
                Vector3 v0 = vertices[f.a], v1 = vertices[f.b], v2 = vertices[f.c];
                Handles.color = hoverLine;
                Handles.DrawAAPolyLine(3f, v0, v1, v2, v0);
            }
            Handles.color = oldColor;
            Handles.zTest = oldTest;
        }

        // ---- Panels -----------------------------------------------------------------------------

        public override void OnToolsGUI(VertexEditorStage stage)
        {
            DrawControls(stage);
        }

        public override void OnWindowGUI(VertexEditorStage stage)
        {
            DrawControls(stage);
        }

        private void DrawControls(VertexEditorStage stage)
        {
            if (Event.current.type == EventType.Layout)
            {
                EnsureFaces(stage);
            }
            GUILayout.Label("Delete Faces", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Click a face in the Scene view to select it; click it again to take it out. Delete removes the " +
                "selected faces from their slot assets. Only slots ticked for Edit in the Slots panel can be picked.",
                MessageType.None);
            if (faces.Count == 0)
            {
                EditorGUILayout.HelpBox(slotsNotInProject > 0
                    ? "The slots ticked for Edit are not assets in the project, so their faces cannot be deleted."
                    : "No slot is ticked for Edit in the Slots panel.", MessageType.Warning);
            }
            GUILayout.Label("Selected: " + selection.Count + (selection.Count == 1 ? " face" : " faces"));
            using (new EditorGUI.DisabledScope(selection.Count == 0))
            {
                if (GUILayout.Button(new GUIContent("Delete Selected Faces", "Removes the selected faces from their slot assets and saves those assets. Also the Delete key.")))
                {
                    DeleteSelected(stage, true);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(new GUIContent("Clear Selection", "Deselects every face.")))
                {
                    selection.Clear();
                    stage.RepaintEditors();
                }
            }
            using (new EditorGUI.DisabledScope(backups.Count == 0))
            {
                if (GUILayout.Button(new GUIContent("Restore Deleted Faces", "Puts back every face deleted since the Vertex Editor was opened, and saves the slot assets.")))
                {
                    RestoreDeleted(stage);
                    GUIUtility.ExitGUI();
                }
            }
            if (!string.IsNullOrEmpty(status))
            {
                EditorGUILayout.HelpBox(status, statusType);
            }
        }

        // ---- Deleting ---------------------------------------------------------------------------

        /// <summary>
        /// Deletes the selected faces from their slot assets, saves those assets and rebuilds the character.
        /// </summary>
        /// <param name="ask">Ask before deleting. Scripts and tests pass false.</param>
        /// <returns>The number of faces deleted.</returns>
        public int DeleteSelected(VertexEditorStage stage, bool ask)
        {
            if (selection.Count == 0)
            {
                return 0;
            }
            var byAsset = new Dictionary<string, Dictionary<int, HashSet<int>>>();
            var names = new Dictionary<string, string>();
            foreach (int index in selection)
            {
                if (index < 0 || index >= faces.Count)
                {
                    continue;
                }
                Face f = faces[index];
                if (!byAsset.TryGetValue(f.assetPath, out Dictionary<int, HashSet<int>> bySubmesh))
                {
                    bySubmesh = new Dictionary<int, HashSet<int>>();
                    byAsset[f.assetPath] = bySubmesh;
                    names[f.assetPath] = f.slotName;
                }
                if (!bySubmesh.TryGetValue(f.submesh, out HashSet<int> set))
                {
                    set = new HashSet<int>();
                    bySubmesh[f.submesh] = set;
                }
                set.Add(f.face);
            }
            if (byAsset.Count == 0)
            {
                return 0;
            }

            if (ask)
            {
                var text = new StringBuilder("Delete the selected faces from these slots?\n\n");
                foreach (KeyValuePair<string, Dictionary<int, HashSet<int>>> entry in byAsset)
                {
                    int count = 0;
                    foreach (HashSet<int> set in entry.Value.Values) count += set.Count;
                    text.Append(names[entry.Key]).Append(": ").Append(count).Append(count == 1 ? " face\n" : " faces\n");
                }
                text.Append("\nThe slot assets are changed and saved now. Restore Deleted Faces puts them back until the Vertex Editor is closed.");
                if (!EditorUtility.DisplayDialog("Delete Faces", text.ToString(), "Delete", "Cancel"))
                {
                    return 0;
                }
            }

            int total = 0;
            var problems = new StringBuilder();
            var notes = new StringBuilder();
            foreach (KeyValuePair<string, Dictionary<int, HashSet<int>>> entry in byAsset)
            {
                var asset = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(entry.Key);
                if (asset == null || UMAMeshData.IsNullOrEmptyMeshData(asset.meshData) || asset.meshData.submeshes == null)
                {
                    problems.Append(names[entry.Key]).Append(": the slot asset could not be loaded.\n");
                    continue;
                }
                if (!backups.ContainsKey(entry.Key))
                {
                    var kept = new UMASlotFaceRemoval.SubmeshBackup[asset.meshData.submeshes.Length];
                    for (int s = 0; s < kept.Length; s++)
                    {
                        kept[s] = UMASlotFaceRemoval.Backup(asset.meshData, s);
                    }
                    backups[entry.Key] = kept;
                }
                int removedHere = 0;
                foreach (KeyValuePair<int, HashSet<int>> submesh in entry.Value)
                {
                    int removed = UMASlotFaceRemoval.RemoveFaces(asset.meshData, submesh.Key, submesh.Value, out string message);
                    removedHere += removed;
                    if (removed == 0 && !string.IsNullOrEmpty(message))
                    {
                        problems.Append(asset.slotName).Append(": ").Append(message).Append('\n');
                    }
                }
                if (removedHere > 0)
                {
                    total += removedHere;
                    Commit(asset, notes);
                }
            }

            selection.Clear();
            hover = -1;
            pickDirty = true;
            if (total > 0)
            {
                stage.RebuildCharacter(false);
            }
            status = (total == 1 ? "Deleted 1 face." : "Deleted " + total + " faces.") +
                     (notes.Length > 0 ? "\n" + notes.ToString().TrimEnd() : string.Empty) +
                     (problems.Length > 0 ? "\n" + problems.ToString().TrimEnd() : string.Empty);
            statusType = problems.Length > 0 || notes.Length > 0 ? MessageType.Warning : MessageType.Info;
            stage.RepaintEditors();
            return total;
        }

        /// <summary>Puts back every face deleted since the stage opened, saves the slot assets and rebuilds the character.</summary>
        /// <returns>The number of slot assets restored.</returns>
        public int RestoreDeleted(VertexEditorStage stage)
        {
            int restored = 0;
            var notes = new StringBuilder();
            foreach (KeyValuePair<string, UMASlotFaceRemoval.SubmeshBackup[]> entry in backups)
            {
                var asset = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(entry.Key);
                if (asset == null || asset.meshData == null || asset.meshData.submeshes == null)
                {
                    continue;
                }
                bool any = false;
                for (int s = 0; s < entry.Value.Length && s < asset.meshData.submeshes.Length; s++)
                {
                    any |= UMASlotFaceRemoval.Restore(asset.meshData, s, entry.Value[s]);
                }
                if (any)
                {
                    restored++;
                    Commit(asset, notes);
                }
            }
            backups.Clear();
            selection.Clear();
            hover = -1;
            pickDirty = true;
            if (restored > 0)
            {
                stage.RebuildCharacter(false);
            }
            status = restored == 0 ? "Nothing to restore." : (restored == 1 ? "Restored 1 slot." : "Restored " + restored + " slots.") +
                     (notes.Length > 0 ? "\n" + notes.ToString().TrimEnd() : string.Empty);
            statusType = notes.Length > 0 ? MessageType.Warning : MessageType.Info;
            stage.RepaintEditors();
            return restored;
        }

        // Saves a slot whose faces changed, has the Global Library build from it again, and brings the Mesh Hide
        // assets made for the slot in line with its new faces.
        private static void Commit(SlotDataAsset asset, StringBuilder notes)
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            VertexEditorStage.ReleaseSlotFromLibrary(asset);

            string[] guids = AssetDatabase.FindAssets("t:MeshHideAsset");
            for (int i = 0; i < guids.Length; i++)
            {
                var hide = AssetDatabase.LoadAssetAtPath<MeshHideAsset>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (hide == null || hide.AssetSlotName != asset.slotName)
                {
                    continue;
                }
                if (hide.NeedsRebuildFromUV())
                {
                    hide.RebuildFlagsFromEditorUVMask(asset);
                    EditorUtility.SetDirty(hide);
                    AssetDatabase.SaveAssetIfDirty(hide);
                }
                if (!hide.IsCompatibleWithSlot(asset, out string reason))
                {
                    notes.Append("Mesh Hide '").Append(hide.name).Append("' no longer fits ").Append(asset.slotName)
                        .Append(" (").Append(reason).Append("). Open it in the Mesh Hide Editor to rebuild it.\n");
                }
            }
        }
    }
}
