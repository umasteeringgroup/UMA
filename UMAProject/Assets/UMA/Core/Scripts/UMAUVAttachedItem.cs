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
}

