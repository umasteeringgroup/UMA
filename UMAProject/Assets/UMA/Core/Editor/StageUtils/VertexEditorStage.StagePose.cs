using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Pose as a tool of the whole Vertex Editor: turn the character's bones while sculpting, painting
    /// vertex colors or adjusting vertices, to work on the mesh as it bends.
    /// </summary>
    /// <remarks>
    /// The stage edits a baked copy of the character's mesh. Everything it keeps about that copy is in
    /// the pose it was baked in: the vertices as sculpted, the vertices each slot started with, the rest
    /// shape of a blendshape being edited. When a bone is turned, the character is baked again and all
    /// of that is carried over to the new pose: a vertex nobody moved takes its place in the new bake,
    /// and a vertex that was moved keeps its movement, turned as the skin under it turned. The same
    /// rule gives back the first pose exactly, so posing does not change what was sculpted.
    /// <para>
    /// What is saved is always for the pose the stage opened with. Before a save reads the sculpt, the
    /// pose is put aside (the mesh goes back to the opening pose), and it is put back afterwards.
    /// </para>
    /// <para>
    /// The pose itself is a working aid, as in Touchup Weights: it is not saved, it is not a step of
    /// Undo, and the bones get their own rotations back when the stage closes. Undo of a stroke made
    /// in another pose still works: each state of the mesh that Undo keeps is marked with the pose it
    /// was in, and is carried over to the pose of the moment when it comes back.
    /// </para>
    /// </remarks>
    public partial class VertexEditorStage
    {
        private const string StagePoseSectionPrefsKey = "UMA.VertexEditor.ShowPoseSection";
        private const string StageShowBonesPrefsKey = "UMA.VertexEditor.ShowBones";
        private const string StagePoseMeshName = "BakedMesh";

        private bool stagePosePrefsLoaded;
        private bool showStagePoseSection;
        private bool stageShowBones;
        /// <summary>The Pose tool has the Scene view: the brushes and selection tools wait.</summary>
        private bool stagePoseToolActive;
        // The workflow tool that was current when the Pose tool was turned on: choosing another ends it.
        private SceneToolMode stagePoseToolSceneMode;

        // The bake the stage's mesh was last matched to, and the bones' skinning matrices of that pose.
        private Mesh stagePoseBaselineMesh;
        private Vector3[] stagePoseBakeVertices;
        private Vector3[] stagePoseBakeNormals;
        private Vector4[] stagePoseBakeTangents;
        private Matrix4x4[] stagePoseBoneMatrices;

        // The character's own skin weights, read once per generated mesh.
        private Mesh stagePoseWeightsMesh;
        private int[] stagePoseWeightStarts;
        private BoneWeight1[] stagePoseWeights;

        // Working arrays of one conversion.
        private Matrix4x4[] stagePoseTurns;
        private byte[] stagePoseTurnKnown;
        private Matrix4x4[] stagePoseTurnFrom;
        private Matrix4x4[] stagePoseTurnTo;
        private int stagePoseTurnLimit;

        // Which pose the stage's mesh is in. 0 is the pose the stage opened with; every other pose that
        // the mesh was in gets a number, written into the mesh's name so Undo brings it back with the mesh.
        private int stagePoseStamp;
        private int stagePoseNextStamp = 1;
        private readonly Dictionary<int, Dictionary<Transform, Quaternion>> stagePoseSnapshots =
            new Dictionary<int, Dictionary<Transform, Quaternion>>();
        // Every bone that was turned in this stage, with the rotation it had before.
        private readonly Dictionary<Transform, Quaternion> stagePoseOpenRotations = new Dictionary<Transform, Quaternion>();

        private int stagePoseSuspendDepth;
        private Dictionary<Transform, Quaternion> stagePoseSuspendedRotations;

        /// <summary>True while the Pose tool has the Scene view outside Touchup Weights.</summary>
        internal bool IsStagePoseToolActive => stagePoseToolActive && IsStagePoseAvailable;

        /// <summary>
        /// Whether bones can be posed now: in the stage's own workflows (Sculpt, Vertex Paint, Advanced),
        /// not while a plugin workflow has the stage. Touchup Weights has its own Pose mode.
        /// </summary>
        internal bool IsStagePoseAvailable =>
            !closing && !touchupWeightsMode && !slotWeightEditorMode && activeWorkflow == null &&
            stageSkinnedMeshRenderer != null && BakedMesh != null && VertexObject != null;

        private void LoadStagePosePrefs()
        {
            if (stagePosePrefsLoaded)
            {
                return;
            }
            stagePosePrefsLoaded = true;
            showStagePoseSection = EditorPrefs.GetBool(StagePoseSectionPrefsKey, false);
            stageShowBones = EditorPrefs.GetBool(StageShowBonesPrefsKey, false);
        }

        // --- the tool ----------------------------------------------------------------------------------

        /// <summary>Gives the Scene view to the Pose tool, or back to the workflow's own tools.</summary>
        internal void SetStagePoseToolActive(bool active)
        {
            if (active && !IsStagePoseAvailable)
            {
                active = false;
            }
            if (active == stagePoseToolActive)
            {
                return;
            }
            if (active)
            {
                CancelInteraction();
                EndSculptStroke(true);
                EndVertexPaintStroke(true);
            }
            stagePoseToolActive = active;
            stagePoseToolSceneMode = sceneToolMode;
            touchupHoverBone = null;
            RepaintLinkedEditors();
            SceneView.RepaintAll();
        }

        /// <summary>
        /// A brush or selection tool was chosen on the stage's toolbar (also the one that is current):
        /// the Pose tool makes way for it. The pose stays.
        /// </summary>
        private void EndStagePoseToolForToolbar(StageFloatingToolbar toolbar)
        {
            if (stagePoseToolActive && toolbar != null && toolbar.ToggleClicked)
            {
                SetStagePoseToolActive(false);
            }
        }

        /// <summary>
        /// A plugin workflow is taking the stage: it works on the character as it was opened, so the pose
        /// goes. Called before the workflow starts.
        /// </summary>
        private void LeaveStagePoseForWorkflow()
        {
            if (touchupWeightsMode)
            {
                return;
            }
            stagePoseToolActive = false;
            if (TouchupPosedBoneCount > 0)
            {
                ResetTouchupPose();
            }
        }

        /// <summary>The Pose section of the tools panel, under the view options.</summary>
        private void DrawStagePoseSection()
        {
            if (!IsStagePoseAvailable || (modifierEditor != null && modifierEditor.IsBlendshapeExtractionWorkflow))
            {
                return;
            }
            LoadStagePosePrefs();
            LoadTouchupPosePrefs();
            int posed = TouchupPosedBoneCount;
            if (stagePoseToolActive && sceneToolMode != stagePoseToolSceneMode)
            {
                // Another tool was chosen on a toolbar: the Pose tool makes way for it.
                SetStagePoseToolActive(false);
            }
            bool shownBefore = showStagePoseSection;
            bool show = DrawSectionFoldout(ref showStagePoseSection, posed > 0 ? "Pose (" + posed + (posed == 1 ? " bone turned)" : " bones turned)") : "Pose");
            if (shownBefore != showStagePoseSection)
            {
                EditorPrefs.SetBool(StagePoseSectionPrefsKey, showStagePoseSection);
            }
            if (!show)
            {
                return;
            }

            bool active = GUILayout.Toggle(
                stagePoseToolActive,
                new GUIContent(
                    stagePoseToolActive ? "Posing: click a bone  (Esc: done)" : "Pose Bones",
                    "Turn the character's bones in the Scene view, to work on the mesh as it bends. While this is on, the brushes and selection tools wait. " +
                    "The pose is a working aid: it is not saved and is not a step of Undo, and what you save is for the character's own pose."),
                GUI.skin.button);
            if (active != stagePoseToolActive)
            {
                SetStagePoseToolActive(active);
            }

            if (stagePoseToolActive)
            {
                DrawPoseBoneControls();
            }
            else if (posed > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(posed == 1 ? "1 bone turned" : posed + " bones turned", EditorStyles.miniLabel);
                if (GUILayout.Button(new GUIContent("Reset Pose", "Give every turned bone its own rotation back."), EditorStyles.miniButton, GUILayout.Width(80f)))
                {
                    ResetTouchupPose();
                }
                GUILayout.EndHorizontal();
            }

            bool bones = EditorGUILayout.Toggle(
                new GUIContent("Show Bones", "Draw the skeleton over the character, also when the Pose tool is off."),
                stageShowBones);
            if (bones != stageShowBones)
            {
                stageShowBones = bones;
                EditorPrefs.SetBool(StageShowBonesPrefsKey, bones);
                SceneView.RepaintAll();
            }
            if (posed > 0)
            {
                EditorGUILayout.LabelField(
                    "Sculpting follows the pose. Saving is for the character's own pose. Symmetry and the Advanced gizmos work along the mesh as it is posed.",
                    EditorStyles.wordWrappedMiniLabel);
            }
        }

        /// <summary>
        /// The Scene view while the stage's own workflows are shown: the Pose tool when it is on, else
        /// the skeleton when Show Bones is on. Returns true when the Pose tool took the event.
        /// </summary>
        private bool HandleStagePoseSceneGUI(SceneView sceneView, Event currentEvent, bool mouseOverAnyWindow)
        {
            if (touchupWeightsMode)
            {
                return false;
            }
            if (stagePoseToolActive && (!IsStagePoseAvailable || sceneToolMode != stagePoseToolSceneMode))
            {
                stagePoseToolActive = false;
            }
            if (!stagePoseToolActive)
            {
                LoadStagePosePrefs();
                if (stageShowBones && currentEvent.type == EventType.Repaint && IsStagePoseAvailable)
                {
                    DrawTouchupSkeleton(TouchupPoseRenderer, false);
                }
                return false;
            }
            if (currentEvent.type == EventType.KeyDown && currentEvent.keyCode == KeyCode.Escape && !EditorGUIUtility.editingTextField)
            {
                SetStagePoseToolActive(false);
                currentEvent.Use();
                return true;
            }
            HandleTouchupPoseSceneGUI(sceneView, currentEvent, mouseOverAnyWindow);
            if (currentEvent.type == EventType.Repaint)
            {
                // Says why the brushes do nothing, where the eye is.
                Handles.BeginGUI();
                var label = new GUIContent(touchupPoseBone != null
                    ? "Pose: turning " + touchupPoseBone.name + "   (click another bone, Esc when done)"
                    : "Pose: click a bone   (Esc when done)");
                Vector2 size = EditorStyles.helpBox.CalcSize(label);
                // Under the Close button, clear of the tools panel and of the tool strip beside it.
                Rect close = StageFloatingToolbar.CloseButtonRect(sceneView, CloseButtonLabel);
                Rect banner = new Rect(0f, close.yMax + 4f, size.x + 8f, size.y + 2f);
                banner.x = Mathf.Max(leftPanelRect.xMax + 8f, close.center.x - banner.width * 0.5f);
                if (stageToolbar != null && stageToolbar.Rect.Overlaps(banner))
                {
                    banner.x = stageToolbar.Rect.xMax + 6f;
                }
                GUI.Label(banner, label, EditorStyles.helpBox);
                Handles.EndGUI();
            }
            return true;
        }

        // --- baking and the skin ----------------------------------------------------------------------

        private bool StagePoseBaselineValid()
        {
            return stagePoseBaselineMesh != null && ReferenceEquals(stagePoseBaselineMesh, BakedMesh) &&
                   stagePoseBakeVertices != null && stagePoseBakeVertices.Length == BakedMesh.vertexCount &&
                   stagePoseBoneMatrices != null;
        }

        /// <summary>The character's mesh as its renderer skins it now, and the skinning matrix of each bone.</summary>
        private bool BakeStagePose(out Vector3[] vertices, out Vector3[] normals, out Vector4[] tangents, out Matrix4x4[] boneMatrices)
        {
            vertices = null;
            normals = null;
            tangents = null;
            boneMatrices = null;
            SkinnedMeshRenderer renderer = stageSkinnedMeshRenderer;
            Mesh shared = renderer != null ? renderer.sharedMesh : null;
            if (shared == null || BakedMesh == null || shared.vertexCount != BakedMesh.vertexCount)
            {
                return false;
            }
            if (touchupPoseBakeMesh == null)
            {
                touchupPoseBakeMesh = new Mesh { name = "Touchup Pose Bake", hideFlags = HideFlags.HideAndDontSave };
            }
            renderer.BakeMesh(touchupPoseBakeMesh, true);
            if (touchupPoseBakeMesh.vertexCount != BakedMesh.vertexCount)
            {
                return false;
            }
            vertices = touchupPoseBakeMesh.vertices;
            normals = touchupPoseBakeMesh.normals;
            tangents = touchupPoseBakeMesh.tangents;

            Transform[] bones = renderer.bones;
            Matrix4x4[] bindPoses = shared.bindposes;
            boneMatrices = new Matrix4x4[bindPoses.Length];
            Matrix4x4 toRenderer = renderer.transform.worldToLocalMatrix;
            for (int i = 0; i < boneMatrices.Length; i++)
            {
                boneMatrices[i] = i < bones.Length && bones[i] != null ? toRenderer * bones[i].localToWorldMatrix * bindPoses[i] : Matrix4x4.identity;
            }
            return true;
        }

        /// <summary>
        /// Remembers the pose the stage's mesh is in now, before a bone is turned. Does nothing when it
        /// is already known.
        /// </summary>
        private void EnsureStagePoseBaseline()
        {
            if (touchupWeightsMode || BakedMesh == null || StagePoseBaselineValid())
            {
                return;
            }
            if (BakeStagePose(out Vector3[] vertices, out Vector3[] normals, out Vector4[] tangents, out Matrix4x4[] boneMatrices))
            {
                stagePoseBaselineMesh = BakedMesh;
                stagePoseBakeVertices = vertices;
                stagePoseBakeNormals = normals;
                stagePoseBakeTangents = tangents;
                stagePoseBoneMatrices = boneMatrices;
            }
            else
            {
                stagePoseBaselineMesh = null;
            }
        }

        private bool EnsureStagePoseWeights()
        {
            Mesh shared = stageSkinnedMeshRenderer != null ? stageSkinnedMeshRenderer.sharedMesh : null;
            if (shared == null)
            {
                return false;
            }
            int count = shared.vertexCount;
            if (ReferenceEquals(stagePoseWeightsMesh, shared) && stagePoseWeightStarts != null && stagePoseWeightStarts.Length == count + 1)
            {
                return true;
            }
            stagePoseWeightsMesh = null;
            using (Unity.Collections.NativeArray<byte> perVertex = shared.GetBonesPerVertex())
            using (Unity.Collections.NativeArray<BoneWeight1> weights = shared.GetAllBoneWeights())
            {
                if (perVertex.Length != count)
                {
                    return false;
                }
                var starts = new int[count + 1];
                int cursor = 0;
                for (int v = 0; v < count; v++)
                {
                    starts[v] = cursor;
                    cursor += perVertex[v];
                }
                starts[count] = cursor;
                if (cursor > weights.Length)
                {
                    return false;
                }
                stagePoseWeightStarts = starts;
                stagePoseWeights = weights.ToArray();
            }
            stagePoseWeightsMesh = shared;
            return true;
        }

        /// <summary>
        /// How the skin under a vertex turned between two poses: the vertex's blended skinning matrix of
        /// the new pose times the inverse of the old one, without the translation.
        /// </summary>
        private Matrix4x4 StagePoseTurn(int vertex)
        {
            if (stagePoseTurnKnown[vertex] != 0)
            {
                return stagePoseTurns[vertex];
            }
            stagePoseTurnKnown[vertex] = 1;
            Matrix4x4 from = default;
            Matrix4x4 to = default;
            float total = 0f;
            int start = stagePoseWeightStarts[vertex];
            int end = stagePoseWeightStarts[vertex + 1];
            // Unity skins with the strongest influences only, as many as the quality setting allows.
            for (int k = start; k < end && k - start < stagePoseTurnLimit; k++)
            {
                BoneWeight1 weight = stagePoseWeights[k];
                if (weight.weight <= 0f || weight.boneIndex < 0 || weight.boneIndex >= stagePoseTurnFrom.Length || weight.boneIndex >= stagePoseTurnTo.Length)
                {
                    continue;
                }
                Matrix4x4 a = stagePoseTurnFrom[weight.boneIndex];
                Matrix4x4 b = stagePoseTurnTo[weight.boneIndex];
                float w = weight.weight;
                from.m00 += a.m00 * w; from.m01 += a.m01 * w; from.m02 += a.m02 * w;
                from.m10 += a.m10 * w; from.m11 += a.m11 * w; from.m12 += a.m12 * w;
                from.m20 += a.m20 * w; from.m21 += a.m21 * w; from.m22 += a.m22 * w;
                to.m00 += b.m00 * w; to.m01 += b.m01 * w; to.m02 += b.m02 * w;
                to.m10 += b.m10 * w; to.m11 += b.m11 * w; to.m12 += b.m12 * w;
                to.m20 += b.m20 * w; to.m21 += b.m21 * w; to.m22 += b.m22 * w;
                total += w;
            }
            Matrix4x4 turn = Matrix4x4.identity;
            if (total > 1e-6f)
            {
                // The same scale on both sides cancels out: the sums can be used as they are.
                from.m33 = 1f;
                to.m33 = 1f;
                float determinant =
                    from.m00 * (from.m11 * from.m22 - from.m12 * from.m21) -
                    from.m01 * (from.m10 * from.m22 - from.m12 * from.m20) +
                    from.m02 * (from.m10 * from.m21 - from.m11 * from.m20);
                if (Mathf.Abs(determinant) > 1e-9f * total * total * total)
                {
                    turn = to * from.inverse;
                    turn.m03 = 0f; turn.m13 = 0f; turn.m23 = 0f;
                    turn.m30 = 0f; turn.m31 = 0f; turn.m32 = 0f; turn.m33 = 1f;
                }
            }
            stagePoseTurns[vertex] = turn;
            return turn;
        }

        private Vector3 ConvertStagePosePosition(int vertex, Vector3 position, Vector3[] fromVertices, Vector3[] toVertices)
        {
            Vector3 moved = position - fromVertices[vertex];
            if (moved.sqrMagnitude < 1e-14f)
            {
                return toVertices[vertex];
            }
            return toVertices[vertex] + StagePoseTurn(vertex).MultiplyVector(moved);
        }

        private Vector3 ConvertStagePoseDirection(int vertex, Vector3 direction, Vector3[] fromDirections, Vector3[] toDirections)
        {
            if ((direction - fromDirections[vertex]).sqrMagnitude < 1e-10f)
            {
                return toDirections[vertex];
            }
            Vector3 turned = StagePoseTurn(vertex).MultiplyVector(direction);
            float length = turned.magnitude;
            return length > 1e-8f ? turned / length : toDirections[vertex];
        }

        private Vector4 ConvertStagePoseTangent(int vertex, Vector4 tangent, Vector4[] fromTangents, Vector4[] toTangents)
        {
            Vector4 from = fromTangents[vertex];
            if ((tangent - from).sqrMagnitude < 1e-10f)
            {
                return toTangents[vertex];
            }
            Vector3 turned = StagePoseTurn(vertex).MultiplyVector(new Vector3(tangent.x, tangent.y, tangent.z));
            float length = turned.magnitude;
            if (length <= 1e-8f)
            {
                return toTangents[vertex];
            }
            turned /= length;
            return new Vector4(turned.x, turned.y, turned.z, tangent.w);
        }

        /// <summary>
        /// Carries the stage's mesh from one pose to another. With <paramref name="everything"/> also
        /// what the stage keeps beside the mesh: each slot's starting vertices, normals and tangents, and
        /// the rest shape of a blendshape being edited.
        /// </summary>
        private bool ConvertStagePose(
            Vector3[] fromVertices, Vector3[] fromNormals, Vector4[] fromTangents, Matrix4x4[] fromBones,
            Vector3[] toVertices, Vector3[] toNormals, Vector4[] toTangents, Matrix4x4[] toBones,
            bool everything)
        {
            int count = BakedMesh.vertexCount;
            if (fromVertices == null || toVertices == null || fromVertices.Length != count || toVertices.Length != count ||
                fromBones == null || toBones == null || !EnsureStagePoseWeights() || stagePoseWeightStarts.Length != count + 1)
            {
                return false;
            }
            if (stagePoseTurns == null || stagePoseTurns.Length != count)
            {
                stagePoseTurns = new Matrix4x4[count];
                stagePoseTurnKnown = new byte[count];
            }
            else
            {
                Array.Clear(stagePoseTurnKnown, 0, count);
            }
            stagePoseTurnFrom = fromBones;
            stagePoseTurnTo = toBones;
            stagePoseTurnLimit = SkinInfluenceLimit(stageSkinnedMeshRenderer);

            Vector3[] vertices = BakedMesh.vertices;
            Vector3[] normals = BakedMesh.normals;
            Vector4[] tangents = BakedMesh.tangents;
            bool hasNormals = normals != null && normals.Length == count && fromNormals != null && fromNormals.Length == count &&
                              toNormals != null && toNormals.Length == count;
            bool hasTangents = tangents != null && tangents.Length == count && fromTangents != null && fromTangents.Length == count &&
                               toTangents != null && toTangents.Length == count;
            for (int v = 0; v < count; v++)
            {
                vertices[v] = ConvertStagePosePosition(v, vertices[v], fromVertices, toVertices);
                if (hasNormals)
                {
                    normals[v] = ConvertStagePoseDirection(v, normals[v], fromNormals, toNormals);
                }
                if (hasTangents)
                {
                    tangents[v] = ConvertStagePoseTangent(v, tangents[v], fromTangents, toTangents);
                }
            }

            if (everything)
            {
                foreach (SculptSlotEditState state in sculptSlotStates.Values)
                {
                    if (state == null || state.originalVertices == null || state.start < 0)
                    {
                        continue;
                    }
                    int stateCount = Mathf.Min(state.count, Mathf.Min(state.originalVertices.Length, count - state.start));
                    bool stateNormals = hasNormals && state.originalNormals != null && state.originalNormals.Length >= stateCount;
                    bool stateTangents = hasTangents && state.originalTangents != null && state.originalTangents.Length >= stateCount;
                    for (int i = 0; i < stateCount; i++)
                    {
                        int v = state.start + i;
                        state.originalVertices[i] = ConvertStagePosePosition(v, state.originalVertices[i], fromVertices, toVertices);
                        if (stateNormals)
                        {
                            state.originalNormals[i] = ConvertStagePoseDirection(v, state.originalNormals[i], fromNormals, toNormals);
                        }
                        if (stateTangents)
                        {
                            state.originalTangents[i] = ConvertStagePoseTangent(v, state.originalTangents[i], fromTangents, toTangents);
                        }
                    }
                }
                if (editRestVertices != null && editRestVertices.Length == count)
                {
                    for (int v = 0; v < count; v++)
                    {
                        editRestVertices[v] = ConvertStagePosePosition(v, editRestVertices[v], fromVertices, toVertices);
                    }
                }
            }

            BakedMesh.vertices = vertices;
            if (hasNormals)
            {
                BakedMesh.normals = normals;
            }
            if (hasTangents)
            {
                BakedMesh.tangents = tangents;
            }
            BakedMesh.RecalculateBounds();
            stagePoseTurnFrom = null;
            stagePoseTurnTo = null;
            return true;
        }

        // --- which pose the mesh is in ---------------------------------------------------------------

        /// <summary>
        /// A number for the pose the bones are in now: 0 when every bone that was ever turned stands as
        /// it did when the stage opened.
        /// </summary>
        private int RecordStagePoseStamp()
        {
            Dictionary<Transform, Quaternion> snapshot = null;
            bool posed = false;
            foreach (KeyValuePair<Transform, Quaternion> pair in stagePoseOpenRotations)
            {
                if (pair.Key == null)
                {
                    continue;
                }
                Quaternion rotation = pair.Key.localRotation;
                (snapshot ?? (snapshot = new Dictionary<Transform, Quaternion>()))[pair.Key] = rotation;
                if (Quaternion.Angle(rotation, pair.Value) > 0.0001f)
                {
                    posed = true;
                }
            }
            if (!posed)
            {
                return 0;
            }
            int stamp = stagePoseNextStamp++;
            stagePoseSnapshots[stamp] = snapshot;
            return stamp;
        }

        private static string StagePoseMeshNameFor(int stamp)
        {
            return stamp == 0 ? StagePoseMeshName : StagePoseMeshName + "@" + stamp;
        }

        private static int StagePoseStampOf(Mesh mesh)
        {
            string name = mesh != null ? mesh.name : null;
            int at = name != null ? name.LastIndexOf('@') : -1;
            return at >= 0 && int.TryParse(name.Substring(at + 1), out int stamp) ? stamp : 0;
        }

        /// <summary>The stage baked its mesh anew (the character was rebuilt): it is in the pose of the moment.</summary>
        private void NoteStageMeshBaked()
        {
            stagePoseBaselineMesh = null;
            stagePoseBakeVertices = null;
            stagePoseBakeNormals = null;
            stagePoseBakeTangents = null;
            stagePoseBoneMatrices = null;
            if (BakedMesh == null || touchupWeightsMode)
            {
                return;
            }
            stagePoseStamp = RecordStagePoseStamp();
            BakedMesh.name = StagePoseMeshNameFor(stagePoseStamp);
        }

        /// <summary>
        /// The bones were turned: bakes the character in the new pose and carries the stage's mesh, and
        /// all it keeps about it, over to that pose.
        /// </summary>
        private void RefreshStagePosedMesh()
        {
            if (closing || touchupWeightsMode || stageSkinnedMeshRenderer == null || BakedMesh == null || VertexObject == null)
            {
                return;
            }
            if (!StagePoseBaselineValid())
            {
                // Nothing to carry over from: the mesh is taken to be in the pose of the moment.
                EnsureStagePoseBaseline();
                return;
            }
            if (!BakeStagePose(out Vector3[] vertices, out Vector3[] normals, out Vector4[] tangents, out Matrix4x4[] boneMatrices))
            {
                return;
            }

            // What was saved stays saved: the marks are of the vertices, which are about to change.
            List<SculptSlotEditState> savedStates = null;
            BakedMesh.GetVertices(sculptChangeVertices);
            BakedMesh.GetNormals(sculptChangeNormals);
            BakedMesh.GetUVs(0, sculptChangeUVs);
            foreach (SculptSlotEditState state in sculptSlotStates.Values)
            {
                if (state != null && state.hasSavedChecksum &&
                    SculptStateChecksum(state, sculptChangeVertices, sculptChangeNormals, sculptChangeUVs) == state.savedChecksum)
                {
                    (savedStates ?? (savedStates = new List<SculptSlotEditState>())).Add(state);
                }
            }

            if (!ConvertStagePose(
                    stagePoseBakeVertices, stagePoseBakeNormals, stagePoseBakeTangents, stagePoseBoneMatrices,
                    vertices, normals, tangents, boneMatrices, true))
            {
                return;
            }
            stagePoseBakeVertices = vertices;
            stagePoseBakeNormals = normals;
            stagePoseBakeTangents = tangents;
            stagePoseBoneMatrices = boneMatrices;
            stagePoseStamp = RecordStagePoseStamp();
            BakedMesh.name = StagePoseMeshNameFor(stagePoseStamp);
            if (savedStates != null)
            {
                MarkSculptStatesSaved(savedStates);
            }
            OnStageMeshPoseChanged();
        }

        /// <summary>Everything that is worked out from where the vertices are is worked out again.</summary>
        private void OnStageMeshPoseChanged()
        {
            bakedSkin = null;
            bakedSkinMesh = null;
            brushSearchCacheValid = false;
            sculptMaskDirty = true;
            sculptChangesUiDirty = true;
            unsavedWorkCache = null;
            ClearVertexPaintGlobalNeighborhood();
            RefreshBakedMeshCaches();
            RefreshSculptCollider();
            RefreshStageSelectionPositions();
            SceneView.RepaintAll();
        }

        private void RefreshStageSelectionPositions()
        {
            if (SelectedVertexes == null || bakedVertices == null || VertexObject == null)
            {
                return;
            }
            Transform space = VertexObject.transform;
            for (int i = 0; i < SelectedVertexes.Count; i++)
            {
                VertexSelection selection = SelectedVertexes[i];
                if (selection == null || selection.slot == null ||
                    !TryGetVisibleBakedVertexIndex(selection.slot, selection.vertexIndexOnSlot, out int bakedIndex) ||
                    bakedIndex < 0 || bakedIndex >= bakedVertices.Length)
                {
                    continue;
                }
                selection.WorldPosition = space.TransformPoint(bakedVertices[bakedIndex]);
            }
        }

        /// <summary>
        /// Undo or Redo brought back a state of the mesh. When it was in another pose than the bones are
        /// in now, it is carried over to this pose. Called before the stage reads the restored mesh.
        /// </summary>
        private void FixStagePoseAfterUndo()
        {
            if (touchupWeightsMode || BakedMesh == null || stagePoseSuspendDepth > 0)
            {
                return;
            }
            int meshStamp = StagePoseStampOf(BakedMesh);
            if (meshStamp == stagePoseStamp)
            {
                return;
            }
            string liveName = StagePoseMeshNameFor(stagePoseStamp);
            Dictionary<Transform, Quaternion> recorded = null;
            if (stageSkinnedMeshRenderer == null || (meshStamp != 0 && !stagePoseSnapshots.TryGetValue(meshStamp, out recorded)))
            {
                BakedMesh.name = liveName;
                return;
            }

            EnsureStagePoseBaseline();
            var live = new Dictionary<Transform, Quaternion>();
            foreach (KeyValuePair<Transform, Quaternion> pair in stagePoseOpenRotations)
            {
                if (pair.Key == null)
                {
                    continue;
                }
                live[pair.Key] = pair.Key.localRotation;
                pair.Key.localRotation = recorded != null && recorded.TryGetValue(pair.Key, out Quaternion rotation) ? rotation : pair.Value;
            }
            bool baked = BakeStagePose(out Vector3[] vertices, out Vector3[] normals, out Vector4[] tangents, out Matrix4x4[] boneMatrices);
            foreach (KeyValuePair<Transform, Quaternion> pair in live)
            {
                pair.Key.localRotation = pair.Value;
            }
            if (baked && StagePoseBaselineValid())
            {
                ConvertStagePose(
                    vertices, normals, tangents, boneMatrices,
                    stagePoseBakeVertices, stagePoseBakeNormals, stagePoseBakeTangents, stagePoseBoneMatrices, false);
            }
            BakedMesh.name = liveName;
            bakedSkin = null;
            bakedSkinMesh = null;
            brushSearchCacheValid = false;
            unsavedWorkCache = null;
        }

        // --- saving in the character's own pose ---------------------------------------------------

        private sealed class StagePoseSuspension : IDisposable
        {
            private VertexEditorStage stage;

            public StagePoseSuspension(VertexEditorStage stage)
            {
                this.stage = stage;
            }

            public void Dispose()
            {
                VertexEditorStage owner = stage;
                stage = null;
                if (owner != null)
                {
                    owner.ResumeStagePose();
                }
            }
        }

        /// <summary>
        /// Puts the pose aside while something reads the sculpt to save it or to build the character with
        /// it: the bones stand as they did when the stage opened, and the mesh with them. Disposing the
        /// result puts the pose back. Calls can be nested.
        /// </summary>
        private IDisposable SuspendStagePose()
        {
            stagePoseSuspendDepth++;
            if (stagePoseSuspendDepth == 1 && !closing && !touchupWeightsMode && BakedMesh != null &&
                stageSkinnedMeshRenderer != null && TouchupPosedBoneCount > 0)
            {
                EnsureStagePoseBaseline();
                var rotations = new Dictionary<Transform, Quaternion>();
                foreach (KeyValuePair<Transform, Quaternion> pair in touchupPoseOriginal)
                {
                    if (pair.Key != null)
                    {
                        rotations[pair.Key] = pair.Key.localRotation;
                        pair.Key.localRotation = pair.Value;
                    }
                }
                stagePoseSuspendedRotations = rotations;
                RefreshStagePosedMesh();
            }
            return new StagePoseSuspension(this);
        }

        private void ResumeStagePose()
        {
            stagePoseSuspendDepth = Mathf.Max(0, stagePoseSuspendDepth - 1);
            if (stagePoseSuspendDepth > 0 || stagePoseSuspendedRotations == null)
            {
                return;
            }
            Dictionary<Transform, Quaternion> rotations = stagePoseSuspendedRotations;
            stagePoseSuspendedRotations = null;
            if (closing)
            {
                return;
            }
            // A save that built the character again has already baked it in the pose (see BuildCollisionMesh).
            bool carryOver = StagePoseBaselineValid();
            foreach (KeyValuePair<Transform, Quaternion> pair in rotations)
            {
                if (pair.Key != null)
                {
                    pair.Key.localRotation = pair.Value;
                }
            }
            if (carryOver)
            {
                RefreshStagePosedMesh();
            }
            else
            {
                NoteStageMeshBaked();
            }
        }

        private void DestroyStagePoseResources()
        {
            stagePoseToolActive = false;
            stagePoseBaselineMesh = null;
            stagePoseBakeVertices = null;
            stagePoseBakeNormals = null;
            stagePoseBakeTangents = null;
            stagePoseBoneMatrices = null;
            stagePoseWeightsMesh = null;
            stagePoseWeightStarts = null;
            stagePoseWeights = null;
            stagePoseTurns = null;
            stagePoseTurnKnown = null;
            stagePoseSnapshots.Clear();
            stagePoseOpenRotations.Clear();
            stagePoseSuspendedRotations = null;
            stagePoseSuspendDepth = 0;
            stagePoseStamp = 0;
        }
    }
}
