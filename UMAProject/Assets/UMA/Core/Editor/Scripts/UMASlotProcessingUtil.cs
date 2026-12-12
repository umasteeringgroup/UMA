#if UNITY_EDITOR

using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using Unity.Collections;
using UMA.CharacterSystem;
using System;

namespace UMA.Editors
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMASlotProcessingUtil
    {
        public static SkinnedMeshRenderer finalMeshRenderer;

        internal static string GetUdimGroupName(SlotBuilderParameters sbp)
        {
            if (!string.IsNullOrWhiteSpace(sbp.slotName))
            {
                return sbp.slotName.Trim();
            }

            Mesh sourceMesh = sbp.slotMesh != null
                ? sbp.slotMesh.sharedMesh
                : null;
            return sourceMesh != null && !string.IsNullOrWhiteSpace(sourceMesh.name)
                ? sourceMesh.name.Trim()
                : "UDIM Slot";
        }

        internal static string BuildUdimGroupId(SlotBuilderParameters sbp)
        {
            UnityEngine.Object source = sbp.slotMesh != null
                ? sbp.slotMesh.sharedMesh
                : null;
            string sourceIdentity;
            if (source != null &&
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    source,
                    out string sourceGuid,
                    out long sourceLocalId) &&
                !string.IsNullOrEmpty(sourceGuid))
            {
                sourceIdentity = sourceGuid + ":" + sourceLocalId;
            }
            else
            {
                sourceIdentity = source != null
                    ? source.GetType().FullName + ":" + source.name
                    : "missing-source-mesh";
            }

            string identity = string.Join(
                "|",
                "UMA-UDIM-SLOT-GROUP-V1",
                sourceIdentity,
                GetUdimGroupName(sbp));
            return Hash128.Compute(identity).ToString();
        }

        internal static void SetUdimMetadata(
            SlotDataAsset slot,
            string groupId,
            string groupName,
            int tileNumber,
            int sourceSubmeshIndex)
        {
            if (slot == null)
            {
                return;
            }

            slot.udimGroupId = groupId ?? string.Empty;
            slot.udimGroupName = groupName ?? string.Empty;
            slot.udimTileNumber = tileNumber;
            slot.udimSourceSubmeshIndex = sourceSubmeshIndex;
        }

        internal static void ClearUdimMetadata(SlotDataAsset slot)
        {
            if (slot == null)
            {
                return;
            }

            slot.udimGroupId = string.Empty;
            slot.udimGroupName = string.Empty;
            slot.udimTileNumber = 0;
            slot.udimSourceSubmeshIndex = -1;
            slot.UdimSharedVertexMap = null;
        }

        private sealed class ExistingSlotAssetLookup
        {
            private readonly Dictionary<string, List<SlotDataAsset>> slotsByName =
                new Dictionary<string, List<SlotDataAsset>>(StringComparer.Ordinal);
            private readonly HashSet<string> duplicateWarnings =
                new HashSet<string>(StringComparer.Ordinal);

            private void AddMatch(string name, SlotDataAsset slot)
            {
                if (string.IsNullOrEmpty(name) || slot == null)
                {
                    return;
                }

                if (!slotsByName.TryGetValue(name, out List<SlotDataAsset> matches))
                {
                    matches = new List<SlotDataAsset>();
                    slotsByName.Add(name, matches);
                }

                if (!matches.Contains(slot))
                {
                    matches.Add(slot);
                }
            }

            private void AddMatchWithSlotSuffixAlias(string name, SlotDataAsset slot)
            {
                AddMatch(name, slot);

                const string slotSuffix = "_slot";
                if (!string.IsNullOrEmpty(name) &&
                    name.EndsWith(slotSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    AddMatch(name.Substring(0, name.Length - slotSuffix.Length), slot);
                }
            }

            private void AddSlotNameAliases(SlotDataAsset slot, string path)
            {
                AddMatchWithSlotSuffixAlias(slot.name, slot);
                AddMatchWithSlotSuffixAlias(slot.slotName, slot);

                string fileName = System.IO.Path.GetFileNameWithoutExtension(path);
                AddMatchWithSlotSuffixAlias(fileName, slot);
            }

            public ExistingSlotAssetLookup()
            {
                string[] guids = AssetDatabase.FindAssets("t:SlotDataAsset");
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(path) ||
                        !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    SlotDataAsset slot = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(path);
                    if (slot == null || string.IsNullOrEmpty(slot.name))
                    {
                        continue;
                    }

                    AddSlotNameAliases(slot, path);
                }

                foreach (List<SlotDataAsset> matches in slotsByName.Values)
                {
                    matches.Sort((left, right) => string.Compare(
                        AssetDatabase.GetAssetPath(left),
                        AssetDatabase.GetAssetPath(right),
                        StringComparison.OrdinalIgnoreCase));
                }
            }

            public SlotDataAsset Find(string slotName, string preferredPath)
            {
                if (string.IsNullOrEmpty(slotName) ||
                    !slotsByName.TryGetValue(slotName, out List<SlotDataAsset> matches) ||
                    matches.Count == 0)
                {
                    return null;
                }

                SlotDataAsset selected = matches[0];
                if (!string.IsNullOrEmpty(preferredPath))
                {
                    for (int i = 0; i < matches.Count; i++)
                    {
                        string candidatePath = AssetDatabase.GetAssetPath(matches[i]);
                        if (string.Equals(candidatePath, preferredPath, StringComparison.OrdinalIgnoreCase))
                        {
                            selected = matches[i];
                            break;
                        }
                    }
                }

                if (matches.Count > 1 && duplicateWarnings.Add(slotName))
                {
                    Debug.LogWarning(
                        "[SlotBuilder] Found " + matches.Count +
                        " SlotDataAssets named '" + slotName +
                        "'. Updating '" + AssetDatabase.GetAssetPath(selected) +
                        "'. Rename duplicate assets to make this selection unambiguous.");
                }

                return selected;
            }
        }

        private static SlotDataAsset ResolveSlotAssetForWrite(
            SlotBuilderParameters sbp,
            ExistingSlotAssetLookup existingSlotLookup,
            string slotName,
            string intendedPath)
        {
            if (sbp.findAndUpdateExistingSlot && existingSlotLookup != null)
            {
                SlotDataAsset existingByName = existingSlotLookup.Find(slotName, intendedPath);
                if (existingByName != null)
                {
                    string existingPath = AssetDatabase.GetAssetPath(existingByName);
                    if (!string.Equals(existingPath, intendedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.Log(
                            "[SlotBuilder] Updating existing SlotDataAsset '" +
                            slotName + "' at '" + existingPath + "'.");
                    }
                    return existingByName;
                }
            }

            return AssetDatabase.LoadAssetAtPath<SlotDataAsset>(intendedPath);
        }

        // Helper: choose a triangle's UDIM tile by majority vertex membership.
        // If the triangle spans multiple tiles, it will be assigned to the tile that contains the most vertices.
        // Ties are resolved deterministically by choosing the lowest UDIM number (lowest v, then u).
        private static bool TryGetTriangleUdimTileByMajority(Vector2[] uv, int a, int b, int c, int tilesU, int tilesV, out (int u, int v) tileKey)
        {
            tileKey = default;
            if (uv == null)
            {
                return false;
            }

            (int u, int v) ta = (Mathf.FloorToInt(uv[a].x), Mathf.FloorToInt(uv[a].y));
            (int u, int v) tb = (Mathf.FloorToInt(uv[b].x), Mathf.FloorToInt(uv[b].y));
            (int u, int v) tc = (Mathf.FloorToInt(uv[c].x), Mathf.FloorToInt(uv[c].y));

            int ca = 1;
            int cb = 0;
            int cc = 0;

            if (tb.u == ta.u && tb.v == ta.v)
            {
                ca++;
            }
            else
            {
                cb = 1;
            }

            if (tc.u == ta.u && tc.v == ta.v)
            {
                ca++;
            }
            else if (cb > 0 && tc.u == tb.u && tc.v == tb.v)
            {
                cb++;
            }
            else
            {
                cc = 1;
            }

            (int u, int v) best = ta;
            int bestCount = ca;

            if (cb > bestCount)
            {
                best = tb;
                bestCount = cb;
            }
            else if (cb == bestCount && cb > 0)
            {
                if (tb.v < best.v || (tb.v == best.v && tb.u < best.u))
                {
                    best = tb;
                }
            }

            if (cc > bestCount)
            {
                best = tc;
                bestCount = cc;
            }
            else if (cc == bestCount && cc > 0)
            {
                if (tc.v < best.v || (tc.v == best.v && tc.u < best.u))
                {
                    best = tc;
                }
            }

            // Ignore outside configured UDIM grid
            if (best.u < 0 || best.v < 0 || best.u >= tilesU || best.v >= tilesV)
            {
                return false;
            }

            tileKey = best;
            return true;
        }

        // Result object returned to the caller with all created assets
        public class SlotBuildResult
        {
            public List<SlotDataAsset> Slots = new List<SlotDataAsset>();
            public Dictionary<SlotDataAsset, OverlayDataAsset> SlotToOverlay = new Dictionary<SlotDataAsset, OverlayDataAsset>();
            public Dictionary<SlotDataAsset, string> SlotToSourceMesh = new Dictionary<SlotDataAsset, string>();
            public Dictionary<SlotDataAsset, List<UnityEngine.Object>> SlotToRecipes = new Dictionary<SlotDataAsset, List<UnityEngine.Object>>();
            public Dictionary<SlotDataAsset, bool> SlotWasReplaced = new Dictionary<SlotDataAsset, bool>();
            public Dictionary<SlotDataAsset, string> SlotWrittenPath = new Dictionary<SlotDataAsset, string>();
            public bool IsUDIM;
            // New: paths to temporary assets to delete later (when in batch mode)
            public List<string> TempAssetsToDelete = new List<string>();

            public void AddSourceMesh(SlotDataAsset slot, string sourceMeshName)
            {
                if (slot == null || string.IsNullOrEmpty(sourceMeshName))
                {
                    return;
                }

                SlotToSourceMesh[slot] = sourceMeshName;
            }

            public void AddSlotWrite(SlotDataAsset slot, bool wasReplaced)
            {
                if (slot == null)
                {
                    return;
                }

                SlotWasReplaced[slot] = wasReplaced;
                SlotWrittenPath[slot] = AssetDatabase.GetAssetPath(slot);
            }

            public void AddRecipe(SlotDataAsset slot, UnityEngine.Object recipe)
            {
                if (slot == null || recipe == null)
                {
                    return;
                }

                if (!SlotToRecipes.TryGetValue(slot, out var recipes))
                {
                    recipes = new List<UnityEngine.Object>();
                    SlotToRecipes.Add(slot, recipes);
                }

                if (!recipes.Contains(recipe))
                {
                    recipes.Add(recipe);
                }
            }

            /// <summary>
            /// Writes the slots, overlays and recipes this build created or changed, and the Global Library
            /// when saveLibrary is true. It never calls AssetDatabase.SaveAssets, which would also write
            /// every other unsaved asset in the project.
            /// </summary>
            public void SaveWrittenAssets(bool saveLibrary)
            {
                if (Slots != null)
                {
                    foreach (var slot in Slots)
                    {
                        SaveIfAsset(slot);
                    }
                }
                if (SlotToOverlay != null)
                {
                    foreach (var overlay in SlotToOverlay.Values)
                    {
                        SaveIfAsset(overlay);
                    }
                }
                if (SlotToRecipes != null)
                {
                    foreach (var recipes in SlotToRecipes.Values)
                    {
                        if (recipes == null) continue;
                        foreach (var recipe in recipes)
                        {
                            SaveIfAsset(recipe);
                        }
                    }
                }
                if (saveLibrary)
                {
                    UMAAssetIndexer.Instance.ForceSave();
                }
            }

            private static void SaveIfAsset(UnityEngine.Object asset)
            {
                if (asset != null && EditorUtility.IsPersistent(asset))
                {
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
            }
        }

        private class SlotPreserveData
        {
            public string[] races;
            public string[] tags;
            public bool forceKeep;
            public bool noAutoAdd;
            public bool isClippingPlane;
            public bool isSmooshable;
            public Vector3 smooshOffset;
            public Vector3 smooshExpand;
            public bool isWildCardSlot;
            public BaseUpdatedObject[] animatedBones;
            public int maxLOD;
            public bool useAtlasOverlay;
            public float overlayScale;
            public bool hairControlReady;
            public SlotDataAsset.HairControlSourceType hairControlSource;
            public float hairControlStart;
            public float hairControlAngle;
            public float hairControlLength;

            public static SlotPreserveData FromSlot(SlotDataAsset slot)
            {
                if (slot == null)
                {
                    return null;
                }
                var data = new SlotPreserveData();
                if (slot.Races != null)
                {
                    data.races = (string[])slot.Races.Clone();
                }
                if (slot.tags != null)
                {
                    data.tags = (string[])slot.tags.Clone();
                }
                data.forceKeep = slot.forceKeep;
                data.noAutoAdd = slot.noAutoAdd;
                data.isClippingPlane = slot.isClippingPlane;
                data.isSmooshable = slot.isSmooshable;
                data.smooshOffset = slot.smooshOffset;
                data.smooshExpand = slot.smooshExpand;
                data.isWildCardSlot = slot.isWildCardSlot;
                if (slot.animatedBones != null)
                {
                    data.animatedBones = (BaseUpdatedObject[])slot.animatedBones.Clone();
                }
                data.maxLOD = slot.maxLOD;
                data.useAtlasOverlay = slot.useAtlasOverlay;
                data.overlayScale = slot.overlayScale;
                data.hairControlReady = slot.HairControlReady;
                data.hairControlSource = slot.HairControlSource;
                data.hairControlStart = slot.HairControlStart;
                data.hairControlAngle = slot.HairControlAngle;
                data.hairControlLength = slot.HairControlLength;
                return data;
            }

            public void ApplyTo(SlotDataAsset slot)
            {
                if (slot == null)
                {
                    return;
                }
                if (races != null)
                {
                    slot.Races = (string[])races.Clone();
                }
                if (tags != null)
                {
                    slot.tags = (string[])tags.Clone();
                }
                slot.forceKeep = forceKeep;
                slot.noAutoAdd = noAutoAdd;
                slot.isClippingPlane = isClippingPlane;
                slot.isSmooshable = isSmooshable;
                slot.smooshOffset = smooshOffset;
                slot.smooshExpand = smooshExpand;
                slot.isWildCardSlot = isWildCardSlot;
                if (animatedBones != null)
                {
                    slot.animatedBones = (BaseUpdatedObject[])animatedBones.Clone();
                }
                slot.maxLOD = maxLOD;
                slot.useAtlasOverlay = useAtlasOverlay;
                slot.overlayScale = overlayScale;
                slot.HairControlReady = hairControlReady;
                slot.HairControlSource = hairControlSource;
                slot.HairControlStart = hairControlStart;
                slot.HairControlAngle = hairControlAngle;
                slot.HairControlLength = hairControlLength;
            }
        }

        // Helper: copy LOD ranges from a source mesh submesh into a SlotDataAsset's meshData submesh
        private static void CopyLodRangesFromSourceMesh(SlotDataAsset sda, int targetSubmeshIndex, Mesh sourceMesh, int sourceSubmeshIndex)
        {
#if UNITY_6000_2_OR_NEWER
            if (sda == null || UMAMeshData.IsNullOrEmptyMeshData(sda.meshData) || sda.meshData.submeshes == null) return;
            if (targetSubmeshIndex < 0 || targetSubmeshIndex >= sda.meshData.submeshes.Length) return;
            if (sourceMesh == null) return;
            int lodCount = sourceMesh.lodCount;
            if (lodCount <= 0) return;

            var ranges = new List<UMA.UMALodRange>(lodCount);
            for (int l = 0; l < lodCount; l++)
            {
                Debug.Log("Processing LOD " + l + " for slot " + sda.slotName);
                var lor = sourceMesh.GetLod(sourceSubmeshIndex, l);
                ranges.Add(new UMA.UMALodRange(lor));
            }
            sda.meshData.submeshes[targetSubmeshIndex].SetLodRanges(ranges);
#endif
        }

        private static void ClearInternalLods(SlotDataAsset slot, int targetSubmeshIndex)
        {
#if UNITY_6000_2_OR_NEWER
            if (slot == null || UMAMeshData.IsNullOrEmptyMeshData(slot.meshData) || slot.meshData.submeshes == null)
            {
                return;
            }
            if (targetSubmeshIndex < 0 || targetSubmeshIndex >= slot.meshData.submeshes.Length)
            {
                return;
            }
            var smt = slot.meshData.submeshes[targetSubmeshIndex];
            if (smt == null)
            {
                return;
            }
            if (smt.lodRanges != null && smt.lodRanges.Count > 0)
            {
                smt.lodRanges = null;
                EditorUtility.SetDirty(slot);
            }
#endif
        }

        private static List<int> GetNonEmptySubmeshIndices(Mesh mesh)
        {
            var nonEmptySubmeshIndices = new List<int>();
            if (mesh == null)
            {
                return nonEmptySubmeshIndices;
            }

            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] triangles = mesh.GetTriangles(sub);
                if (triangles != null && triangles.Length > 0)
                {
                    nonEmptySubmeshIndices.Add(sub);
                }
            }

            if (nonEmptySubmeshIndices.Count == 0 && mesh.subMeshCount > 0)
            {
                nonEmptySubmeshIndices.Add(0);
            }

            return nonEmptySubmeshIndices;
        }

        private static void GenerateSlotLodsIfEnabled(SlotBuilderParameters sbp, SlotDataAsset slot)
        {
            if (!sbp.generateSlotLods)
            {
                return;
            }
            if (slot == null)
            {
                return;
            }

            try
            {
                var md = slot.meshData;
                int lodsBefore = (!UMAMeshData.IsNullOrEmptyMeshData(md) && md.submeshes != null && md.submeshes.Length > 0 && md.submeshes[0] != null) ? md.submeshes[0].LODCount() : -1;
                Debug.Log($"[SlotLOD] BEFORE slot='{slot.slotName}' (new slots use submesh0) useUnity={sbp.useUnityLodGenerator} lodCount={lodsBefore}");
            }
            catch { }

            Debug.Log(string.Format("[SlotLOD] Generating internal LODs for slot='{0}' maxLevels={1} minTris={2} reduction={3} preserveBorders={4} borderWeight={5}",
                slot.slotName,
                sbp.slotLodMaxLevels,
                sbp.slotLodMinTriangles,
                sbp.slotLodTargetReductionPerLevel,
                sbp.slotLodPreserveBoundaryEdges,
                sbp.slotLodBoundaryWeight));

            // Persist the parameters used for LOD generation onto the slot (editor-only) so Updates can reuse them.
            try
            {
                var snap = new SlotDataAsset.SlotBuilderParametersSnapshot();
                snap.generateSlotLods = sbp.generateSlotLods;
                snap.slotLodMaxLevels = sbp.slotLodMaxLevels;
                snap.slotLodMinTriangles = sbp.slotLodMinTriangles;
                snap.slotLodTargetReductionPerLevel = sbp.slotLodTargetReductionPerLevel;
                snap.slotLodPreserveBoundaryEdges = sbp.slotLodPreserveBoundaryEdges;
                snap.slotLodBoundaryWeight = sbp.slotLodBoundaryWeight;
                slot.SetSlotBuilderParamsSnapshot(snap);
                EditorUtility.SetDirty(slot);
            }
            catch { }

          var options = new SlotLodGenerator.LodGenOptions();
            options.MaxLodLevels = Mathf.Clamp(sbp.slotLodMaxLevels > 0 ? sbp.slotLodMaxLevels : 8, 1, 8);
            options.MinTriangles = Mathf.Max(0, sbp.slotLodMinTriangles > 0 ? sbp.slotLodMinTriangles : 256);
            options.TargetReductionPerLevel = Mathf.Clamp01(sbp.slotLodTargetReductionPerLevel > 0f ? sbp.slotLodTargetReductionPerLevel : 0.5f);
            options.PreserveBoundaryEdges = sbp.slotLodPreserveBoundaryEdges;
            options.BoundaryWeight = Mathf.Max(0f, sbp.slotLodBoundaryWeight);
#if UNITY_6000_2_OR_NEWER
            options.useUnityLodGenerator = sbp.useUnityLodGenerator;
#endif

            try
            {
                SlotLodGenerator.GenerateAndApplyLods(slot, options);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SlotLOD] Failed generating internal slot LODs: " + ex.Message);
            }

            try
            {
                var md = slot.meshData;
                int lodsAfter = (!UMAMeshData.IsNullOrEmptyMeshData(md) && md.submeshes != null && md.submeshes.Length > 0 && md.submeshes[0] != null) ? md.submeshes[0].LODCount() : -1;
                Debug.Log($"[SlotLOD] AFTER slot='{slot.slotName}' (new slots use submesh0) useUnity={sbp.useUnityLodGenerator} lodCount={lodsAfter}");
            }
            catch { }
        }

        /// <summary>
        /// Updates an Existing SlotDataAsset.
        /// </summary>
        /// <param name="stripBlendShapePrefix">Removes the part of each blendshape name up to and including its first dot, as Slot Builder's "Strip Blendshape Prefix" does.</param>
        /// <returns>False when the slot was not updated (the reason is logged).</returns>
        public static bool UpdateSlotData(SlotDataAsset slot, SkinnedMeshRenderer mesh, UMAMaterial material, SkinnedMeshRenderer prefabMesh, string rootBone, bool calcTangents, bool clearNormals, bool clearTangents, bool stripBlendShapePrefix = false)
        {
            if (ReportMissingSkinnedBones(mesh))
            {
                return false;
            }
#if UNITY_EDITOR
            // If this slot was built with Slot Builder LOD settings, reuse those defaults on update.
            // This keeps updates consistent even when called from other tools.
            try
            {
                if (slot != null && slot.HasSlotBuilderParamsSnapshot)
                {
                    var snap = slot.GetSlotBuilderParamsSnapshot();
                    if (snap.hasData)
                    {
                        // We only override options that are commonly driven by the builder.
                        // Tangent recomputation is expensive: only force it when LOD generation was enabled.
                        if (snap.generateSlotLods)
                        {
                            calcTangents = true;
                        }
                    }
                }
            }
            catch { }
#endif

            int subMesh = slot.subMeshIndex;
            if (slot.sourceSubmeshIndex > 0)
            {
                subMesh = slot.sourceSubmeshIndex;
            }
            string path = UMAUtils.GetAssetFolder(AssetDatabase.GetAssetPath(slot));
            string assetName = slot.slotName;

            if (path.Length <= 0)
            {
                Debug.LogWarning("CreateSlotData: Path to existing asset is empty!");
                return false;
            }

            GameObject tempGameObject = null;
            GameObject newObject = null;
            string meshAssetName = null;
            string skinnedName = null;

            try
            {
                tempGameObject = CreateTemporarySceneClone(mesh.transform.parent.gameObject);
                var resultingSkinnedMeshes = tempGameObject.GetComponentsInChildren<SkinnedMeshRenderer>();
                SkinnedMeshRenderer resultingSkinnedMesh = null;
                foreach (var skinnedMesh in resultingSkinnedMeshes)
                {
                    if (skinnedMesh.name == mesh.name)
                    {
                        resultingSkinnedMesh = skinnedMesh;
                    }
                }

                Mesh resultingMesh;
                if (prefabMesh != null)
                {
                    resultingMesh = SeamRemoval.PerformSeamRemoval(resultingSkinnedMesh, prefabMesh, 0.0001f, calcTangents);
                    resultingSkinnedMesh.sharedMesh = resultingMesh;
                    SkinnedMeshAligner.AlignBindPose(prefabMesh, resultingSkinnedMesh);
                }
                else
                {
                    resultingMesh = (Mesh)GameObject.Instantiate(resultingSkinnedMesh.sharedMesh);
                    if (calcTangents)
                    {
                        resultingMesh.RecalculateTangents();
                    }
                }

                var usedBonesDictionaryUpdate = CompileUsedBonesDictionary(resultingMesh, new List<int>());
                if (usedBonesDictionaryUpdate.Count != resultingSkinnedMesh.bones.Length)
                {
                    resultingMesh = BuildNewReduceBonesMesh(resultingMesh, usedBonesDictionaryUpdate);
                }

                meshAssetName = path + '/' + mesh.name + "_TempMesh.asset";

                AssetDatabase.CreateAsset(resultingMesh, meshAssetName);

                tempGameObject.name = mesh.transform.parent.gameObject.name;
                Transform[] transformList = tempGameObject.GetComponentsInChildren<Transform>();

                newObject = new GameObject { hideFlags = HideFlags.HideInHierarchy };

                for (int i = 0; i < transformList.Length; i++)
                {
                    if (transformList[i].name == rootBone)
                    {
                        transformList[i].parent = newObject.transform;
                        // The imported renderer may use an armature above the extracted skeleton.
                        // Keep its root reference inside the hierarchy retained for the slot.
                        resultingSkinnedMesh.rootBone = transformList[i];
                    }
                    else if (transformList[i].name == mesh.name)
                    {
                        transformList[i].parent = newObject.transform;
                    }
                }

                string keptRoot = KeepSkinnedBones(resultingSkinnedMesh, newObject.transform, rootBone, tempGameObject.name);
                if (keptRoot == null)
                {
                    return false;
                }
                rootBone = keptRoot;

                DestroyTemporarySceneObject(ref tempGameObject);
                resultingSkinnedMesh = newObject.GetComponentInChildren<SkinnedMeshRenderer>();
                if (resultingSkinnedMesh)
                {
                    if (usedBonesDictionaryUpdate.Count != resultingSkinnedMesh.bones.Length)
                    {

                        resultingSkinnedMesh.bones = BuildNewReducedBonesList(resultingSkinnedMesh.bones, usedBonesDictionaryUpdate);
                    }
                    resultingSkinnedMesh.sharedMesh = resultingMesh;
                }

                skinnedName = path + '/' + assetName + "_TempSkinned.prefab";

                Debug.Log($"Saving prefab to {skinnedName}");
                var skinnedResult = PrefabUtility.SaveAsPrefabAsset(newObject, skinnedName);

                var meshgo = skinnedResult.transform.Find(mesh.name);
                finalMeshRenderer = meshgo.GetComponent<SkinnedMeshRenderer>();

                slot.UpdateMeshData(finalMeshRenderer, rootBone, false, subMesh, clearNormals, clearTangents);
                slot.meshData.SlotName = slot.slotName;
                RemoveEmptyBlendShapes(slot.meshData, slot.slotName);
                if (stripBlendShapePrefix)
                {
                    StripBlendShapePrefixes(slot.meshData, slot.slotName);
                }
#if UNITY_6000_2_OR_NEWER
                // Try to carry LOD ranges from the source mesh (if available)
                var srcMesh = mesh != null ? mesh.sharedMesh : null;
                if (srcMesh != null)
                {
                    CopyLodRangesFromSourceMesh(slot, 0, srcMesh, subMesh);
                }
#endif
                var cloth = mesh.GetComponent<Cloth>();
                if (cloth != null)
                {
                    slot.meshData.RetrieveDataFromUnityCloth(cloth);
                }

#if UNITY_EDITOR
                // If the slot was previously built with internal LODs, regenerate them after updating mesh data.
                try
                {
                    if (slot != null && slot.HasSlotBuilderParamsSnapshot)
                    {
                        var snap = slot.GetSlotBuilderParamsSnapshot();
                        if (snap.hasData && snap.generateSlotLods)
                        {
                            var sbp = new SlotBuilderParameters();
                            sbp.generateSlotLods = true;
                            sbp.slotLodMaxLevels = snap.slotLodMaxLevels;
                            sbp.slotLodMinTriangles = snap.slotLodMinTriangles;
                            sbp.slotLodTargetReductionPerLevel = snap.slotLodTargetReductionPerLevel;
                            sbp.slotLodPreserveBoundaryEdges = snap.slotLodPreserveBoundaryEdges;
                            sbp.slotLodBoundaryWeight = snap.slotLodBoundaryWeight;
                            GenerateSlotLodsIfEnabled(sbp, slot);
                        }
                    }
                }
                catch { }
#endif
                UMASlotPreparationUtility.PrepareSlot(slot);
                // The updated slot alone: never the project's other unsaved assets.
                EditorUtility.SetDirty(slot);
                AssetDatabase.SaveAssetIfDirty(slot);
            }
            finally
            {
                // Destroy both scene roots even if Unity reports a problem while destroying one of them.
                try
                {
                    DestroyTemporarySceneObject(ref tempGameObject);
                }
                finally
                {
                    try
                    {
                        DestroyTemporarySceneObject(ref newObject);
                    }
                    finally
                    {
                        // Always clean up here; batch deferral is handled only in CreateSlotData.
                        try
                        {
                            if (!string.IsNullOrEmpty(skinnedName))
                            {
                                AssetDatabase.DeleteAsset(skinnedName);
                            }
                        }
                        finally
                        {
                            if (!string.IsNullOrEmpty(meshAssetName))
                            {
                                AssetDatabase.DeleteAsset(meshAssetName);
                            }
                        }
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Creates an off-hierarchy copy used only while extracting mesh data. Instantiating a
        /// scene object otherwise makes the copy a child of the source object's parent.
        /// </summary>
        private static GameObject CreateTemporarySceneClone(GameObject source)
        {
            GameObject clone = UnityEngine.Object.Instantiate(source);
            clone.transform.SetParent(null, true);
            clone.hideFlags = HideFlags.HideInHierarchy;
            return clone;
        }

        private static void DestroyTemporarySceneObject(ref GameObject sceneObject)
        {
            GameObject objectToDestroy = sceneObject;
            sceneObject = null;
            if (objectToDestroy != null)
            {
                UnityEngine.Object.DestroyImmediate(objectToDestroy);
            }
        }

        // Helper: create an OverlayDataAsset for a slot using the source Unity material and UMAMaterial channels
        private static OverlayDataAsset CreateOverlayFromMaterial(SlotBuilderParameters sbp, SlotDataAsset slot, Material srcMat, int? udimNumber, string assetDir)
        {
            if (sbp.material == null)
            {
                return null;
            }

            string overlayName = slot.slotName;
            if (sbp.nameByMaterial)
            {
                string matName = (srcMat != null && !string.IsNullOrEmpty(srcMat.name)) ? srcMat.name : "Material";
                matName = matName.Replace(" (Instance)", "").Replace(" ", "_");
                overlayName += "_" + matName;
            }
            if (sbp.appendTypeToName)
            {
                overlayName += "_overlay";
            }


            // Build texture list based on UMAMaterial channels from the source material
            int channelCount = (sbp.material.channels != null) ? sbp.material.channels.Length : 0;
            if (channelCount < 0) channelCount = 0;
            Texture[] newTextureList = new Texture[channelCount];
            OverlayDataAsset.OverlayBlend[] newBlend = new OverlayDataAsset.OverlayBlend[channelCount];
            for (int i = 0; i < channelCount; i++)
            {
                newBlend[i] = OverlayDataAsset.OverlayBlend.Normal;
                try
                {
                    if (srcMat != null)
                    {
                        string prop = sbp.material.channels[i].materialPropertyName;
                        if (!string.IsNullOrEmpty(prop) && srcMat.HasProperty(prop))
                        {
                            var tex = srcMat.GetTexture(prop);
                            if (tex != null)
                            {
                                newTextureList[i] = tex;
                            }
                        }
                    }
                }
                catch { }
            }

            // Compute target asset path (no unique name generation)
            string fileName = overlayName+".asset";
            string overlayPath = sbp.useRootFolder ? (sbp.slotFolder + '/' + fileName) : (assetDir + '/' + fileName);

            // If an overlay already exists at this path, update it in place
            var existing = AssetDatabase.LoadAssetAtPath<OverlayDataAsset>(overlayPath);
            if (existing != null)
            {
                Undo.RecordObject(existing, "Update OverlayDataAsset");
                existing.name = overlayName;
                existing.material = sbp.material;
                // Resize arrays if needed
                if (existing.textureList == null || existing.textureList.Length != channelCount)
                {
                    existing.textureList = new Texture[channelCount];
                }
                if (existing.overlayBlend == null || existing.overlayBlend.Length != channelCount)
                {
                    existing.overlayBlend = new OverlayDataAsset.OverlayBlend[channelCount];
                }
                // Assign values
                for (int i = 0; i < channelCount; i++)
                {
                    existing.textureList[i] = newTextureList[i];
                    existing.overlayBlend[i] = newBlend[i];
                }
                EditorUtility.SetDirty(existing);
                if (sbp.addToGlobalLibrary)
                {
                    UMAAssetIndexer.Instance.AddIfIndexed(existing);
                }
                return existing;
            }

            // Create a new overlay asset
            var oda = ScriptableObject.CreateInstance<OverlayDataAsset>();
            oda.name = overlayName;
            oda.material = sbp.material;
            oda.textureList = newTextureList;
            oda.overlayBlend = newBlend;

            AssetDatabase.CreateAsset(oda, overlayPath);
            // Add to index if requested
            if (sbp.addToGlobalLibrary)
            {
                UMAAssetIndexer.Instance.EvilAddAsset(typeof(OverlayDataAsset), oda);
            }
            return oda;
        }

        public static SlotBuildResult CreateSlotData(SlotBuilderParameters sbp)
        {
            if (ReportMissingSkinnedBones(sbp.slotMesh))
            {
                return null;
            }
            ExistingSlotAssetLookup existingSlotLookup =
                sbp.findAndUpdateExistingSlot ? new ExistingSlotAssetLookup() : null;

            if (sbp.useRootFolder)
            {
                if (!System.IO.Directory.Exists(sbp.slotFolder))
                {
                    System.IO.Directory.CreateDirectory(sbp.slotFolder);
                }
            }
            else
            {
                if (!System.IO.Directory.Exists(sbp.slotFolder + '/' + sbp.assetFolder))
                {
                    System.IO.Directory.CreateDirectory(sbp.slotFolder + '/' + sbp.assetFolder);
                }

                if (!System.IO.Directory.Exists(sbp.slotFolder + '/' + sbp.assetName))
                {
                    System.IO.Directory.CreateDirectory(sbp.slotFolder + '/' + sbp.assetName);
                }
            }

            GameObject tempGameObject = UnityEngine.Object.Instantiate(sbp.slotMesh.transform.parent.gameObject) as GameObject;

            var resultingSkinnedMeshes = tempGameObject.GetComponentsInChildren<SkinnedMeshRenderer>();
            SkinnedMeshRenderer resultingSkinnedMesh = null;
            foreach (var skinnedMesh in resultingSkinnedMeshes)
            {
                if (skinnedMesh.name == sbp.slotMesh.name)
                {
                    resultingSkinnedMesh = skinnedMesh;
                }
            }

            Transform[] bones = resultingSkinnedMesh.bones;
            List<int> KeepBoneIndexes = new List<int>();

            int startBone = sbp.keepAllBones ? 1 : 0;
            for (int i = startBone; i < bones.Length; i++)
            {
                Transform t = bones[i];
                if (sbp.keepList.Contains(t.name) || sbp.keepAllBones)
                {
                    if (!string.IsNullOrEmpty(t.name))
                    {
                        KeepBoneIndexes.Add(i);
                    }
                }
            }


            Mesh resultingMesh;
            if (sbp.seamsMesh != null)
            {
                resultingMesh = SeamRemoval.PerformSeamRemoval(resultingSkinnedMesh, sbp.seamsMesh, 0.0001f, sbp.calculateTangents);
                resultingSkinnedMesh.sharedMesh = resultingMesh;
                SkinnedMeshAligner.AlignBindPose(sbp.seamsMesh, resultingSkinnedMesh);
            }
            else
            {
                resultingMesh = (Mesh)GameObject.Instantiate(resultingSkinnedMesh.sharedMesh);
            }
            if (sbp.calculateTangents)
            {
                resultingMesh.RecalculateTangents();
            }

            // Preserve all bones in UDIM mode; otherwise optionally reduce
            if (!sbp.udimAdjustment)
            {
                var usedBonesDictionary = CompileUsedBonesDictionary(resultingMesh, KeepBoneIndexes);
                if (usedBonesDictionary.Count != resultingSkinnedMesh.bones.Length)
                {
                    resultingMesh = BuildNewReduceBonesMesh(resultingMesh, usedBonesDictionary);
                }
            }

            string theMesh = sbp.slotFolder + '/' + sbp.assetName + '/' + sbp.slotMesh.name + "_TempMesh.asset";
            if (sbp.useRootFolder)
            {
                theMesh = sbp.slotFolder + '/' + sbp.slotMesh.name + "_TempMesh.asset";
            }
            // Bulk processing only needs the renderer long enough for UpdateMeshData to copy it.
            // Keeping that renderer in memory avoids an expensive mesh import per slot and also
            // prevents existing-slot updates from colliding with an asset that is still importing.
            bool createTemporaryAssets = !sbp.batchMode;
            if (createTemporaryAssets && sbp.binarySerialization)
            {
                //Work around for mesh being serialized as project format settings (text) when binary is much faster.
                BinaryAssetWrapper binaryAsset = ScriptableObject.CreateInstance<BinaryAssetWrapper>();
                AssetDatabase.CreateAsset(binaryAsset, theMesh);
                AssetDatabase.AddObjectToAsset(resultingMesh, binaryAsset);
            }
            else if (createTemporaryAssets)
            {
                AssetDatabase.CreateAsset(resultingMesh, theMesh);
            }

            tempGameObject.name = sbp.slotMesh.transform.parent.gameObject.name;
            Transform[] transformList = tempGameObject.GetComponentsInChildren<Transform>();

            GameObject newObject = new GameObject();

            for (int i = 0; i < transformList.Length; i++)
            {
                if (!string.IsNullOrEmpty(sbp.stripBones))
                {
                    string bname = transformList[i].name;
                    if (bname.Contains(sbp.stripBones))
                    {
                        bname = bname.Replace(sbp.stripBones, "");
                      }
                    transformList[i].name = bname;
                }
                if (transformList[i].name == sbp.rootBone)
                {
                    transformList[i].parent = newObject.transform;
                    // The imported renderer may use an armature above the extracted skeleton.
                    // Keep its root reference inside the hierarchy retained for the slot.
                    resultingSkinnedMesh.rootBone = transformList[i];
                }
                else if (transformList[i].name == sbp.slotMesh.name)
                {
                    transformList[i].parent = newObject.transform;
                }
            }

            string keptRootBone = KeepSkinnedBones(resultingSkinnedMesh, newObject.transform, sbp.rootBone, tempGameObject.name);
            if (keptRootBone == null)
            {
                GameObject.DestroyImmediate(tempGameObject);
                GameObject.DestroyImmediate(newObject);
                return null;
            }
            sbp.rootBone = keptRootBone;

            resultingSkinnedMesh = newObject.GetComponentInChildren<SkinnedMeshRenderer>();
            if (resultingSkinnedMesh == null)
            {
                Debug.Log("Skinned mesh is null!!!");
                return null;
            }

            if (!sbp.udimAdjustment)
            {
                var usedBonesDictionary2 = CompileUsedBonesDictionary(resultingSkinnedMesh.sharedMesh, KeepBoneIndexes);
                if (usedBonesDictionary2.Count != resultingSkinnedMesh.bones.Length)
                {

                    resultingSkinnedMesh.bones = BuildNewReducedBonesList(resultingSkinnedMesh.bones, usedBonesDictionary2);
                }
            }
            resultingSkinnedMesh.sharedMesh = resultingMesh;

            string SkinnedName = sbp.slotFolder + '/' + sbp.assetName + '/' + sbp.assetName + "_TempSkinned.prefab";

            if (sbp.useRootFolder)
            {
                SkinnedName = sbp.slotFolder + '/' + sbp.assetName + "_TempSkinned.prefab";
            }

            SkinnedMeshRenderer finalMeshRenderer = resultingSkinnedMesh;
            if (createTemporaryAssets)
            {
                var skinnedResult = PrefabUtility.SaveAsPrefabAsset(newObject, SkinnedName, out bool success);
                if (!success)
                {
                    Debug.Log($"failed saving {SkinnedName} prefab");
                }

                finalMeshRenderer = null;
                int childCount = skinnedResult.transform.childCount;
                for (int i = 0; i < childCount; i++)
                {
                    var child = skinnedResult.transform.GetChild(i);
                    if (child.name == sbp.slotMesh.name && child.GetComponent<SkinnedMeshRenderer>() != null)
                    {
                        finalMeshRenderer = child.GetComponent<SkinnedMeshRenderer>();
                        break;
                    }
                }
            }

            if (finalMeshRenderer == null)
            {
                Debug.LogWarning($"Final Mesh Renderer is null on temp object {sbp.slotMesh.name} of skinned prefab {SkinnedName}");
                return null;
            }
            if (finalMeshRenderer.sharedMesh == null)
            {
                Debug.Log("Final Mesh Renderer shareMesh is null!!!");
                finalMeshRenderer.sharedMesh = resultingMesh;
            }

            // Decide if this mesh actually uses UDIM tiles beyond (0,0)
            bool isUdimMesh = false;
            if (sbp.udimAdjustment)
            {
                var mesh = finalMeshRenderer.sharedMesh;
                var uv = mesh.uv;
                if (uv != null && uv.Length == mesh.vertexCount)
                {
                    for (int i = 0; i < uv.Length; i++)
                    {
                        int u = Mathf.FloorToInt(uv[i].x);
                        int v = Mathf.FloorToInt(uv[i].y);
                        if (u != 0 || v != 0)
                        {
                            isUdimMesh = true;
                            break;
                        }
                    }
                }
            }

            if (isUdimMesh)
            {
                var result = GenerateUDIMSlotsResult(sbp, finalMeshRenderer, existingSlotLookup);
                if (!sbp.batchMode)
                {
                    result.SaveWrittenAssets(sbp.addToGlobalLibrary);
                }
                GameObject.DestroyImmediate(tempGameObject);
                GameObject.DestroyImmediate(newObject);
                if (sbp.batchMode)
                {
                    UnityEngine.Object.DestroyImmediate(resultingMesh);
                }
                else
                {
                    AssetDatabase.DeleteAsset(SkinnedName);
                    AssetDatabase.DeleteAsset(theMesh);
                }
                return result;
            }

            // Track created slots and overlays
            var createdSlots = new List<SlotDataAsset>();
            var slotToOverlay = new Dictionary<SlotDataAsset, OverlayDataAsset>();
            var materialToOverlay = new Dictionary<Material, OverlayDataAsset>();
            var nonUdimResult = new SlotBuildResult
            {
                Slots = createdSlots,
                SlotToOverlay = slotToOverlay,
                IsUDIM = false
            };
            string assetDir = sbp.useRootFolder ? sbp.slotFolder : (sbp.slotFolder + '/' + sbp.assetName);
            List<int> nonEmptySubmeshIndices = GetNonEmptySubmeshIndices(finalMeshRenderer.sharedMesh);
            int baseSubmeshIndex = nonEmptySubmeshIndices.Count > 0 ? nonEmptySubmeshIndices[0] : 0;

            // Base slot
            var slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            slot.isLegacySlot = false;
            slot.name = sbp.slotName;
            slot.sourceSubmeshIndex = baseSubmeshIndex;
            try
            {
                // Non-UDIM path: ensure udimAdjustment=false in UpdateMeshData
                slot.UpdateMeshData(finalMeshRenderer, sbp.rootBone, false, baseSubmeshIndex, sbp.clearNormals, sbp.clearTangents);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return null;
            }
            TransformMeshData(slot, sbp);
            StripBlendShapePrefixes(slot, sbp);

            var cloth = sbp.slotMesh.GetComponent<Cloth>();
            if (cloth != null)
            {
                slot.meshData.RetrieveDataFromUnityCloth(cloth);
            }
            string slotPath = sbp.slotFolder + '/' + sbp.assetName + '/' + sbp.slotName + "_slot.asset";
            if (sbp.useRootFolder)
            {
                slotPath = sbp.slotFolder + '/' + sbp.slotName + "_slot.asset";
            }

            SlotDataAsset OldAsset = ResolveSlotAssetForWrite(
                sbp,
                existingSlotLookup,
                sbp.slotName,
                slotPath);
            bool baseSlotWasReplaced = OldAsset != null;
            if (sbp.batchMode && !sbp.findAndUpdateExistingSlot)
            {
                if (OldAsset != null)
                {
                    AssetDatabase.DeleteAsset(slotPath);
                    OldAsset = null;
                }
            }

            if (sbp.alwaysRecreateSlots && !sbp.findAndUpdateExistingSlot)
            {
                if (OldAsset != null)
                {
                    AssetDatabase.DeleteAsset(slotPath);
                    OldAsset = null;
                }
            }

            if (OldAsset != null)
            {
                // The working slot already contains the fully prepared mesh data. Transferring it
                // avoids running UpdateSlotData's standalone temp-asset pipeline a second time.
                OldAsset.sourceSubmeshIndex = baseSubmeshIndex;
                OldAsset.meshData = slot.meshData;
                slot.meshData = null;
                if (OldAsset.meshData != null)
                {
                    OldAsset.meshData.SlotName = OldAsset.slotName;
                }
                EditorUtility.SetDirty(OldAsset);
#if UNITY_6000_2_OR_NEWER
                if (!sbp.generateSlotLods)
                {
                    ClearInternalLods(OldAsset, 0);
                }
#endif
                // Carry LOD ranges from the source mesh
#if UNITY_6000_2_OR_NEWER
                if (sbp.generateSlotLods)
                {
                    CopyLodRangesFromSourceMesh(OldAsset, 0, sbp.slotMesh.sharedMesh, baseSubmeshIndex);
                }
#endif
                GenerateSlotLodsIfEnabled(sbp, OldAsset);
                OldAsset.PrepareForAssetPath(AssetDatabase.GetAssetPath(OldAsset), sbp.slotName);
                createdSlots.Add(OldAsset);
                // Replace working reference with existing for overlay mapping
                UnityEngine.Object.DestroyImmediate(slot);
                slot = OldAsset;
            }
            else
            {
                slot.PrepareForAssetPath(slotPath, sbp.slotName);
                AssetDatabase.CreateAsset(slot, slotPath);
#if UNITY_6000_2_OR_NEWER
                // Carry LOD ranges from the source mesh
                if (sbp.generateSlotLods)
                {
                    CopyLodRangesFromSourceMesh(slot, 0, sbp.slotMesh.sharedMesh, baseSubmeshIndex);
                }
                else
                {
                    ClearInternalLods(slot, 0);
                }
#endif
                GenerateSlotLodsIfEnabled(sbp, slot);
                if (sbp.addToGlobalLibrary)
                {
                    UMAAssetIndexer.Instance.EvilAddAsset(typeof(SlotDataAsset), slot);
                }
                createdSlots.Add(slot);
            }
            ClearUdimMetadata(slot);
            EditorUtility.SetDirty(slot);
            nonUdimResult.AddSlotWrite(slot, baseSlotWasReplaced);

            // Create/overwrite overlay for submesh0 if requested (non-UDIM reuse rule applies)
            if (sbp.createOverlays)
            {
                var srcMat0 = (sbp.slotMesh.sharedMaterials != null && baseSubmeshIndex < sbp.slotMesh.sharedMaterials.Length) ? sbp.slotMesh.sharedMaterials[baseSubmeshIndex] : null;
                if (srcMat0 != null)
                {
                    var oda = CreateOverlayFromMaterial(sbp, slot, srcMat0, null, assetDir);
                    slotToOverlay[slot] = oda;
                }
                else
                {
                    // Create overlay shell with no textures if we can't determine a material
                    var oda = CreateOverlayFromMaterial(sbp, slot, null, null, assetDir);
                    slotToOverlay[slot] = oda;
                }
            }

            // Additional submeshes
            for (int additionalIndex = 1; additionalIndex < nonEmptySubmeshIndices.Count; additionalIndex++)
            {
                int sourceSubmeshIndex = nonEmptySubmeshIndices[additionalIndex];
                string theSlotName = string.Format("{0}_{1}", sbp.slotName, additionalIndex);

                if (sourceSubmeshIndex < sbp.slotMesh.sharedMaterials.Length && sbp.nameByMaterial)
                {
                    var sourceMaterial = sbp.slotMesh.sharedMaterials[sourceSubmeshIndex];
                    if (sourceMaterial != null && !string.IsNullOrWhiteSpace(sourceMaterial.name))
                    {
                        theSlotName = sourceMaterial.name;
                    }
                }

                string theSlotPath = sbp.slotFolder + '/' + sbp.assetName + '/' + theSlotName + "_slot.asset";
                if (sbp.useRootFolder)
                {
                    theSlotPath = sbp.slotFolder + '/' + theSlotName + "_slot.asset";
                }

                var existingAdditional = ResolveSlotAssetForWrite(
                    sbp,
                    existingSlotLookup,
                    theSlotName,
                    theSlotPath);
                bool additionalSlotWasReplaced = existingAdditional != null;
                if (sbp.alwaysRecreateSlots && !sbp.findAndUpdateExistingSlot)
                {
                    if (existingAdditional != null)
                    {
                        AssetDatabase.DeleteAsset(theSlotPath);
                        existingAdditional = null;
                    }
                }
                if (existingAdditional != null)
                {
                    // Update directly from the renderer that was already prepared for this batch
                    // item instead of creating and importing another temporary mesh and prefab.
                    existingAdditional.sourceSubmeshIndex = sourceSubmeshIndex;
                    existingAdditional.UpdateMeshData(
                        finalMeshRenderer,
                        sbp.rootBone,
                        false,
                        sourceSubmeshIndex,
                        sbp.clearNormals,
                        sbp.clearTangents);
                    TransformMeshData(existingAdditional, sbp);
                    StripBlendShapePrefixes(existingAdditional, sbp);
                    if (existingAdditional.meshData != null)
                    {
                        existingAdditional.meshData.SlotName = existingAdditional.slotName;
                    }
                    var existingAdditionalCloth = sbp.slotMesh.GetComponent<Cloth>();
                    if (existingAdditionalCloth != null)
                    {
                        existingAdditional.meshData.RetrieveDataFromUnityCloth(existingAdditionalCloth);
                    }
#if UNITY_6000_2_OR_NEWER
                    if (!sbp.generateSlotLods)
                    {
                        ClearInternalLods(existingAdditional, 0);
                    }
                    if (sbp.generateSlotLods)
                    {
                        CopyLodRangesFromSourceMesh(existingAdditional, 0, sbp.slotMesh.sharedMesh, sourceSubmeshIndex);
                    }
#endif
                    GenerateSlotLodsIfEnabled(sbp, existingAdditional);
                    ClearUdimMetadata(existingAdditional);
                    existingAdditional.PrepareForAssetPath(
                        AssetDatabase.GetAssetPath(existingAdditional), theSlotName);
                    EditorUtility.SetDirty(existingAdditional);
                    createdSlots.Add(existingAdditional);
                    nonUdimResult.AddSlotWrite(existingAdditional, additionalSlotWasReplaced);

                    // Overlay for this submesh
                    if (sbp.createOverlays)
                    {
                        Material srcMat = (sbp.slotMesh.sharedMaterials != null && sourceSubmeshIndex < sbp.slotMesh.sharedMaterials.Length) ? sbp.slotMesh.sharedMaterials[sourceSubmeshIndex] : null;
                        var oda = CreateOverlayFromMaterial(sbp, existingAdditional, srcMat, null, assetDir);
                        slotToOverlay[existingAdditional] = oda;
                    }
                    continue;
                }

                // Create new additional slot
                var additionalSlot = ScriptableObject.CreateInstance<SlotDataAsset>();
                additionalSlot.isLegacySlot = false;
                additionalSlot.name = theSlotName;
                ClearUdimMetadata(additionalSlot);
                // Non-UDIM path: ensure udimAdjustment=false
                additionalSlot.UpdateMeshData(finalMeshRenderer, sbp.rootBone, false, sourceSubmeshIndex, sbp.clearNormals, sbp.clearTangents);
                TransformMeshData(additionalSlot, sbp);
                StripBlendShapePrefixes(additionalSlot, sbp);

                additionalSlot.sourceSubmeshIndex = sourceSubmeshIndex;

                additionalSlot.PrepareForAssetPath(theSlotPath, theSlotName);
                AssetDatabase.CreateAsset(additionalSlot, theSlotPath);
#if UNITY_6000_2_OR_NEWER
                if (sbp.generateSlotLods)
                {
                    CopyLodRangesFromSourceMesh(additionalSlot, 0, sbp.slotMesh.sharedMesh, sourceSubmeshIndex);
                }
                else
                {
                    ClearInternalLods(additionalSlot, 0);
                }
#endif
                GenerateSlotLodsIfEnabled(sbp, additionalSlot);
                if (sbp.addToGlobalLibrary)
                {
                    UMAAssetIndexer.Instance.EvilAddAsset(typeof(SlotDataAsset), additionalSlot);
                }
                createdSlots.Add(additionalSlot);
                nonUdimResult.AddSlotWrite(additionalSlot, additionalSlotWasReplaced);

                // Overlay creation for additional submeshes (non-UDIM reuse rule)
                if (sbp.createOverlays)
                {
                    Material srcMat = (sbp.slotMesh.sharedMaterials != null && sourceSubmeshIndex < sbp.slotMesh.sharedMaterials.Length) ? sbp.slotMesh.sharedMaterials[sourceSubmeshIndex] : null;
                    var oda = CreateOverlayFromMaterial(sbp, additionalSlot, srcMat, null, assetDir);
                    slotToOverlay[additionalSlot] = oda;
                }
            }
            foreach (var preparedSlot in createdSlots) UMASlotPreparationUtility.PrepareSlot(preparedSlot);
            if (!sbp.batchMode)
            {
                nonUdimResult.SaveWrittenAssets(sbp.addToGlobalLibrary);
            }
            GameObject.DestroyImmediate(tempGameObject);
            GameObject.DestroyImmediate(newObject);

            if (sbp.batchMode)
            {
                for (int i = 0; i < createdSlots.Count; i++)
                {
                    nonUdimResult.AddSourceMesh(createdSlots[i], sbp.slotMesh != null ? sbp.slotMesh.name : string.Empty);
                }
                UnityEngine.Object.DestroyImmediate(resultingMesh);
                return nonUdimResult;
            }

            AssetDatabase.DeleteAsset(SkinnedName);
            AssetDatabase.DeleteAsset(theMesh);

            // Build and return result. Recipe creation is handled by the caller (window)
            for (int i = 0; i < createdSlots.Count; i++)
            {
                nonUdimResult.AddSourceMesh(createdSlots[i], sbp.slotMesh != null ? sbp.slotMesh.name : string.Empty);
            }
            return nonUdimResult;
        }

        private static void TransformMeshData(SlotDataAsset slot, SlotBuilderParameters sbp)
        {
            var meshData = slot.meshData;
            var Vertices = meshData.vertices;
            Vector3[] newVerts = new Vector3[meshData.vertices.Length];
            for (int i = 0; i < Vertices.Length; i++)
            {
                if (sbp.rotationEnabled)
                {
                    newVerts[i] = sbp.rotation * Vertices[i];
                }
                else
                {
                    newVerts[i] = DoInversions(sbp, Vertices[i]);
                }
            }
            slot.meshData.vertices = newVerts;
        }

        /// <summary>
        /// Removes the part of a blendshape name up to and including its first dot: "Head.BigNose" becomes "BigNose".
        /// Only the first part is removed, so "Head.Smile.L" becomes "Smile.L". A name without a dot, or with
        /// nothing after the dot, is returned unchanged.
        /// </summary>
        public static string StripBlendShapePrefix(string shapeName)
        {
            if (string.IsNullOrEmpty(shapeName))
            {
                return shapeName;
            }

            int dot = shapeName.IndexOf('.');
            if (dot < 0 || dot == shapeName.Length - 1)
            {
                return shapeName;
            }

            return shapeName.Substring(dot + 1);
        }

        /// <summary>
        /// Applies <see cref="StripBlendShapePrefix(string)"/> to every blendshape of the mesh data. Blendshapes that
        /// would end up sharing a name keep their full names, because a mesh cannot hold two blendshapes with one name.
        /// </summary>
        /// <returns>The number of blendshapes that were renamed.</returns>
        public static int StripBlendShapePrefixes(UMAMeshData meshData, string slotName = null)
        {
            if (meshData == null || meshData.blendShapes == null || meshData.blendShapes.Length == 0)
            {
                return 0;
            }

            UMABlendShape[] shapes = meshData.blendShapes;
            string[] newNames = new string[shapes.Length];
            for (int i = 0; i < shapes.Length; i++)
            {
                newNames[i] = shapes[i] != null ? StripBlendShapePrefix(shapes[i].shapeName) : null;
            }

            // Putting a name back can make it clash with another shortened name, so repeat until nothing clashes.
            List<string> kept = null;
            var useCount = new Dictionary<string, int>(StringComparer.Ordinal);
            bool changed = true;
            while (changed)
            {
                changed = false;
                useCount.Clear();
                for (int i = 0; i < newNames.Length; i++)
                {
                    if (newNames[i] == null) continue;
                    useCount.TryGetValue(newNames[i], out int count);
                    useCount[newNames[i]] = count + 1;
                }

                for (int i = 0; i < newNames.Length; i++)
                {
                    if (newNames[i] == null || newNames[i] == shapes[i].shapeName) continue;
                    if (useCount[newNames[i]] > 1)
                    {
                        newNames[i] = shapes[i].shapeName;
                        (kept ?? (kept = new List<string>())).Add(newNames[i]);
                        changed = true;
                    }
                }
            }

            int renamed = 0;
            for (int i = 0; i < shapes.Length; i++)
            {
                if (newNames[i] != null && newNames[i] != shapes[i].shapeName)
                {
                    shapes[i].shapeName = newNames[i];
                    renamed++;
                }
            }

            if (kept != null)
            {
                Debug.LogWarning("Strip Blendshape Prefix: " + kept.Count + " blendshape(s)"
                    + (string.IsNullOrEmpty(slotName) ? "" : " on slot '" + slotName + "'")
                    + " kept their full names, because the shortened names would be the same: " + string.Join(", ", kept));
            }

            return renamed;
        }

        private static void StripBlendShapePrefixes(SlotDataAsset slot, SlotBuilderParameters sbp)
        {
            if (slot == null)
            {
                return;
            }

            // First, so a blendshape that is left out cannot make a shortened name clash.
            RemoveEmptyBlendShapes(slot.meshData, slot.slotName);
            if (sbp.stripBlendShapePrefix)
            {
                StripBlendShapePrefixes(slot.meshData, slot.slotName);
            }
        }

        /// <summary>
        /// Removes every blendshape that changes nothing on the mesh data: no vertex is moved and no normal or
        /// tangent is changed, in any frame (<see cref="UMABlendShape.IsEmpty"/>). A model split into several slots
        /// gives each slot all of the model's blendshapes, and most of them only change one or two slots.
        /// A slot without a blendshape is combined as "no change", so the built character is the same.
        /// A blendshape whose only content is normal or tangent deltas is kept, as those are used when a character
        /// loads blendshape normals or tangents. Clearing them (Clear Blendshape Normals, Clear Blendshape Tangents)
        /// before this call makes such a blendshape empty.
        /// </summary>
        /// <returns>The number of blendshapes that were removed.</returns>
        public static int RemoveEmptyBlendShapes(UMAMeshData meshData, string slotName = null)
        {
            if (meshData == null || meshData.blendShapes == null || meshData.blendShapes.Length == 0)
            {
                return 0;
            }

            UMABlendShape[] shapes = meshData.blendShapes;
            var kept = new List<UMABlendShape>(shapes.Length);
            List<string> removed = null;
            for (int i = 0; i < shapes.Length; i++)
            {
                if (shapes[i] != null && !shapes[i].IsEmpty())
                {
                    kept.Add(shapes[i]);
                }
                else
                {
                    (removed ?? (removed = new List<string>())).Add(shapes[i] != null ? shapes[i].shapeName : "(null)");
                }
            }

            if (removed == null)
            {
                return 0;
            }

            meshData.blendShapes = kept.ToArray();
            Debug.Log("Slot" + (string.IsNullOrEmpty(slotName) ? "" : " '" + slotName + "'")
                + ": left out " + removed.Count + " blendshape(s) that change nothing on this slot (no vertex, normal or tangent): " + string.Join(", ", removed));
            return removed.Count;
        }

        public static void OptimizeSlotDataMesh(SkinnedMeshRenderer smr, List<int> KeepBonesList)
        {
            if (smr == null) return;
            var mesh = smr.sharedMesh;

            var usedBonesDictionary = CompileUsedBonesDictionary(mesh, KeepBonesList);
            var smrOldBones = smr.bones.Length;
            if (usedBonesDictionary.Count != smrOldBones)
            {
                mesh.SetBoneWeights(mesh.GetBonesPerVertex(), BuildNewBoneWeights(mesh.GetAllBoneWeights(), usedBonesDictionary));
                mesh.bindposes = BuildNewBindPoses(mesh.bindposes, usedBonesDictionary);
                EditorUtility.SetDirty(mesh);
                smr.bones = BuildNewReducedBonesList(smr.bones, usedBonesDictionary);
                EditorUtility.SetDirty(smr);
                Debug.Log(string.Format("Optimized Mesh {0} from {1} bones to {2} bones.", smr.name, smrOldBones, usedBonesDictionary.Count), smr);
            }
        }

        private static Mesh BuildNewReduceBonesMesh(Mesh sourceMesh, Dictionary<int, int> usedBonesDictionary)
        {
            Mesh newMesh = GameObject.Instantiate<Mesh>(sourceMesh);
            newMesh.SetBoneWeights(sourceMesh.GetBonesPerVertex(), BuildNewBoneWeights(sourceMesh.GetAllBoneWeights(), usedBonesDictionary));
            newMesh.bindposes = BuildNewBindPoses(sourceMesh.bindposes, usedBonesDictionary);

            return newMesh;
        }

        private static Matrix4x4[] BuildNewBindPoses(Matrix4x4[] bindPoses, Dictionary<int, int> usedBonesDictionary)
        {
            var res = new Matrix4x4[usedBonesDictionary.Count];
            foreach (var entry in usedBonesDictionary)
            {
                res[entry.Value] = bindPoses[entry.Key];
            }
            return res;
        }

        private static NativeArray<BoneWeight1> BuildNewBoneWeights(NativeArray<BoneWeight1> boneWeight, Dictionary<int, int> usedBonesDictionary)
        {
            var newBoneWeights = new BoneWeight1[boneWeight.Length];
            for (int i = 0; i < boneWeight.Length; i++)
            {
                BoneWeight1 bone = boneWeight[i];

                if (usedBonesDictionary.ContainsKey(boneWeight[i].boneIndex))
                {
                    bone.boneIndex = usedBonesDictionary[boneWeight[i].boneIndex];
                }
                newBoneWeights[i] = bone;
            }
            var weightsArray = new NativeArray<BoneWeight1>(newBoneWeights, Allocator.Temp);
            return weightsArray;
        }

        /// <summary>
        /// The model files among these objects (a model, a renderer or object inside one, or a folder of them) that are
        /// imported with Optimize Game Objects on and an Avatar made from the model (Generic or Humanoid rig). That removes
        /// the bone transforms (the renderer is left with no bones), so the Slot Builder cannot build slots from the model.
        /// </summary>
        internal static List<string> ModelsWithOptimizedGameObjects(IEnumerable<UnityEngine.Object> objects)
        {
            var paths = new List<string>();
            if (objects == null)
            {
                return paths;
            }
            void Check(string path)
            {
                if (string.IsNullOrEmpty(path) || paths.Contains(path))
                {
                    return;
                }
                // Unity removes the bones only when the import also makes an Avatar (measured on Unity 6.3: with
                // No Avatar the setting changes nothing).
                if (AssetImporter.GetAtPath(path) is ModelImporter importer && importer.optimizeGameObjects &&
                    importer.avatarSetup != ModelImporterAvatarSetup.NoAvatar &&
                    (importer.animationType == ModelImporterAnimationType.Generic || importer.animationType == ModelImporterAnimationType.Human))
                {
                    paths.Add(path);
                }
            }
            foreach (UnityEngine.Object obj in objects)
            {
                if (obj == null)
                {
                    continue;
                }
                string path = AssetDatabase.GetAssetPath(obj);
                if (!string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path))
                {
                    foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { path }))
                    {
                        Check(AssetDatabase.GUIDToAssetPath(guid));
                    }
                }
                else
                {
                    Check(path);
                }
            }
            return paths;
        }

        /// <summary>
        /// Warns when a model given to the Slot Builder is imported with Optimize Game Objects on, and offers to turn it
        /// off. Returns true when it did, and reimported those models: objects from them must be loaded again.
        /// </summary>
        internal static bool OfferToKeepModelBones(IEnumerable<UnityEngine.Object> objects)
        {
            List<string> paths = ModelsWithOptimizedGameObjects(objects);
            if (paths.Count == 0)
            {
                return false;
            }
            string list = string.Join("\n", paths.GetRange(0, Math.Min(paths.Count, 8))) + (paths.Count > 8 ? "\n..." : "");
            if (!EditorUtility.DisplayDialog("Slot Builder",
                (paths.Count == 1 ? "This model is" : "These models are") + " imported with 'Optimize Game Objects' on (Rig tab of the import settings):\n\n" +
                list + "\n\nThat removes the bones, so the Slot Builder cannot build slots from " + (paths.Count == 1 ? "it" : "them") +
                ". Turn it off and reimport?", "Turn Off and Reimport", "Leave As Is"))
            {
                return false;
            }
            foreach (string path in paths)
            {
                if (AssetImporter.GetAtPath(path) is ModelImporter importer)
                {
                    importer.optimizeGameObjects = false;
                    importer.SaveAndReimport();
                }
            }
            return true;
        }

        /// <summary>
        /// Logs an error and returns true when bones the mesh is weighted to have no transform in the model. Importing
        /// with Optimize Game Objects removes the bone transforms (the renderer then lists empty bones), and the build
        /// failed later with a NullReferenceException or in UMAMeshData.FindRoot, with no hint of the cause.
        /// </summary>
        internal static bool ReportMissingSkinnedBones(SkinnedMeshRenderer renderer)
        {
            Mesh mesh = renderer != null ? renderer.sharedMesh : null;
            if (mesh == null)
            {
                return false;
            }
            Transform[] bones = renderer.bones ?? new Transform[0];
            var weights = mesh.GetAllBoneWeights();
            var missing = new HashSet<int>();
            for (int i = 0; i < weights.Length; i++)
            {
                int index = weights[i].boneIndex;
                if (weights[i].weight > 0f && (index < 0 || index >= bones.Length || bones[index] == null))
                {
                    missing.Add(index);
                }
            }
            if (missing.Count == 0)
            {
                return false;
            }
            string model = renderer.transform.root != null ? renderer.transform.root.name : renderer.name;
            Debug.LogError("UMA Slot Builder: '" + renderer.name + "' in '" + model + "' is weighted to " + missing.Count +
                " bone(s) that are not in the model (its Skinned Mesh Renderer lists empty bones). This usually means the model " +
                "was imported with 'Optimize Game Objects' on, which removes the bones: select the model, turn it off on the Rig tab " +
                "of its import settings, press Apply, and build the slot again.", renderer);
            return true;
        }

        /// <summary>
        /// The slot keeps only the hierarchy under the Root Bone (with the mesh) in its temporary prefab, so every
        /// bone the mesh is skinned to must be in it. A model whose skeleton has no bone with the Root Bone's
        /// name (a weapon or prop skinned to a hand bone, for example "Armature/hand_R" or "hand_R" alone) lost
        /// all its bones that way, and building the slot failed with a NullReferenceException in
        /// UMAMeshData.FindRoot. Then the top of the skeleton the mesh is skinned to is kept and used as the
        /// root, with a warning. Returns the root bone name to build with, or null (error logged) when the
        /// skinned bones are not under the Root Bone that was found.
        /// </summary>
        internal static string KeepSkinnedBones(SkinnedMeshRenderer renderer, Transform keptParent, string rootBoneName, string modelName)
        {
            Transform[] bones = renderer != null ? renderer.bones : null;
            if (bones == null || keptParent == null)
            {
                return rootBoneName;
            }
            // Only the bones the mesh has weights on: a renderer can list others (an armature above the root).
            bool[] used = new bool[bones.Length];
            bool anyWeights = false;
            Mesh skinnedMesh = renderer.sharedMesh;
            if (skinnedMesh != null)
            {
                var weights = skinnedMesh.GetAllBoneWeights();
                for (int i = 0; i < weights.Length; i++)
                {
                    int index = weights[i].boneIndex;
                    if (weights[i].weight > 0f && index >= 0 && index < used.Length)
                    {
                        used[index] = true;
                        anyWeights = true;
                    }
                }
            }
            if (!anyWeights)
            {
                for (int i = 0; i < used.Length; i++) used[i] = true;
            }
            Transform outside = null;
            for (int i = 0; i < bones.Length; i++)
            {
                if (used[i] && bones[i] != null && !bones[i].IsChildOf(keptParent))
                {
                    outside = bones[i];
                    break;
                }
            }
            if (outside == null)
            {
                return rootBoneName;
            }

            bool rootFound = false;
            for (int i = 0; i < keptParent.childCount; i++)
            {
                if (keptParent.GetChild(i).name == rootBoneName)
                {
                    rootFound = true;
                    break;
                }
            }
            if (rootFound)
            {
                Debug.LogError("UMA Slot Builder: '" + renderer.name + "' in '" + modelName + "' is skinned to bone '" + outside.name +
                    "', which is not under the Root Bone '" + rootBoneName + "'. Every bone the mesh uses must be under the Root Bone; " +
                    "set Root Bone to the top bone of the skeleton the mesh is skinned to.");
                return null;
            }

            // The top of the skeleton the mesh is skinned to (below the model's own root object).
            Transform top = outside;
            while (top.parent != null && top.parent.parent != null)
            {
                top = top.parent;
            }
            for (int i = 0; i < bones.Length; i++)
            {
                if (used[i] && bones[i] != null && !bones[i].IsChildOf(keptParent) && !bones[i].IsChildOf(top))
                {
                    Debug.LogError("UMA Slot Builder: the Root Bone '" + rootBoneName + "' is not in '" + modelName + "', and the bones '" + renderer.name +
                        "' is skinned to are not in one skeleton (for example '" + outside.name + "' and '" + bones[i].name + "'). Set Root Bone to the top bone of its skeleton.");
                    return null;
                }
            }
            top.SetParent(keptParent, true);
            renderer.rootBone = top;
            Debug.LogWarning("UMA Slot Builder: the Root Bone '" + rootBoneName + "' is not in '" + modelName + "', so '" + top.name +
                "' (the top of the skeleton '" + renderer.name + "' is skinned to) is used as the slot's root bone. Set Root Bone to '" + top.name + "' to build this model without this warning.");
            return top.name;
        }

        private static Transform[] BuildNewReducedBonesList(Transform[] bones, Dictionary<int, int> usedBonesDictionary)
        {
            var res = new Transform[usedBonesDictionary.Count];
            foreach (var entry in usedBonesDictionary)
            {
                res[entry.Value] = bones[entry.Key];
            }
            return res;
        }

        private static Dictionary<int, int> CompileUsedBonesDictionary(Mesh resultingMesh, List<int> keepBones)
        {
            var usedBones = new Dictionary<int, int>();
            var boneWeights = resultingMesh.GetAllBoneWeights();

            foreach (int boneIndex in keepBones)
            {
                usedBones.Add(boneIndex, usedBones.Count);
            }
            for (int i = 0; i < boneWeights.Length; i++)
            {

                BoneWeight1 boneWeight = boneWeights[i];
                if (boneWeight.weight > 0 && !usedBones.ContainsKey(boneWeight.boneIndex))
                {
                    usedBones.Add(boneWeight.boneIndex, usedBones.Count);
                }
            }
            return usedBones;
        }

        private static Vector3 DoInversions(SlotBuilderParameters sbp, Vector3 inVector)
        {
            float x = sbp.invertX ? -inVector.x : inVector.x;
            float y = sbp.invertY ? -inVector.y : inVector.y;
            float z = sbp.invertZ ? -inVector.z : inVector.z;
            return new Vector3(x, y, z);
        }

        // Build a compact mesh from a subset of triangles, remapping all vertex attributes and bone weights
        private static Mesh BuildCompactTriangleMesh(Mesh source, IList<int> triangleIndices)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (triangleIndices == null) throw new ArgumentNullException("triangleIndices");

            int srcVertexCount = source.vertexCount;

            // Build remap from old vertex index -> new compact index, preserving discovery order
            var oldToNew = new Dictionary<int, int>(1024);
            var newToOld = new List<int>(1024);
            int triCount = triangleIndices.Count;
            for (int i = 0; i < triCount; i++)
            {
                int oldIndex = triangleIndices[i];
                if (!oldToNew.ContainsKey(oldIndex))
                {
                    int newIndex = newToOld.Count;
                    oldToNew.Add(oldIndex, newIndex);
                    newToOld.Add(oldIndex);
                }
            }

            int newVertexCount = newToOld.Count;

            // Prepare source attributes
            var srcVertices = source.vertices;
            var srcNormals = source.normals;
            var srcTangents = source.tangents;
            var srcColors32 = source.colors32;
            var srcUV0 = source.uv;
            var srcUV1 = source.uv2;
            var srcUV2 = source.uv3;
            var srcUV3 = source.uv4;

            // Allocate new attributes
            var newVertices = new Vector3[newVertexCount];
            Vector3[] newNormals = (srcNormals != null && srcNormals.Length == srcVertexCount) ? new Vector3[newVertexCount] : null;
            Vector4[] newTangents = (srcTangents != null && srcTangents.Length == srcVertexCount) ? new Vector4[newVertexCount] : null;
            Color32[] newColors32 = (srcColors32 != null && srcColors32.Length == srcVertexCount) ? new Color32[newVertexCount] : null;
            Vector2[] newUV0 = (srcUV0 != null && srcUV0.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;
            Vector2[] newUV1 = (srcUV1 != null && srcUV1.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;
            Vector2[] newUV2 = (srcUV2 != null && srcUV2.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;
            Vector2[] newUV3 = (srcUV3 != null && srcUV3.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;

            for (int i = 0; i < newVertexCount; i++)
            {
                int old = newToOld[i];
                newVertices[i] = srcVertices[old];
                if (newNormals != null) newNormals[i] = srcNormals[old];
                if (newTangents != null) newTangents[i] = srcTangents[old];
                if (newColors32 != null) newColors32[i] = srcColors32[old];
                if (newUV0 != null) newUV0[i] = srcUV0[old];
                if (newUV1 != null) newUV1[i] = srcUV1[old];
                if (newUV2 != null) newUV2[i] = srcUV2[old];
                if (newUV3 != null) newUV3[i] = srcUV3[old];
            }

            // Remap triangles
            var newTris = new int[triCount];
            for (int i = 0; i < triCount; i++)
            {
                newTris[i] = oldToNew[triangleIndices[i]];
            }

            // Bone weights
            NativeArray<byte> srcBPV = default;
            NativeArray<BoneWeight1> srcAllBW = default;
            bool hasSkinning = false;
            try
            {
                srcBPV = source.GetBonesPerVertex();
                srcAllBW = source.GetAllBoneWeights();
                hasSkinning = srcBPV.IsCreated && srcBPV.Length == srcVertexCount && srcAllBW.IsCreated;
            }
            catch { hasSkinning = false; }

            NativeArray<byte> newBPV = default;
            NativeArray<BoneWeight1> newAllBW = default;
            if (hasSkinning)
            {
                var offsets = new int[srcVertexCount];
                int acc = 0;
                for (int v = 0; v < srcVertexCount; v++)
                {
                    offsets[v] = acc;
                    acc += (v < srcBPV.Length ? srcBPV[v] : (byte)0);
                }
                var bpvManaged = new byte[newVertexCount];
                var bwManaged = new List<BoneWeight1>(acc);
                for (int i = 0; i < newVertexCount; i++)
                {
                    int old = newToOld[i];
                    byte count = (old < srcBPV.Length) ? srcBPV[old] : (byte)0;
                    bpvManaged[i] = count;
                    int srcOffset = offsets[old];
                    for (int j = 0; j < count; j++)
                    {
                        bwManaged.Add(srcAllBW[srcOffset + j]);
                    }
                }
                newBPV = new NativeArray<byte>(bpvManaged, Allocator.Temp);
                var bwArray = bwManaged.Count > 0 ? bwManaged.ToArray() : Array.Empty<BoneWeight1>();
                newAllBW = new NativeArray<BoneWeight1>(bwArray, Allocator.Temp);
            }

            // Build mesh
            var compact = new Mesh();
            compact.name = source.name + "_Compact";
            compact.indexFormat = (newVertexCount > 65535) ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            compact.vertices = newVertices;
            if (newNormals != null) compact.normals = newNormals;
            if (newTangents != null) compact.tangents = newTangents;
            if (newColors32 != null) compact.colors32 = newColors32;
            if (newUV0 != null) compact.uv = newUV0;
            if (newUV1 != null) compact.uv2 = newUV1;
            if (newUV2 != null) compact.uv3 = newUV2;
            if (newUV3 != null) compact.uv4 = newUV3;
            compact.bindposes = source.bindposes;
            compact.subMeshCount = 1;
            compact.SetTriangles(newTris, 0, true);
            if (hasSkinning && newBPV.IsCreated && newAllBW.IsCreated)
            {
                compact.SetBoneWeights(newBPV, newAllBW);
            }

            // Copy blendshapes with remapped vertices
            int shapeCount = source.blendShapeCount;
            if (shapeCount > 0)
            {
                var dv = new Vector3[srcVertexCount];
                var dn = new Vector3[srcVertexCount];
                var dt = new Vector3[srcVertexCount];

                for (int si = 0; si < shapeCount; si++)
                {
                    string shapeName = source.GetBlendShapeName(si);
                    int frameCount = source.GetBlendShapeFrameCount(si);
                    for (int fi = 0; fi < frameCount; fi++)
                    {
                        float w = source.GetBlendShapeFrameWeight(si, fi);
                        source.GetBlendShapeFrameVertices(si, fi, dv, dn, dt);
                        var ndv = new Vector3[newVertexCount];
                        var ndn = new Vector3[newVertexCount];
                        var ndt = new Vector3[newVertexCount];
                        for (int vi = 0; vi < newVertexCount; vi++)
                        {
                            int old = newToOld[vi];
                            ndv[vi] = dv[old];
                            ndn[vi] = dn[old];
                            ndt[vi] = dt[old];
                        }
                        compact.AddBlendShapeFrame(shapeName, w, ndv, ndn, ndt);
                    }
                }
            }

            compact.RecalculateBounds();

            // Cleanup NativeArrays
            if (srcBPV.IsCreated) srcBPV.Dispose();
            if (srcAllBW.IsCreated) srcAllBW.Dispose();
            if (newBPV.IsCreated) newBPV.Dispose();
            if (newAllBW.IsCreated) newAllBW.Dispose();

            return compact;
        }

        // Build a compact mesh and also return the mapping between original indices and new indices
        private struct CompactMeshResult
        {
            public Mesh Mesh;
            public Dictionary<int, int> OldToNew; // original -> local
            public List<int> NewToOld; // local -> original
        }
        private static CompactMeshResult BuildCompactTriangleMeshWithMap(Mesh source, IList<int> triangleIndices)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (triangleIndices == null) throw new ArgumentNullException("triangleIndices");

            int srcVertexCount = source.vertexCount;

            // Build remap from old vertex index -> new compact index, preserving discovery order
            var oldToNew = new Dictionary<int, int>(1024);
            var newToOld = new List<int>(1024);
            int triCount = triangleIndices.Count;
            for (int i = 0; i < triCount; i++)
            {
                int oldIndex = triangleIndices[i];
                if (!oldToNew.ContainsKey(oldIndex))
                {
                    int newIndex = newToOld.Count;
                    oldToNew.Add(oldIndex, newIndex);
                    newToOld.Add(oldIndex);
                }
            }

            int newVertexCount = newToOld.Count;

            // Prepare attributes
            var srcVertices = source.vertices;
            var srcNormals = source.normals;
            var srcTangents = source.tangents;
            var srcColors32 = source.colors32;
            var srcUV0 = source.uv;
            var srcUV1 = source.uv2;
            var srcUV2 = source.uv3;
            var srcUV3 = source.uv4;

            var newVertices = new Vector3[newVertexCount];
            Vector3[] newNormals = (srcNormals != null && srcNormals.Length == srcVertexCount) ? new Vector3[newVertexCount] : null;
            Vector4[] newTangents = (srcTangents != null && srcTangents.Length == srcVertexCount) ? new Vector4[newVertexCount] : null;
            Color32[] newColors32 = (srcColors32 != null && srcColors32.Length == srcVertexCount) ? new Color32[newVertexCount] : null;
            Vector2[] newUV0 = (srcUV0 != null && srcUV0.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;
            Vector2[] newUV1 = (srcUV1 != null && srcUV1.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;
            Vector2[] newUV2 = (srcUV2 != null && srcUV2.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;
            Vector2[] newUV3 = (srcUV3 != null && srcUV3.Length == srcVertexCount) ? new Vector2[newVertexCount] : null;

            for (int i = 0; i < newVertexCount; i++)
            {
                int old = newToOld[i];
                newVertices[i] = srcVertices[old];
                if (newNormals != null) newNormals[i] = srcNormals[old];
                if (newTangents != null) newTangents[i] = srcTangents[old];
                if (newColors32 != null) newColors32[i] = srcColors32[old];
                if (newUV0 != null) newUV0[i] = srcUV0[old];
                if (newUV1 != null) newUV1[i] = srcUV1[old];
                if (newUV2 != null) newUV2[i] = srcUV2[old];
                if (newUV3 != null) newUV3[i] = srcUV3[old];
            }

            // Remap triangles
            var newTris = new int[triCount];
            for (int i = 0; i < triCount; i++)
            {
                newTris[i] = oldToNew[triangleIndices[i]];
            }

            // Bone weights
            NativeArray<byte> srcBPV = default;
            NativeArray<BoneWeight1> srcAllBW = default;
            bool hasSkinning = false;
            try
            {
                srcBPV = source.GetBonesPerVertex();
                srcAllBW = source.GetAllBoneWeights();
                hasSkinning = srcBPV.IsCreated && srcBPV.Length == srcVertexCount && srcAllBW.IsCreated;
            }
            catch { hasSkinning = false; }

            NativeArray<byte> newBPV = default;
            NativeArray<BoneWeight1> newAllBW = default;
            if (hasSkinning)
            {
                var offsets = new int[srcVertexCount];
                int acc = 0;
                for (int v = 0; v < srcVertexCount; v++)
                {
                    offsets[v] = acc;
                    acc += (v < srcBPV.Length ? srcBPV[v] : (byte)0);
                }
                var bpvManaged = new byte[newVertexCount];
                var bwManaged = new List<BoneWeight1>(acc);
                for (int i = 0; i < newVertexCount; i++)
                {
                    int old = newToOld[i];
                    byte count = (old < srcBPV.Length) ? srcBPV[old] : (byte)0;
                    bpvManaged[i] = count;
                    int srcOffset = offsets[old];
                    for (int j = 0; j < count; j++)
                    {
                        bwManaged.Add(srcAllBW[srcOffset + j]);
                    }
                }
                newBPV = new NativeArray<byte>(bpvManaged, Allocator.Temp);
                var bwArray = bwManaged.Count > 0 ? bwManaged.ToArray() : Array.Empty<BoneWeight1>();
                newAllBW = new NativeArray<BoneWeight1>(bwArray, Allocator.Temp);
            }

            // Build mesh
            var compact = new Mesh();
            compact.name = source.name + "_Compact";
            compact.indexFormat = (newVertexCount > 65535) ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            compact.vertices = newVertices;
            if (newNormals != null) compact.normals = newNormals;
            if (newTangents != null) compact.tangents = newTangents;
            if (newColors32 != null) compact.colors32 = newColors32;
            if (newUV0 != null) compact.uv = newUV0;
            if (newUV1 != null) compact.uv2 = newUV1;
            if (newUV2 != null) compact.uv3 = newUV2;
            if (newUV3 != null) compact.uv4 = newUV3;
            compact.bindposes = source.bindposes;
            compact.subMeshCount = 1;
            compact.SetTriangles(newTris, 0, true);
            if (hasSkinning && newBPV.IsCreated && newAllBW.IsCreated)
            {
                compact.SetBoneWeights(newBPV, newAllBW);
            }

            // Blendshapes remap
            int shapeCount = source.blendShapeCount;
            if (shapeCount > 0)
            {
                var dv = new Vector3[srcVertexCount];
                var dn = new Vector3[srcVertexCount];
                var dt = new Vector3[srcVertexCount];
                for (int si = 0; si < shapeCount; si++)
                {
                    string shapeName = source.GetBlendShapeName(si);
                    int frameCount = source.GetBlendShapeFrameCount(si);
                    for (int fi = 0; fi < frameCount; fi++)
                    {
                        float w = source.GetBlendShapeFrameWeight(si, fi);
                        source.GetBlendShapeFrameVertices(si, fi, dv, dn, dt);
                        var ndv = new Vector3[newVertexCount];
                        var ndn = new Vector3[newVertexCount];
                        var ndt = new Vector3[newVertexCount];
                        for (int vi = 0; vi < newVertexCount; vi++)
                        {
                            int old = newToOld[vi];
                            ndv[vi] = dv[old];
                            ndn[vi] = dn[old];
                            ndt[vi] = dt[old];
                        }
                        compact.AddBlendShapeFrame(shapeName, w, ndv, ndn, ndt);
                    }
                }
            }

            compact.RecalculateBounds();

            if (srcBPV.IsCreated) srcBPV.Dispose();
            if (srcAllBW.IsCreated) srcAllBW.Dispose();
            if (newBPV.IsCreated) newBPV.Dispose();
            if (newAllBW.IsCreated) newAllBW.Dispose();

            return new CompactMeshResult { Mesh = compact, OldToNew = oldToNew, NewToOld = newToOld };
        }

        // Helper: Generate one slot per UDIM tile per submesh, return result set
        private static SlotBuildResult GenerateUDIMSlotsResult(
            SlotBuilderParameters sbp,
            SkinnedMeshRenderer sourceRenderer,
            ExistingSlotAssetLookup existingSlotLookup)
        {
            Mesh mesh = sourceRenderer.sharedMesh;
            if (mesh == null)
            {
                Debug.LogError("[UDIM] Source mesh is null");
                return null;
            }
            if (mesh.uv == null || mesh.uv.Length != mesh.vertexCount)
            {
                Debug.LogError("[UDIM] Mesh has no primary UVs to classify UDIM tiles");
                return null;
            }

            int tilesU = sbp.udimTilesU > 0 ? sbp.udimTilesU : 10;
            int tilesV = sbp.udimTilesV > 0 ? sbp.udimTilesV : 10;
            string udimGroupId = BuildUdimGroupId(sbp);
            string udimGroupName = GetUdimGroupName(sbp);

            Vector2[] uv = mesh.uv;
            string assetDir = sbp.useRootFolder ? sbp.slotFolder : (sbp.slotFolder + '/' + sbp.assetName);

            // Track for result
            var createdSlots = new List<SlotDataAsset>();
            var slotToOverlay = new Dictionary<SlotDataAsset, OverlayDataAsset>();
            var udimResult = new SlotBuildResult
            {
                Slots = createdSlots,
                SlotToOverlay = slotToOverlay,
                IsUDIM = true
            };

            // First pass: gather triangles per (submesh, tile) and record which original vertices belong to multiple tiles.
            var perSubTileToTris = new Dictionary<int, Dictionary<(int u, int v), List<int>>>();
            var oldIndexToTiles = new Dictionary<int, HashSet<(int u, int v)>>();
#if UNITY_6000_2_OR_NEWER
            // Also track per-tile LOD counts in original order so we can rebuild ranges on the compact mesh
            var perSubTileToLodCounts = new Dictionary<int, Dictionary<(int u, int v), int[]>>();
#endif

            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] tris = mesh.GetTriangles(sub);
                // Classify triangles by tile
                var tileToTris = new Dictionary<(int u, int v), List<int>>();
#if UNITY_6000_2_OR_NEWER
                int lodCount = mesh.lodCount;
                // Pre-fetch source submesh LOD ranges
                var lodRanges = new List<(int start, int count)>(lodCount);
                for (int l = 0; l < lodCount; l++)
                {
                    var lor = mesh.GetLod(sub, l);
                    lodRanges.Add(((int)lor.indexStart, (int)lor.indexCount));
                }
                var tileToLodCounts = new Dictionary<(int u, int v), int[]>();
#endif

                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t];
                    int b = tris[t + 1];
                    int c = tris[t + 2];

                    // Choose the owning tile by majority vertex membership (supports triangles spanning tiles)
                    if (!TryGetTriangleUdimTileByMajority(uv, a, b, c, tilesU, tilesV, out var key))
                    {
                        continue;
                    }
                    if (!tileToTris.TryGetValue(key, out var list))
                    {
                        list = new List<int>(6);
                        tileToTris.Add(key, list);
                    }
                    list.Add(a);
                    list.Add(b);
                    list.Add(c);

#if UNITY_6000_2_OR_NEWER
                    // Determine which LOD this triangle belongs to based on its starting index 't'
                    int lodLevel = 0;
                    if (lodCount > 0 && lodRanges.Count == lodCount)
                    {
                        for (int l = 0; l < lodCount; l++)
                        {
                            var lr = lodRanges[l];
                            if (t >= lr.start && t < (lr.start + lr.count))
                            {
                                lodLevel = l;
                                break;
                            }
                        }
                    }
                    if (!tileToLodCounts.TryGetValue(key, out var counts))
                    {
                        counts = (lodCount > 0) ? new int[lodCount] : new int[0];
                        tileToLodCounts.Add(key, counts);
                    }
                    if (counts.Length > 0)
                    {
                        counts[lodLevel] += 3; // three indices for this triangle
                    }
#endif

                    // Record tile membership for each original vertex index.
                    if (!oldIndexToTiles.TryGetValue(a, out var setA)) { setA = new HashSet<(int, int)>(); oldIndexToTiles.Add(a, setA); }
                    setA.Add(key);
                    if (!oldIndexToTiles.TryGetValue(b, out var setB)) { setB = new HashSet<(int, int)>(); oldIndexToTiles.Add(b, setB); }
                    setB.Add(key);
                    if (!oldIndexToTiles.TryGetValue(c, out var setC)) { setC = new HashSet<(int, int)>(); oldIndexToTiles.Add(c, setC); }
                    setC.Add(key);
                }

                // Store per submesh tile map
                perSubTileToTris[sub] = tileToTris;
#if UNITY_6000_2_OR_NEWER
                perSubTileToLodCounts[sub] = tileToLodCounts;
#endif
            }

            Dictionary<int, int> seamKeyByOriginalVertex = BuildUdimSeamKeys(mesh.vertices, oldIndexToTiles);

            var nonEmptyUdimSubmeshOrdinals = new Dictionary<int, int>();
            int nonEmptyUdimSubmeshCount = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (perSubTileToTris.TryGetValue(sub, out var tileToTrisForSubmesh) && tileToTrisForSubmesh != null && tileToTrisForSubmesh.Count > 0)
                {
                    nonEmptyUdimSubmeshOrdinals[sub] = nonEmptyUdimSubmeshCount++;
                }
            }

            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (!perSubTileToTris.TryGetValue(sub, out var tileToTris) || tileToTris.Count == 0)
                {
                    continue;
                }

                int i = 0;
                bool hasMultipleTilesForSubmesh = tileToTris.Count > 1;
                // Create a slot per used tile
                foreach (var kvp in tileToTris)
                {
                    ++i;
                    int tu = kvp.Key.u;
                    int tv = kvp.Key.v;
                    int udimNumber = 1001 + tu + (tv * 10);

                    // Base name logic like existing code
                    int createdSubmeshOrdinal = nonEmptyUdimSubmeshOrdinals.TryGetValue(sub, out var ordinal) ? ordinal : sub;
                    string baseName = (createdSubmeshOrdinal == 0) ? sbp.slotName : string.Format("{0}_{1}", sbp.slotName, createdSubmeshOrdinal);
                    if (sub < sbp.slotMesh.sharedMaterials.Length && sbp.nameByMaterial)
                    {
                        var mat = sbp.slotMesh.sharedMaterials[sub];
                        if (mat != null && !string.IsNullOrWhiteSpace(mat.name))
                        {
                            baseName = mat.name;
                        }
                    }
                    string theSlotName = baseName;

                    if (sbp.addUDIMTileNumbers)
                    {    
                        theSlotName = string.Format("{0}_UDIM{1}", baseName, udimNumber);
                    }
                    else if (hasMultipleTilesForSubmesh)
                    {
                        theSlotName = string.Format("{0}_{1}", baseName, i);
                    }


                    // Build a compact temporary mesh limited to this tile for submesh ->0, with index map
                    Mesh tileMeshSrc = UnityEngine.Object.Instantiate(mesh);
                    var cmr = BuildCompactTriangleMeshWithMap(tileMeshSrc, kvp.Value);

                    // Create temp renderer to feed UpdateMeshData
                    var go = new GameObject("UDIM_Tile_TempSMR");
                    var smr = go.AddComponent<SkinnedMeshRenderer>();
                    smr.sharedMesh = cmr.Mesh;
                    smr.bones = sourceRenderer.bones;
                    smr.rootBone = sourceRenderer.rootBone;

                    try
                    {
                        string append = ".asset";
                        if (sbp.appendTypeToName)
                        {
                            append = "_slot.asset";
                        }
                        // Determine target path
                        string theSlotPath = sbp.slotFolder + '/' + sbp.assetName + '/' + theSlotName + append;
                        if (sbp.useRootFolder)
                        {
                            theSlotPath = sbp.slotFolder + '/' + theSlotName + append;
                        }

                        var existing = ResolveSlotAssetForWrite(
                            sbp,
                            existingSlotLookup,
                            theSlotName,
                            theSlotPath);
                        bool slotWasReplaced = existing != null;
						SlotPreserveData preserved = null;
                        if (sbp.alwaysRecreateSlots && !sbp.findAndUpdateExistingSlot)
                        {
                            if (existing != null)
                            {
								preserved = SlotPreserveData.FromSlot(existing);
                                AssetDatabase.DeleteAsset(theSlotPath);
                                existing = null;
                            }
                        }
                        SlotDataAsset sda;
                        if (existing != null)
                        {
                            // Update existing asset in place
                            sda = existing;
                            sda.sourceSubmeshIndex = sub;
                            sda.UpdateMeshData(smr, sbp.rootBone, true, 0, sbp.clearNormals, sbp.clearTangents);
                            TransformMeshData(sda, sbp);
                            StripBlendShapePrefixes(sda, sbp);

#if UNITY_6000_2_OR_NEWER
                            if (!sbp.generateSlotLods)
                            {
                                ClearInternalLods(sda, 0);
                            }
#endif

                            PopulateUdimSeamMap(sda, cmr.NewToOld, seamKeyByOriginalVertex);
                            var cloth = sbp.slotMesh.GetComponent<Cloth>();
                            if (cloth != null)
                            {
                                sda.meshData.RetrieveDataFromUnityCloth(cloth);
                            }
                            sda.PrepareForAssetPath(AssetDatabase.GetAssetPath(sda), theSlotName);
                            EditorUtility.SetDirty(sda);
                        }
                        else
                        {
                            // Create a new slot asset
                            sda = ScriptableObject.CreateInstance<SlotDataAsset>();
                            sda.isLegacySlot = false;
                            sda.name = theSlotName;
                            sda.sourceSubmeshIndex = sub;

                            // Normalize UVs via udimAdjustment flag
                            sda.UpdateMeshData(smr, sbp.rootBone, true, 0, sbp.clearNormals, sbp.clearTangents);
                            TransformMeshData(sda, sbp);
                            StripBlendShapePrefixes(sda, sbp);
							if (preserved != null)
							{
								preserved.ApplyTo(sda);
							}

                            PopulateUdimSeamMap(sda, cmr.NewToOld, seamKeyByOriginalVertex);

                            var cloth = sbp.slotMesh.GetComponent<Cloth>();
                            if (cloth != null)
                            {
                                sda.meshData.RetrieveDataFromUnityCloth(cloth);
                            }

                            sda.PrepareForAssetPath(theSlotPath, theSlotName);
                            AssetDatabase.CreateAsset(sda, theSlotPath);
                            if (sbp.addToGlobalLibrary)
                            {
                                UMAAssetIndexer.Instance.EvilAddAsset(typeof(SlotDataAsset), sda);
                            }

#if UNITY_6000_2_OR_NEWER
                            if (!sbp.generateSlotLods)
                            {
                                ClearInternalLods(sda, 0);
                            }
#endif
                        }

                        SetUdimMetadata(
                            sda,
                            udimGroupId,
                            udimGroupName,
                            udimNumber,
                            sub);
                        EditorUtility.SetDirty(sda);

                        // If requested, generate internal per-slot LOD buffers/ranges for this UDIM slot.
                        // This must run after UpdateMeshData (meshData exists) and after the asset is created/updated.
                        GenerateSlotLodsIfEnabled(sbp, sda);

#if UNITY_6000_2_OR_NEWER
                        // If we are NOT generating UMA internal LODs, preserve Unity-authored mesh LODs by
                        // rebuilding compact-mesh LOD ranges from per-tile counts.
                        //
                        // When UMA internal LODs are generated above, they already append triangle buffers and
                        // assign correct `lodRanges`. Overwriting here would destroy those generated ranges.
                        if (!sbp.generateSlotLods && perSubTileToLodCounts.TryGetValue(sub, out var tileLodCounts) && tileLodCounts.TryGetValue((tu, tv), out var countsArr) && countsArr != null && countsArr.Length > 0)
                        {
                            var ranges = new List<UMA.UMALodRange>(countsArr.Length);
                            uint offset = 0;
                            for (int l = 0; l < countsArr.Length; l++)
                            {
                                uint cnt = (uint)Mathf.Max(0, countsArr[l]);
                                ranges.Add(new UMA.UMALodRange(offset, cnt));
                                offset += cnt;
                            }
                            if (!UMAMeshData.IsNullOrEmptyMeshData(sda.meshData) && sda.meshData.submeshes != null && sda.meshData.submeshes.Length > 0)
                            {
                                sda.meshData.submeshes[0].SetLodRanges(ranges);
                            }
                        }
#endif

                        createdSlots.Add(sda);
                        udimResult.AddSlotWrite(sda, slotWasReplaced);

                        // UDIM rule: always create/overwrite overlay per tile
                        if (sbp.createOverlays)
                        {
                            Material srcMat = (sbp.slotMesh.sharedMaterials != null && sub < sbp.slotMesh.sharedMaterials.Length) ? sbp.slotMesh.sharedMaterials[sub] : null;
                            var oda = CreateOverlayFromMaterial(sbp, sda, srcMat, udimNumber, assetDir);
                            slotToOverlay[sda] = oda;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        UnityEngine.Object.DestroyImmediate(go);
                        UnityEngine.Object.DestroyImmediate(cmr.Mesh);
                        UnityEngine.Object.DestroyImmediate(tileMeshSrc);
                        for (int si = 0; si < createdSlots.Count; si++)
                        {
                            udimResult.AddSourceMesh(createdSlots[si], sourceRenderer != null ? sourceRenderer.name : string.Empty);
                        }
                        return udimResult;
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(go);
                        UnityEngine.Object.DestroyImmediate(cmr.Mesh);
                        UnityEngine.Object.DestroyImmediate(tileMeshSrc);
                    }
                }
            }

            // Optional: weld normals/tangents across UDIM seams by averaging
            if (sbp.weldUdimNormals)
            {
                WeldUdimSeamNormalsAverage(createdSlots);
                foreach (var s in createdSlots) { EditorUtility.SetDirty(s); }
            }

            // Build result for UDIM; recipe creation happens in caller
            for (int i = 0; i < createdSlots.Count; i++)
            {
                UMASlotPreparationUtility.PrepareSlot(createdSlots[i]);
                udimResult.AddSourceMesh(createdSlots[i], sourceRenderer != null ? sourceRenderer.name : string.Empty);
            }
            return udimResult;
        }

        private static Dictionary<int, int> BuildUdimSeamKeys(
            Vector3[] sourceVertices,
            Dictionary<int, HashSet<(int u, int v)>> tileMembershipByOriginalVertex)
        {
            var seamKeyByOriginalVertex = new Dictionary<int, int>();
            if (sourceVertices == null || tileMembershipByOriginalVertex == null)
            {
                return seamKeyByOriginalVertex;
            }

            var originalVerticesByPosition = new Dictionary<Vector3, List<int>>();
            foreach (KeyValuePair<int, HashSet<(int u, int v)>> membership in tileMembershipByOriginalVertex)
            {
                int originalVertexIndex = membership.Key;
                if (originalVertexIndex < 0 || originalVertexIndex >= sourceVertices.Length)
                {
                    continue;
                }

                Vector3 position = sourceVertices[originalVertexIndex];
                if (!originalVerticesByPosition.TryGetValue(position, out List<int> vertexIndices))
                {
                    vertexIndices = new List<int>();
                    originalVerticesByPosition.Add(position, vertexIndices);
                }
                vertexIndices.Add(originalVertexIndex);
            }

            foreach (List<int> vertexIndices in originalVerticesByPosition.Values)
            {
                var tilesAtPosition = new HashSet<(int u, int v)>();
                int seamKey = int.MaxValue;
                for (int vertexIndex = 0; vertexIndex < vertexIndices.Count; vertexIndex++)
                {
                    int originalVertexIndex = vertexIndices[vertexIndex];
                    seamKey = Mathf.Min(seamKey, originalVertexIndex);
                    if (tileMembershipByOriginalVertex.TryGetValue(originalVertexIndex, out HashSet<(int u, int v)> tiles))
                    {
                        tilesAtPosition.UnionWith(tiles);
                    }
                }

                if (tilesAtPosition.Count < 2)
                {
                    continue;
                }

                for (int vertexIndex = 0; vertexIndex < vertexIndices.Count; vertexIndex++)
                {
                    seamKeyByOriginalVertex[vertexIndices[vertexIndex]] = seamKey;
                }
            }

            return seamKeyByOriginalVertex;
        }

        private static void PopulateUdimSeamMap(
            SlotDataAsset slot,
            List<int> localToOriginalVertex,
            Dictionary<int, int> seamKeyByOriginalVertex)
        {
            if (slot == null || localToOriginalVertex == null || seamKeyByOriginalVertex == null)
            {
                return;
            }

            var seamKeys = new List<int>();
            var localIndices = new List<int>();
            for (int localIndex = 0; localIndex < localToOriginalVertex.Count; localIndex++)
            {
                int originalVertexIndex = localToOriginalVertex[localIndex];
                if (seamKeyByOriginalVertex.TryGetValue(originalVertexIndex, out int seamKey))
                {
                    seamKeys.Add(seamKey);
                    localIndices.Add(localIndex);
                }
            }

            slot.UdimSharedVertexMap = seamKeys.Count > 0
                ? new SlotDataAsset.UdimSeamMap
                {
                    originalIndices = seamKeys.ToArray(),
                    localIndices = localIndices.ToArray()
                }
                : null;
        }

        private static void WeldUdimSeamNormalsAverage(List<SlotDataAsset> slots)
        {
            if (slots == null || slots.Count == 0) return;
            // Build map: original index -> list of (slot, local index)
            var map = new Dictionary<int, List<(SlotDataAsset s, int idx)>>();
            foreach (var s in slots)
            {
                if (s == null || UMAMeshData.IsNullOrEmptyMeshData(s.meshData)) continue;
                var m = s.UdimSharedVertexMap;
                if (m == null || m.originalIndices == null || m.localIndices == null) continue;
                int count = Math.Min(m.originalIndices.Length, m.localIndices.Length);
                for (int i = 0; i < count; i++)
                {
                    int orig = m.originalIndices[i];
                    int loc = m.localIndices[i];
                    if (loc < 0 || s.meshData.vertices == null || loc >= s.meshData.vertices.Length) continue;
                    if (!map.TryGetValue(orig, out var list)) { list = new List<(SlotDataAsset, int)>(); map.Add(orig, list); }
                    list.Add((s, loc));
                }
            }

            // Average normals/tangents per original vertex across participating slots
            foreach (var kv in map)
            {
                var list = kv.Value;
                if (list == null || list.Count <= 1) continue; // nothing to weld

                // Compute average normal
                Vector3 sumNormal = Vector3.zero;
                bool haveNormals = true;
                foreach (var r in list)
                {
                    var md = r.s.meshData;
                    if (md.normals == null || md.normals.Length != md.vertices.Length) { haveNormals = false; break; }
                    sumNormal += md.normals[r.idx];
                }
                if (haveNormals && sumNormal != Vector3.zero)
                {
                    Vector3 avgN = sumNormal.normalized;
                    foreach (var r in list)
                    {
                        r.s.meshData.normals[r.idx] = avgN;
                    }
                }

                // Average tangents if present
                bool haveTangents = true;
                Vector3 sumTan = Vector3.zero;
                float wSign = 1f;
                foreach (var r in list)
                {
                    var md = r.s.meshData;
                    if (md.tangents == null || md.tangents.Length != md.vertices.Length) { haveTangents = false; break; }
                    Vector4 t = md.tangents[r.idx];
                    sumTan += new Vector3(t.x, t.y, t.z);
                    wSign = t.w; // keep any
                }
                if (haveTangents && sumTan != Vector3.zero)
                {
                    Vector3 avgT = sumTan.normalized;
                    Vector4 t4 = new Vector4(avgT.x, avgT.y, avgT.z, wSign);
                    foreach (var r in list)
                    {
                        r.s.meshData.tangents[r.idx] = t4;
                    }
                }
            }
        }
    }
}
#endif
