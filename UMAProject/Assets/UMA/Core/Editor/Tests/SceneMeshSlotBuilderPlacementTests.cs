#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// A slot made with the Scene Mesh Slot Builder must sit, when worn, where its source mesh sat in
    /// the scene. Reported: a belt buckle weighted to one bone (Spine) moved inside the character.
    /// </summary>
    public sealed class SceneMeshSlotBuilderPlacementTests
    {
        private const string RacePath = "Assets/UMA/UMA3/Races/HumanMale30.asset";
        private const float Tolerance = 0.001f;

        private GameObject avatarObject;
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            if (avatarObject != null)
            {
                var avatar = avatarObject.GetComponent<DynamicCharacterAvatar>();
                try { if (avatar != null) avatar.CleanupGeneratedData(); } catch { }
                Object.DestroyImmediate(avatarObject);
            }
            foreach (Object o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        [TestCase("Spine", false)]
        [TestCase("Spine", true)]
        [TestCase("Hips", false)]
        [TestCase("Head", false)]
        public void SingleBoneSlot_IsWornWhereTheSourceWas(string boneName, bool movedAvatar)
        {
            var race = AssetDatabase.LoadAssetAtPath<RaceData>(RacePath);
            Assert.IsNotNull(race, RacePath);

            DynamicCharacterAvatar avatar = BuildAvatar(race, movedAvatar);
            UMASlotSkinTransfer.TargetData target = UMASlotSkinTransfer.CaptureTargetData(avatar, 0, false);
            UMASlotSkinTransfer.BuildTargetSurface(target);
            int boneIndex = FindBone(target.Bones, boneName);
            Assert.GreaterOrEqual(boneIndex, 0, boneName + " is on the target renderer");

            // A small box 25 cm in front of the bone, as a buckle placed in the scene.
            Vector3 centre = target.Bones[boneIndex].position + avatarObject.transform.forward * 0.25f;
            Vector3[] world = Box(centre, 0.02f);
            Matrix4x4 toTarget = target.Renderer.transform.worldToLocalMatrix;
            var local = new Vector3[world.Length];
            for (int i = 0; i < world.Length; i++) local[i] = toTarget.MultiplyPoint3x4(world[i]);
            var channels = new Mesh { vertices = world, triangles = BoxTriangles };
            var uv = new Vector2[world.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2((i & 1) * 0.5f, (i >> 1) * 0.25f);
            channels.uv = uv;
            created.Add(channels);
            var geometry = new UMASlotSkinTransfer.SourceGeometry { ChannelSourceMesh = channels, TargetLocalVertices = local, Triangles = BoxTriangles };

            UMASlotSkinTransfer.WeightTransferResult weights = UMASlotSkinTransfer.BuildManualWeights(world.Length, boneIndex);
            Mesh slotMesh = UMASlotSkinTransfer.BuildSlotMesh(geometry, target, weights, new UMASlotSkinTransfer.SlotMeshOptions { SlotName = "PlacementTest", RecalculateTangents = true });
            created.Add(slotMesh);

            GameObject temp = UMASlotSkinTransfer.CreateTemporaryRenderer(target.Renderer);
            created.Add(temp);
            var tempRenderer = temp.GetComponent<SkinnedMeshRenderer>();
            tempRenderer.sharedMesh = slotMesh;
            tempRenderer.bones = target.Bones;
            tempRenderer.rootBone = target.RootBone;

            SlotDataAsset slotAsset = BuildSlot(tempRenderer, target);
            created.Add(slotAsset);

            // Before wearing: the slot mesh on the same bones gives the source positions back.
            Vector3[] direct = Skin(slotMesh.vertices, slotMesh, target.Bones);
            float directError = MaxError(world, direct, out Vector3 directOffset);

            // Wear it: the character is generated again with the slot in its recipe.
            SlotData worn = Wear(avatar, slotAsset);
            SkinnedMeshRenderer renderer = avatar.umaData.GetRenderer(worn.skinnedMeshRenderer);
            Mesh combined = renderer.sharedMesh;
            Vector3[] vertices = combined.vertices;
            var wornVertices = new Vector3[world.Length];
            System.Array.Copy(vertices, worn.vertexOffset, wornVertices, 0, world.Length);
            Vector3[] wornWorld = Skin(wornVertices, combined, renderer.bones, worn.vertexOffset);
            float wornError = MaxError(world, wornWorld, out Vector3 wornOffset);

            Debug.Log($"[SceneMeshSlotBuilderPlacementTests] bone {boneName} moved={movedAvatar}: direct error {directError * 100f:0.###} cm {directOffset * 100f}, worn error {wornError * 100f:0.###} cm {wornOffset * 100f} (centre {centre})");
            Assert.Less(directError, Tolerance, "the slot mesh skinned on the target bones");
            Assert.Less(wornError, Tolerance, "the slot worn on the character");
        }

        public enum SourceKind { Static, StaticScaledParent, ChildOfSpine, Skinned, SkinnedOffset, SkinnedRotated, SkinnedScaled }

        /// <summary>
        /// The whole window path for a scene object: the source is read the way the window reads it
        /// (and the character is regenerated first, as the window does), weighted to Spine and worn.
        /// </summary>
        [TestCase(SourceKind.Static)]
        [TestCase(SourceKind.StaticScaledParent)]
        [TestCase(SourceKind.ChildOfSpine)]
        [TestCase(SourceKind.Skinned)]
        [TestCase(SourceKind.SkinnedOffset)]
        [TestCase(SourceKind.SkinnedRotated)]
        [TestCase(SourceKind.SkinnedScaled)]
        public void SceneSourceOnSpine_IsWornWhereItWas(SourceKind kind)
        {
            var race = AssetDatabase.LoadAssetAtPath<RaceData>(RacePath);
            Assert.IsNotNull(race, RacePath);
            DynamicCharacterAvatar avatar = BuildAvatar(race, true);
            Transform spine = FindDeep(avatarObject.transform, "Spine");
            Assert.IsNotNull(spine, "Spine bone");

            Vector3 centre = spine.position + avatarObject.transform.forward * 0.25f;
            Vector3[] world = Box(centre, 0.02f);
            GameObject source = MakeSource(kind, world, spine, centre - spine.position);
            for (int i = 0; i < world.Length; i++) world[i] = SourceWorld(source, i);
            Vector3[] before = (Vector3[])world.Clone();

            var window = ScriptableObject.CreateInstance<SceneMeshSlotBuilderWindow>();
            created.Add(window);
            Type windowType = typeof(SceneMeshSlotBuilderWindow);
            MethodInfo resolve = windowType.GetMethod("TryResolveSource", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo buildSource = windowType.GetMethod("BuildSourceGeometry", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(resolve, "TryResolveSource");
            Assert.IsNotNull(buildSource, "BuildSourceGeometry");
            object[] resolveArgs = { source, null, null };
            Assert.IsTrue((bool)resolve.Invoke(null, resolveArgs), resolveArgs[2] as string);

            // As the window does: capture regenerates the character first.
            UMASlotSkinTransfer.TargetData target = UMASlotSkinTransfer.CaptureTargetData(avatar, 0);
            UMASlotSkinTransfer.BuildTargetSurface(target);
            for (int i = 0; i < world.Length; i++) world[i] = SourceWorld(source, i);
            float movedByCapture = MaxError(before, world, out Vector3 captureOffset);

            object[] sourceArgs = { resolveArgs[1], target.Renderer, null };
            var geometry = (UMASlotSkinTransfer.SourceGeometry)buildSource.Invoke(window, sourceArgs);
            if (sourceArgs[2] is Object baked) created.Add(baked);

            int boneIndex = FindBone(target.Bones, "Spine");
            UMASlotSkinTransfer.WeightTransferResult weights = UMASlotSkinTransfer.BuildManualWeights(geometry.VertexCount, boneIndex);
            Mesh slotMesh = UMASlotSkinTransfer.BuildSlotMesh(geometry, target, weights, new UMASlotSkinTransfer.SlotMeshOptions { SlotName = "PlacementTest", RecalculateTangents = true });
            created.Add(slotMesh);
            Vector3[] direct = Skin(slotMesh.vertices, slotMesh, target.Bones);
            float directError = MaxError(world, direct, out Vector3 directOffset);

            Debug.Log($"[SceneMeshSlotBuilderPlacementTests] source {kind}: capture moved the source {movedByCapture * 100f:0.###} cm {captureOffset * 100f}, slot error {directError * 100f:0.###} cm {directOffset * 100f}");
            Assert.Less(movedByCapture, Tolerance, "capturing the character moved the source object");
            Assert.Less(directError, Tolerance, "the slot reproduces the source where it was");
        }

        /// <summary>
        /// The surface the weights are read from must lie where the body is drawn, also on a scaled
        /// character.
        /// </summary>
        [TestCase(1f)]
        [TestCase(1.25f)]
        public void TargetSurface_MatchesTheDrawnBody(float scale)
        {
            var race = AssetDatabase.LoadAssetAtPath<RaceData>(RacePath);
            Assert.IsNotNull(race, RacePath);
            DynamicCharacterAvatar avatar = BuildAvatar(race, true);
            avatarObject.transform.localScale = Vector3.one * scale;
            UMASlotSkinTransfer.TargetData target = UMASlotSkinTransfer.CaptureTargetData(avatar, 0, false);
            UMASlotSkinTransfer.TargetSurface surface = UMASlotSkinTransfer.BuildTargetSurface(target);

            SkinnedMeshRenderer renderer = target.Renderer;
            Mesh mesh = renderer.sharedMesh;
            Vector3[] drawn = Skin(mesh.vertices, mesh, renderer.bones);
            Matrix4x4 toTarget = renderer.transform.worldToLocalMatrix;
            float max = 0f;
            int checkedCount = 0;
            for (int i = 0; i < surface.Triangles.Length && checkedCount < 2000; i += 7, checkedCount++)
            {
                UMASlotSkinTransfer.TriangleInfo triangle = surface.Triangles[i];
                if (triangle.RendererIndex != 0) continue;
                max = Mathf.Max(max, Vector3.Distance(triangle.A, toTarget.MultiplyPoint3x4(drawn[triangle.Index0])));
            }
            Debug.Log($"[SceneMeshSlotBuilderPlacementTests] surface at scale {scale}: max error {max * 100f:0.###} cm over {checkedCount} triangles");
            Assert.Greater(checkedCount, 0);
            Assert.Less(max, Tolerance);
        }

        private GameObject MakeSource(SourceKind kind, Vector3[] world, Transform spine, Vector3 offset)
        {
            var root = new GameObject("PlacementSource") { hideFlags = HideFlags.HideAndDontSave };
            created.Add(root);
            Transform holder = root.transform;
            switch (kind)
            {
                case SourceKind.StaticScaledParent:
                case SourceKind.SkinnedScaled:
                    root.transform.SetPositionAndRotation(new Vector3(0.4f, -0.2f, 0.7f), Quaternion.Euler(-90f, 20f, 0f));
                    root.transform.localScale = new Vector3(100f, 100f, 100f);
                    var child = new GameObject("Scaled") { hideFlags = HideFlags.HideAndDontSave };
                    child.transform.SetParent(root.transform, false);
                    child.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
                    holder = child.transform;
                    break;
                case SourceKind.SkinnedOffset:
                    // Read as world space, the renderer-local box would sit at the bone, inside the body.
                    root.transform.position = offset;
                    break;
                case SourceKind.SkinnedRotated:
                    root.transform.rotation = Quaternion.Euler(-90f, 75f, 20f);
                    break;
                case SourceKind.ChildOfSpine:
                    root.transform.SetParent(spine, false);
                    root.transform.localRotation = Quaternion.Euler(10f, 30f, -15f);
                    break;
            }

            Matrix4x4 toLocal = holder.worldToLocalMatrix;
            var local = new Vector3[world.Length];
            for (int i = 0; i < world.Length; i++) local[i] = toLocal.MultiplyPoint3x4(world[i]);
            var mesh = new Mesh { name = "PlacementBox", vertices = local, triangles = BoxTriangles };
            var uv = new Vector2[world.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2((i & 1) * 0.5f, (i >> 1) * 0.25f);
            mesh.uv = uv;
            mesh.RecalculateBounds();
            created.Add(mesh);

            GameObject target = holder.gameObject;
            if (kind == SourceKind.Skinned || kind == SourceKind.SkinnedOffset || kind == SourceKind.SkinnedRotated || kind == SourceKind.SkinnedScaled)
            {
                var bone = new GameObject("SourceBone") { hideFlags = HideFlags.HideAndDontSave };
                bone.transform.SetParent(holder, false);
                bone.transform.localPosition = new Vector3(0.001f, 0.002f, 0f);
                var bpv = new Unity.Collections.NativeArray<byte>(local.Length, Unity.Collections.Allocator.Temp);
                var bw = new Unity.Collections.NativeArray<BoneWeight1>(local.Length, Unity.Collections.Allocator.Temp);
                for (int i = 0; i < local.Length; i++) { bpv[i] = 1; bw[i] = new BoneWeight1 { boneIndex = 0, weight = 1f }; }
                mesh.SetBoneWeights(bpv, bw);
                bpv.Dispose(); bw.Dispose();
                mesh.bindposes = new[] { bone.transform.worldToLocalMatrix * holder.localToWorldMatrix };
                var smr = target.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = mesh;
                smr.bones = new[] { bone.transform };
                smr.rootBone = bone.transform;
            }
            else
            {
                target.AddComponent<MeshFilter>().sharedMesh = mesh;
                target.AddComponent<MeshRenderer>();
            }
            return target;
        }

        private static Vector3 SourceWorld(GameObject source, int index)
        {
            var smr = source.GetComponent<SkinnedMeshRenderer>();
            Mesh mesh = smr != null ? smr.sharedMesh : source.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 m = smr != null ? smr.bones[0].localToWorldMatrix * mesh.bindposes[0] : source.transform.localToWorldMatrix;
            return m.MultiplyPoint3x4(mesh.vertices[index]);
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent)
            {
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private DynamicCharacterAvatar BuildAvatar(RaceData race, bool moved)
        {
            avatarObject = new GameObject("SceneSlotPlacementAvatar") { hideFlags = HideFlags.HideAndDontSave };
            if (moved)
            {
                avatarObject.transform.position = new Vector3(2.5f, 0.3f, -1.75f);
                avatarObject.transform.rotation = Quaternion.Euler(0f, 130f, 0f);
            }
            var avatar = avatarObject.AddComponent<DynamicCharacterAvatar>();
            avatar.editorTimeGeneration = false;
            avatar.showPlaceholder = false;
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            avatar.predefinedDNA = new UMAPredefinedDNA();
            avatar.GenerateNow();
            Assert.IsNotNull(avatar.umaData, "the character was generated");
            return avatar;
        }

        private static SlotData Wear(DynamicCharacterAvatar avatar, SlotDataAsset slotAsset)
        {
            avatar.activeRace.SetRaceData();
            avatar.BuildCharacter(false, true);
            UMAData.UMARecipe recipe = avatar.umaData.umaRecipe;
            OverlayData overlay = null;
            foreach (SlotData slot in recipe.slotDataList)
            {
                if (slot != null && slot.OverlayCount > 0) { overlay = slot.GetOverlay(0).Duplicate(); break; }
            }
            Assert.IsNotNull(overlay, "an overlay to draw the test slot with");
            var worn = new SlotData(slotAsset);
            worn.AddOverlay(overlay);
            var list = new List<SlotData>(recipe.slotDataList) { worn };
            recipe.slotDataList = list.ToArray();
            UMAGenerator generator = avatar.umaData.umaGenerator;
            generator.GenerateSingleUMA(avatar.umaData, false);
            generator.Clear();
            return worn;
        }

        private static SlotDataAsset BuildSlot(SkinnedMeshRenderer renderer, UMASlotSkinTransfer.TargetData target)
        {
            MethodInfo build = typeof(UMASlotPublisher).GetMethod("BuildSlot", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(build, "UMASlotPublisher.BuildSlot");
            var request = new UMASlotPublisher.Request { SlotName = "PlacementTest", FolderPath = "Assets" };
            var slot = (SlotDataAsset)build.Invoke(null, new object[] { request, renderer, target, "PlacementTest" });
            UMASlotPreparationUtility.PrepareSlot(slot);
            return slot;
        }

        private static Vector3[] Skin(Vector3[] vertices, Mesh mesh, Transform[] bones, int vertexOffset = 0)
        {
            byte[] perVertex = mesh.GetBonesPerVertex().ToArray();
            BoneWeight1[] weights = mesh.GetAllBoneWeights().ToArray();
            Matrix4x4[] binds = mesh.bindposes;
            int start = 0;
            for (int v = 0; v < vertexOffset; v++) start += perVertex[v];
            var result = new Vector3[vertices.Length];
            for (int v = 0; v < vertices.Length; v++)
            {
                Vector3 sum = Vector3.zero;
                for (int k = 0; k < perVertex[vertexOffset + v]; k++, start++)
                {
                    BoneWeight1 w = weights[start];
                    sum += w.weight * (bones[w.boneIndex].localToWorldMatrix * binds[w.boneIndex]).MultiplyPoint3x4(vertices[v]);
                }
                result[v] = sum;
            }
            return result;
        }

        private static float MaxError(Vector3[] expected, Vector3[] actual, out Vector3 meanOffset)
        {
            float max = 0f;
            meanOffset = Vector3.zero;
            for (int i = 0; i < expected.Length; i++)
            {
                max = Mathf.Max(max, Vector3.Distance(expected[i], actual[i]));
                meanOffset += actual[i] - expected[i];
            }
            meanOffset /= expected.Length;
            return max;
        }

        private static int FindBone(Transform[] bones, string name)
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == name) return i;
            return -1;
        }

        private static Vector3[] Box(Vector3 centre, float half)
        {
            var points = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                points[i] = centre + new Vector3((i & 1) != 0 ? half : -half, (i & 2) != 0 ? half : -half, (i & 4) != 0 ? half : -half);
            }
            return points;
        }

        private static readonly int[] BoxTriangles =
        {
            0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6,
            0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7,
            0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5
        };
    }
}
#endif
