using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Touchup Weights: the paint brush, its shortcuts and settings, mirror painting, bone locks, and
    /// the Scene view panel.
    /// </summary>
    /// <remarks>
    /// The brush has a size on the surface (in millimetres) and a falloff, as the Sculpt and Vertex
    /// Paint brushes have. A stroke never applies more than its Strength to a vertex, however often
    /// the pointer passes over it: each vertex remembers the strongest part of the brush that reached
    /// it in this stroke, and its weights are worked out from what they were when the stroke began.
    /// The Smooth brush with Constant Application is the exception: it starts again at each interval.
    /// <para>
    /// Ctrl inverts the operation for one stroke (Add and Remove swap, Replace paints towards zero),
    /// Shift smooths, and Ctrl+Shift+click picks the bone under the pointer. [ and ] change the size.
    /// </para>
    /// <para>
    /// Mirror paints the other side of the slot with the bone of the same name on the other side. The
    /// other side of each vertex is found in the slot's own mesh, so it does not depend on the pose.
    /// A locked bone keeps its weight on every vertex: the brushes share out only what the unlocked
    /// bones have.
    /// </para>
    /// </remarks>
    public partial class VertexEditorStage
    {
        private const string TouchupPaintPrefsPrefix = "UMA.TouchupWeights.";
        private static readonly float[] DefaultTouchupPaintStrengths = { 1f, 0.1f, 0.1f, 0.5f, 0.5f };
        private const float TouchupSelectRadiusStep = 1.15f;

        private static readonly GUIContent[] TouchupToolContents =
        {
            new GUIContent("Select", "Select vertices of the slot, to edit their weights as numbers, smooth them, or restrict the paint brush to them."),
            new GUIContent("Paint", "Paint the weight of one bone onto the slot."),
            new GUIContent("Pose", "Turn the character's bones to see how the weights deform. The pose is not saved."),
        };

        private static readonly GUIContent[] TouchupPaintOperationContents =
        {
            new GUIContent("Replace", "Move the bone's weight towards Weight. Hold Ctrl to paint towards zero."),
            new GUIContent("Add", "Raise the bone's weight. Hold Ctrl to lower it."),
            new GUIContent("Remove", "Lower the bone's weight. Hold Ctrl to raise it."),
            new GUIContent("Smooth", "Even the weights out with the vertices around. Hold Shift with any other operation for the same."),
            new GUIContent("Smear", "Drag the bone's weight along the stroke."),
        };

        private static readonly GUIContent[] TouchupFalloffContents =
        {
            new GUIContent("Smooth", "Full strength in the middle, easing out to nothing at the edge."),
            new GUIContent("Linear", "Strength falls off evenly from the middle to the edge."),
            new GUIContent("Sharp", "Strong only near the middle."),
            new GUIContent("Constant", "Full strength over the whole brush."),
        };

        private static readonly SculptFalloff[] TouchupFalloffValues =
        {
            SculptFalloff.Smooth, SculptFalloff.Linear, SculptFalloff.Sharp, SculptFalloff.Constant,
        };

        // --- settings (remembered between sessions) ------------------------------------------------------

        private bool touchupPaintPrefsLoaded;
        private float touchupPaintWeight = 1f;
        private readonly float[] touchupPaintStrengths = (float[])DefaultTouchupPaintStrengths.Clone();
        /// <summary>The paint brush's radius on the surface, in metres.</summary>
        private float touchupPaintRadius = 0.02f;
        private SculptFalloff touchupPaintFalloff = SculptFalloff.Smooth;
        private bool touchupPaintMirror;
        [NonSerialized] private bool showTouchupBrushSection = true;
        [NonSerialized] private bool showTouchupMaskSection = true;
        [NonSerialized] private bool showTouchupDisplaySection = true;

        private void LoadTouchupPaintPrefs()
        {
            if (touchupPaintPrefsLoaded)
            {
                return;
            }
            touchupPaintPrefsLoaded = true;
            string p = TouchupPaintPrefsPrefix;
            touchupPaintWeight = Mathf.Clamp01(EditorPrefs.GetFloat(p + "PaintWeight", 1f));
            for (int i = 0; i < touchupPaintStrengths.Length; i++)
            {
                touchupPaintStrengths[i] = Mathf.Clamp01(EditorPrefs.GetFloat(
                    p + "PaintStrength." + (TouchupWeightPaintMode)i, DefaultTouchupPaintStrengths[i]));
            }
            touchupWeightPaintMode = (TouchupWeightPaintMode)Mathf.Clamp(
                EditorPrefs.GetInt(p + "PaintOperation", (int)TouchupWeightPaintMode.Replace), 0, touchupPaintStrengths.Length - 1);
            touchupPaintRadius = Mathf.Clamp(
                EditorPrefs.GetFloat(p + "PaintRadius", 0.02f), StageBrushSize.MinRadiusMm / 1000f, StageBrushSize.MaxRadiusMm / 1000f);
            int falloff = EditorPrefs.GetInt(p + "PaintFalloff", (int)SculptFalloff.Smooth);
            touchupPaintFalloff = Array.IndexOf(TouchupFalloffValues, (SculptFalloff)falloff) >= 0 ? (SculptFalloff)falloff : SculptFalloff.Smooth;
            touchupPaintMirror = EditorPrefs.GetBool(p + "PaintMirror", false);
            touchupPaintSelectedVerticesOnly = EditorPrefs.GetBool(p + "SelectedVerticesOnly", false);
            touchupSmoothSelectedBoneOnly = EditorPrefs.GetBool(p + "SmoothSelectedBoneOnly", false);
            touchupAutoMaskConnectedVertices = EditorPrefs.GetBool(p + "AutoMaskConnected", true);
            selectObscured = EditorPrefs.GetBool(p + "AffectHidden", selectObscured);
            selectFacingAway = EditorPrefs.GetBool(p + "AffectBackfacing", selectFacingAway);
            selectionBrushRadiusPixels = Mathf.Clamp(
                EditorPrefs.GetInt(p + "SelectRadiusPixels", selectionBrushRadiusPixels), MinSelectionBrushRadiusPixels, MaxSelectionBrushRadiusPixels);
            HandlesSize = Mathf.Clamp(EditorPrefs.GetFloat(p + "HandleSize", HandlesSize), 0f, 0.04f);
            touchupLiveUpdate = EditorPrefs.GetBool(p + "LiveUpdate", false);
            touchupSelectionSmoothPercentage = Mathf.Clamp(EditorPrefs.GetInt(p + "SelectionSmoothPercentage", 50), 0, 100);
            showTouchupBrushSection = EditorPrefs.GetBool(p + "ShowBrushSection", true);
            showTouchupMaskSection = EditorPrefs.GetBool(p + "ShowMaskSection", true);
            showTouchupDisplaySection = EditorPrefs.GetBool(p + "ShowDisplaySection", true);
        }

        private void SaveTouchupPaintPrefs()
        {
            if (!touchupPaintPrefsLoaded)
            {
                return;
            }
            string p = TouchupPaintPrefsPrefix;
            EditorPrefs.SetFloat(p + "PaintWeight", touchupPaintWeight);
            for (int i = 0; i < touchupPaintStrengths.Length; i++)
            {
                EditorPrefs.SetFloat(p + "PaintStrength." + (TouchupWeightPaintMode)i, touchupPaintStrengths[i]);
            }
            EditorPrefs.SetInt(p + "PaintOperation", (int)touchupWeightPaintMode);
            EditorPrefs.SetFloat(p + "PaintRadius", touchupPaintRadius);
            EditorPrefs.SetInt(p + "PaintFalloff", (int)touchupPaintFalloff);
            EditorPrefs.SetBool(p + "PaintMirror", touchupPaintMirror);
            EditorPrefs.SetBool(p + "SelectedVerticesOnly", touchupPaintSelectedVerticesOnly);
            EditorPrefs.SetBool(p + "SmoothSelectedBoneOnly", touchupSmoothSelectedBoneOnly);
            EditorPrefs.SetBool(p + "AutoMaskConnected", touchupAutoMaskConnectedVertices);
            EditorPrefs.SetBool(p + "AffectHidden", selectObscured);
            EditorPrefs.SetBool(p + "AffectBackfacing", selectFacingAway);
            EditorPrefs.SetInt(p + "SelectRadiusPixels", selectionBrushRadiusPixels);
            EditorPrefs.SetFloat(p + "HandleSize", HandlesSize);
            EditorPrefs.SetBool(p + "LiveUpdate", touchupLiveUpdate);
            EditorPrefs.SetInt(p + "SelectionSmoothPercentage", touchupSelectionSmoothPercentage);
            EditorPrefs.SetBool(p + "ShowBrushSection", showTouchupBrushSection);
            EditorPrefs.SetBool(p + "ShowMaskSection", showTouchupMaskSection);
            EditorPrefs.SetBool(p + "ShowDisplaySection", showTouchupDisplaySection);
        }

        /// <summary>How many vertices of the slot have weight changes that are not saved.</summary>
        internal int TouchupPendingVertexCount => touchupPendingPaintWeights.Count;

        private void SetTouchupStatus(string message, MessageType type = MessageType.Info)
        {
            touchupPaintStatusMessage = message ?? string.Empty;
            touchupPaintStatusType = type;
        }

        private float EvaluateTouchupPaintFalloff(float normalizedDistance)
        {
            float x = Mathf.Clamp01(normalizedDistance);
            switch (touchupPaintFalloff)
            {
                case SculptFalloff.Constant: return 1f;
                case SculptFalloff.Linear: return 1f - x;
                case SculptFalloff.Sharp: return Mathf.Pow(1f - x, 4f);
                default: { float y = 1f - x; return y * y * (3f - 2f * y); }
            }
        }

        // --- bone locks -------------------------------------------------------------------------------------

        // By bone name hash; kept for the session, across slots (the skeleton is the same).
        private readonly HashSet<int> touchupLockedBoneHashes = new HashSet<int>();
        private int touchupLockRevision;
        private HashSet<int> touchupLockedBoneIndexCache;
        private SlotDataAsset touchupLockedBoneIndexAsset;
        private int touchupLockedBoneIndexBoneCount = -1;
        private int touchupLockedBoneIndexRevision = -1;

        /// <summary>How many bones are locked: the brushes leave their weights as they are.</summary>
        internal int TouchupLockedBoneCount => touchupLockedBoneHashes.Count;

        internal bool IsTouchupBoneLocked(int boneHash)
        {
            return boneHash != 0 && touchupLockedBoneHashes.Contains(boneHash);
        }

        /// <summary>
        /// Locks or unlocks a bone. The paint brushes and Smooth Vertex Weights keep a locked bone's
        /// weight on every vertex and share out only what the unlocked bones have. Numeric edits and
        /// Copy Weights from the Body are deliberate and are not held back by locks.
        /// </summary>
        internal void SetTouchupBoneLocked(int boneHash, bool locked)
        {
            if (boneHash == 0 || (locked ? !touchupLockedBoneHashes.Add(boneHash) : !touchupLockedBoneHashes.Remove(boneHash)))
            {
                return;
            }
            touchupLockRevision++;
            RepaintLinkedEditors();
            SceneView.RepaintAll();
        }

        internal void ClearTouchupBoneLocks()
        {
            if (touchupLockedBoneHashes.Count == 0)
            {
                return;
            }
            touchupLockedBoneHashes.Clear();
            touchupLockRevision++;
            RepaintLinkedEditors();
            SceneView.RepaintAll();
        }

        /// <summary>The locked bones as indices into the current slot's bone table; null when none of them is on the slot.</summary>
        private HashSet<int> CurrentTouchupLockedBoneIndices()
        {
            if (touchupLockedBoneHashes.Count == 0 || touchupWeightSlot == null || touchupWeightSlot.asset == null)
            {
                return null;
            }
            UMAMeshData meshData = touchupWeightSlot.asset.meshData;
            int boneCount = meshData != null && meshData.boneNameHashes != null ? meshData.boneNameHashes.Length : 0;
            if (!ReferenceEquals(touchupLockedBoneIndexAsset, touchupWeightSlot.asset) ||
                touchupLockedBoneIndexBoneCount != boneCount || touchupLockedBoneIndexRevision != touchupLockRevision)
            {
                touchupLockedBoneIndexAsset = touchupWeightSlot.asset;
                touchupLockedBoneIndexBoneCount = boneCount;
                touchupLockedBoneIndexRevision = touchupLockRevision;
                touchupLockedBoneIndexCache = null;
                for (int i = 0; i < boneCount; i++)
                {
                    if (touchupLockedBoneHashes.Contains(meshData.boneNameHashes[i]))
                    {
                        (touchupLockedBoneIndexCache ?? (touchupLockedBoneIndexCache = new HashSet<int>())).Add(i);
                    }
                }
            }
            return touchupLockedBoneIndexCache;
        }

        /// <summary>
        /// Sets one or two bones of a vertex to a weight. The other unlocked bones are scaled to fill
        /// what is left; locked bones keep what they have. A bone index of -1 is left out. When there
        /// is no other unlocked bone to take up the difference, the bones being set share all of it,
        /// and a vertex that has nothing else keeps its weights.
        /// </summary>
        private List<BoneWeight1> SetTouchupBoneWeights(
            List<BoneWeight1> currentWeights, int boneA, float targetA, int boneB, float targetB)
        {
            if (boneB == boneA)
            {
                boneB = -1;
            }
            if (boneA < 0 && boneB < 0)
            {
                return CloneBoneWeightList(currentWeights);
            }
            HashSet<int> locked = CurrentTouchupLockedBoneIndices();
            float lockedTotal = 0f;
            float otherTotal = 0f;
            for (int i = 0; i < currentWeights.Count; i++)
            {
                BoneWeight1 weight = currentWeights[i];
                if (weight.boneIndex == boneA || weight.boneIndex == boneB)
                {
                    continue;
                }
                float value = Mathf.Max(0f, weight.weight);
                if (locked != null && locked.Contains(weight.boneIndex))
                {
                    lockedTotal += value;
                }
                else
                {
                    otherTotal += value;
                }
            }

            float available = Mathf.Clamp01(1f - lockedTotal);
            float a = boneA >= 0 ? Mathf.Clamp(targetA, 0f, available) : 0f;
            float b = boneB >= 0 ? Mathf.Clamp(targetB, 0f, available) : 0f;
            if (a + b > available && a + b > Mathf.Epsilon)
            {
                float scale = available / (a + b);
                a *= scale;
                b *= scale;
            }
            float remaining = available - a - b;
            if (otherTotal <= Mathf.Epsilon && remaining > BoneWeightMismatchTolerance)
            {
                // Nothing else can take what these bones give up.
                if (a + b <= BoneWeightMismatchTolerance)
                {
                    return CloneBoneWeightList(currentWeights);
                }
                float scale = available / (a + b);
                a *= scale;
                b *= scale;
                remaining = 0f;
            }

            var result = new List<BoneWeight1>(currentWeights.Count + 2);
            float total = 0f;
            for (int i = 0; i < currentWeights.Count; i++)
            {
                BoneWeight1 weight = currentWeights[i];
                if (weight.boneIndex == boneA || weight.boneIndex == boneB)
                {
                    continue;
                }
                float value = Mathf.Max(0f, weight.weight);
                if (locked == null || !locked.Contains(weight.boneIndex))
                {
                    value = otherTotal > Mathf.Epsilon ? value / otherTotal * remaining : 0f;
                }
                if (value > BoneWeightMismatchTolerance)
                {
                    result.Add(new BoneWeight1 { boneIndex = weight.boneIndex, weight = value });
                    total += value;
                }
            }
            if (boneA >= 0 && a > BoneWeightMismatchTolerance)
            {
                result.Add(new BoneWeight1 { boneIndex = boneA, weight = a });
                total += a;
            }
            if (boneB >= 0 && b > BoneWeightMismatchTolerance)
            {
                result.Add(new BoneWeight1 { boneIndex = boneB, weight = b });
                total += b;
            }
            if (result.Count == 0 || total <= Mathf.Epsilon)
            {
                return CloneBoneWeightList(currentWeights);
            }
            if (Mathf.Abs(total - 1f) > 1e-6f)
            {
                // The weights dropped for being too small to matter.
                for (int i = 0; i < result.Count; i++)
                {
                    BoneWeight1 weight = result[i];
                    weight.weight /= total;
                    result[i] = weight;
                }
            }
            result.Sort((left, right) => right.weight.CompareTo(left.weight));
            return result;
        }

        /// <summary>
        /// After smoothing every bone of a vertex: locked bones go back to what they were, and the
        /// unlocked ones are scaled to fill the rest.
        /// </summary>
        private List<BoneWeight1> NormalizeTouchupWeightsKeepingLocked(
            List<BoneWeight1> weights, List<BoneWeight1> current, HashSet<int> locked)
        {
            float lockedTotal = 0f;
            for (int i = 0; i < current.Count; i++)
            {
                if (locked.Contains(current[i].boneIndex))
                {
                    lockedTotal += Mathf.Max(0f, current[i].weight);
                }
            }
            float available = 1f - lockedTotal;
            var totals = new Dictionary<int, float>();
            float unlockedTotal = 0f;
            for (int i = 0; i < weights.Count; i++)
            {
                float value = Mathf.Max(0f, weights[i].weight);
                if (value <= BoneWeightMismatchTolerance || locked.Contains(weights[i].boneIndex))
                {
                    continue;
                }
                totals.TryGetValue(weights[i].boneIndex, out float existing);
                totals[weights[i].boneIndex] = existing + value;
                unlockedTotal += value;
            }
            if (available <= BoneWeightMismatchTolerance || unlockedTotal <= Mathf.Epsilon)
            {
                return CloneBoneWeightList(current);
            }
            var result = new List<BoneWeight1>(totals.Count + 2);
            for (int i = 0; i < current.Count; i++)
            {
                if (locked.Contains(current[i].boneIndex) && current[i].weight > BoneWeightMismatchTolerance)
                {
                    result.Add(current[i]);
                }
            }
            foreach (KeyValuePair<int, float> pair in totals)
            {
                result.Add(new BoneWeight1 { boneIndex = pair.Key, weight = pair.Value / unlockedTotal * available });
            }
            result.Sort((left, right) => right.weight.CompareTo(left.weight));
            return result;
        }

        // --- the bones of the slot, for the popup and the window's list ------------------------------

        internal class TouchupBoneInfo
        {
            public BoneOption option;
            /// <summary>How many vertices of the slot the bone has weight on, with the unsaved changes.</summary>
            public int weightedVertexCount;
        }

        private List<TouchupBoneInfo> touchupBoneInfos;
        private SlotData touchupBoneInfosSlot;
        private int touchupBoneInfosRevision = -1;
        private int touchupBoneInfosBoneCount = -1;
        private GUIContent[] touchupBonePopupContents;

        /// <summary>
        /// The bones the current slot can be weighted to: the ones it has weight on first, then the
        /// rest of the skeleton. Worked out again when the weights change.
        /// </summary>
        internal List<TouchupBoneInfo> GetTouchupBoneInfos()
        {
            UMAMeshData meshData = touchupWeightSlot != null && touchupWeightSlot.asset != null ? touchupWeightSlot.asset.meshData : null;
            int boneCount = meshData != null && meshData.boneNameHashes != null ? meshData.boneNameHashes.Length : 0;
            if (touchupBoneInfos != null && ReferenceEquals(touchupBoneInfosSlot, touchupWeightSlot) &&
                touchupBoneInfosRevision == touchupWeightsRevision && touchupBoneInfosBoneCount == boneCount)
            {
                return touchupBoneInfos;
            }
            touchupBoneInfosSlot = touchupWeightSlot;
            touchupBoneInfosRevision = touchupWeightsRevision;
            touchupBoneInfosBoneCount = boneCount;
            touchupBonePopupContents = null;

            int[] counts = new int[Mathf.Max(1, boneCount)];
            if (meshData != null && EnsureTouchupPaintData(out _) && touchupWorkingWeights != null)
            {
                for (int v = 0; v < touchupWorkingWeights.Length; v++)
                {
                    List<BoneWeight1> weights = touchupWorkingWeights[v];
                    if (weights == null)
                    {
                        continue;
                    }
                    for (int i = 0; i < weights.Count; i++)
                    {
                        int index = weights[i].boneIndex;
                        if (index >= 0 && index < boneCount && weights[i].weight > BoneWeightMismatchTolerance)
                        {
                            counts[index]++;
                        }
                    }
                }
            }

            List<BoneOption> options = GetTouchupBoneOptions();
            var weighted = new List<TouchupBoneInfo>();
            var others = new List<TouchupBoneInfo>();
            for (int i = 0; i < options.Count; i++)
            {
                BoneOption option = options[i];
                int index = meshData != null ? GetBoundBoneIndex(meshData, option.boneHash) : -1;
                var info = new TouchupBoneInfo
                {
                    option = option,
                    weightedVertexCount = index >= 0 && index < boneCount ? counts[index] : 0
                };
                (info.weightedVertexCount > 0 ? weighted : others).Add(info);
            }
            weighted.AddRange(others);
            touchupBoneInfos = weighted;
            return touchupBoneInfos;
        }

        /// <summary>The weight a bone has on a vertex of the current slot, with the unsaved changes.</summary>
        internal float GetTouchupVertexBoneWeight(int vertexIndex, int boneHash)
        {
            if (touchupWeightSlot == null || touchupWeightSlot.asset == null || !EnsureTouchupPaintData(out _) ||
                vertexIndex < 0 || vertexIndex >= touchupWorkingWeights.Length)
            {
                return 0f;
            }
            int boneIndex = GetBoundBoneIndex(touchupWeightSlot.asset.meshData, boneHash);
            return boneIndex >= 0 ? GetWeightFromList(touchupWorkingWeights[vertexIndex], boneIndex) : 0f;
        }

        // --- the weight colours' legend ----------------------------------------------------------------

        private static Texture2D touchupWeightLegendTexture;

        /// <summary>The colours the slot is drawn in, from no weight (left) to full weight (right).</summary>
        internal static Texture2D TouchupWeightLegendTexture
        {
            get
            {
                if (touchupWeightLegendTexture == null)
                {
                    const int width = 128;
                    touchupWeightLegendTexture = new Texture2D(width, 1, TextureFormat.RGBA32, false, true)
                    {
                        name = "Touchup Weight Legend",
                        hideFlags = HideFlags.HideAndDontSave,
                        wrapMode = TextureWrapMode.Clamp
                    };
                    var pixels = new Color32[width];
                    for (int i = 0; i < width; i++)
                    {
                        pixels[i] = BlenderWeightColor(i / (width - 1f));
                    }
                    touchupWeightLegendTexture.SetPixels32(pixels);
                    touchupWeightLegendTexture.Apply(false, true);
                }
                return touchupWeightLegendTexture;
            }
        }

        /// <summary>Draws the weight colours with 0, 0.5 and 1 under them.</summary>
        internal static void DrawTouchupWeightLegend()
        {
            Rect bar = GUILayoutUtility.GetRect(1f, 10f, GUILayout.ExpandWidth(true));
            bar.xMin += 2f;
            bar.xMax -= 2f;
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(bar, TouchupWeightLegendTexture, ScaleMode.StretchToFill, false);
            }
            Rect labels = GUILayoutUtility.GetRect(1f, 12f, GUILayout.ExpandWidth(true));
            GUIStyle style = EditorStyles.miniLabel;
            TextAnchor previous = style.alignment;
            style.alignment = TextAnchor.UpperLeft;
            GUI.Label(labels, "0  none", style);
            style.alignment = TextAnchor.UpperCenter;
            GUI.Label(labels, "0.5", style);
            style.alignment = TextAnchor.UpperRight;
            GUI.Label(labels, "full  1", style);
            style.alignment = previous;
        }

        // --- mirror: the other side of each vertex, and of each bone ------------------------------

        // For each vertex of the slot, the vertex on the other side of the character; -1 when it has none.
        private int[] touchupMirrorVertices;
        private SlotDataAsset touchupMirrorAsset;
        private int touchupMirrorVertexCount = -1;
        private int touchupMirroredVertexCount;

        /// <summary>How many vertices of the current slot have a vertex on the other side.</summary>
        internal int TouchupMirroredVertexCount => EnsureTouchupMirrorMap() ? touchupMirroredVertexCount : 0;

        /// <summary>The vertex on the other side of the character; -1 when there is none.</summary>
        internal int GetTouchupMirrorVertex(int vertexIndex)
        {
            return EnsureTouchupMirrorMap() && vertexIndex >= 0 && vertexIndex < touchupMirrorVertices.Length
                ? touchupMirrorVertices[vertexIndex]
                : -1;
        }

        /// <summary>
        /// A bone name with its side swapped (Left and Right, and the usual L and R marks); null when
        /// the name has no side.
        /// </summary>
        internal static string TouchupMirrorBoneName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }
            string[,] words = { { "Left", "Right" }, { "left", "right" }, { "LEFT", "RIGHT" } };
            for (int i = 0; i < words.GetLength(0); i++)
            {
                if (name.Contains(words[i, 0])) return name.Replace(words[i, 0], words[i, 1]);
                if (name.Contains(words[i, 1])) return name.Replace(words[i, 1], words[i, 0]);
            }
            string[,] suffixes = { { "_L", "_R" }, { ".L", ".R" }, { " L", " R" }, { "_l", "_r" }, { ".l", ".r" } };
            for (int i = 0; i < suffixes.GetLength(0); i++)
            {
                for (int side = 0; side < 2; side++)
                {
                    string from = suffixes[i, side];
                    if (name.Length > from.Length && name.EndsWith(from, StringComparison.Ordinal))
                    {
                        return name.Substring(0, name.Length - from.Length) + suffixes[i, 1 - side];
                    }
                }
            }
            string[,] prefixes = { { "L_", "R_" }, { "L.", "R." }, { "l_", "r_" } };
            for (int i = 0; i < prefixes.GetLength(0); i++)
            {
                for (int side = 0; side < 2; side++)
                {
                    string from = prefixes[i, side];
                    if (name.Length > from.Length && name.StartsWith(from, StringComparison.Ordinal))
                    {
                        return prefixes[i, 1 - side] + name.Substring(from.Length);
                    }
                }
            }
            return null;
        }

        /// <summary>The bone of the same name on the other side; the bone itself when it has no other side.</summary>
        private int GetTouchupMirrorBoneHash(int boneHash)
        {
            Transform bone = FindTouchupBone(boneHash);
            if (bone == null && thisDCA != null && thisDCA.umaData != null && thisDCA.umaData.skeleton != null)
            {
                bone = thisDCA.umaData.skeleton.GetBoneTransform(boneHash);
            }
            Transform other = FindTouchupMirrorBone(bone);
            return other != null ? UMAUtils.StringToHash(other.name) : boneHash;
        }

        /// <summary>
        /// Pairs the slot's vertices across the middle of the character, in the slot's own mesh. The
        /// middle is found from where the slot's left and right bones were bound; a slot with no such
        /// pair is mirrored across X = 0.
        /// </summary>
        private bool EnsureTouchupMirrorMap()
        {
            UMAMeshData meshData = touchupWeightSlot != null && touchupWeightSlot.asset != null ? touchupWeightSlot.asset.meshData : null;
            Vector3[] vertices = meshData != null ? meshData.vertices : null;
            if (vertices == null || vertices.Length == 0 || vertices.Length < meshData.vertexCount)
            {
                touchupMirrorVertices = null;
                touchupMirrorAsset = null;
                return false;
            }
            int count = meshData.vertexCount;
            if (touchupMirrorVertices != null && ReferenceEquals(touchupMirrorAsset, touchupWeightSlot.asset) && touchupMirrorVertexCount == count)
            {
                return true;
            }

            Vector3 planeNormal = Vector3.right;
            Vector3 planePoint = Vector3.zero;
            if (meshData.boneNameHashes != null && meshData.bindPoses != null)
            {
                var indexOfHash = new Dictionary<int, int>();
                for (int i = 0; i < meshData.boneNameHashes.Length && i < meshData.bindPoses.Length; i++)
                {
                    indexOfHash[meshData.boneNameHashes[i]] = i;
                }
                Vector3 sum = Vector3.zero;
                Vector3 middle = Vector3.zero;
                int pairs = 0;
                foreach (KeyValuePair<int, int> entry in indexOfHash)
                {
                    int otherHash = GetTouchupMirrorBoneHash(entry.Key);
                    // Each pair once.
                    if (otherHash == entry.Key || !indexOfHash.TryGetValue(otherHash, out int otherIndex) || otherIndex <= entry.Value)
                    {
                        continue;
                    }
                    Vector3 a = meshData.bindPoses[entry.Value].inverse.MultiplyPoint3x4(Vector3.zero);
                    Vector3 b = meshData.bindPoses[otherIndex].inverse.MultiplyPoint3x4(Vector3.zero);
                    Vector3 across = a - b;
                    if (across.sqrMagnitude < 1e-10f)
                    {
                        continue;
                    }
                    if (Vector3.Dot(across, sum) < 0f)
                    {
                        across = -across;
                    }
                    sum += across;
                    middle += (a + b) * 0.5f;
                    pairs++;
                }
                if (pairs > 0 && sum.sqrMagnitude > 1e-10f)
                {
                    planeNormal = sum.normalized;
                    planePoint = middle / pairs;
                }
            }

            Bounds bounds = new Bounds(vertices[0], Vector3.zero);
            for (int i = 1; i < count; i++)
            {
                bounds.Encapsulate(vertices[i]);
            }
            float tolerance = Mathf.Max(1e-5f, bounds.size.magnitude * 0.002f);
            float inverseCell = 1f / tolerance;
            var cells = new Dictionary<Vector3Int, List<int>>(count);
            for (int i = 0; i < count; i++)
            {
                Vector3Int key = GetTouchupPositionCell(vertices[i], inverseCell);
                if (!cells.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>(1);
                    cells.Add(key, list);
                }
                list.Add(i);
            }

            var mirror = new int[count];
            int mirrored = 0;
            float toleranceSqr = tolerance * tolerance;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = vertices[i];
                Vector3 reflected = p - 2f * Vector3.Dot(p - planePoint, planeNormal) * planeNormal;
                Vector3Int home = GetTouchupPositionCell(reflected, inverseCell);
                int best = -1;
                float bestDistance = toleranceSqr;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!cells.TryGetValue(new Vector3Int(home.x + dx, home.y + dy, home.z + dz), out List<int> list))
                            {
                                continue;
                            }
                            for (int k = 0; k < list.Count; k++)
                            {
                                float distance = (vertices[list[k]] - reflected).sqrMagnitude;
                                // Of vertices equally near, the vertex itself: one on the middle is its own other side.
                                if (distance < bestDistance || (distance <= bestDistance && list[k] == i))
                                {
                                    bestDistance = distance;
                                    best = list[k];
                                }
                            }
                        }
                    }
                }
                mirror[i] = best;
                if (best >= 0)
                {
                    mirrored++;
                }
            }
            touchupMirrorVertices = mirror;
            touchupMirrorAsset = touchupWeightSlot.asset;
            touchupMirrorVertexCount = count;
            touchupMirroredVertexCount = mirrored;
            return true;
        }

        // --- the stroke -------------------------------------------------------------------------------------

        /// <summary>What one stroke has done to a vertex. Vertices that are one point of the surface share one.</summary>
        private sealed class TouchupStrokeVertex
        {
            public List<BoneWeight1> baseWeights;
            /// <summary>The strongest part of the brush that reached the vertex itself.</summary>
            public float direct;
            /// <summary>The strongest part of the brush that reached its other side, with Mirror.</summary>
            public float mirrored;
        }

        private readonly Dictionary<int, TouchupStrokeVertex> touchupStrokeVertices = new Dictionary<int, TouchupStrokeVertex>();
        private readonly List<int> touchupBrushCandidates = new List<int>();
        private readonly Dictionary<int, float> touchupBrushInfluence = new Dictionary<int, float>();
        private bool touchupStrokeHeld;
        private bool touchupStrokeBonesResolved;
        private TouchupWeightPaintMode touchupStrokeOperation;
        private bool touchupStrokeErase;
        private float touchupStrokeStrength;
        private float touchupStrokeTargetWeight;
        private int touchupStrokeBoneHash;
        private int touchupStrokeMirrorBoneHash;
        private int touchupStrokeBoneIndex = -1;
        private int touchupStrokeMirrorBoneIndex = -1;
        private bool touchupStrokeMirror;
        private bool touchupStrokeNeedsBone;
        private bool touchupStrokeCanAddBone;
        private HashSet<int> touchupStrokeSelection;
        private bool touchupBrushHoverValid;
        private BrushSurfaceHit touchupBrushHover;
        private int touchupPaintControlId;

        /// <summary>The operation a stroke started now would use: Shift smooths, Ctrl inverts.</summary>
        private TouchupWeightPaintMode GetEffectiveTouchupPaintMode(Event currentEvent, out bool erase)
        {
            erase = false;
            TouchupWeightPaintMode mode = touchupWeightPaintMode;
            if (currentEvent == null)
            {
                return mode;
            }
            if (currentEvent.shift && !currentEvent.control)
            {
                return TouchupWeightPaintMode.Smooth;
            }
            if (currentEvent.control && !currentEvent.shift)
            {
                switch (mode)
                {
                    case TouchupWeightPaintMode.Add: return TouchupWeightPaintMode.Remove;
                    case TouchupWeightPaintMode.Remove: return TouchupWeightPaintMode.Add;
                    case TouchupWeightPaintMode.Replace:
                        erase = true;
                        return TouchupWeightPaintMode.Replace;
                }
            }
            return mode;
        }

        private bool IsTouchupWeightBrushTarget(SlotData slot)
        {
            return slot != null && touchupWeightSlot != null &&
                   (ReferenceEquals(slot, touchupWeightSlot) || string.Equals(slot.slotName, touchupWeightSlot.slotName, StringComparison.Ordinal));
        }

        /// <summary>Where the pointer's ray meets the slot being weighted. Other slots do not block the brush.</summary>
        private bool TryGetTouchupPaintHit(Vector2 guiPoint, out BrushSurfaceHit hit)
        {
            hit = default;
            if (touchupWeightSlot == null || VertexObject == null || BakedMesh == null)
            {
                return false;
            }
            BakedMesh.GetVertices(hitTestVertices);
            return TryFindBrushSurface(HandleUtility.GUIPointToWorldRay(guiPoint), IsTouchupWeightBrushTarget, hitTestVertices, out hit);
        }

        /// <summary>The mouse button went down in Paint mode: fixes what this stroke does. False when it cannot paint.</summary>
        private bool BeginTouchupPaintStroke(Event currentEvent)
        {
            EndTouchupWeightPaintStroke(true);
            touchupStrokeVertices.Clear();
            touchupStrokeHeld = false;
            touchupStrokeBonesResolved = false;
            touchupPaintStrokeBlocked = false;
            touchupSmearHasPreviousSample = false;
            touchupSmearPreviousCandidates.Clear();

            if (touchupPreviewWeights != null)
            {
                SetTouchupStatus("Apply or discard the numeric edits in the Touchup Weights window before painting.", MessageType.Warning);
                return false;
            }
            if (!EnsureTouchupPaintData(out string statusMessage))
            {
                SetTouchupStatus(statusMessage, MessageType.Error);
                return false;
            }

            TouchupWeightPaintMode mode = GetEffectiveTouchupPaintMode(currentEvent, out bool erase);
            bool needsBone = mode != TouchupWeightPaintMode.Smooth || touchupSmoothSelectedBoneOnly;
            if (needsBone && touchupWeightBoneHash == 0)
            {
                SetTouchupStatus("Choose a bone to paint first.", MessageType.Warning);
                return false;
            }
            if (needsBone && IsTouchupBoneLocked(touchupWeightBoneHash))
            {
                SetTouchupStatus("'" + GetBoneDisplayName(touchupWeightBoneHash, -1) + "' is locked. Unlock it to paint it.", MessageType.Warning);
                return false;
            }
            float strength = Mathf.Clamp01(touchupPaintStrengths[(int)mode]);
            if (strength <= BoneWeightMismatchTolerance)
            {
                SetTouchupStatus("Strength is 0, so the brush changes nothing.", MessageType.Warning);
                return false;
            }

            touchupStrokeSelection = null;
            if (touchupPaintSelectedVerticesOnly)
            {
                var selection = new HashSet<int>();
                List<VertexSelection> selected = GetTouchupSelectedVertices();
                for (int i = 0; i < selected.Count; i++)
                {
                    selection.Add(selected[i].vertexIndexOnSlot);
                }
                AddTouchupBuddies(selection);
                if (selection.Count == 0)
                {
                    SetTouchupStatus("Selected Vertices Only is on and no vertex is selected. Select vertices in Select mode, or turn it off.", MessageType.Warning);
                    return false;
                }
                touchupStrokeSelection = selection;
            }

            bool mirror = touchupPaintMirror && mode != TouchupWeightPaintMode.Smear;
            int mirrorHash = touchupWeightBoneHash;
            if (mirror && !EnsureTouchupMirrorMap())
            {
                mirror = false;
            }
            if (mirror && needsBone)
            {
                mirrorHash = GetTouchupMirrorBoneHash(touchupWeightBoneHash);
                if (IsTouchupBoneLocked(mirrorHash))
                {
                    SetTouchupStatus("'" + GetBoneDisplayName(mirrorHash, -1) + "', the bone on the other side, is locked. Unlock it or turn Mirror off.", MessageType.Warning);
                    return false;
                }
            }

            touchupStrokeOperation = mode;
            touchupStrokeErase = erase;
            touchupStrokeStrength = strength;
            touchupStrokeTargetWeight = erase ? 0f : Mathf.Clamp01(touchupPaintWeight);
            touchupStrokeBoneHash = touchupWeightBoneHash;
            touchupStrokeMirrorBoneHash = mirrorHash;
            touchupStrokeBoneIndex = -1;
            touchupStrokeMirrorBoneIndex = -1;
            touchupStrokeMirror = mirror;
            touchupStrokeNeedsBone = needsBone;
            touchupStrokeCanAddBone =
                mode == TouchupWeightPaintMode.Add ||
                (mode == TouchupWeightPaintMode.Replace && touchupStrokeTargetWeight > BoneWeightMismatchTolerance);
            touchupStrokeHeld = true;
            return true;
        }

        /// <summary>
        /// Finds the stroke's bones in the slot's bone table, binding them when the stroke can give a
        /// bone its first weight. Done when the brush first reaches a vertex, so a click that misses
        /// does not change the slot.
        /// </summary>
        private bool ResolveTouchupStrokeBones(out string statusMessage)
        {
            statusMessage = string.Empty;
            if (touchupStrokeBonesResolved)
            {
                return true;
            }
            if (!touchupStrokeNeedsBone)
            {
                touchupStrokeBonesResolved = true;
                return true;
            }
            UMAMeshData meshData = touchupWeightSlot.asset.meshData;
            if (!ResolveTouchupStrokeBone(meshData, touchupStrokeBoneHash, out touchupStrokeBoneIndex, out statusMessage))
            {
                return false;
            }
            if (touchupStrokeBoneIndex < 0)
            {
                statusMessage = "The slot has no weight on '" + GetBoneDisplayName(touchupStrokeBoneHash, -1) + "', so there is nothing for this operation to change.";
                return false;
            }
            touchupStrokeMirrorBoneIndex = touchupStrokeBoneIndex;
            if (touchupStrokeMirror && touchupStrokeMirrorBoneHash != touchupStrokeBoneHash &&
                !ResolveTouchupStrokeBone(meshData, touchupStrokeMirrorBoneHash, out touchupStrokeMirrorBoneIndex, out statusMessage))
            {
                return false;
            }
            touchupStrokeBonesResolved = true;
            return true;
        }

        private bool ResolveTouchupStrokeBone(UMAMeshData meshData, int boneHash, out int boneIndex, out string statusMessage)
        {
            statusMessage = string.Empty;
            boneIndex = GetBoundBoneIndex(meshData, boneHash);
            if (boneIndex >= 0 || !touchupStrokeCanAddBone)
            {
                return true;
            }
            Undo.RecordObject(touchupWeightSlot.asset, "Bind Weight Paint Bone");
            var binding = new VertexWeightEntry
            {
                boneIndex = -1,
                boneHash = boneHash,
                boneName = GetBoneDisplayName(boneHash, -1),
                weight = 1f
            };
            if (!EnsureEditedWeightBonesAreBound(meshData, new List<VertexWeightEntry> { binding }, out statusMessage))
            {
                return false;
            }
            boneIndex = binding.boneIndex >= 0 ? binding.boneIndex : GetBoundBoneIndex(meshData, boneHash);
            return true;
        }

        /// <summary>
        /// The slot's vertices under the brush at a point of the surface, with how strongly the brush
        /// reaches each. Honours Selected Vertices Only, Affect Hidden and Affect Backfacing.
        /// </summary>
        private void GatherTouchupBrushCandidates(Vector3 localCenter)
        {
            touchupBrushCandidates.Clear();
            touchupBrushInfluence.Clear();
            if (touchupWeightSlot == null || touchupWeightSlot.asset == null || BakedMesh == null || VertexObject == null)
            {
                return;
            }
            if (bakedVertices == null || bakedVertices.Length != BakedMesh.vertexCount)
            {
                RefreshBakedMeshCaches();
            }
            if (bakedVertices == null || bakedVertices.Length == 0)
            {
                return;
            }
            int start = touchupWeightSlot.vertexOffset;
            int count = Mathf.Min(touchupWeightSlot.asset.meshData.vertexCount, bakedVertices.Length - start);
            if (start < 0 || count <= 0)
            {
                return;
            }
            float radius = Mathf.Max(0.0001f, touchupPaintRadius);
            float radiusSqr = radius * radius;
            Transform space = VertexObject.transform;
            for (int vertexIndex = 0; vertexIndex < count; vertexIndex++)
            {
                if (touchupStrokeSelection != null && !touchupStrokeSelection.Contains(vertexIndex))
                {
                    continue;
                }
                int bakedIndex = start + vertexIndex;
                float distanceSqr = (bakedVertices[bakedIndex] - localCenter).sqrMagnitude;
                if (distanceSqr > radiusSqr)
                {
                    continue;
                }
                float influence = EvaluateTouchupPaintFalloff(Mathf.Sqrt(distanceSqr) / radius);
                if (influence <= 0.0005f)
                {
                    continue;
                }
                Vector2 screenPosition = HandleUtility.WorldToGUIPoint(space.TransformPoint(bakedVertices[bakedIndex]));
                if (!IsPaintCandidateVisible(bakedIndex, screenPosition, bakedVertices, bakedNormals))
                {
                    continue;
                }
                touchupBrushCandidates.Add(vertexIndex);
                touchupBrushInfluence[vertexIndex] = influence;
            }
        }

        private bool IsTouchupVertexAutoMasked(int vertexIndex)
        {
            return touchupAutoMaskConnectedVertices && touchupCrossSlotMaskedVertices != null &&
                   touchupCrossSlotMaskedVertices.Contains(vertexIndex);
        }

        /// <summary>Applies the brush where the pointer is. Returns true when a weight changed.</summary>
        private bool ApplyTouchupPaintSample(Event currentEvent)
        {
            if (!touchupStrokeHeld || touchupPaintStrokeBlocked)
            {
                return false;
            }
            if (!touchupBrushHoverValid)
            {
                if (touchupStrokeOperation == TouchupWeightPaintMode.Smear)
                {
                    // The stroke left the slot: it picks weights up again where it comes back.
                    touchupSmearHasPreviousSample = false;
                    touchupSmearPreviousCandidates.Clear();
                }
                return false;
            }

            GatherTouchupBrushCandidates(touchupBrushHover.localPoint);
            if (touchupStrokeOperation == TouchupWeightPaintMode.Smear)
            {
                return ApplyTouchupSmearSample(currentEvent);
            }
            if (touchupBrushCandidates.Count == 0)
            {
                return false;
            }
            int beforeMask = touchupBrushCandidates.Count;
            touchupBrushCandidates.RemoveAll(IsTouchupVertexAutoMasked);
            if (touchupBrushCandidates.Count == 0)
            {
                if (beforeMask > 0)
                {
                    SetTouchupStatus("Every vertex under the brush is protected by Auto-mask Connected Vertices.");
                }
                return false;
            }
            if (!ResolveTouchupStrokeBones(out string statusMessage))
            {
                touchupPaintStrokeBlocked = true;
                SetTouchupStatus(statusMessage, MessageType.Warning);
                return false;
            }
            if (!touchupPaintStrokeActive)
            {
                touchupPaintStrokeActive = true;
                touchupPaintStrokeWeights.Clear();
            }

            var changedVertices = new List<int>();
            for (int i = 0; i < touchupBrushCandidates.Count; i++)
            {
                int vertexIndex = touchupBrushCandidates[i];
                float influence = touchupBrushInfluence[vertexIndex];
                RaiseTouchupStrokeInfluence(vertexIndex, influence, false, changedVertices);
                if (!touchupStrokeMirror)
                {
                    continue;
                }
                int other = touchupMirrorVertices != null && vertexIndex < touchupMirrorVertices.Length ? touchupMirrorVertices[vertexIndex] : -1;
                if (other < 0 || other >= touchupWorkingWeights.Length || IsTouchupVertexAutoMasked(other) ||
                    (touchupStrokeSelection != null && !touchupStrokeSelection.Contains(other)))
                {
                    continue;
                }
                RaiseTouchupStrokeInfluence(other, influence, true, changedVertices);
            }
            if (changedVertices.Count == 0)
            {
                return false;
            }
            UpdateTouchupWeightVisualization(changedVertices);
            RepaintLinkedEditors();
            return true;
        }

        /// <summary>
        /// The brush reached a vertex (or its other side) with this much of its strength. When that is
        /// more than before in this stroke, the vertex's weights are worked out again from what they
        /// were when the stroke began.
        /// </summary>
        private void RaiseTouchupStrokeInfluence(int vertexIndex, float influence, bool mirroredSide, List<int> changedVertices)
        {
            if (!touchupStrokeVertices.TryGetValue(vertexIndex, out TouchupStrokeVertex record))
            {
                record = new TouchupStrokeVertex { baseWeights = CloneBoneWeightList(touchupWorkingWeights[vertexIndex]) };
                touchupStrokeVertices.Add(vertexIndex, record);
                int[] buddies = GetTouchupBuddies(vertexIndex);
                if (buddies != null)
                {
                    // One point of the surface: one record, so every copy gets the same result.
                    for (int i = 0; i < buddies.Length; i++)
                    {
                        if (buddies[i] >= 0 && buddies[i] < touchupWorkingWeights.Length)
                        {
                            touchupStrokeVertices[buddies[i]] = record;
                        }
                    }
                }
            }
            if (mirroredSide)
            {
                if (influence <= record.mirrored + 0.0005f) return;
                record.mirrored = influence;
            }
            else
            {
                if (influence <= record.direct + 0.0005f) return;
                record.direct = influence;
            }

            List<BoneWeight1> result = BuildTouchupStrokeWeights(vertexIndex, record);
            if (result == null)
            {
                return;
            }
            SetTouchupStrokeResult(vertexIndex, result, changedVertices);
            int[] others = GetTouchupBuddies(vertexIndex);
            if (others != null)
            {
                for (int i = 0; i < others.Length; i++)
                {
                    if (others[i] >= 0 && others[i] < touchupWorkingWeights.Length)
                    {
                        SetTouchupStrokeResult(others[i], result, changedVertices);
                    }
                }
            }
        }

        private void SetTouchupStrokeResult(int vertexIndex, List<BoneWeight1> weights, List<int> changedVertices)
        {
            if (BoneWeightListsApproximatelyEqual(touchupWorkingWeights[vertexIndex], weights))
            {
                return;
            }
            touchupWorkingWeights[vertexIndex] = CloneBoneWeightList(weights);
            touchupPaintStrokeWeights[vertexIndex] = CloneBoneWeightList(weights);
            if (!changedVertices.Contains(vertexIndex))
            {
                changedVertices.Add(vertexIndex);
            }
        }

        /// <summary>The weights a vertex ends the stroke with, from what it had when the stroke began.</summary>
        private List<BoneWeight1> BuildTouchupStrokeWeights(int vertexIndex, TouchupStrokeVertex record)
        {
            List<BoneWeight1> weights = CloneBoneWeightList(record.baseWeights);
            float strength = touchupStrokeStrength;
            int bone = touchupStrokeBoneIndex;
            int mirrorBone = touchupStrokeMirrorBoneIndex;
            if (touchupStrokeOperation == TouchupWeightPaintMode.Smooth)
            {
                if (!touchupSmoothSelectedBoneOnly)
                {
                    return SmoothAllTouchupWeights(vertexIndex, weights, Mathf.Clamp01(strength * Mathf.Max(record.direct, record.mirrored)));
                }
                if (mirrorBone == bone)
                {
                    return SmoothTouchupSelectedBone(vertexIndex, weights, bone, Mathf.Clamp01(strength * Mathf.Max(record.direct, record.mirrored)));
                }
                if (record.direct > 0f && bone >= 0)
                {
                    weights = SmoothTouchupSelectedBone(vertexIndex, weights, bone, Mathf.Clamp01(strength * record.direct));
                }
                if (record.mirrored > 0f && mirrorBone >= 0)
                {
                    weights = SmoothTouchupSelectedBone(vertexIndex, weights, mirrorBone, Mathf.Clamp01(strength * record.mirrored));
                }
                return weights;
            }

            if (mirrorBone == bone)
            {
                float influence = Mathf.Max(record.direct, record.mirrored);
                return SetTouchupBoneWeights(weights, bone, TouchupPaintTarget(GetWeightFromList(weights, bone), influence), -1, 0f);
            }
            // The bone on the vertex's own side and, with Mirror, the bone of the other side: both from
            // the starting weights, so the order the brush reached them in does not matter.
            bool direct = record.direct > 0f && bone >= 0;
            bool mirrored = record.mirrored > 0f && mirrorBone >= 0;
            return SetTouchupBoneWeights(
                weights,
                direct ? bone : -1,
                direct ? TouchupPaintTarget(GetWeightFromList(weights, bone), record.direct) : 0f,
                mirrored ? mirrorBone : -1,
                mirrored ? TouchupPaintTarget(GetWeightFromList(weights, mirrorBone), record.mirrored) : 0f);
        }

        private float TouchupPaintTarget(float currentWeight, float influence)
        {
            float amount = Mathf.Clamp01(touchupStrokeStrength * influence);
            switch (touchupStrokeOperation)
            {
                case TouchupWeightPaintMode.Add: return Mathf.Clamp01(currentWeight + amount);
                case TouchupWeightPaintMode.Remove: return Mathf.Clamp01(currentWeight - amount);
                default: return Mathf.Lerp(currentWeight, touchupStrokeTargetWeight, amount);
            }
        }

        /// <summary>
        /// Smear: each vertex under the brush takes the bone's weight from where the brush just was,
        /// by Strength and the brush's falloff. It works on every movement of the pointer.
        /// </summary>
        private bool ApplyTouchupSmearSample(Event currentEvent)
        {
            Vector2 smearDelta = Vector2.zero;
            bool firstSample = false;
            if (!touchupSmearHasPreviousSample)
            {
                touchupSmearHasPreviousSample = true;
                touchupSmearPreviousMousePosition = currentEvent.mousePosition;
                firstSample = true;
            }
            else
            {
                smearDelta = currentEvent.mousePosition - touchupSmearPreviousMousePosition;
                if (smearDelta.sqrMagnitude < 0.01f)
                {
                    return false;
                }
                touchupSmearPreviousMousePosition = currentEvent.mousePosition;
            }

            var sources = new List<int>(touchupBrushCandidates);
            touchupBrushCandidates.RemoveAll(IsTouchupVertexAutoMasked);
            if (firstSample || touchupBrushCandidates.Count == 0)
            {
                if (!firstSample && sources.Count > 0)
                {
                    SetTouchupStatus("Every vertex under the brush is protected by Auto-mask Connected Vertices.");
                }
                touchupSmearPreviousCandidates.Clear();
                touchupSmearPreviousCandidates.AddRange(sources);
                return false;
            }
            if (!ResolveTouchupStrokeBones(out string statusMessage))
            {
                touchupPaintStrokeBlocked = true;
                SetTouchupStatus(statusMessage, MessageType.Warning);
                return false;
            }
            int bone = touchupStrokeBoneIndex;
            Dictionary<int, float> targets = BuildTouchupSmearTargetWeights(
                touchupBrushCandidates, touchupSmearPreviousCandidates, smearDelta, bone);
            touchupSmearPreviousCandidates.Clear();
            touchupSmearPreviousCandidates.AddRange(sources);
            if (targets.Count == 0)
            {
                return false;
            }
            if (!touchupPaintStrokeActive)
            {
                touchupPaintStrokeActive = true;
                touchupPaintStrokeWeights.Clear();
            }

            var changedVertices = new List<int>();
            for (int i = 0; i < touchupBrushCandidates.Count; i++)
            {
                int vertexIndex = touchupBrushCandidates[i];
                if (!targets.TryGetValue(vertexIndex, out float sourceWeight))
                {
                    continue;
                }
                List<BoneWeight1> current = touchupWorkingWeights[vertexIndex];
                float amount = Mathf.Clamp01(touchupStrokeStrength * touchupBrushInfluence[vertexIndex]);
                float smeared = Mathf.Lerp(GetWeightFromList(current, bone), Mathf.Clamp01(sourceWeight), amount);
                List<BoneWeight1> result = SetTouchupBoneWeights(current, bone, smeared, -1, 0f);
                SetTouchupStrokeResult(vertexIndex, result, changedVertices);
                int[] buddies = GetTouchupBuddies(vertexIndex);
                if (buddies != null)
                {
                    for (int b = 0; b < buddies.Length; b++)
                    {
                        if (buddies[b] >= 0 && buddies[b] < touchupWorkingWeights.Length)
                        {
                            SetTouchupStrokeResult(buddies[b], result, changedVertices);
                        }
                    }
                }
            }
            if (changedVertices.Count == 0)
            {
                return false;
            }
            UpdateTouchupWeightVisualization(changedVertices);
            RepaintLinkedEditors();
            return true;
        }

        /// <summary>
        /// Constant Application: the stroke starts again from the weights as they are now, so the
        /// Smooth brush can work the same vertices once more.
        /// </summary>
        private void ReopenTouchupPaintStroke()
        {
            foreach (KeyValuePair<int, TouchupStrokeVertex> pair in touchupStrokeVertices)
            {
                if (pair.Key >= 0 && touchupWorkingWeights != null && pair.Key < touchupWorkingWeights.Length)
                {
                    pair.Value.baseWeights = CloneBoneWeightList(touchupWorkingWeights[pair.Key]);
                }
                pair.Value.direct = 0f;
                pair.Value.mirrored = 0f;
            }
        }

        private void ClearTouchupStrokeRecords()
        {
            touchupStrokeVertices.Clear();
            touchupStrokeHeld = false;
            touchupStrokeBonesResolved = false;
            touchupStrokeSelection = null;
        }

        // --- picking the bone in the Scene view ----------------------------------------------------

        /// <summary>
        /// Ctrl+Shift+click: makes the bone under the pointer the bone being weighted. A drawn bone
        /// under the pointer wins; otherwise the bone with the most weight on the slot's vertex there.
        /// </summary>
        private bool PickTouchupWeightBoneAt(Vector2 guiPoint)
        {
            int hash = 0;
            LoadTouchupPosePrefs();
            if (touchupShowBones)
            {
                Transform bone = PickTouchupBone(TouchupPoseRenderer, guiPoint);
                if (bone != null)
                {
                    hash = UMAUtils.StringToHash(bone.name);
                }
            }
            if (hash == 0 && TryGetTouchupPaintHit(guiPoint, out BrushSurfaceHit hit) && EnsureTouchupPaintData(out _))
            {
                int[] triangles = GetBakedTriangles();
                int first = hit.triangleIndex * 3;
                int start = touchupWeightSlot.vertexOffset;
                UMAMeshData meshData = touchupWeightSlot.asset.meshData;
                float bestDistance = float.MaxValue;
                int bestVertex = -1;
                for (int corner = 0; corner < 3 && first + corner < triangles.Length; corner++)
                {
                    int vertexIndex = triangles[first + corner] - start;
                    if (vertexIndex < 0 || vertexIndex >= touchupWorkingWeights.Length || triangles[first + corner] >= hitTestVertices.Count)
                    {
                        continue;
                    }
                    float distance = (hitTestVertices[triangles[first + corner]] - hit.localPoint).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestVertex = vertexIndex;
                    }
                }
                if (bestVertex >= 0)
                {
                    List<BoneWeight1> weights = touchupWorkingWeights[bestVertex];
                    float best = 0f;
                    for (int i = 0; i < weights.Count; i++)
                    {
                        if (weights[i].weight > best)
                        {
                            best = weights[i].weight;
                            hash = GetSlotBoneHash(meshData, weights[i].boneIndex);
                        }
                    }
                }
            }
            if (hash == 0)
            {
                SetTouchupStatus("No bone there. Ctrl+Shift+click the slot, or a drawn bone, to pick the bone to paint.");
                return false;
            }
            TouchupWeightBoneHash = hash;
            SetTouchupStatus("Painting '" + GetBoneDisplayName(hash, -1) + "'.");
            RepaintLinkedEditors();
            SceneView.RepaintAll();
            return true;
        }

        // --- Scene view -------------------------------------------------------------------------------------

        /// <summary>[ and ] make the brush of the current mode smaller and larger. True when the key was taken.</summary>
        private bool HandleTouchupBrushSizeKeys(Event currentEvent)
        {
            if (currentEvent.type != EventType.KeyDown || EditorGUIUtility.editingTextField ||
                currentEvent.control || currentEvent.alt || currentEvent.command ||
                (currentEvent.keyCode != KeyCode.LeftBracket && currentEvent.keyCode != KeyCode.RightBracket))
            {
                return false;
            }
            LoadTouchupPaintPrefs();
            bool larger = currentEvent.keyCode == KeyCode.RightBracket;
            if (touchupWeightTool == TouchupWeightTool.Paint)
            {
                float mm = touchupPaintRadius * 1000f;
                mm = larger ? Mathf.Max(mm + 1f, mm * 1.1f) : Mathf.Min(mm - 1f, mm / 1.1f);
                touchupPaintRadius = Mathf.Clamp(Mathf.Round(mm) / 1000f, StageBrushSize.MinRadiusMm / 1000f, StageBrushSize.MaxRadiusMm / 1000f);
            }
            else if (touchupWeightTool == TouchupWeightTool.Select)
            {
                float pixels = selectionBrushRadiusPixels;
                pixels = larger ? Mathf.Max(pixels + 1f, pixels * TouchupSelectRadiusStep) : Mathf.Min(pixels - 1f, pixels / TouchupSelectRadiusStep);
                selectionBrushRadiusPixels = Mathf.Clamp(Mathf.RoundToInt(pixels), MinSelectionBrushRadiusPixels, MaxSelectionBrushRadiusPixels);
            }
            else
            {
                return false;
            }
            SaveTouchupPaintPrefs();
            currentEvent.Use();
            SceneView.RepaintAll();
            return true;
        }

        /// <summary>Paint mode in the Scene view: the brush, its modifier keys, and the cursor.</summary>
        private void HandleTouchupPaintSceneGUI(SceneView sceneView, Event currentEvent, bool mouseOverAnyWindow)
        {
            LoadTouchupPaintPrefs();
            LoadTouchupPosePrefs();
            touchupPaintControlId = GUIUtility.GetControlID(GetHashCode() ^ 0x7A1D7, FocusType.Passive);
            bool pointerUsable = !mouseOverAnyWindow && !currentEvent.alt;
            if (currentEvent.type == EventType.Layout && pointerUsable)
            {
                HandleUtility.AddDefaultControl(touchupPaintControlId);
            }
            if (currentEvent.type == EventType.Repaint && touchupShowBones)
            {
                DrawTouchupSkeleton(TouchupPoseRenderer, false);
            }

            bool holding = GUIUtility.hotControl == touchupPaintControlId;
            EventType type = currentEvent.type;
            if (type == EventType.MouseMove || type == EventType.MouseDrag || type == EventType.MouseDown || type == EventType.Repaint)
            {
                touchupBrushHoverValid = (pointerUsable || holding) && TryGetTouchupPaintHit(currentEvent.mousePosition, out touchupBrushHover);
            }

            if (type == EventType.MouseDown && currentEvent.button == 0 && pointerUsable)
            {
                if (currentEvent.control && currentEvent.shift)
                {
                    PickTouchupWeightBoneAt(currentEvent.mousePosition);
                }
                else if (BeginTouchupPaintStroke(currentEvent))
                {
                    GUIUtility.hotControl = touchupPaintControlId;
                    ApplyTouchupPaintSample(currentEvent);
                }
                currentEvent.Use();
            }
            else if (type == EventType.MouseDrag && currentEvent.button == 0 && holding)
            {
                ApplyTouchupPaintSample(currentEvent);
                currentEvent.Use();
            }
            else if (currentEvent.rawType == EventType.MouseUp && currentEvent.button == 0 && holding)
            {
                GUIUtility.hotControl = 0;
                EndTouchupWeightPaintStroke(true);
                if (type == EventType.MouseUp)
                {
                    currentEvent.Use();
                }
            }
            else if (type == EventType.MouseLeaveWindow && touchupStrokeHeld && !holding)
            {
                EndTouchupWeightPaintStroke(true);
            }
            else if (type == EventType.Repaint)
            {
                if (holding && touchupStrokeHeld && PrepareTouchupConstantSmooth())
                {
                    ApplyTouchupPaintSample(currentEvent);
                }
                if (pointerUsable || holding)
                {
                    DrawTouchupPaintCursor(currentEvent);
                }
            }

            DrawHandles(SelectedVertexes);
            if (type == EventType.Repaint || type == EventType.MouseMove)
            {
                sceneView.Repaint();
            }
        }

        private static Color TouchupPaintCursorColor(TouchupWeightPaintMode mode, bool erase)
        {
            if (erase)
            {
                return new Color(1f, 0.35f, 0.25f, 1f);
            }
            switch (mode)
            {
                case TouchupWeightPaintMode.Add: return new Color(0.35f, 0.95f, 0.4f, 1f);
                case TouchupWeightPaintMode.Remove: return new Color(1f, 0.35f, 0.25f, 1f);
                case TouchupWeightPaintMode.Smooth: return new Color(1f, 0.85f, 0.2f, 1f);
                case TouchupWeightPaintMode.Smear: return new Color(0.85f, 0.55f, 1f, 1f);
                default: return new Color(0.25f, 0.75f, 1f, 1f);
            }
        }

        /// <summary>
        /// The brush on the surface, in the colour of what it will do: blue Replace, green Add, red
        /// Remove (or erase), yellow Smooth, violet Smear. With Mirror, a dimmer ring on the other side.
        /// </summary>
        private void DrawTouchupPaintCursor(Event currentEvent)
        {
            TouchupWeightPaintMode mode;
            bool erase;
            if (touchupStrokeHeld)
            {
                mode = touchupStrokeOperation;
                erase = touchupStrokeErase;
            }
            else
            {
                mode = GetEffectiveTouchupPaintMode(currentEvent, out erase);
            }
            Color color = TouchupPaintCursorColor(mode, erase);
            if (!touchupBrushHoverValid || VertexObject == null)
            {
                // Off the slot: a small ring at the pointer, so the brush does not just vanish.
                Handles.BeginGUI();
                Color previous = Handles.color;
                Handles.color = new Color(color.r, color.g, color.b, 0.45f);
                Handles.DrawWireDisc(currentEvent.mousePosition, Vector3.forward, 5f);
                Handles.color = previous;
                Handles.EndGUI();
                return;
            }

            Transform space = VertexObject.transform;
            Vector3 point = space.TransformPoint(touchupBrushHover.localPoint);
            Vector3 normal = space.TransformDirection(touchupBrushHover.localFaceNormal).normalized;
            DrawTouchupBrushRing(point, normal, color);

            bool mirror = touchupStrokeHeld ? touchupStrokeMirror : touchupPaintMirror && mode != TouchupWeightPaintMode.Smear;
            if (!mirror || !EnsureTouchupMirrorMap() || bakedVertices == null)
            {
                return;
            }
            int[] triangles = GetBakedTriangles();
            int first = touchupBrushHover.triangleIndex * 3;
            int start = touchupWeightSlot.vertexOffset;
            if (first < 0 || first >= triangles.Length)
            {
                return;
            }
            int vertexIndex = triangles[first] - start;
            int other = vertexIndex >= 0 && vertexIndex < touchupMirrorVertices.Length ? touchupMirrorVertices[vertexIndex] : -1;
            if (other < 0 || other == vertexIndex || start + other >= bakedVertices.Length || triangles[first] >= bakedVertices.Length)
            {
                return;
            }
            // The other side of the vertex the pointer is at, moved by the same step the pointer is from it.
            Vector3 otherPoint = space.TransformPoint(bakedVertices[start + other]);
            Vector3 otherNormal = bakedNormals != null && start + other < bakedNormals.Length
                ? space.TransformDirection(bakedNormals[start + other]).normalized
                : normal;
            DrawTouchupBrushRing(otherPoint, otherNormal, new Color(color.r, color.g, color.b, 0.55f));
        }

        private void DrawTouchupBrushRing(Vector3 point, Vector3 normal, Color color)
        {
            if (normal.sqrMagnitude < 1e-6f)
            {
                normal = Vector3.up;
            }
            UnityEngine.Rendering.CompareFunction previousZTest = Handles.zTest;
            Color previousColor = Handles.color;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            float radius = Mathf.Max(0.0001f, touchupPaintRadius);
            Handles.color = new Color(0f, 0f, 0f, 0.7f * color.a);
            Handles.DrawWireDisc(point, normal, radius, 4f);
            Handles.color = color;
            Handles.DrawWireDisc(point, normal, radius, 2f);
            Handles.DrawLine(point, point + (normal * radius * 0.35f), 2f);
            Handles.color = previousColor;
            Handles.zTest = previousZTest;
        }

        // --- the Scene view panel ---------------------------------------------------------------------

        private void SetTouchupWeightTool(TouchupWeightTool tool)
        {
            if (tool == touchupWeightTool)
            {
                return;
            }
            CancelInteraction();
            EndTouchupWeightPaintStroke(true);
            if (GUIUtility.hotControl == touchupPaintControlId && touchupPaintControlId != 0)
            {
                GUIUtility.hotControl = 0;
            }
            touchupWeightTool = tool;
            selectionBrushedVerticesThisStroke.Clear();
            touchupPaintStatusMessage = string.Empty;
            SceneView.RepaintAll();
        }

        private void DrawTouchupWeightsTools(SceneView sceneView)
        {
            sceneToolMode = SceneToolMode.SelectionBrush;
            currentDefineMode = DefineMode.DefineVertexSet;
            selectionBrushShape = SelectionBrushShape.Circle;
            currentMode = selectMode.Add;
            selectionBrushModeSet = true;
            selectionBrushModeState = true;
            LoadTouchupPaintPrefs();
            LoadTouchupPosePrefs();

            TouchupWeightTool requestedTool = (TouchupWeightTool)GUILayout.Toolbar((int)touchupWeightTool, TouchupToolContents);
            if (requestedTool != touchupWeightTool)
            {
                SetTouchupWeightTool(requestedTool);
            }
            EditorGUILayout.LabelField(
                new GUIContent("Slot", "The slot being weighted. Choose it in the Touchup Weights window."),
                new GUIContent(touchupWeightSlot != null ? touchupWeightSlot.slotName : "No slot selected"),
                EditorStyles.miniBoldLabel);

            EditorGUI.BeginChangeCheck();
            switch (touchupWeightTool)
            {
                case TouchupWeightTool.Pose:
                    DrawTouchupPoseOptions();
                    break;
                case TouchupWeightTool.Select:
                    DrawTouchupSelectOptions();
                    break;
                default:
                    DrawTouchupPaintOptions();
                    break;
            }
            DrawTouchupDisplayOptions();
            if (EditorGUI.EndChangeCheck())
            {
                SaveTouchupPaintPrefs();
                SceneView.RepaintAll();
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Frame Slot", "Move the Scene camera to show the whole slot.")) && sceneView != null)
            {
                FrameTouchupWeightSlot(sceneView);
            }
            if (GUILayout.Button(new GUIContent("Weights Window", "Show the Touchup Weights window: the slot, the bones and their locks, and the selected vertices' weights as numbers.")))
            {
                if (touchupWeightsWindow != null)
                {
                    touchupWeightsWindow.Focus();
                }
                else
                {
                    touchupWeightsWindow = UmaTouchupWeightsWindow.Open(this);
                }
                GUIUtility.ExitGUI();
            }
            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// Before the stage closes: unsaved weights are saved or dropped, or the close is called off.
        /// The Touchup Weights window asks when it is open (it also knows of numbers not applied yet);
        /// when it was closed, the stage asks.
        /// </summary>
        private bool ResolveTouchupUnsavedBeforeClose()
        {
            EndTouchupWeightPaintStroke(true);
            if (touchupWeightsWindow != null)
            {
                return touchupWeightsWindow.TryResolveUnsavedChangesBeforeClose();
            }
            ClearTouchupWeightPreview();
            int pending = touchupPendingPaintWeights.Count;
            if (pending == 0)
            {
                return true;
            }
            int choice = EditorUtility.DisplayDialogComplex(
                "Unsaved Touchup Weights",
                pending + " vertex(es) have weight changes that are not saved.",
                "Save",
                "Discard",
                "Cancel");
            if (choice == 2)
            {
                return false;
            }
            if (choice == 1)
            {
                RevertPendingTouchupPaintWeights();
                return true;
            }
            if (!TrySavePendingTouchupPaintWeights(out string message))
            {
                SetTouchupStatus(message, MessageType.Error);
                return false;
            }
            return true;
        }

        private void DrawTouchupSelectOptions()
        {
            if (DrawSectionFoldout(ref showTouchupBrushSection, "Brush"))
            {
                selectionBrushRadiusPixels = EditorGUILayout.IntSlider(
                    new GUIContent("Radius (pixels)", "The size of the selection circle on screen. [ and ] change it."),
                    selectionBrushRadiusPixels, MinSelectionBrushRadiusPixels, MaxSelectionBrushRadiusPixels);
                selectObscured = EditorGUILayout.Toggle(
                    new GUIContent("Select Obscured", "Also select vertices hidden behind the surface you see."),
                    selectObscured);
                using (new EditorGUI.DisabledScope(!selectObscured))
                {
                    selectFacingAway = EditorGUILayout.Toggle(
                        new GUIContent("Select Backfacing", "Also select vertices that face away from the camera."),
                        selectFacingAway);
                }
                DrawTouchupClearSelectionButton();
            }
            if (DrawSectionFoldout(ref showTouchupMaskSection, "Smooth the Selection"))
            {
                touchupSelectionSmoothPercentage = EditorGUILayout.IntSlider(
                    new GUIContent("Amount (%)", "How far each selected vertex's weights move towards the average of the vertices it is connected to."),
                    touchupSelectionSmoothPercentage, 0, 100);
                touchupAutoMaskConnectedVertices = EditorGUILayout.Toggle(
                    new GUIContent("Auto-mask Connected", "Leave vertices that sit on a vertex of another slot as they are, so the slots do not come apart where they join."),
                    touchupAutoMaskConnectedVertices);
                using (new EditorGUI.DisabledScope(TouchupSelectionCount == 0 || touchupSelectionSmoothPercentage <= 0))
                {
                    if (GUILayout.Button(new GUIContent("Smooth Vertex Weights", "Smooth the weights of the selected vertices once. Locked bones keep their weight.")))
                    {
                        SmoothSelectedTouchupVertexWeights();
                    }
                }
            }
        }

        private void DrawTouchupClearSelectionButton()
        {
            int selected = TouchupSelectionCount;
            using (new EditorGUI.DisabledScope(selected == 0))
            {
                if (GUILayout.Button(new GUIContent(
                        selected > 0 ? "Clear Selection (" + selected + ")" : "Clear Selection",
                        "Deselect every vertex.")))
                {
                    ClearTouchupSelection();
                }
            }
        }

        private void DrawTouchupPaintBonePopup()
        {
            List<TouchupBoneInfo> infos = GetTouchupBoneInfos();
            if (touchupBonePopupContents == null || touchupBonePopupContents.Length != infos.Count)
            {
                touchupBonePopupContents = new GUIContent[infos.Count];
                for (int i = 0; i < infos.Count; i++)
                {
                    // A slash would open a submenu.
                    string name = infos[i].option.boneName.Replace('/', '∕');
                    touchupBonePopupContents[i] = new GUIContent(infos[i].weightedVertexCount > 0 ? name : name + "   (no weight)");
                }
            }
            int current = -1;
            for (int i = 0; i < infos.Count; i++)
            {
                if (infos[i].option.boneHash == touchupWeightBoneHash)
                {
                    current = i;
                    break;
                }
            }
            GUILayout.BeginHorizontal();
            int chosen = EditorGUILayout.Popup(
                new GUIContent("Bone", "The bone the brush paints. Bones the slot has weight on come first. Ctrl+Shift+click in the Scene view picks the bone under the pointer."),
                current, touchupBonePopupContents);
            using (new EditorGUI.DisabledScope(touchupWeightBoneHash == 0))
            {
                bool locked = IsTouchupBoneLocked(touchupWeightBoneHash);
                bool wanted = GUILayout.Toggle(
                    locked,
                    new GUIContent(locked ? "Locked" : "Lock", "A locked bone keeps its weight on every vertex: painting other bones shares out only what the unlocked bones have. A locked bone cannot be painted."),
                    EditorStyles.miniButton, GUILayout.Width(52f));
                if (wanted != locked)
                {
                    SetTouchupBoneLocked(touchupWeightBoneHash, wanted);
                }
            }
            GUILayout.EndHorizontal();
            if (chosen != current && chosen >= 0 && chosen < infos.Count)
            {
                TouchupWeightBoneHash = infos[chosen].option.boneHash;
                RepaintLinkedEditors();
            }
        }

        private string TouchupPaintOperationHelp()
        {
            switch (touchupWeightPaintMode)
            {
                case TouchupWeightPaintMode.Replace:
                    return "Moves the bone's weight towards Weight, by Strength. The other bones share what is left.";
                case TouchupWeightPaintMode.Add:
                    return "Raises the bone's weight by up to Strength in one stroke. The other bones give it up.";
                case TouchupWeightPaintMode.Remove:
                    return "Lowers the bone's weight by up to Strength in one stroke. The other bones take it over; a vertex that has no other bone keeps its weight.";
                case TouchupWeightPaintMode.Smooth:
                    return touchupSmoothSelectedBoneOnly
                        ? "Moves the bone's weight towards the average of the connected vertices, by Strength."
                        : "Moves every bone's weight towards the average of the connected vertices, by Strength.";
                default:
                    return "Drags the bone's weight along the stroke, by Strength.";
            }
        }

        private void DrawTouchupPaintOptions()
        {
            DrawTouchupPaintBonePopup();
            GUILayout.Space(2f);
            touchupWeightPaintMode = (TouchupWeightPaintMode)GUILayout.Toolbar((int)touchupWeightPaintMode, TouchupPaintOperationContents);
            EditorGUILayout.LabelField(TouchupPaintOperationHelp(), EditorStyles.wordWrappedMiniLabel);

            if (DrawSectionFoldout(ref showTouchupBrushSection, "Brush"))
            {
                if (touchupWeightPaintMode == TouchupWeightPaintMode.Replace)
                {
                    touchupPaintWeight = EditorGUILayout.Slider(
                        new GUIContent("Weight", "The weight Replace paints towards: 1 gives the vertex wholly to this bone, 0 takes the bone off it."),
                        touchupPaintWeight, 0f, 1f);
                }
                int operation = (int)touchupWeightPaintMode;
                touchupPaintStrengths[operation] = EditorGUILayout.Slider(
                    new GUIContent("Strength", "How much one stroke does at the middle of the brush. Each operation remembers its own."),
                    touchupPaintStrengths[operation], 0f, 1f);
                touchupPaintRadius = StageBrushSize.RadiusSlider(
                    new GUIContent("Radius (mm)", "The size of the brush on the surface. [ and ] change it."),
                    touchupPaintRadius);
                int falloffIndex = Mathf.Max(0, Array.IndexOf(TouchupFalloffValues, touchupPaintFalloff));
                falloffIndex = EditorGUILayout.Popup(
                    new GUIContent("Falloff", "How the brush weakens from its middle to its edge."),
                    falloffIndex, TouchupFalloffContents);
                touchupPaintFalloff = TouchupFalloffValues[Mathf.Clamp(falloffIndex, 0, TouchupFalloffValues.Length - 1)];

                if (touchupWeightPaintMode == TouchupWeightPaintMode.Smooth)
                {
                    touchupSmoothSelectedBoneOnly = EditorGUILayout.Toggle(
                        new GUIContent("Selected Bone Only", "Smooth only the bone being painted. Off: all bones are smoothed together."),
                        touchupSmoothSelectedBoneOnly);
                    DrawTouchupConstantSmoothOptions();
                }

                using (new EditorGUI.DisabledScope(touchupWeightPaintMode == TouchupWeightPaintMode.Smear))
                {
                    touchupPaintMirror = EditorGUILayout.Toggle(
                        new GUIContent("Mirror Left/Right", "Paint the other side of the slot too, with the bone of the same name on the other side. Not for Smear."),
                        touchupPaintMirror);
                }
                if (touchupPaintMirror && touchupWeightPaintMode != TouchupWeightPaintMode.Smear && touchupWeightSlot != null && touchupWeightSlot.asset != null)
                {
                    int mirrored = TouchupMirroredVertexCount;
                    int total = touchupWeightSlot.asset.meshData.vertexCount;
                    int otherHash = GetTouchupMirrorBoneHash(touchupWeightBoneHash);
                    string otherBone = otherHash != touchupWeightBoneHash ? GetBoneDisplayName(otherHash, -1) : "the same bone";
                    EditorGUILayout.LabelField(
                        "Other side: " + otherBone + ". " + mirrored + " of " + total + " vertices have a vertex on the other side.",
                        EditorStyles.wordWrappedMiniLabel);
                }
                EditorGUILayout.LabelField(
                    "Ctrl: invert (erase)   Shift: smooth   Ctrl+Shift+click: pick bone   [ ]: size",
                    EditorStyles.wordWrappedMiniLabel);
            }

            if (DrawSectionFoldout(ref showTouchupMaskSection, "Masks"))
            {
                touchupPaintSelectedVerticesOnly = EditorGUILayout.Toggle(
                    new GUIContent("Selected Vertices Only", "Paint only the vertices selected in Select mode."),
                    touchupPaintSelectedVerticesOnly);
                if (touchupPaintSelectedVerticesOnly)
                {
                    if (TouchupSelectionCount == 0)
                    {
                        EditorGUILayout.HelpBox("No vertex is selected, so the brush paints nothing. Select vertices in Select mode.", MessageType.Warning);
                    }
                    else
                    {
                        DrawTouchupClearSelectionButton();
                    }
                }
                touchupAutoMaskConnectedVertices = EditorGUILayout.Toggle(
                    new GUIContent("Auto-mask Connected", "Leave vertices that sit on a vertex of another slot as they are, so the slots do not come apart where they join."),
                    touchupAutoMaskConnectedVertices);
                if (touchupAutoMaskConnectedVertices && touchupCrossSlotMaskedVertices != null && touchupCrossSlotMaskedVertices.Count > 0)
                {
                    EditorGUILayout.LabelField(touchupCrossSlotMaskedVertices.Count + " vertices protected.", EditorStyles.miniLabel);
                }
                selectObscured = EditorGUILayout.Toggle(
                    new GUIContent("Affect Hidden", "Also paint vertices hidden behind the surface you see."),
                    selectObscured);
                selectFacingAway = EditorGUILayout.Toggle(
                    new GUIContent("Affect Backfacing", "Also paint vertices that face away from the camera."),
                    selectFacingAway);
                int lockedCount = TouchupLockedBoneCount;
                if (lockedCount > 0)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(
                        new GUIContent(lockedCount + (lockedCount == 1 ? " bone locked" : " bones locked"), "Locked bones keep their weight on every vertex. Lock and unlock bones here, or in the Touchup Weights window."),
                        EditorStyles.miniLabel);
                    if (GUILayout.Button(new GUIContent("Unlock All", "Unlock every bone."), EditorStyles.miniButton, GUILayout.Width(80f)))
                    {
                        ClearTouchupBoneLocks();
                    }
                    GUILayout.EndHorizontal();
                }
            }
        }

        private void DrawTouchupDisplayOptions()
        {
            if (!DrawSectionFoldout(ref showTouchupDisplaySection, "Display"))
            {
                return;
            }
            DrawTouchupShowBonesOptions();
            if (touchupWeightTool != TouchupWeightTool.Pose)
            {
                HandlesSize = EditorGUILayout.Slider(
                    new GUIContent("Handle Size", "The size of the dots on the selected vertices."),
                    HandlesSize, 0f, 0.04f);
            }
            EditorGUI.BeginChangeCheck();
            touchupLiveUpdate = EditorGUILayout.Toggle(
                new GUIContent("Live Update", "Work out the changed vertices' positions again every editor frame, so the mesh follows the brush during a stroke and follows the bones when something else moves them. Off: positions update when a stroke ends. Slower on large slots."),
                touchupLiveUpdate);
            if (EditorGUI.EndChangeCheck() && touchupLiveUpdate)
            {
                OnTouchupLiveUpdate();
            }
        }

        private string TouchupIdleStatus()
        {
            switch (touchupWeightTool)
            {
                case TouchupWeightTool.Select:
                    return "Drag to select vertices of the slot. Shift adds, Ctrl removes; a click on empty space clears.";
                case TouchupWeightTool.Pose:
                    return "Click a bone, then turn it with the rings or the sliders. The pose is not saved.";
                default:
                    return "Drag over the slot to paint the bone's weight.";
            }
        }

        /// <summary>
        /// The panel's last lines, always in the same place: what just happened, how many vertices
        /// have changes that are not saved, and Save and Revert.
        /// </summary>
        private void DrawTouchupStatusBar()
        {
            GUILayout.Space(2f);
            bool idle = string.IsNullOrEmpty(touchupPaintStatusMessage);
            Rect statusRect = GUILayoutUtility.GetRect(1f, 46f, GUILayout.ExpandWidth(true));
            EditorGUI.HelpBox(statusRect, idle ? TouchupIdleStatus() : touchupPaintStatusMessage, idle ? MessageType.None : touchupPaintStatusType);

            int pending = touchupPendingPaintWeights.Count;
            bool previewing = touchupPreviewWeights != null;
            GUILayout.BeginHorizontal();
            GUILayout.Label(
                new GUIContent(
                    pending > 0 ? pending + (pending == 1 ? " vertex not saved" : " vertices not saved") : "Everything is saved",
                    previewing
                        ? "Numeric edits are being previewed. Apply or discard them in the Touchup Weights window."
                        : "Painted, smoothed, copied and applied numeric weights are kept here until you save them to the slot."),
                pending > 0 ? EditorStyles.boldLabel : EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(pending == 0 || previewing))
            {
                if (GUILayout.Button(new GUIContent("Save", "Write the changed weights to the slot's asset in the project."), GUILayout.Width(52f)))
                {
                    EndTouchupWeightPaintStroke(true);
                    if (!TrySavePendingTouchupPaintWeights(out string message))
                    {
                        SetTouchupStatus(message, MessageType.Error);
                    }
                    GUIUtility.ExitGUI();
                }
            }
            using (new EditorGUI.DisabledScope(pending == 0))
            {
                if (GUILayout.Button(new GUIContent("Revert", "Put back the weights as they were last saved. Undo brings the changes back."), GUILayout.Width(56f)))
                {
                    EndTouchupWeightPaintStroke(true);
                    RevertPendingTouchupPaintWeights();
                    GUIUtility.ExitGUI();
                }
            }
            GUILayout.EndHorizontal();
        }
    }
}
