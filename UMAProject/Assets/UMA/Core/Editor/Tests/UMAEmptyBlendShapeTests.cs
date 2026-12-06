#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// A blendshape that changes nothing on a slot (no vertex, normal or tangent) is left out of that slot.
    /// No modifier is extracted for a slot whose vertices the blendshape does not move.
    /// </summary>
    public sealed class UMAEmptyBlendShapeTests
    {
        private string testFolder;
        private GameObject sourceObject;
        private Mesh sourceMesh;
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            // Slot Builder makes the folder itself. AssetDatabase.CreateFolder would save every unsaved asset.
            testFolder = "Assets/__UMAEmptyBlendShapeTests_" + Guid.NewGuid().ToString("N");
        }

        [TearDown]
        public void TearDown()
        {
            if (sourceObject != null) UnityEngine.Object.DestroyImmediate(sourceObject);
            if (sourceMesh != null) UnityEngine.Object.DestroyImmediate(sourceMesh);
            foreach (UnityEngine.Object item in owned)
            {
                if (item != null) UnityEngine.Object.DestroyImmediate(item);
            }
            owned.Clear();
            if (AssetDatabase.IsValidFolder(testFolder)) AssetDatabase.DeleteAsset(testFolder);
        }

        [Test]
        public void OnlyBlendShapesThatChangeSomethingAreKept()
        {
            Vector3[] none = new Vector3[3];
            Vector3[] moved = { Vector3.zero, new Vector3(0f, 1e-7f, 0f), Vector3.zero };
            Vector3[] turned = { Vector3.zero, Vector3.zero, new Vector3(1e-7f, 0f, 0f) };
            var meshData = new UMAMeshData
            {
                blendShapes = new[]
                {
                    Shape("Moves", Frame(moved, null, null)),
                    Shape("Nothing", Frame(none, null, null)),
                    Shape("NothingWithZeroArrays", Frame(none, new Vector3[3], new Vector3[3])),
                    // What a model importer leaves on a part the blendshape does not reach, when it
                    // recalculates blendshape normals. It changes the normals, so it is not empty.
                    Shape("NormalsOnly", Frame(none, turned, null)),
                    Shape("TangentsOnly", Frame(none, null, turned)),
                    Shape("SecondFrameMoves", Frame(none, null, null), Frame(moved, null, null)),
                    new UMABlendShape { shapeName = "NoFrames" },
                    null
                }
            };

            Assert.That(meshData.blendShapes[1].IsEmpty(), Is.True);
            Assert.That(meshData.blendShapes[3].IsEmpty(), Is.False);

            int removed = UMASlotProcessingUtil.RemoveEmptyBlendShapes(meshData, "Test Slot");

            Assert.That(removed, Is.EqualTo(4));
            Assert.That(
                meshData.blendShapes.Select(shape => shape.shapeName),
                Is.EqualTo(new[] { "Moves", "NormalsOnly", "TangentsOnly", "SecondFrameMoves" }));
            Assert.That(meshData.blendShapes[3].frames, Has.Length.EqualTo(2));
            Assert.That(UMASlotProcessingUtil.RemoveEmptyBlendShapes(meshData), Is.EqualTo(0));
        }

        [Test]
        public void EachSubmeshSlotKeepsOnlyTheBlendShapesThatChangeIt()
        {
            SkinnedMeshRenderer renderer = BuildSource(secondTriangleInNextUdimTile: false, submeshes: 2);

            var result = UMASlotProcessingUtil.CreateSlotData(Parameters(renderer));

            Assert.That(result, Is.Not.Null);
            Assert.That(result.Slots, Has.Count.EqualTo(2));
            AssertEachTriangleSlotKeepsItsOwnShapes(result.Slots);
        }

        // With the blendshape normals cleared, a blendshape that only changed normals has nothing left.
        [Test]
        public void ClearingBlendShapeNormalsMakesANormalsOnlyBlendShapeEmpty()
        {
            SkinnedMeshRenderer renderer = BuildSource(secondTriangleInNextUdimTile: false, submeshes: 2);
            SlotBuilderParameters parameters = Parameters(renderer);
            parameters.clearNormals = true;
            parameters.clearTangents = true;

            var result = UMASlotProcessingUtil.CreateSlotData(parameters);

            Assert.That(result, Is.Not.Null);
            Assert.That(result.Slots, Has.Count.EqualTo(2));
            AssertEachTriangleSlotKeepsItsOwnShapes(result.Slots, normalsOnlyShapeKept: false);
        }

        [Test]
        public void EachUdimTileSlotKeepsOnlyTheBlendShapesThatChangeIt()
        {
            SkinnedMeshRenderer renderer = BuildSource(secondTriangleInNextUdimTile: true, submeshes: 1);
            SlotBuilderParameters parameters = Parameters(renderer);
            parameters.udimAdjustment = true;
            parameters.udimTilesU = 10;
            parameters.udimTilesV = 10;
            parameters.addUDIMTileNumbers = true;
            parameters.appendTypeToName = true;

            var result = UMASlotProcessingUtil.CreateSlotData(parameters);

            Assert.That(result, Is.Not.Null);
            Assert.That(result.IsUDIM, Is.True);
            Assert.That(result.Slots, Has.Count.EqualTo(2));
            AssertEachTriangleSlotKeepsItsOwnShapes(result.Slots);
        }

        // The path the SlotDataAsset inspector uses when a mesh is dropped on an existing slot.
        [Test]
        public void UpdatingAnExistingSlotLeavesEmptyBlendShapesOut()
        {
            SkinnedMeshRenderer renderer = BuildSource(secondTriangleInNextUdimTile: false, submeshes: 1);
            var result = UMASlotProcessingUtil.CreateSlotData(Parameters(renderer));
            Assert.That(result, Is.Not.Null);
            Assert.That(result.Slots, Has.Count.EqualTo(1));
            SlotDataAsset slot = result.Slots[0];
            Assert.That(AssetDatabase.GetAssetPath(slot), Is.Not.Empty);
            string[] expected = { "FirstOnly", "SecondOnly", "Both", "TurnsOnly", "SecondLate" };
            Assert.That(slot.meshData.blendShapes.Select(shape => shape.shapeName), Is.EqualTo(expected));

            bool updated = UMASlotProcessingUtil.UpdateSlotData(slot, renderer, null, null, "Global", false, false, false);

            Assert.That(updated, Is.True);
            Assert.That(slot.meshData.blendShapes.Select(shape => shape.shapeName), Is.EqualTo(expected));
            // The source mesh is only read.
            Assert.That(sourceMesh.blendShapeCount, Is.EqualTo(6));
        }

        [Test]
        public void VertexEditorExtractsNoModifierForASlotTheBlendShapeDoesNotMove()
        {
            Vector3[] none = new Vector3[3];
            Vector3[] turned = Enumerable.Repeat(Vector3.forward, 3).ToArray();
            Vector3[] moved = { Vector3.zero, Vector3.up, Vector3.zero };
            // The feet slot keeps the blendshape, for its normals, but there is no vertex to put in a modifier.
            SlotDataAsset feet = MemorySlot("Feet", Shape("BigChest", Frame(none, turned, null)));
            SlotDataAsset chest = MemorySlot("Chest", Shape("BigChest", Frame(moved, turned, null)));

            var avatarObject = new GameObject("Avatar");
            owned.Add(avatarObject);
            avatarObject.SetActive(false);
            var avatar = avatarObject.AddComponent<DynamicCharacterAvatar>();
            avatar.umaRecipe = new UMAData.UMARecipe();
            avatar.umaRecipe.slotDataList = new[] { new SlotData(feet), new SlotData(chest) };

            var window = ScriptableObject.CreateInstance<MeshModifierEditor>();
            owned.Add(window);
            window.thisDCA = avatar;
            // One left by an earlier version, which made a modifier without vertices.
            window.Modifiers.Add(new MeshModifier.Modifier
            {
                ModifierName = "BigChest",
                SlotName = "Feet",
                adjustments = new VertexBlendshapeAdjustmentCollection(),
                TemplateAdjustment = new VertexBlendshapeAdjustment()
            });

            var notMoved = new List<string>();
            window.ExtractBlendshapes("BigChest", "Manual", new List<bool> { true, true }, new List<string> { "Feet", "Chest" }, notMoved);

            Assert.That(notMoved, Is.EqualTo(new[] { "Feet" }));
            Assert.That(window.Modifiers, Has.Count.EqualTo(1));
            Assert.That(window.Modifiers[0].SlotName, Is.EqualTo("Chest"));
            Assert.That(window.Modifiers[0].adjustments.Count(), Is.EqualTo(1));
        }

        // What the Vertex Editor does with each slot when it saves a blendshape that was edited in Sculpt.
        [Test]
        public void SavingAnEditedBlendShapeNeverStoresAnEmptyOne()
        {
            Vector3[] none = new Vector3[3];
            Vector3[] moved = { Vector3.zero, Vector3.up, Vector3.zero };
            Vector3[] turned = Enumerable.Repeat(Vector3.forward, 3).ToArray();
            UMABlendShape frown = Shape("Frown", Frame(moved, null, null));
            var meshData = new UMAMeshData { blendShapes = new[] { Shape("Smile", Frame(moved, null, null)), frown } };

            // Empty, and the slot does not have it: the slot is left as it is.
            UMABlendShape emptyBlink = Shape("Blink", Frame(none, null, null));
            Assert.That(VertexEditorStage.PlanBlendshapeWrite(meshData, emptyBlink), Is.EqualTo(VertexEditorStage.BlendshapeWrite.Nothing));
            Assert.That(VertexEditorStage.ApplyBlendshapeWrite(meshData, emptyBlink), Is.EqualTo(VertexEditorStage.BlendshapeWrite.Nothing));
            Assert.That(meshData.blendShapes.Select(shape => shape.shapeName), Is.EqualTo(new[] { "Smile", "Frown" }));

            // Empty, and the slot has it (the strokes took the shape back to rest): it comes off the slot.
            Assert.That(
                VertexEditorStage.ApplyBlendshapeWrite(meshData, Shape("Smile", Frame(none, new Vector3[3], null))),
                Is.EqualTo(VertexEditorStage.BlendshapeWrite.Remove));
            Assert.That(meshData.blendShapes, Is.EqualTo(new[] { frown }));

            // A shape that changes something replaces the one of its name, or is added.
            UMABlendShape newFrown = Shape("Frown", Frame(moved, null, null));
            Assert.That(VertexEditorStage.ApplyBlendshapeWrite(meshData, newFrown), Is.EqualTo(VertexEditorStage.BlendshapeWrite.Write));
            Assert.That(meshData.blendShapes, Is.EqualTo(new[] { newFrown }));
            Assert.That(
                VertexEditorStage.ApplyBlendshapeWrite(meshData, Shape("Blink", Frame(moved, null, null))),
                Is.EqualTo(VertexEditorStage.BlendshapeWrite.Write));

            // Changed normals count, as they do in Slot Builder.
            Assert.That(
                VertexEditorStage.ApplyBlendshapeWrite(meshData, Shape("Turn", Frame(none, turned, null))),
                Is.EqualTo(VertexEditorStage.BlendshapeWrite.Write));
            Assert.That(meshData.blendShapes.Select(shape => shape.shapeName), Is.EqualTo(new[] { "Frown", "Blink", "Turn" }));

            // Mesh data without any blendshape.
            var bare = new UMAMeshData();
            Assert.That(VertexEditorStage.ApplyBlendshapeWrite(bare, emptyBlink), Is.EqualTo(VertexEditorStage.BlendshapeWrite.Nothing));
            Assert.That(bare.blendShapes, Is.Null.Or.Empty);
        }

        private static void AssertEachTriangleSlotKeepsItsOwnShapes(List<SlotDataAsset> slots, bool normalsOnlyShapeKept = true)
        {
            string[] shapesPerSlot = slots
                .Select(slot => string.Join(",", slot.meshData.blendShapes.Select(shape => shape.shapeName)))
                .OrderBy(names => names, StringComparer.Ordinal)
                .ToArray();
            string[] expected = normalsOnlyShapeKept
                ? new[] { "FirstOnly,Both,TurnsOnly", "SecondOnly,Both,TurnsOnly,SecondLate" }
                : new[] { "FirstOnly,Both", "SecondOnly,Both,SecondLate" };
            Assert.That(shapesPerSlot, Is.EqualTo(expected));

            foreach (SlotDataAsset slot in slots)
            {
                Assert.That(slot.meshData.vertexCount, Is.EqualTo(3), slot.slotName);
                foreach (UMABlendShape shape in slot.meshData.blendShapes)
                {
                    // What is kept is kept whole.
                    UMABlendFrame last = shape.frames[shape.frames.Length - 1];
                    if (shape.shapeName == "TurnsOnly")
                    {
                        Assert.That(UMABlendFrame.isAllZero(last.deltaVertices), Is.True, slot.slotName);
                        Assert.That(last.HasNormals() && !UMABlendFrame.isAllZero(last.deltaNormals), Is.True, slot.slotName);
                        continue;
                    }
                    Assert.That(last.deltaVertices.All(delta => delta == Vector3.up), Is.True, slot.slotName + " " + shape.shapeName);
                }
                UMABlendShape late = slot.meshData.blendShapes.FirstOrDefault(shape => shape.shapeName == "SecondLate");
                if (late != null)
                {
                    Assert.That(late.frames, Has.Length.EqualTo(2), slot.slotName);
                }
            }
        }

        private SlotDataAsset MemorySlot(string slotName, params UMABlendShape[] shapes)
        {
            SlotDataAsset slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            owned.Add(slot);
            slot.name = slotName;
            slot.meshData = new UMAMeshData { vertices = new Vector3[3], vertexCount = 3, blendShapes = shapes };
            return slot;
        }

        private static UMABlendShape Shape(string shapeName, params UMABlendFrame[] frames)
        {
            return new UMABlendShape { shapeName = shapeName, frames = frames };
        }

        private static UMABlendFrame Frame(Vector3[] deltaVertices, Vector3[] deltaNormals, Vector3[] deltaTangents)
        {
            return new UMABlendFrame
            {
                deltaVertices = deltaVertices,
                deltaNormals = deltaNormals ?? new Vector3[0],
                deltaTangents = deltaTangents ?? new Vector3[0]
            };
        }

        private SlotBuilderParameters Parameters(SkinnedMeshRenderer renderer)
        {
            return new SlotBuilderParameters
            {
                slotMesh = renderer,
                rootBone = "Global",
                slotName = "Body",
                assetName = "Body",
                assetFolder = "Body",
                slotFolder = testFolder,
                useRootFolder = true,
                keepList = new List<string>(),
                // Batch mode keeps the temporary mesh in memory and does not save other unsaved assets.
                batchMode = true
            };
        }

        // Two triangles. Each becomes its own slot when the mesh is split by submesh or by UDIM tile.
        private SkinnedMeshRenderer BuildSource(bool secondTriangleInNextUdimTile, int submeshes)
        {
            sourceObject = new GameObject("Imported Model");
            Transform global = AddChild(sourceObject.transform, "Global");
            Transform spine = AddChild(global, "Spine");
            spine.localPosition = Vector3.up;

            var renderer = AddChild(sourceObject.transform, "Body").gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.rootBone = global;
            renderer.bones = new[] { spine };

            Vector2 tile = secondTriangleInNextUdimTile ? Vector2.right : Vector2.zero;
            sourceMesh = new Mesh
            {
                name = "Body mesh",
                vertices = new[]
                {
                    Vector3.zero, Vector3.right, Vector3.up,
                    Vector3.forward, Vector3.forward + Vector3.right, Vector3.forward + Vector3.up
                },
                uv = new[]
                {
                    new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.1f), new Vector2(0.1f, 0.9f),
                    new Vector2(0.1f, 0.1f) + tile, new Vector2(0.9f, 0.1f) + tile, new Vector2(0.1f, 0.9f) + tile
                },
                bindposes = new[] { spine.worldToLocalMatrix * renderer.transform.localToWorldMatrix },
                boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1f }, 6).ToArray()
            };
            if (submeshes == 2)
            {
                sourceMesh.subMeshCount = 2;
                sourceMesh.SetTriangles(new[] { 0, 1, 2 }, 0);
                sourceMesh.SetTriangles(new[] { 3, 4, 5 }, 1);
            }
            else
            {
                sourceMesh.triangles = new[] { 0, 1, 2, 3, 4, 5 };
            }
            sourceMesh.RecalculateNormals();
            sourceMesh.RecalculateTangents();

            Vector3 up = Vector3.up;
            Vector3 no = Vector3.zero;
            Vector3[] first = { up, up, up, no, no, no };
            Vector3[] second = { no, no, no, up, up, up };
            Vector3[] both = Enumerable.Repeat(up, 6).ToArray();
            Vector3[] none = new Vector3[6];
            Vector3[] turned = Enumerable.Repeat(Vector3.forward, 6).ToArray();
            sourceMesh.AddBlendShapeFrame("FirstOnly", 100f, first, null, null);
            sourceMesh.AddBlendShapeFrame("SecondOnly", 100f, second, null, null);
            sourceMesh.AddBlendShapeFrame("Both", 100f, both, null, null);
            sourceMesh.AddBlendShapeFrame("Nothing", 100f, none, null, null);
            // Normal deltas and no movement, as an imported blendshape has on a part it does not reach.
            sourceMesh.AddBlendShapeFrame("TurnsOnly", 100f, none, turned, null);
            sourceMesh.AddBlendShapeFrame("SecondLate", 50f, none, null, null);
            sourceMesh.AddBlendShapeFrame("SecondLate", 100f, second, null, null);

            renderer.sharedMesh = sourceMesh;
            renderer.sharedMaterials = new Material[submeshes];
            return renderer;
        }

        private static Transform AddChild(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }
    }
}
#endif
