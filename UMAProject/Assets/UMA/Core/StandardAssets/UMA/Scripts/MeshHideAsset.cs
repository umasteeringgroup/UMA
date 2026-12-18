#define UMA_COMPRESS_HIDDENVERTEXESBYUV
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Serialization;
using System.Collections.Specialized;
using Unity.Collections;
using System;
#if UNITY_EDITOR
using System.IO;
using System.IO.Compression;
#endif


namespace UMA
{

    /// <summary>
    /// This ScriptableObject class is used for advanced mesh hiding with UMA and the DCS.  
    /// </summary>
    /// <remarks>
    /// This class simply stores a link to a SlotDataAsset (the slot to get hiding applied to) and a list of the slot's triangles as a BitArray.
    /// Each bit indicates a flag of whether the triangle should be hidden or not in the final generated UMA.
    /// After creating the MeshHideAsset, it can then be added to a list in a wardrobe recipes.  This makes it so when the wardrobe recipe is active and the slot associated
    /// with the MeshHideAsset is found in the UMA recipe, then apply the triangle hiding to the slot.  MeshHideAsset's are also unioned, so multiple MeshHideAssets with
    /// the same slotData can combine to hide their unioned list.
    /// </remarks>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class MeshHideAsset : ScriptableObject, ISerializationCallbackReceiver
    {
        const int bitArraySize = 512;   // bit array dimensions are 512x512. We will index into this as if it were a texture, u*512 + (v * *512x512), 
                                        // This will let us find the bit for any vertex on the triangle,and we will store the visibility of the vertex.
                                        // Then we can determine the visibility of the triangle by checking the visibility of its vertices.
                                        // We can use the same strict flags as we do when calculating the MeshHideAsset LOD levels -- TriangleHideStrategy. 
                                        //                     "Strict: hide only if ALL 3 vertices were previously hidden.\n" +
                                        //                     "Weighted: hide if 2 or more vertices were previously hidden.\n" +
                                        //                     "Conservative: hide if ANY 1 vertex was previously hidden."),
        public enum TriangleHideStrategy
        {
            Strict,
            Conservative,
            Weighted
        }

        public static TriangleHideStrategy HideStrategy = TriangleHideStrategy.Conservative;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void StaticInitializeOnLoad()
        {
            HideStrategy = TriangleHideStrategy.Conservative;
        }

#if UNITY_EDITOR
        public bool NeedsRebuildFromUV()
        {
            var sda = asset;
            if (sda == null || UMAMeshData.IsNullOrEmptyMeshData(sda.meshData))
            {
                return false;
            }
            if (AssetHash == 0)
            {
                return false;
            }

            ulong current = sda.meshData.CalculateHashCode();
            return current != AssetHash;
        }

        public void UpdateEditorHashAndUVMaskFromFlags(SlotDataAsset sourceSlot = null)
        {
            InvalidateGeneratedLODMasks();
            var sda = sourceSlot != null ? sourceSlot : asset;
            if (sda == null || UMAMeshData.IsNullOrEmptyMeshData(sda.meshData))
            {
                return;
            }

            AssetHash = sda.meshData.CalculateHashCode();

            if (HiddenVertexesByUV == null || HiddenVertexesByUV.Length != bitArraySize * bitArraySize)
            {
                HiddenVertexesByUV = new BitArray(bitArraySize * bitArraySize);
            }
            else
            {
                HiddenVertexesByUV.SetAll(false);
            }

            if (_triangleFlags == null || _triangleFlags.Length == 0)
            {
                return;
            }

            var uvs = sda.meshData.uv;
            if (uvs == null || uvs.Length == 0)
            {
                return;
            }

            int submeshCount = Mathf.Min(_triangleFlags.Length, sda.meshData.subMeshCount);
            for (int sm = 0; sm < submeshCount; sm++)
            {
                var flags = _triangleFlags[sm];
                if (flags == null)
                {
                    continue;
                }

                var tris = sda.meshData.submeshes[sm].GetBaseTriangles();
                if (tris == null || tris.Length == 0)
                {
                    continue;
                }

                int triCount = Mathf.Min(flags.Count, tris.Length / 3);
                for (int t = 0; t < triCount; t++)
                {
                    if (!flags[t])
                    {
                        continue;
                    }

                    int ti = t * 3;
                    MarkUV(uvs, tris[ti + 0]);
                    MarkUV(uvs, tris[ti + 1]);
                    MarkUV(uvs, tris[ti + 2]);
                }
            }
        }

        private void MarkUV(Vector2[] uvs, int vertexIndex)
        {
            if (uvs == null || vertexIndex < 0 || vertexIndex >= uvs.Length)
            {
                return;
            }

            Vector2 uv = uvs[vertexIndex];
            float uf = uv.x;
            float vf = uv.y;
            if (!float.IsFinite(uf) || !float.IsFinite(vf))
            {
                return;
            }

            uf = uf - Mathf.Floor(uf);
            vf = vf - Mathf.Floor(vf);

            int u = Mathf.Clamp((int)(uf * (bitArraySize - 1)), 0, bitArraySize - 1);
            int v = Mathf.Clamp((int)(vf * (bitArraySize - 1)), 0, bitArraySize - 1);
            int idx = u + (v * bitArraySize);
            if (idx >= 0 && idx < HiddenVertexesByUV.Length)
            {
                HiddenVertexesByUV[idx] = true;
            }
        }

        public void RebuildFlagsFromEditorUVMask(SlotDataAsset sourceSlot = null)
        {
            InvalidateGeneratedLODMasks();
            var sda = sourceSlot != null ? sourceSlot : asset;
            if (sda == null || UMAMeshData.IsNullOrEmptyMeshData(sda.meshData))
            {
                return;
            }

            if (HiddenVertexesByUV == null || HiddenVertexesByUV.Length != bitArraySize * bitArraySize)
            {
                return;
            }

            if (_triangleFlags == null || _triangleFlags.Length != sda.meshData.subMeshCount)
            {
                _triangleFlags = new BitArray[sda.meshData.subMeshCount];
            }

            var uvs = sda.meshData.uv;
            if (uvs == null || uvs.Length == 0)
            {
                return;
            }

            for (int sm = 0; sm < sda.meshData.subMeshCount; sm++)
            {
                var tris = sda.meshData.submeshes[sm].GetBaseTriangles();
                int triCount = (tris != null) ? (tris.Length / 3) : 0;
                if (triCount <= 0)
                {
                    _triangleFlags[sm] = new BitArray(0);
                    continue;
                }

                BitArray flags = _triangleFlags[sm];
                if (flags == null || flags.Count != triCount)
                {
                    flags = new BitArray(triCount);
                    _triangleFlags[sm] = flags;
                }
                else
                {
                    flags.SetAll(false);
                }

                for (int t = 0; t < triCount; t++)
                {
                    int ti = t * 3;
                    bool v0 = IsUVMarked(uvs, tris[ti + 0]);
                    bool v1 = IsUVMarked(uvs, tris[ti + 1]);
                    bool v2 = IsUVMarked(uvs, tris[ti + 2]);

                    bool hide;
                    if (HideStrategy == TriangleHideStrategy.Strict)
                    {
                        hide = v0 && v1 && v2;
                    }
                    else if (HideStrategy == TriangleHideStrategy.Weighted)
                    {
                        int c = 0;
                        if (v0) c++;
                        if (v1) c++;
                        if (v2) c++;
                        hide = c >= 2;
                    }
                    else
                    {
                        hide = v0 || v1 || v2;
                    }

                    if (hide)
                    {
                        flags[t] = true;
                    }
                }
            }

            AssetHash = sda.meshData.CalculateHashCode();
        }

        private bool IsUVMarked(Vector2[] uvs, int vertexIndex)
        {
            if (uvs == null || vertexIndex < 0 || vertexIndex >= uvs.Length)
            {
                return false;
            }

            Vector2 uv = uvs[vertexIndex];
            float uf = uv.x;
            float vf = uv.y;
            if (!float.IsFinite(uf) || !float.IsFinite(vf))
            {
                return false;
            }

            uf = uf - Mathf.Floor(uf);
            vf = vf - Mathf.Floor(vf);

            int u = Mathf.Clamp((int)(uf * (bitArraySize - 1)), 0, bitArraySize - 1);
            int v = Mathf.Clamp((int)(vf * (bitArraySize - 1)), 0, bitArraySize - 1);
            int idx = u + (v * bitArraySize);
            return idx >= 0 && idx < HiddenVertexesByUV.Length && HiddenVertexesByUV[idx];
        }
#endif

        /// <summary>
        /// The asset we want to apply mesh hiding to if found in the generated UMA.
        /// </summary>
        /// <value>The SlotDataAsset.</value>
        public SlotDataAsset asset
        {
            get
            {
                if (_asset != null)
                {
                    _assetSlotName = _asset.slotName;
                    _asset = null;
                }
                return UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(_assetSlotName);
            }
            set
            {
                if (value != null)
                {
                    _assetSlotName = value.slotName;
                }
                else
                {
                    _assetSlotName = "";
                }
            }
        }
        [FormerlySerializedAs("asset")]
        [SerializeField]
        private SlotDataAsset _asset;

        public bool HasReference
        {
            get { return _asset != null; }
        }
#if UNITY_EDITOR
        // The hash of the meshdata in the asset. This is used to detect when the mesh has changed and the hide asset needs to be reinitialized.
        public ulong AssetHash = 0;
        // A UV map of the vertices in the mesh. This is used to determine which vertices are hidden based on the triangle hiding.
        // This is only needed when the Hash changes, and we have to recreate the hide flags based on the UVs, so we can determine which vertices are hidden and then hide the triangles based on the vertex hiding.
        [NonSerialized]
        public BitArray HiddenVertexesByUV = new BitArray(bitArraySize * bitArraySize); 

        // Serialized backing for HiddenVertexesByUV (BitArray is not Unity-serializable)
        [SerializeField]
        private serializedFlags _serializedHiddenVertexesByUV;

        // Optional compressed backing for HiddenVertexesByUV. Enabled with `UMA_COMPRESS_HIDDENVERTEXESBYUV`.
        // Editor-only because it is only used for authoring/reimport scenarios.
        [SerializeField]
        private byte[] _serializedHiddenVertexesByUVCompressed;

        // Authoring data for the automatic mesh hide generator (UMA > Tools > Slot Tools > Rig Profile
        // Editor > Mesh hides). None of it is read when a character is built.

        [Tooltip("The automatic mesh hide generator leaves a locked hide exactly as it is. Tick this after finishing a hide by hand.")]
        public bool autoGenerationLocked;

        [Tooltip("The wardrobe recipes this Mesh Hide Asset was made for, by name. Written by the tools that make a hide for a recipe (Content Doctor, the automatic generator). Content Doctor's 'Find mesh hides by recipe' reads it to put the hide back on its recipe.")]
        public List<string> madeForRecipes = new List<string>();

        /// <summary>True when the hide was made for the wardrobe recipe of this name (<see cref="madeForRecipes"/>).</summary>
        public bool IsMadeFor(string recipeName)
        {
            return !string.IsNullOrEmpty(recipeName) && madeForRecipes != null && madeForRecipes.Contains(recipeName);
        }

        /// <summary>
        /// Notes that the hide was made for the wardrobe recipe of this name. Returns true when the name was
        /// added (the asset then needs saving), false when it was there already.
        /// </summary>
        public bool AddMadeFor(string recipeName)
        {
            if (string.IsNullOrEmpty(recipeName)) return false;
            if (madeForRecipes == null) madeForRecipes = new List<string>();
            if (madeForRecipes.Contains(recipeName)) return false;
            madeForRecipes.Add(recipeName);
            return true;
        }

        [Tooltip("Triangles the automatic generator never hides in this asset, however covered they are. Painted in the Rig Profile Editor.")]
        [HideInInspector]
        public List<int> autoKeepVisible = new List<int>();

        [Tooltip("Triangles the automatic generator always hides in this asset. Painted in the Rig Profile Editor.")]
        [HideInInspector]
        public List<int> autoForceHidden = new List<int>();

        /// <summary>One triangle of one submesh as a single number, for the two lists above.</summary>
        public static int PackTriangle(int submesh, int triangle)
        {
            return (submesh << 24) | (triangle & 0xFFFFFF);
        }

        public static void UnpackTriangle(int packed, out int submesh, out int triangle)
        {
            submesh = (packed >> 24) & 0xFF;
            triangle = packed & 0xFFFFFF;
        }

        /// <summary>
        /// Applies the painted corrections to a set of flags: the "always hide" triangles are set, then
        /// the "never hide" ones cleared, so a triangle marked both ways stays visible. Marks that do
        /// not fit the flags (the slot's mesh changed) are skipped.
        /// </summary>
        public void ApplyAutoCorrections(BitArray[] flags)
        {
            if (flags == null)
            {
                return;
            }
            ApplyAutoCorrection(flags, autoForceHidden, true);
            ApplyAutoCorrection(flags, autoKeepVisible, false);
        }

        private static void ApplyAutoCorrection(BitArray[] flags, List<int> marks, bool value)
        {
            if (marks == null)
            {
                return;
            }
            for (int i = 0; i < marks.Count; i++)
            {
                UnpackTriangle(marks[i], out int submesh, out int triangle);
                if (submesh < flags.Length && flags[submesh] != null && triangle < flags[submesh].Count)
                {
                    flags[submesh][triangle] = value;
                }
            }
        }

        /// <summary>
        /// Records a painted correction for one triangle and sets its flag to match. Hiding marks it
        /// "always hide"; un-hiding marks it "never hide". Either way the opposite mark is dropped.
        /// Returns false when the triangle is not in this asset's flags.
        /// </summary>
        public bool SetAutoCorrection(int submesh, int triangle, bool hide)
        {
            if (_triangleFlags == null || submesh < 0 || submesh >= _triangleFlags.Length ||
                _triangleFlags[submesh] == null || triangle < 0 || triangle >= _triangleFlags[submesh].Count)
            {
                return false;
            }
            int packed = PackTriangle(submesh, triangle);
            List<int> add = hide ? autoForceHidden : autoKeepVisible;
            List<int> drop = hide ? autoKeepVisible : autoForceHidden;
            drop.Remove(packed);
            if (!add.Contains(packed))
            {
                add.Add(packed);
            }
            if (_triangleFlags[submesh][triangle] != hide)
            {
                _triangleFlags[submesh][triangle] = hide;
                InvalidateGeneratedLODMasks();
            }
            return true;
        }
#endif
        public string AssetSlotName
        {
            get
            {
                if (string.IsNullOrEmpty(_assetSlotName))
                {
                    if (_asset != null)
                    {
                        _assetSlotName = _asset.slotName;
                    }
                }
                return _assetSlotName;
            }
            set
            {
                _assetSlotName = value;
            }
        }
        [SerializeField]
        private string _assetSlotName = "";

        /// <summary>
        /// Find the target in a generated recipe. A hide that names a base slot also applies to the
        /// copy of that slot UMA bakes blend shapes into (same triangles, different slot name), and
        /// the legacy Object.name spelling of a baked slot is still recognised.
        /// </summary>
        public SlotData FindMatchingSlot(SlotData[] slots)
        {
            if (slots == null || string.IsNullOrEmpty(AssetSlotName)) return null;
            // Exact identity takes priority over any alias.
            foreach (var slot in slots)
                if (slot?.asset != null && string.Equals(AssetSlotName, slot.slotName, StringComparison.Ordinal)) return slot;

            // The hide names the base slot and the recipe holds its baked copy. A race with prebaked
            // blend shapes swaps every base slot for "<slot>_baked_<race>" when its recipes unpack.
            SlotData match = null;
            foreach (var slot in slots)
            {
                var candidate = slot?.asset;
                if (candidate == null || !candidate.isBaked) continue;
                if (!string.Equals(AssetSlotName, candidate.sourceSlot, StringComparison.Ordinal)) continue;
                // Do not guess when several baked copies of the slot are present.
                if (match != null) return null;
                match = slot;
            }
            if (match != null) return match;

            match = null;
            foreach (var slot in slots)
            {
                var candidate = slot?.asset;
                if (candidate == null || !candidate.isBaked) continue;
                var source = UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(candidate.sourceSlot, false, true);
                if (source == null) continue;
                string prefix = source.slotName + "_baked_";
                if (!candidate.slotName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string suffix = candidate.slotName.Substring(source.slotName.Length);
                if (!string.Equals(AssetSlotName, source.name + suffix, StringComparison.Ordinal)) continue;
                // Do not guess when multiple generated slots claim the same legacy identity.
                if (match != null) return null;
                match = slot;
            }
            return match;
        }

        /// <summary>
        /// BitArray of the triangle flags list. The list stores only the first index of the triangle vertex in the asset's triangle list.
        /// </summary>
        /// <value>The array of BitArrays. A BitArray for each submesh triangle list.</value>
        public BitArray[] triangleFlags
        {
            get { return _triangleFlags; }
        }

        private BitArray[] _triangleFlags;

        [SerializeField, HideInInspector]
        private TriangleHideStrategy lodGenerationStrategy = TriangleHideStrategy.Weighted;

        // False on every asset saved while Strict was the default (UMA 3.1.6 and older), where a stored
        // Strict cannot be told from one nobody chose. Those load as Weighted; a mode set from here on stays.
        [SerializeField, HideInInspector]
        private bool lodGenerationStrategyChosen;

        /// <summary>
        /// The rule used to generate missing LOD masks directly from LOD 0. Weighted by default: Strict leaves
        /// the large low-LOD triangles at the edge of the hidden area visible.
        /// </summary>
        public TriangleHideStrategy LODGenerationStrategy
        {
            get => lodGenerationStrategy;
            set
            {
                lodGenerationStrategyChosen = true;
                if (lodGenerationStrategy == value) return;
                lodGenerationStrategy = value;
                InvalidateGeneratedLODMasks();
            }
        }

        // Looking at a LOD must not create a saved override or make the bulk "Missing" policy skip it.
        private readonly Dictionary<int, BitArray[]> generatedLODFlags = new Dictionary<int, BitArray[]>();
        private UMAMeshData generatedLODMeshData;

        public void InvalidateGeneratedLODMasks()
        {
            generatedLODFlags.Clear();
            generatedLODMeshData = null;
        }

        [System.Serializable]
        public class serializedFlags
        {
            public int[] flags;
            public int Count;

            public serializedFlags(int count)
            {
                Count = count;
                flags = new int[(Count + 31) / 32];
            }
        }
        [SerializeField]
        [FormerlySerializedAs("_serializedFlags")]
        private serializedFlags[] _serializedFlags;

        // Unity cannot serialize a List of arrays directly; each LOD needs a serializable wrapper.
        [Serializable]
        private class SerializedLODFlags
        {
            public serializedFlags[] submeshes;
        }

        // Backward compatible when no per-LOD data is present.
#if UNITY_6000_2_OR_NEWER
        [SerializeField]
        private List<SerializedLODFlags> _serializedFlagsPerLOD = new List<SerializedLODFlags>(); // index = LOD level

        // runtime cache of per LOD bitarrays, not serialized
        private readonly Dictionary<int, BitArray[]> _triangleFlagsPerLOD = new Dictionary<int, BitArray[]>();
#endif

        [SerializeField]
        private List<UMALodRange> lodOffsets = new List<UMALodRange>();

        // Slot and mask data are immutable during normal player operation. Cache only
        // successful play-mode checks so repeated character builds can take the fast path.
        [NonSerialized]
        private SlotDataAsset _lastCompatibleSlot;
        [NonSerialized]
        private UMAMeshData _lastCompatibleMeshData;
        [NonSerialized]
        private BitArray[] _lastCompatibleTriangleFlags;

        public int SubmeshCount
        {
            get
            {
                if (_triangleFlags != null)
                {
                    return _triangleFlags.Length;
                }
                else
                {
                    return 0;
                }
            }
        }

        /// <summary>
        /// Checks whether this asset's base triangle masks match the referenced slot mesh.
        /// </summary>
        /// <param name="slot">The slot this MeshHideAsset will be applied to.</param>
        /// <param name="reason">A description of the first incompatibility found.</param>
        /// <returns>True when the mask can be safely applied to the slot.</returns>
        public bool IsCompatibleWithSlot(SlotDataAsset slot, out string reason)
        {
            if (slot == null)
            {
                reason = "the referenced slot could not be resolved";
                return false;
            }

            if (UMAMeshData.IsNullOrEmptyMeshData(slot.meshData))
            {
                reason = "the referenced slot has no mesh data";
                return false;
            }

            if (_triangleFlags == null)
            {
                reason = "the triangle mask has not been initialized";
                return false;
            }

            if (Application.isPlaying &&
                ReferenceEquals(_lastCompatibleSlot, slot) &&
                ReferenceEquals(_lastCompatibleMeshData, slot.meshData) &&
                ReferenceEquals(_lastCompatibleTriangleFlags, _triangleFlags))
            {
                reason = null;
                return true;
            }

            if (_triangleFlags.Length != slot.meshData.subMeshCount)
            {
                reason = $"submesh count mismatch (mask: {_triangleFlags.Length}, slot: {slot.meshData.subMeshCount})";
                return false;
            }

            if (slot.meshData.submeshes == null || slot.meshData.submeshes.Length < slot.meshData.subMeshCount)
            {
                reason = "the referenced slot has incomplete submesh data";
                return false;
            }

            for (int submesh = 0; submesh < _triangleFlags.Length; submesh++)
            {
                BitArray flags = _triangleFlags[submesh];
                if (flags == null)
                {
                    reason = $"submesh {submesh} has no triangle mask";
                    return false;
                }

                // GetTriangleCount returns the index-buffer count for the requested LOD
                // without copying its triangle array.
                int indexCount = slot.meshData.submeshes[submesh].GetTriangleCount(0);
                if ((indexCount % 3) != 0)
                {
                    reason = $"submesh {submesh} has an invalid triangle index count ({indexCount})";
                    return false;
                }

                int triangleCount = indexCount / 3;
                if (flags.Count != triangleCount)
                {
                    reason = $"submesh {submesh} triangle count mismatch (mask: {flags.Count}, slot: {triangleCount})";
                    return false;
                }
            }

            if (Application.isPlaying)
            {
                _lastCompatibleSlot = slot;
                _lastCompatibleMeshData = slot.meshData;
                _lastCompatibleTriangleFlags = _triangleFlags;
            }

            reason = null;
            return true;
        }

        /// <summary>
        /// If this contains a reference to an asset, it is freed.
        /// This asset reference is no longer needed, and 
        /// forces the asset to be included in the build.
        /// It is kept only for upgrading from earlier UMA versions
        /// </summary>
        public void FreeReference()
        {
            if (_asset != null)
            {
                _assetSlotName = _asset.slotName;
                _asset = null;
            }
        }

        /// <summary>
        /// Gets the total triangle count in the multidimensional triangleFlags.
        /// </summary>
        /// <value>The triangle count.</value>
        public int TriangleCount
        {
            get
            {
                if (_triangleFlags != null)
                {
                    int total = 0;
                    for (int i = 0; i < _triangleFlags.Length; i++)
                    {
                        total += _triangleFlags[i].Count;
                    }

                    return total;
                }
                else
                {
                    return 0;
                }
            }
        }

        /// <summary>
        /// Gets the hidden triangles count.
        /// </summary>
        /// <value>The hidden triangles count.</value>
        public int HiddenCount
        {
            get
            {
                if (_triangleFlags != null)
                {
                    int total = 0;
                    for (int i = 0; i < _triangleFlags.Length; i++)
                    {
                        total += UMAUtils.GetCardinality(_triangleFlags[i]);
                    }

                    return total;
                }
                else
                {
                    return 0;
                }
            }
        }

#if UNITY_EDITOR
        [ContextMenu("CopyToClipboard")]
        public void CopyToClipboard()
        {
            UnityEditor.EditorGUIUtility.systemCopyBuffer = JsonUtility.ToJson(this);
        }

        [ContextMenu("PasteFromClipboard")]
        public void PasteFromClipboard()
        {
            JsonUtility.FromJsonOverwrite(UnityEditor.EditorGUIUtility.systemCopyBuffer, this);
        }
#endif

        /// <summary>
        /// Custom serialization to write the BitArray to a boolean array.
        /// </summary>
        public void OnBeforeSerialize()
        {
            // _asset = null; // Let's not save this!
            if (_triangleFlags != null && TriangleCount > 0)
            {
                _serializedFlags = new serializedFlags[_triangleFlags.Length];
                for (int i = 0; i < _triangleFlags.Length; i++)
                {
                    _serializedFlags[i] = new serializedFlags(_triangleFlags[i].Length);
                    _serializedFlags[i].flags.Initialize();
                    _triangleFlags[i].CopyTo(_serializedFlags[i].flags, 0);
                }
            }

#if UNITY_EDITOR
            if (HiddenVertexesByUV != null && HiddenVertexesByUV.Length == bitArraySize * bitArraySize)
            {
#if UMA_COMPRESS_HIDDENVERTEXESBYUV
                _serializedHiddenVertexesByUV = null; // keep old field empty when using compressed storage
                _serializedHiddenVertexesByUVCompressed = CompressHiddenVertexesByUV(HiddenVertexesByUV);
#else
                _serializedHiddenVertexesByUV = new serializedFlags(HiddenVertexesByUV.Length);
                _serializedHiddenVertexesByUV.flags.Initialize();
                HiddenVertexesByUV.CopyTo(_serializedHiddenVertexesByUV.flags, 0);
                _serializedHiddenVertexesByUVCompressed = null;
#endif
            }
            else
            {
                _serializedHiddenVertexesByUV = null;
                _serializedHiddenVertexesByUVCompressed = null;
            }
#endif

#if UNITY_600_2_OR_NEWER // guard against accidental symbol typo
#endif
#if UNITY_6000_2_OR_NEWER
            // serialize per-LOD if present
            if (_triangleFlagsPerLOD != null && _triangleFlagsPerLOD.Count > 0)
            {
                int maxLOD = 0;
                foreach (var k in _triangleFlagsPerLOD.Keys)
                {
                    if (k > maxLOD) maxLOD = k;
                }
                // ensure list capacity
                while (_serializedFlagsPerLOD.Count <= maxLOD)
                {
                    _serializedFlagsPerLOD.Add(null);
                }

                for (int lod = 0; lod <= maxLOD; lod++)
                {
                    BitArray[] lodFlags;
                    if (!_triangleFlagsPerLOD.TryGetValue(lod, out lodFlags) || lodFlags == null)
                    {
                        continue;
                    }
                    var ser = new serializedFlags[lodFlags.Length];
                    for (int i = 0; i < lodFlags.Length; i++)
                    {
                        ser[i] = new serializedFlags(lodFlags[i].Length);
                        ser[i].flags.Initialize();
                        lodFlags[i].CopyTo(ser[i].flags, 0);
                    }
                    _serializedFlagsPerLOD[lod] = new SerializedLODFlags { submeshes = ser };
                }
            }
#endif

            if (_serializedFlags == null)
            {
                _serializedFlags = new serializedFlags[0];
            }
        }

        public void OnEnable()
        {
            if (_asset == null && string.IsNullOrEmpty(_assetSlotName))
            {
                return;
            }

            
            if (_asset != null && string.IsNullOrEmpty(_assetSlotName))
            {                
                _assetSlotName = _asset.slotName;
            }
        }

        /// <summary>
        /// Custom deserialization to write the boolean array to the BitArray.
        /// </summary>
        public void OnAfterDeserialize()
        {
            InvalidateGeneratedLODMasks();
            if (!lodGenerationStrategyChosen && lodGenerationStrategy == TriangleHideStrategy.Strict)
            {
                lodGenerationStrategy = TriangleHideStrategy.Weighted;
            }
            /*  Moved these to OnEnable because we need to access the asset name and you cant during deserialization.  
            //We're not logging an error here because we'll get spammed by it for empty/not-set assets.
            if (_asset == null && string.IsNullOrEmpty(_assetSlotName))
            {
                return;
            }

            
            if (_asset != null && string.IsNullOrEmpty(_assetSlotName))
            {                
                _assetSlotName = _asset.slotName;
            }
            */
            if (_serializedFlags != null && _serializedFlags.Length > 0)
            {
                _triangleFlags = new BitArray[_serializedFlags.Length];
                for (int i = 0; i < _serializedFlags.Length; i++)
                {
                    _triangleFlags[i] = new BitArray(_serializedFlags[i].flags);
                    _triangleFlags[i].Length = _serializedFlags[i].Count;
                }
            }

#if UNITY_EDITOR
#if UMA_COMPRESS_HIDDENVERTEXESBYUV
            // Prefer compressed representation when present; fall back to legacy int[] representation for backward compatibility.
            if (_serializedHiddenVertexesByUVCompressed != null && _serializedHiddenVertexesByUVCompressed.Length > 0)
            {
                HiddenVertexesByUV = DecompressHiddenVertexesByUV(_serializedHiddenVertexesByUVCompressed, bitArraySize * bitArraySize);
            }
            else if (_serializedHiddenVertexesByUV != null && _serializedHiddenVertexesByUV.flags != null && _serializedHiddenVertexesByUV.flags.Length > 0)
            {
                HiddenVertexesByUV = new BitArray(_serializedHiddenVertexesByUV.flags);
                HiddenVertexesByUV.Length = _serializedHiddenVertexesByUV.Count;
            }
            else if (HiddenVertexesByUV == null || HiddenVertexesByUV.Length != bitArraySize * bitArraySize)
            {
                HiddenVertexesByUV = new BitArray(bitArraySize * bitArraySize);
            }
#else
            if (_serializedHiddenVertexesByUV != null && _serializedHiddenVertexesByUV.flags != null && _serializedHiddenVertexesByUV.flags.Length > 0)
            {
                HiddenVertexesByUV = new BitArray(_serializedHiddenVertexesByUV.flags);
                HiddenVertexesByUV.Length = _serializedHiddenVertexesByUV.Count;
            }
            else if (HiddenVertexesByUV == null || HiddenVertexesByUV.Length != bitArraySize * bitArraySize)
            {
                HiddenVertexesByUV = new BitArray(bitArraySize * bitArraySize);
            }
#endif
#endif

#if UNITY_6000_2_OR_NEWER
            // Clear stale masks too, including when Undo restores an asset without any LOD overrides.
            _triangleFlagsPerLOD.Clear();
            if (_serializedFlagsPerLOD != null && _serializedFlagsPerLOD.Count > 0)
            {
                for (int lod = 0; lod < _serializedFlagsPerLOD.Count; lod++)
                {
                    var ser = _serializedFlagsPerLOD[lod]?.submeshes;
                    if (ser == null || ser.Length == 0) continue;
                    var arr = new BitArray[ser.Length];
                    for (int i = 0; i < ser.Length; i++)
                    {
                        arr[i] = new BitArray(ser[i].flags);
                        arr[i].Length = ser[i].Count;
                    }
                    _triangleFlagsPerLOD[lod] = arr;
                }
            }
#endif
        }

        /// <summary>
        ///  Initialize this asset by creating a new boolean array that matches the triangle length in the asset triangle list.
        /// </summary>
        [ExecuteInEditMode]
        public void Initialize()
        {
            InvalidateGeneratedLODMasks();
            SlotDataAsset slot = asset;

            if (slot == null)
            {
                _triangleFlags = null;
                return;
            }

            if (UMAMeshData.IsNullOrEmptyMeshData(slot.meshData))
            {
                return;
            }

            _triangleFlags = new BitArray[slot.meshData.subMeshCount];
            for (int i = 0; i < slot.meshData.subMeshCount; i++)
            {
#if UNITY_6000_2_OR_NEWER
                // default initialize against base LOD (0)
                int triCount = slot.meshData.submeshes[i].GetTriangles(0).Length / 3;
#else
                int triCount = slot.meshData.submeshes[i].GetTriangles().Length / 3;
#endif
                _triangleFlags[i] = new BitArray(triCount);
            }
        }

        /// <summary>
        ///  Set the triangle flag's boolean value
        /// </summary>
        /// <param name="triangleIndex">The first index for the triangle to set.</param>
        /// <param name="flag">Bool to set the triangle flag to.</param>
        /// <param name="submesh">The submesh index to access. Default = 0.</param>
        [ExecuteInEditMode]
        public void SetTriangleFlag(int triangleIndex, bool flag, int submesh = 0)
        {
            if (_triangleFlags == null)
            {
                if (Debug.isDebugBuild)
                {
                    Debug.LogError("Triangle Array not initialized!");
                }

                return;
            }

            if (triangleIndex >= 0 && (_triangleFlags[submesh].Length - 3) > triangleIndex)
            {
                _triangleFlags[submesh][triangleIndex] = flag;
                InvalidateGeneratedLODMasks();
            }
        }

        /// <summary>
        /// Set the given BitArray to this object's triangleFlag's BitArray.
        /// </summary>
        /// <param name="selection">The BitArray selection.</param>
        [ExecuteInEditMode]
        public void SaveSelection(BitArray selection)
        {
            int submesh = asset.subMeshIndex;
            if (_triangleFlags == null || submesh < 0 || submesh >= _triangleFlags.Length)
            {
                return;
            }
            if (selection.Count != _triangleFlags[submesh].Count)
            {
                if (Debug.isDebugBuild)
                {
                    Debug.Log("SaveSelection: counts don't match!");
                }

                return;
            }

            _triangleFlags[submesh].SetAll(false);
            if (selection.Length == _triangleFlags[submesh].Length)
            {
                _triangleFlags[submesh] = new BitArray(selection);
                InvalidateGeneratedLODMasks();
            }
#if UNITY_EDITOR
            else
            {
                if (Debug.isDebugBuild)
                {
                    Debug.LogWarning("SaveSelection: counts don't match!");
                }
            }
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

#if UNITY_6000_2_OR_NEWER
        // LOD helpers
        public int GetLODCount()
        {
            if (asset == null || UMAMeshData.IsNullOrEmptyMeshData(asset.meshData) || asset.subMeshIndex < 0 || asset.subMeshIndex >= asset.meshData.subMeshCount)
            {
                return 1;
            }
            var ranges = asset.meshData.submeshes[asset.subMeshIndex].lodRanges;
            return (ranges != null && ranges.Count > 0) ? ranges.Count : 1;
        }

        public bool HasStoredLODMask(int lod)
        {
            if (lod <= 0)
            {
                return true;
            }

            if (_triangleFlagsPerLOD != null && _triangleFlagsPerLOD.ContainsKey(lod))
            {
                return true;
            }

            // If we have serialized data for this LOD, it exists even if not yet cached.
            if (_serializedFlagsPerLOD != null && lod >= 0 && lod < _serializedFlagsPerLOD.Count)
            {
                return _serializedFlagsPerLOD[lod]?.submeshes?.Length > 0;
            }

            return false;
        }

        private void EnsureLODAllocated(int lod)
        {
            if (asset == null || UMAMeshData.IsNullOrEmptyMeshData(asset.meshData)) return;
            if (_triangleFlagsPerLOD.ContainsKey(lod)) return;

            var perSubmesh = new BitArray[asset.meshData.subMeshCount];
            for (int sm = 0; sm < asset.meshData.subMeshCount; sm++)
            {
                int triCount = asset.meshData.submeshes[sm].GetTriangles(lod).Length / 3;
                perSubmesh[sm] = new BitArray(triCount);
            }
            _triangleFlagsPerLOD[lod] = perSubmesh;
        }

        private static HashSet<int> BuildHiddenVertexSet(BitArray[] mask, UMAMeshData meshData, int submesh, int lod)
        {
            var set = new HashSet<int>();
            if (mask == null || UMAMeshData.IsNullOrEmptyMeshData(meshData)) return set;
#if UNITY_6000_2_OR_NEWER
            var tris = meshData.submeshes[submesh].GetTriangles(lod);
#else
            var tris = meshData.submeshes[submesh].GetTriangles();
#endif
            if (submesh < 0 || submesh >= mask.Length || mask[submesh] == null) return set;
            int triCount = tris.Length / 3;
            int mcount = Mathf.Min(mask[submesh].Length, triCount);
            for (int i = 0; i < mcount; i++)
            {
                if (mask[submesh][i])
                {
                    int t = i * 3;
                    set.Add(tris[t + 0]);
                    set.Add(tris[t + 1]);
                    set.Add(tris[t + 2]);
                }
            }
            return set;
        }

        public BitArray[] GetTriangleFlagsForLOD(int lod, SlotDataAsset sourceSlot = null)
        {
            if (lod <= 0) return _triangleFlags;
            if (_triangleFlagsPerLOD.TryGetValue(lod, out var savedFlags) && savedFlags != null) return savedFlags;
            var slot = sourceSlot != null ? sourceSlot : asset;
            if (slot == null || UMAMeshData.IsNullOrEmptyMeshData(slot.meshData)) return _triangleFlags;
            if (!ReferenceEquals(generatedLODMeshData, slot.meshData))
            {
                InvalidateGeneratedLODMasks();
                generatedLODMeshData = slot.meshData;
            }
            if (generatedLODFlags.TryGetValue(lod, out var cachedFlags)) return cachedFlags;

            var generated = CalculateLODMask(lod, LODGenerationStrategy, slot);
            if (generated == null) return _triangleFlags;
            generatedLODFlags[lod] = generated;
            return generated;
        }

        /// <summary>Calculate a fresh mask from LOD 0 without modifying any saved mask or preview cache.</summary>
        public BitArray[] CalculateLODMask(int lod, TriangleHideStrategy mode, SlotDataAsset sourceSlot = null)
        {
            var slot = sourceSlot != null ? sourceSlot : asset;
            if (slot == null || UMAMeshData.IsNullOrEmptyMeshData(slot.meshData)) return null;
            return CalculateLODMask(_triangleFlags, slot.meshData, 0, Mathf.Max(0, lod), mode);
        }

        private static BitArray[] CalculateLODMask(BitArray[] source, UMAMeshData meshData, int fromLOD, int toLOD, TriangleHideStrategy mode)
        {
            var result = new BitArray[meshData.subMeshCount];
            for (int sm = 0; sm < result.Length; sm++)
            {
                var hiddenVerts = BuildHiddenVertexSet(source, meshData, sm, fromLOD);
                var triangles = meshData.submeshes[sm].GetTriangles(toLOD);
                var flags = new BitArray(triangles.Length / 3);
                for (int t = 0; t < flags.Length; t++)
                {
                    int index = t * 3;
                    int hidden = (hiddenVerts.Contains(triangles[index]) ? 1 : 0)
                        + (hiddenVerts.Contains(triangles[index + 1]) ? 1 : 0)
                        + (hiddenVerts.Contains(triangles[index + 2]) ? 1 : 0);
                    flags[t] = mode == TriangleHideStrategy.Strict ? hidden == 3
                        : mode == TriangleHideStrategy.Weighted ? hidden >= 2 : hidden >= 1;
                }
                result[sm] = flags;
            }
            return result;
        }

        /// <summary>Replace one LOD's complete mask without changing any other LOD.</summary>
        public void SaveSelectionForLOD(BitArray[] selection, int lod)
        {
            if (selection == null) return;
            var copy = new BitArray[selection.Length];
            for (int sm = 0; sm < selection.Length; sm++)
            {
                copy[sm] = selection[sm] != null ? new BitArray(selection[sm]) : new BitArray(0);
            }
            if (lod <= 0)
            {
                _triangleFlags = copy;
                InvalidateGeneratedLODMasks();
            }
            else
            {
                _triangleFlagsPerLOD[lod] = copy;
                generatedLODFlags.Remove(lod);
            }
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        public void SaveSelectionForLOD(BitArray selection, int lod)
        {
            if (asset == null || UMAMeshData.IsNullOrEmptyMeshData(asset.meshData)) return;

            if (lod <= 0)
            {
                SaveSelection(selection);
                return;
            }

            EnsureLODAllocated(lod);
            int submesh = asset.subMeshIndex;
            var perSm = _triangleFlagsPerLOD[lod];
            if (selection != null && submesh >= 0 && submesh < perSm.Length)
            {
                if (selection.Length == perSm[submesh].Length)
                {
                    perSm[submesh] = new BitArray(selection);
#if UNITY_EDITOR
                    UnityEditor.EditorUtility.SetDirty(this);
#endif
                }
            }
        }

        public void CopyLODMask(int fromLOD, int toLOD, bool replaceDestination)
        {
            CopyLODMask(fromLOD, toLOD, replaceDestination, LODGenerationStrategy);
        }

        public void CopyLODMask(int fromLOD, int toLOD, bool replaceDestination, TriangleHideStrategy mode)
        {
            var slot = asset;
            if (slot == null || UMAMeshData.IsNullOrEmptyMeshData(slot.meshData) || fromLOD == toLOD) return;
            fromLOD = Mathf.Max(0, fromLOD);
            toLOD = Mathf.Max(0, toLOD);
            LODGenerationStrategy = mode;
            var source = fromLOD == 0 ? _triangleFlags : GetTriangleFlagsForLOD(fromLOD);
            var result = CalculateLODMask(source, slot.meshData, fromLOD, toLOD, mode);
            if (!replaceDestination)
            {
                // Merge only an explicitly saved destination; a previous preview is not an override.
                BitArray[] previous = toLOD == 0 ? _triangleFlags
                    : _triangleFlagsPerLOD.TryGetValue(toLOD, out var saved) ? saved : null;
                if (previous != null)
                {
                    for (int sm = 0; sm < result.Length && sm < previous.Length; sm++)
                    {
                        if (previous[sm] != null && previous[sm].Length == result[sm].Length) result[sm].Or(previous[sm]);
                    }
                }
            }
            SaveSelectionForLOD(result, toLOD);
        }
#endif

        /// <summary>
        /// Generates a final BitArray mask from a list of MeshHideAssets.
        /// </summary>
        /// <returns>The BitArray array mask.</returns>
        /// <param name="assets">List of MeshHideAssets.</param>
        public static BitArray[] GenerateMask(List<MeshHideAsset> assets)
        {
            List<BitArray[]> flags = new List<BitArray[]>();
            for (int i = 0; i < assets.Count; i++)
            {
                MeshHideAsset asset = assets[i];
                flags.Add(asset.triangleFlags);
            }

            return CombineTriangleFlags(flags);
        }

        /// <summary>
        /// Generates a final BitArray mask for a specific LOD from a list of MeshHideAssets.
        /// </summary>
        public static BitArray[] GenerateMask(List<MeshHideAsset> assets, int lod, SlotDataAsset sourceSlot = null)
        {
            if (assets == null || assets.Count == 0) return null;
            var flags = new List<BitArray[]>();
            for (int i = 0; i < assets.Count; i++)
            {
                var a = assets[i];
#if UNITY_6000_2_OR_NEWER
                flags.Add(a.GetTriangleFlagsForLOD(Mathf.Max(0, lod), sourceSlot) ?? a.triangleFlags);
#else
                flags.Add(a.triangleFlags);
#endif
            }
            return CombineTriangleFlags(flags);
        }

        /// <summary>
        /// Combines the list of BitArray arrays.
        /// </summary>
        /// <returns>The final combined BitArray array.</returns>
        /// <param name="flags">List of BitArray array flags.</param>
        public static BitArray[] CombineTriangleFlags(List<BitArray[]> flags)
        {
            if (flags == null || flags.Count <= 0)
            {
                return null;
            }

            BitArray[] final = new BitArray[flags[0].Length];
            for (int i = 0; i < flags[0].Length; i++)
            {
                final[i] = new BitArray(flags[0][i]);
            }

            BitArray[] baseSubmeshFlags = flags[0];

            for (int i = 1; i < flags.Count; i++)
            {
                BitArray[] SubmeshFlags = flags[i];

                for (int j = 0; j < SubmeshFlags.Length; j++)
                {
                    if (j < baseSubmeshFlags.Length)
                    {
                        if (SubmeshFlags[j] != null && baseSubmeshFlags[j] != null && SubmeshFlags[j].Count == baseSubmeshFlags[j].Count)
                        {
                            final[j].Or(SubmeshFlags[j]);
                        }
                    }
                }
            }

            return final;
        }

#if UNITY_EDITOR
#if UMA_HOTKEYS
        [UnityEditor.MenuItem("Assets/Create/UMA/Misc/Mesh Hide Asset %#h")]
#else
        [UnityEditor.MenuItem("Assets/Create/UMA/Misc/Mesh Hide Asset")]
#endif
        public static void CreateMeshHideAsset()
        {
            UMA.CustomAssetUtility.CreateAsset<MeshHideAsset>();
        }

#if UMA_COMPRESS_HIDDENVERTEXESBYUV
        private static byte[] CompressHiddenVertexesByUV(BitArray bits)
        {
            if (bits == null || bits.Length <= 0)
            {
                return null;
            }

            int byteCount = (bits.Length + 7) / 8;
            var raw = new byte[byteCount];
            bits.CopyTo(raw, 0);

            using (var ms = new MemoryStream())
            {
                // Store original bit length first so we can restore exact length even if not fixed-size in future.
                // Don't use BinaryWriter without leaveOpen here (it would dispose the MemoryStream in some Unity profiles).
                var header = BitConverter.GetBytes(bits.Length);
                ms.Write(header, 0, header.Length);

                using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                {
                    gz.Write(raw, 0, raw.Length);
                }

                return ms.ToArray();
            }
        }

        private static BitArray DecompressHiddenVertexesByUV(byte[] blob, int fallbackBitLength)
        {
            if (blob == null || blob.Length == 0)
            {
                return new BitArray(fallbackBitLength);
            }

            using (var ms = new MemoryStream(blob))
            {
                int bitLength;
                using (var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    bitLength = br.ReadInt32();
                }
                if (bitLength <= 0)
                {
                    bitLength = fallbackBitLength;
                }

                int byteCount = (bitLength + 7) / 8;
                var raw = new byte[byteCount];
                using (var gz = new GZipStream(ms, CompressionMode.Decompress, leaveOpen: true))
                {
                    int offset = 0;
                    while (offset < raw.Length)
                    {
                        int read = gz.Read(raw, offset, raw.Length - offset);
                        if (read <= 0) break;
                        offset += read;
                    }
                }

                var bits = new BitArray(raw);
                bits.Length = bitLength;
                return bits;
            }
        }
#endif
#endif
    }
}
