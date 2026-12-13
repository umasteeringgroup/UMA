#define USING_BAKEMESH
using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using UMA;
using UMA.CharacterSystem;
using Unity.Collections;
using UnityEngine;


namespace UMA
{
    [Serializable]
    public class UMAUVAttachedItem 
    {
        public Vector2 uVLocation;
        public Vector2 uvUp;
		// Debugging
		public Vector2 uvInAtlas;
		public Rect uvArea;

        public string slotName;
        public Quaternion rotation;
        public Vector3 normalAdjust;
        public Vector3 translation;
        public GameObject prefab;
        public string boneName;
        public string sourceSlotName;
        public bool useMostestBone;

        public GameObject prefabInstance;
        public int subMeshNumber;
        public List<int> triangle = new List<int>();
        public SkinnedMeshRenderer skin;
		private bool initialized;
        private UMAData umaData;
        private Transform mostestBone;
        public Vector3 originalPosition;
        public Vector3 normal;
        public Vector3 normalMult = Vector3.one;
		public List<UMAUVAttachedItemBlendshapeAdjuster> blendshapeAdjusters = new List<UMAUVAttachedItemBlendshapeAdjuster>();

        public bool InitialFound = false;
        public float DistanceFromBone = 0.0f;
        public float InitialDistanceFromBone = 0.0f;
		[Tooltip("The UV set to use for the attached item")]
		[Range(0, 3)]
        public int UVSet = 0;

        public enum PrefabStatus
        {
            ShouldBeActivated,
            ShouldBeDeactivated,
            ShouldBeDeleted
        }

        public PrefabStatus prefabStatus = PrefabStatus.ShouldBeActivated;

        private struct BonesAndWeights
        {
            public Transform Bone;
            public float Weight;
            public Vector3 Normal;
        }

        private struct UVVerts
        {
            public int positionVertex;
            public int upVertex;
            public Vector3 InitialPosition;
        }

        private List<BonesAndWeights> weights;

        public bool worldTransform;
        private UVVerts uvVerts;

#if UMA_VES_PERFTEST
		// UMA_VES_PERFTEST: each frame only the vertices this item reads (its position vertex and, when it follows
		// the surface, the up vertex and its triangle) are skinned by hand, instead of baking the whole mesh.
		// The data is collected once per character update by FindAttachment and UMAUVAttachedItemBuildContext.
		internal const int DirectSlots = 5; // 0 position, 1 up, 2-4 triangle

		private sealed class DirectShape
		{
			public int index;
			public float[] frameWeights;
			public Vector3[] deltas; // [frame * DirectSlots + slot]
		}

		[NonSerialized] private SkinnedMeshRenderer directRenderer;
		[NonSerialized] private Mesh directMesh;
		[NonSerialized] private int directMeshVertexCount;
		[NonSerialized] private int directCount;
		[NonSerialized] private bool directReady;
		[NonSerialized] private readonly int[] directVertices = new int[DirectSlots];
		[NonSerialized] private readonly int[] directSourceOffset = new int[DirectSlots];
		[NonSerialized] private readonly int[] directSourceCount = new int[DirectSlots];
		[NonSerialized] private readonly Vector3[] directRest = new Vector3[DirectSlots];
		[NonSerialized] private readonly Vector3[] directSkinned = new Vector3[DirectSlots];
		[NonSerialized] private readonly int[] directInfluenceStart = new int[DirectSlots + 1];
		[NonSerialized] private Transform[] directBones;
		[NonSerialized] private Matrix4x4[] directBindposes;
		[NonSerialized] private float[] directWeights;
		[NonSerialized] private readonly List<DirectShape> directShapes = new List<DirectShape>();
		// Per blendshape adjuster: the blendshape index, -1 when the mesh has no such shape, -2 when the adjuster is for another race.
		[NonSerialized] private int[] directAdjusterShape;

		internal int DirectCount { get { return directCount; } }
		internal int DirectVertex(int slot) { return directVertices[slot]; }
#endif

        public void CleanUp()
        {
            if (prefabInstance != null)
            {
                GameObject.Destroy(prefabInstance);
                prefabInstance = null;
            }
        }

		public void Setup(UMAData umaData, UMAUVAttachedItemLauncher bootstrap, bool Activate) {
			if(!initialized) {
				initialized = true;
                uvVerts = new UVVerts();
                subMeshNumber = -1;
                blendshapeAdjusters.Clear();
				foreach(var bsa in bootstrap.blendshapeAdjusters) {
                    blendshapeAdjusters.Add(new UMAUVAttachedItemBlendshapeAdjuster(bsa));
				}

                normalAdjust = bootstrap.normalAdjust;
                uVLocation = bootstrap.uVLocation;
                uvUp = bootstrap.uVUp;
                slotName = bootstrap.slotName;
                rotation = bootstrap.rotation;
                translation = bootstrap.translation;
                prefab = bootstrap.prefab;
                boneName = bootstrap.boneName;
                sourceSlotName = bootstrap.sourceSlot.slotName;
                useMostestBone = bootstrap.useMostestBone;
                UVSet = bootstrap.UVSet;
                this.umaData = umaData;
				FixupMaterial(prefab);
            }
            this.prefabStatus = Activate ? PrefabStatus.ShouldBeActivated : PrefabStatus.ShouldBeDeactivated;
        }

		//VES added: restore the original shaders on the source prefab's materials (the Addressables
		// generator swaps them for the error shader and stores the original in the OriginalShader tag).
		public void FixupMaterial(GameObject go)
		{
			if (go == null)
			{
				Debug.LogError("[UMAUVAttachedItem] FixupMaterial called with null GameObject.");
				return;
			}
#if UMA_VES
			Debug.Log($"[UMAUVAttachedItem] New: FixupMaterial called on GameObject '{go.name}'.");
#endif
			var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
			if (renderers == null || renderers.Length == 0)
			{
				return;
			}
			for (int r = 0; r < renderers.Length; r++)
			{
				var mr = renderers[r];
				if (mr == null)
				{
					continue;
				}
				var mats = mr.sharedMaterials;
				if (mats == null || mats.Length == 0)
				{
					continue;
				}
				for (int m = 0; m < mats.Length; m++)
				{
					var mat = mats[m];
					if (mat == null || mat.shader == null)
					{
						continue;
					}
					string original = mat.GetTag("OriginalShader", false, "");
					if (!string.IsNullOrEmpty(original))
					{
						var overridden = Shader.Find(original);
						if (overridden != null)
						{
							mat.shader = overridden;
						}
					}
				}
			}
		}

		public void ProcessSlot(UMAData umaData, SlotData slotData, DynamicCharacterAvatar avatar) {
			if(slotData != null) {
                Debug.Log($"Processing slot {slotData.slotName}");
                Vector2 UVInAtlas = slotData.ConvertToAtlasUV(uVLocation);
                Vector2 UvUpInAtlas = slotData.ConvertToAtlasUV(uvUp);
                SkinnedMeshRenderer smr = umaData.GetRenderer(slotData.skinnedMeshRenderer);

                Mesh mesh = smr.sharedMesh;
                subMeshNumber = slotData.submeshIndex;
                var smd = mesh.GetSubMesh(subMeshNumber);
                int maxVert = slotData.asset.meshData.vertexCount + slotData.vertexOffset;

				using(var dataArray = Mesh.AcquireReadOnlyMeshData(mesh)) {

					// slotData.ConvertToAtlasUV(uVLocation);\
					this.uvInAtlas = UVInAtlas;
					this.uvArea = slotData.UVArea;

                    Mesh.MeshData dat = dataArray[0];
                    var allUVS = new NativeArray<Vector2>(mesh.vertexCount, Allocator.Temp);
                    var allNormals = new NativeArray<Vector3>(mesh.vertexCount, Allocator.Temp);
                    var allVerts = new NativeArray<Vector3>(mesh.vertexCount, Allocator.Temp);

                    dat.GetUVs(UVSet, allUVS);
                    dat.GetNormals(allNormals);
                    dat.GetVertices(allVerts);
                    uvVerts = FindVert(slotData, maxVert, UVInAtlas, UvUpInAtlas, allUVS);
                    //Debug.Log($"Found vertex {uvVerts.positionVertex}");
                    triangle = FindTriangle(uvVerts.positionVertex, dat, mesh);
                    mostestBone = GetMostestBone(uvVerts.positionVertex, mesh, smr);
                }
			} else {
				subMeshNumber = -1;
                uvVerts = new UVVerts();
                triangle.Clear();
                mostestBone = null;
            }

            // No prefab, and should be deleted. So we are done.
			if(prefabInstance == null && prefabStatus == PrefabStatus.ShouldBeDeleted) {
                return;
            }

			if(prefabInstance == null) {
                Debug.Log("Creating prefab");
				if(useMostestBone) {
                    prefabInstance = GameObject.Instantiate(prefab, mostestBone);
					prefabInstance.name = $"MB_{this.sourceSlotName} {prefab.name}";
				} else {
                    prefabInstance = GameObject.Instantiate(prefab, umaData.gameObject.transform);
					prefabInstance.name = $"NMB_{this.sourceSlotName} {prefab.name}";
                }
                FixupShaders(prefabInstance);

            }
            switch (prefabStatus) {
                case PrefabStatus.ShouldBeActivated:
					FixupShaders(prefabInstance); //VES added: a reactivated instance can still carry the stripped shader
                    prefabInstance.SetActive(true);
                    break;
                case PrefabStatus.ShouldBeDeactivated:
                    prefabInstance.SetActive(false);
                    break;
                case PrefabStatus.ShouldBeDeleted:
                    CleanUp();
                    break;
            }
        }

		//VES changed: null-safe, and only touches materials still on the stripped (error) shader.
		private void FixupShaders(GameObject go)
		{
			if (go == null)
			{
				Debug.LogError("[UMAUVAttachedItem] FixupShaders called with null GameObject.");
				return;
			}
			var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
			if (renderers == null || renderers.Length == 0)
			{
				return;
			}
			for (int r = 0; r < renderers.Length; r++)
			{
				var mr = renderers[r];
				if (mr == null)
				{
					continue;
				}
				var mats = mr.sharedMaterials;
				if (mats == null || mats.Length == 0)
				{
					continue;
				}
				for (int m = 0; m < mats.Length; m++)
				{
					var mat = mats[m];
					if (mat == null)
					{
						continue;
					}
					var currentShader = mat.shader;
					if (currentShader == null)
					{
						continue;
					}
					if (currentShader.name == "Hidden/InternalErrorShader")
					{
						string original = mat.GetTag("OriginalShader", false, "");
						if (string.IsNullOrEmpty(original))
						{
							continue;
						}

						if(original.ToLower().Contains("internalerror")) {
							Debug.LogWarning($"[UMAUVAttachedItem] GameObject '{go.name}' The tagged shader is the error shader '{original}'! This will always be pink!");
						}

						var restored = Shader.Find(original);
						if (restored != null)
						{
							mat.shader = restored;
						}
					}
				}
			}
		}

        private List<int> FindTriangle(int vert, Mesh.MeshData dat, Mesh mesh)
        {
            var f = dat.indexFormat;


            for (int i = 0; i < dat.subMeshCount; i++)
            {
                var mt = mesh.GetTopology(i);

                if (mt != MeshTopology.Triangles)
                {
                    continue;
                }
                var submesh = dat.GetSubMesh(i);
                var count = submesh.indexCount;

                var subIndices = new NativeArray<int>(count,Allocator.Temp);
                dat.GetIndices(subIndices, i);
                for(int j = 0; j < count; j+= 3)
                {
                    if (subIndices[j] == vert || subIndices[j+1] == vert || subIndices[j+2] == vert)
                    {
                        var tri = new List<int>(3);
                        tri.Add(subIndices[j]);
                        tri.Add(subIndices[j + 1]);
                        tri.Add(subIndices[j + 2]);
                        return tri;
                    }
                }
            }
            return new List<int>();
        }

        private Transform GetMostestBone(int vertexNumber, Mesh mesh, SkinnedMeshRenderer smr)
        {
            var weights = new List<BonesAndWeights>();
            var meshweights = mesh.GetAllBoneWeights();
            var meshbpv = mesh.GetBonesPerVertex();

            int myOffset = 0;

            // find the beginning of the bone
            for (int i = 0; i < vertexNumber; i++)
            {
                myOffset += meshbpv[i];
            }
            Transform mostestBone = smr.bones[meshweights[myOffset].boneIndex];

            //Debug.Log($"Vertex {vertexNumber} Offset = {myOffset} in BoneWeights Mostest Bone = {mostestBone.gameObject.name}");
            return mostestBone;
        }

        private List<BonesAndWeights> GetBoneWeights(int vertexNumber, Mesh mesh, SkinnedMeshRenderer smr)
        {
            var weights = new List<BonesAndWeights>();
            var meshweights = mesh.GetAllBoneWeights();
            var meshbpv = mesh.GetBonesPerVertex();

            int myOffset = 0;

            // find the beginning of the bone
            for (int i = 0; i < vertexNumber; i++)
            {
                myOffset += meshbpv[i];
            }

            for(int i=myOffset; i < myOffset + meshbpv[vertexNumber]; i++)
            {
                BonesAndWeights boneWeights = new BonesAndWeights();
                boneWeights.Bone = smr.bones[meshweights[i].boneIndex];
                boneWeights.Weight = meshweights[i].weight;
                weights.Add(boneWeights);
            }
            return weights;
        }


		private UVVerts FindVert(SlotData slotData, int maxVert, Vector2 UV, Vector2 UvUp, NativeArray<Vector2> allUVS) {
            UVVerts verts = new UVVerts();
            verts.positionVertex = slotData.vertexOffset;
            float shortestDistance =   Mathf.Abs((allUVS[slotData.vertexOffset] - UV).magnitude);
            float shortestUpDistance = Mathf.Abs((allUVS[slotData.vertexOffset] - UvUp).magnitude);

			for(int i = slotData.vertexOffset + 1; i < maxVert; i++) {
                float thisDist = Mathf.Abs((allUVS[i] - UV).magnitude);
                float upDist = Mathf.Abs((allUVS[i]-UvUp).magnitude);
                    Vector3 restPos = slotData.asset.meshData.vertices[i - slotData.vertexOffset];

				if(thisDist < shortestDistance) {
                    verts.InitialPosition = new Vector3(restPos.x, restPos.z, restPos.y);
                    verts.positionVertex = i;
                    shortestDistance = thisDist;
                }
				if(upDist < shortestUpDistance) {
                    verts.upVertex = i;
                    shortestUpDistance = upDist;
                }
            }

            return verts;
        }

        public Vector3 GetOffset(Vector3 position, Vector3 initialposition, DynamicCharacterAvatar avatar)
        {
            Vector3 offset = position - initialposition;
            return offset;
        }

		private Vector3 LerpVector(Vector3 a, Vector3 b, float t) 
		{
			if (Mathf.Approximately(t, 0f))
                return a;
            if (Mathf.Approximately(t, 1f))
                return b;

            Vector3 result = new Vector3();
			result.x = Mathf.Lerp(a.x, b.x, t);
			result.y = Mathf.Lerp(a.y, b.y, t);
			result.z = Mathf.Lerp(a.z, b.z, t);
			return result;
		}

		private Vector3 LerpAngle(Vector3 a, Vector3 b, float t) 
		{
			if(Mathf.Approximately(t, 0f))
                return a;
            if (Mathf.Approximately(t, 1f))
                return b;

            Vector3 result = new Vector3();
			result.x = Mathf.LerpAngle(a.x, b.x, t);
			result.y = Mathf.LerpAngle(a.y, b.y, t);
			result.z = Mathf.LerpAngle(a.z, b.z, t);
			return result;
		}

#if UMA_VES_PERFTEST
		// Step 1 of a character update: find this item's vertices on the built mesh. The mesh is read through the
		// shared build context, so it is copied once however many items the avatar has.
		internal void FindAttachment(UMAUVAttachedItemBuildContext context, UMAData umaData, SlotData slotData) {
			directReady = false;
			directCount = 0;
			directRenderer = null;
			directMesh = null;
			directAdjusterShape = null;
			directShapes.Clear();
			if(slotData == null) {
				subMeshNumber = -1;
				uvVerts = new UVVerts();
				triangle.Clear();
				mostestBone = null;
				return;
			}
			Debug.Log($"Processing slot {slotData.slotName}");
			Vector2 UVInAtlas = slotData.ConvertToAtlasUV(uVLocation);
			Vector2 UvUpInAtlas = slotData.ConvertToAtlasUV(uvUp);
			SkinnedMeshRenderer smr = umaData.GetRenderer(slotData.skinnedMeshRenderer);
			Mesh mesh = smr.sharedMesh;
			subMeshNumber = slotData.submeshIndex;
			int maxVert = slotData.asset.meshData.vertexCount + slotData.vertexOffset;
			this.uvInAtlas = UVInAtlas;
			this.uvArea = slotData.UVArea;

			UMAUVAttachedItemBuildContext.MeshEntry entry = context.GetMesh(smr, mesh);
			uvVerts = FindVertFast(slotData, maxVert, UVInAtlas, UvUpInAtlas, entry.GetUVs(UVSet));
			triangle = FindTriangleFast(uvVerts.positionVertex, entry.data, subMeshNumber);
			mostestBone = null;

			int vertexCount = mesh.vertexCount;
			if(!IsValidVertex(uvVerts.positionVertex, vertexCount)) {
				return;
			}
			directRenderer = smr;
			directMesh = mesh;
			directMeshVertexCount = vertexCount;
			directVertices[0] = uvVerts.positionVertex;
			directCount = 1;
			if(!useMostestBone && triangle.Count >= 3 && IsValidVertex(uvVerts.upVertex, vertexCount) &&
				IsValidVertex(triangle[0], vertexCount) && IsValidVertex(triangle[1], vertexCount) && IsValidVertex(triangle[2], vertexCount)) {
				directVertices[1] = uvVerts.upVertex;
				directVertices[2] = triangle[0];
				directVertices[3] = triangle[1];
				directVertices[4] = triangle[2];
				directCount = DirectSlots;
			}
			entry.items.Add(this);
		}

		// Same result as FindVert, without a square root or a slot asset read per vertex.
		private UVVerts FindVertFast(SlotData slotData, int maxVert, Vector2 UV, Vector2 UvUp, NativeArray<Vector2> allUVS) {
			UVVerts verts = new UVVerts();
			int first = slotData.vertexOffset;
			verts.positionVertex = first;
			ReadOnlySpan<Vector2> uvs = allUVS.AsReadOnlySpan();
			if(maxVert > uvs.Length) {
				maxVert = uvs.Length;
			}
			if(first < 0 || first >= maxVert) {
				return verts;
			}
			// As in FindVert, the slot's first vertex only sets the distances to beat: when it is the nearest one to
			// the up point, upVertex stays 0. Kept so both paths pose an item the same way.
			Vector2 firstUV = uvs[first];
			float shortestDistance = (firstUV.x - UV.x) * (firstUV.x - UV.x) + (firstUV.y - UV.y) * (firstUV.y - UV.y);
			float shortestUpDistance = (firstUV.x - UvUp.x) * (firstUV.x - UvUp.x) + (firstUV.y - UvUp.y) * (firstUV.y - UvUp.y);
			for(int i = first + 1; i < maxVert; i++) {
				Vector2 uv = uvs[i];
				float dx = uv.x - UV.x;
				float dy = uv.y - UV.y;
				float thisDist = dx * dx + dy * dy;
				dx = uv.x - UvUp.x;
				dy = uv.y - UvUp.y;
				float upDist = dx * dx + dy * dy;
				if(thisDist < shortestDistance) {
					verts.positionVertex = i;
					shortestDistance = thisDist;
				}
				if(upDist < shortestUpDistance) {
					verts.upVertex = i;
					shortestUpDistance = upDist;
				}
			}
			Vector3[] restVertices = slotData.asset.meshData.vertices;
			int local = verts.positionVertex - first;
			if(local > 0 && restVertices != null && local < restVertices.Length) {
				Vector3 restPos = restVertices[local];
				verts.InitialPosition = new Vector3(restPos.x, restPos.z, restPos.y);
			}
			return verts;
		}

		// Same result as FindTriangle for a slot's own vertices: the slot's submesh is searched first and the index
		// buffer is read in place, instead of copying the indices of every submesh up to the one that has the vertex.
		private static List<int> FindTriangleFast(int vert, Mesh.MeshData dat, int ownSubMesh) {
			List<int> tri;
			int subMeshCount = dat.subMeshCount;
			if(ownSubMesh >= 0 && ownSubMesh < subMeshCount && FindTriangleInSubMesh(vert, dat, ownSubMesh, out tri)) {
				return tri;
			}
			for(int i = 0; i < subMeshCount; i++) {
				if(i != ownSubMesh && FindTriangleInSubMesh(vert, dat, i, out tri)) {
					return tri;
				}
			}
			return new List<int>();
		}

		private static bool FindTriangleInSubMesh(int vert, Mesh.MeshData dat, int subMesh, out List<int> tri) {
			tri = null;
			UnityEngine.Rendering.SubMeshDescriptor sm = dat.GetSubMesh(subMesh);
			if(sm.topology != MeshTopology.Triangles) {
				return false;
			}
			int target = vert - sm.baseVertex;
			int end = sm.indexStart + sm.indexCount - 2;
			if(target < 0) {
				return false;
			}
			if(dat.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16) {
				if(target > ushort.MaxValue) {
					return false;
				}
				ReadOnlySpan<ushort> indices = dat.GetIndexData<ushort>().AsReadOnlySpan();
				for(int j = sm.indexStart; j < end; j += 3) {
					if(indices[j] == target || indices[j + 1] == target || indices[j + 2] == target) {
						tri = new List<int>(3) { indices[j] + sm.baseVertex, indices[j + 1] + sm.baseVertex, indices[j + 2] + sm.baseVertex };
						return true;
					}
				}
			} else {
				ReadOnlySpan<int> indices = dat.GetIndexData<int>().AsReadOnlySpan();
				for(int j = sm.indexStart; j < end; j += 3) {
					if(indices[j] == target || indices[j + 1] == target || indices[j + 2] == target) {
						tri = new List<int>(3) { indices[j] + sm.baseVertex, indices[j + 1] + sm.baseVertex, indices[j + 2] + sm.baseVertex };
						return true;
					}
				}
			}
			return false;
		}

		// Step 2 of a character update, called by the build context: where this vertex's bone weights start in the mesh.
		internal void SetInfluenceRange(int slot, int offset, int count) {
			directSourceOffset[slot] = offset;
			directSourceCount[slot] = count;
		}

		// Step 2 of a character update, called by the build context: keep the rest position, bones, bind poses and
		// weights of this item's vertices. Also sets the bone the position vertex is weighted to most.
		internal void BuildDirect(NativeArray<BoneWeight1> boneWeights, NativeArray<Matrix4x4> bindposes, Transform[] bones, NativeArray<Vector3> positions) {
			directReady = false;
			mostestBone = null;
			if(directCount == 0) {
				return;
			}
			if(directSourceCount[0] > 0) {
				int mostest = boneWeights[directSourceOffset[0]].boneIndex;
				if(mostest >= 0 && mostest < bones.Length) {
					mostestBone = bones[mostest];
				}
			}
			int total = 0;
			for(int s = 0; s < directCount; s++) {
				total += directSourceCount[s];
			}
			directBones = new Transform[total];
			directBindposes = new Matrix4x4[total];
			directWeights = new float[total];
			bool complete = true;
			int n = 0;
			for(int s = 0; s < directCount; s++) {
				directInfluenceStart[s] = n;
				directRest[s] = positions[directVertices[s]];
				if(directSourceCount[s] == 0) {
					complete = false;
				}
				for(int k = 0; k < directSourceCount[s]; k++) {
					BoneWeight1 boneWeight = boneWeights[directSourceOffset[s] + k];
					int bone = boneWeight.boneIndex;
					if(bone < 0 || bone >= bones.Length || bone >= bindposes.Length || bones[bone] == null) {
						complete = false;
						continue;
					}
					directBones[n] = bones[bone];
					directBindposes[n] = bindposes[bone];
					directWeights[n] = boneWeight.weight;
					n++;
				}
			}
			directInfluenceStart[directCount] = n;
			// An incomplete item is posed by the whole-mesh bake instead.
			directReady = complete;
		}

		// Step 2 of a character update, called by the build context once per blendshape frame: keep what the frame
		// does to this item's vertices. A shape that does not move any of them is not kept.
		internal void AddShapeFrame(Mesh mesh, int shapeIndex, int frame, int frameCount, Vector3[] frameDeltas) {
			if(!directReady) {
				return;
			}
			bool moves = false;
			for(int s = 0; s < directCount; s++) {
				Vector3 delta = frameDeltas[directVertices[s]];
				if(delta.x != 0f || delta.y != 0f || delta.z != 0f) {
					moves = true;
					break;
				}
			}
			if(!moves) {
				return;
			}
			DirectShape shape = directShapes.Count > 0 ? directShapes[directShapes.Count - 1] : null;
			if(shape == null || shape.index != shapeIndex) {
				shape = new DirectShape();
				shape.index = shapeIndex;
				shape.frameWeights = new float[frameCount];
				for(int f = 0; f < frameCount; f++) {
					shape.frameWeights[f] = mesh.GetBlendShapeFrameWeight(shapeIndex, f);
				}
				shape.deltas = new Vector3[frameCount * DirectSlots];
				directShapes.Add(shape);
			}
			for(int s = 0; s < directCount; s++) {
				shape.deltas[frame * DirectSlots + s] = frameDeltas[directVertices[s]];
			}
		}

		// Step 3 of a character update: create, show, hide or remove the prefab instance. Same as the end of ProcessSlot.
		internal void FinishAttachment(UMAData umaData) {
			// No prefab, and should be deleted. So we are done.
			if(prefabInstance == null && prefabStatus == PrefabStatus.ShouldBeDeleted) {
				return;
			}

			if(prefabInstance == null) {
				Debug.Log("Creating prefab");
				if(useMostestBone) {
					prefabInstance = GameObject.Instantiate(prefab, mostestBone);
					prefabInstance.name = $"MB_{this.sourceSlotName} {prefab.name}";
				} else {
					prefabInstance = GameObject.Instantiate(prefab, umaData.gameObject.transform);
					prefabInstance.name = $"NMB_{this.sourceSlotName} {prefab.name}";
				}
				FixupShaders(prefabInstance);
			}
			switch(prefabStatus) {
				case PrefabStatus.ShouldBeActivated:
					FixupShaders(prefabInstance);
					prefabInstance.SetActive(true);
					break;
				case PrefabStatus.ShouldBeDeactivated:
					prefabInstance.SetActive(false);
					break;
				case PrefabStatus.ShouldBeDeleted:
					CleanUp();
					break;
			}
		}

		// True when this item can be posed from its own vertices this frame. When false the manager falls back to the
		// whole-mesh bake (CanUpdatePose / DoLateUpdate).
		internal bool CanUpdatePoseDirect() {
			if(!directReady || prefabInstance == null || !prefabInstance.activeInHierarchy || subMeshNumber < 0 || directRenderer == null) {
				return false;
			}
			Mesh mesh = directRenderer.sharedMesh;
			if(mesh != directMesh || mesh.vertexCount != directMeshVertexCount) {
				return false;
			}
			for(int i = 0; i < directBones.Length; i++) {
				if(directBones[i] == null) {
					return false;
				}
			}
			if(useMostestBone || triangle == null || triangle.Count == 0) {
				return mostestBone != null;
			}
			return directCount == DirectSlots;
		}

		// Unity's blendshape frame rule, measured against BakeMesh: below the first frame the first frame is scaled
		// (a negative weight gives a negative amount), between two frames they are interpolated, and past the last
		// frame the last frame alone keeps growing at the rate of the last interval.
		private static void ShapeFrames(float[] frameWeights, float weight, out int frameA, out float amountA, out int frameB, out float amountB) {
			int last = frameWeights.Length - 1;
			frameB = -1;
			amountB = 0f;
			if(last == 0 || weight <= frameWeights[0]) {
				frameA = 0;
				amountA = frameWeights[0] != 0f ? weight / frameWeights[0] : 0f;
				return;
			}
			if(weight >= frameWeights[last]) {
				float interval = frameWeights[last] - frameWeights[last - 1];
				frameA = last;
				amountA = interval != 0f ? (weight - frameWeights[last - 1]) / interval : 1f;
				return;
			}
			int next = 1;
			while(weight > frameWeights[next]) {
				next++;
			}
			float span = frameWeights[next] - frameWeights[next - 1];
			float t = span != 0f ? (weight - frameWeights[next - 1]) / span : 1f;
			frameA = next - 1;
			amountA = 1f - t;
			frameB = next;
			amountB = t;
		}

		// Skins this item's vertices by hand (blendshapes, then bones) and poses the prefab instance from them.
		// The positions are in the same space BakeMesh gives (the renderer's own space, without its scale), so the
		// pose rules below are the ones in DoLateUpdate. Call only after CanUpdatePoseDirect. "normal" is not updated here.
		internal void DoLateUpdateDirect(Transform transform, DynamicCharacterAvatar avatar) {
			SkinnedMeshRenderer skin = directRenderer;
			for(int s = 0; s < directCount; s++) {
				directSkinned[s] = directRest[s];
			}
			for(int i = 0; i < directShapes.Count; i++) {
				DirectShape shape = directShapes[i];
				float weight = skin.GetBlendShapeWeight(shape.index);
				if(weight == 0f) {
					continue;
				}
				ShapeFrames(shape.frameWeights, weight, out int frameA, out float amountA, out int frameB, out float amountB);
				for(int s = 0; s < directCount; s++) {
					directSkinned[s] += shape.deltas[frameA * DirectSlots + s] * amountA;
				}
				if(frameB >= 0) {
					for(int s = 0; s < directCount; s++) {
						directSkinned[s] += shape.deltas[frameB * DirectSlots + s] * amountB;
					}
				}
			}

			// The renderer skins with at most this many bones per vertex, strongest first, weights scaled back to a sum of one.
			int maxBones = (int)skin.quality;
			if(maxBones <= 0) {
				maxBones = (int)QualitySettings.skinWeights;
			}
			Transform skinTransform = skin.transform;
			Vector3 skinPosition = skinTransform.position;
			Quaternion toSkinSpace = Quaternion.Inverse(skinTransform.rotation);
			for(int s = 0; s < directCount; s++) {
				int start = directInfluenceStart[s];
				int end = directInfluenceStart[s + 1];
				float weightScale = 1f;
				if(end - start > maxBones) {
					end = start + maxBones;
					float sum = 0f;
					for(int k = start; k < end; k++) {
						sum += directWeights[k];
					}
					if(sum > 0f) {
						weightScale = 1f / sum;
					}
				}
				Vector3 restPosition = directSkinned[s];
				Vector3 world = Vector3.zero;
				for(int k = start; k < end; k++) {
					world += (directWeights[k] * weightScale) * directBones[k].localToWorldMatrix.MultiplyPoint3x4(directBindposes[k].MultiplyPoint3x4(restPosition));
				}
				directSkinned[s] = toSkinSpace * (world - skinPosition);
			}

			Vector3 vertexInLocalSpace = directSkinned[0];
			Transform attachmentTransform = prefabInstance.transform;
			if(useMostestBone) {
				if(directAdjusterShape == null) {
					// The blendshape index and race test of each adjuster, looked up once instead of every frame.
					directAdjusterShape = new int[blendshapeAdjusters.Count];
					string raceName = avatar.activeRace.name;
					for(int i = 0; i < directAdjusterShape.Length; i++) {
						UMAUVAttachedItemBlendshapeAdjuster adjuster = blendshapeAdjusters[i];
						if(string.IsNullOrEmpty(adjuster.RaceName) || adjuster.RaceName == raceName) {
							directAdjusterShape[i] = directMesh.GetBlendShapeIndex(adjuster.BlendshapeName);
						} else {
							directAdjusterShape[i] = -2;
						}
					}
				}
				Vector3 newNormalAdjust = normalAdjust;
				Vector3 newTranslation = translation;
				for(int i = 0; i < directAdjusterShape.Length && i < blendshapeAdjusters.Count; i++) {
					int blendShapeIndex = directAdjusterShape[i];
					if(blendShapeIndex == -2) {
						continue;
					}
					UMAUVAttachedItemBlendshapeAdjuster blendshapeAdjuster = blendshapeAdjusters[i];
					if(blendShapeIndex >= 0) {
						float blendShapeWeight = skin.GetBlendShapeWeight(blendShapeIndex) / 100f;
						newTranslation = LerpVector(translation, blendshapeAdjuster.newOffset, blendShapeWeight);
						newNormalAdjust = LerpAngle(normalAdjust, blendshapeAdjuster.newOrientation, blendShapeWeight);
					} else {
						newTranslation = blendshapeAdjuster.newOffset;
						newNormalAdjust = blendshapeAdjuster.newOrientation;
					}
				}
				Vector3 vertexInBoneSpace = mostestBone.InverseTransformPoint(transform.TransformPoint(vertexInLocalSpace));
				attachmentTransform.localPosition = newTranslation + vertexInBoneSpace;
				attachmentTransform.localRotation = Quaternion.Euler(newNormalAdjust);
			} else if(directCount == DirectSlots) {
				Plane plane = new Plane(directSkinned[2], directSkinned[3], directSkinned[4]);
				attachmentTransform.localPosition = vertexInLocalSpace;
				attachmentTransform.localRotation = Quaternion.FromToRotation(vertexInLocalSpace - directSkinned[1], plane.normal);
			} else {
				attachmentTransform.localPosition = vertexInLocalSpace;
				attachmentTransform.localRotation = Quaternion.LookRotation(Vector3.Normalize(mostestBone.position - vertexInLocalSpace));
			}
		}
#endif

		internal bool CanUpdatePose(int vertexCount) {
			if(prefabInstance == null || !prefabInstance.activeInHierarchy || subMeshNumber < 0 || !IsValidVertex(uvVerts.positionVertex, vertexCount)) {
				return false;
			}
			if(useMostestBone || triangle == null || triangle.Count == 0) {
				return mostestBone != null;
			}
			return triangle.Count >= 3 && IsValidVertex(uvVerts.upVertex, vertexCount) &&
				IsValidVertex(triangle[0], vertexCount) && IsValidVertex(triangle[1], vertexCount) && IsValidVertex(triangle[2], vertexCount);
		}

		static bool IsValidVertex(int vertexIndex, int vertexCount) {
			return vertexIndex >= 0 && vertexIndex < vertexCount;
		}

		// bakedVertices/bakedNormals come from the manager's single BakeMesh for this frame. Call only after CanUpdatePose.
		internal void DoLateUpdate(SkinnedMeshRenderer skin, Transform transform, DynamicCharacterAvatar avatar, List<Vector3> bakedVertices, List<Vector3> bakedNormals) {
			Vector3 vertexInLocalSpace = bakedVertices[uvVerts.positionVertex];
			normal = bakedNormals[uvVerts.positionVertex];
			Transform attachmentTransform = prefabInstance.transform;
			if(useMostestBone) {
				Vector3 newNormalAdjust = normalAdjust;
				Vector3 newTranslation = translation;
				foreach(UMAUVAttachedItemBlendshapeAdjuster blendshapeAdjuster in blendshapeAdjusters) {
					if(string.IsNullOrEmpty(blendshapeAdjuster.RaceName) || blendshapeAdjuster.RaceName == avatar.activeRace.name) {
						int blendShapeIndex = skin.sharedMesh.GetBlendShapeIndex(blendshapeAdjuster.BlendshapeName);
						if(blendShapeIndex >= 0) {
							float blendShapeWeight = skin.GetBlendShapeWeight(blendShapeIndex) / 100f;
							newTranslation = LerpVector(translation, blendshapeAdjuster.newOffset, blendShapeWeight);
							newNormalAdjust = LerpAngle(normalAdjust, blendshapeAdjuster.newOrientation, blendShapeWeight);
						} else {
							newTranslation = blendshapeAdjuster.newOffset;
							newNormalAdjust = blendshapeAdjuster.newOrientation;
						}
					}
				}
				Vector3 vertexInBoneSpace = mostestBone.InverseTransformPoint(transform.TransformPoint(vertexInLocalSpace));
				attachmentTransform.localPosition = newTranslation + vertexInBoneSpace;
				attachmentTransform.localRotation = Quaternion.Euler(newNormalAdjust);
			} else if(triangle != null && triangle.Count >= 3) {
				Plane plane = new Plane(bakedVertices[triangle[0]], bakedVertices[triangle[1]], bakedVertices[triangle[2]]);
				attachmentTransform.localPosition = vertexInLocalSpace;
				attachmentTransform.localRotation = Quaternion.FromToRotation(vertexInLocalSpace - bakedVertices[uvVerts.upVertex], plane.normal);
			} else {
				attachmentTransform.localPosition = vertexInLocalSpace;
				attachmentTransform.localRotation = Quaternion.LookRotation(Vector3.Normalize(mostestBone.position - vertexInLocalSpace));
			}
		}
    }

#if UMA_VES_PERFTEST
	// UMA_VES_PERFTEST: the mesh data every attached item of one character update reads. Each mesh is acquired
	// once, its UVs and positions are copied once, and the bone weight table and the blendshape frames are walked
	// once for all items, instead of once per item.
	#if UNITY_6000_7_OR_NEWER
	[global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
	#endif
	internal sealed class UMAUVAttachedItemBuildContext : IDisposable
	{
		internal sealed class MeshEntry
		{
			public SkinnedMeshRenderer renderer;
			public Mesh mesh;
			public Mesh.MeshDataArray dataArray;
			public Mesh.MeshData data;
			public readonly List<UMAUVAttachedItem> items = new List<UMAUVAttachedItem>();
			private readonly NativeArray<Vector2>[] uvs = new NativeArray<Vector2>[8];

			public NativeArray<Vector2> GetUVs(int uvSet) {
				uvSet = Mathf.Clamp(uvSet, 0, uvs.Length - 1);
				if(!uvs[uvSet].IsCreated) {
					uvs[uvSet] = new NativeArray<Vector2>(mesh.vertexCount, Allocator.Temp);
					data.GetUVs(uvSet, uvs[uvSet]);
				}
				return uvs[uvSet];
			}

			public void Dispose() {
				for(int i = 0; i < uvs.Length; i++) {
					if(uvs[i].IsCreated) {
						uvs[i].Dispose();
					}
				}
				dataArray.Dispose();
			}
		}

		private struct Request
		{
			public int vertex;
			public int slot;
			public UMAUVAttachedItem item;
		}

		private static readonly Comparison<Request> byVertex = (a, b) => a.vertex.CompareTo(b.vertex);
		// GetBlendShapeFrameVertices needs an array of exactly the vertex count. Kept between character updates, so
		// rebuilding the same avatar does not allocate it again.
		private static Vector3[] shapeBuffer;

		private readonly List<MeshEntry> entries = new List<MeshEntry>();
		private readonly List<Request> requests = new List<Request>();

		public MeshEntry GetMesh(SkinnedMeshRenderer renderer, Mesh mesh) {
			for(int i = 0; i < entries.Count; i++) {
				if(entries[i].mesh == mesh && entries[i].renderer == renderer) {
					return entries[i];
				}
			}
			MeshEntry entry = new MeshEntry();
			entry.renderer = renderer;
			entry.mesh = mesh;
			entry.dataArray = Mesh.AcquireReadOnlyMeshData(mesh);
			entry.data = entry.dataArray[0];
			entries.Add(entry);
			return entry;
		}

		// Call after every item has run FindAttachment and before any runs FinishAttachment.
		public void Resolve() {
			for(int e = 0; e < entries.Count; e++) {
				MeshEntry entry = entries[e];
				Mesh mesh = entry.mesh;
				int vertexCount = mesh.vertexCount;
				requests.Clear();
				for(int i = 0; i < entry.items.Count; i++) {
					UMAUVAttachedItem item = entry.items[i];
					for(int s = 0; s < item.DirectCount; s++) {
						requests.Add(new Request { vertex = item.DirectVertex(s), slot = s, item = item });
					}
				}
				if(requests.Count == 0) {
					continue;
				}
				NativeArray<byte> bonesPerVertex = mesh.GetBonesPerVertex();
				if(bonesPerVertex.Length != vertexCount) {
					// Not a skinned mesh: the items keep no bone and are not posed.
					continue;
				}
				NativeArray<BoneWeight1> boneWeights = mesh.GetAllBoneWeights();
				NativeArray<Matrix4x4> bindposes = mesh.GetBindposes();
				Transform[] bones = entry.renderer.bones;

				// One walk over the bones-per-vertex table gives every requested vertex its place in the weight table.
				requests.Sort(byVertex);
				ReadOnlySpan<byte> perVertex = bonesPerVertex.AsReadOnlySpan();
				int cursor = 0;
				int offset = 0;
				for(int r = 0; r < requests.Count; r++) {
					Request request = requests[r];
					while(cursor < request.vertex) {
						offset += perVertex[cursor];
						cursor++;
					}
					request.item.SetInfluenceRange(request.slot, offset, perVertex[request.vertex]);
				}

				NativeArray<Vector3> positions = new NativeArray<Vector3>(vertexCount, Allocator.Temp);
				entry.data.GetVertices(positions);
				for(int i = 0; i < entry.items.Count; i++) {
					entry.items[i].BuildDirect(boneWeights, bindposes, bones, positions);
				}
				positions.Dispose();

				int shapeCount = mesh.blendShapeCount;
				if(shapeCount == 0) {
					continue;
				}
				if(shapeBuffer == null || shapeBuffer.Length != vertexCount) {
					shapeBuffer = new Vector3[vertexCount];
				}
				for(int shape = 0; shape < shapeCount; shape++) {
					int frameCount = mesh.GetBlendShapeFrameCount(shape);
					for(int frame = 0; frame < frameCount; frame++) {
						mesh.GetBlendShapeFrameVertices(shape, frame, shapeBuffer, null, null);
						for(int i = 0; i < entry.items.Count; i++) {
							entry.items[i].AddShapeFrame(mesh, shape, frame, frameCount, shapeBuffer);
						}
					}
				}
			}
		}

		public void Dispose() {
			for(int i = 0; i < entries.Count; i++) {
				entries[i].Dispose();
			}
			entries.Clear();
		}
	}
#endif
}

