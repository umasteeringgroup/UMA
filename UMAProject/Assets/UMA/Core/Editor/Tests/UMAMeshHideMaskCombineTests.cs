#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Tests
{
    // The jobified combiner turns a slot's triangle mask into one byte per triangle in a single pass that also
    // counts the hidden triangles. Every mask must hide exactly the triangles it flags, in order, whatever its
    // length and wherever its flags fall inside the 32-flag words it is copied out in.
    public class UMAMeshHideMaskCombineTests
    {
        private const int TriangleCount = 150;

        // A strip of separate triangles, so every triangle is recognisable by its three vertex indices.
        private static void GiveStrip(UMAResourceReuseMeshTests.Fixture f)
        {
            int vertexCount = TriangleCount * 3;
            var mesh = f.Slot.meshData;
            mesh.vertexCount = vertexCount;
            mesh.vertices = Enumerable.Range(0, vertexCount).Select(i => new Vector3(i / 3, i % 3 == 1 ? 1 : 0, i % 3 == 2 ? 1 : 0)).ToArray();
            mesh.normals = Enumerable.Repeat(Vector3.forward, vertexCount).ToArray();
            mesh.tangents = Enumerable.Repeat(new Vector4(1, 0, 0, 1), vertexCount).ToArray();
            mesh.uv = Enumerable.Range(0, vertexCount).Select(i => new Vector2(i % 3 == 1 ? 1 : 0, i % 3 == 2 ? 1 : 0)).ToArray();
            mesh.submeshes = new[] { new SubMeshTriangles(Enumerable.Range(0, vertexCount).ToArray()) };
            mesh.ManagedBonesPerVertex = Enumerable.Repeat((byte)1, vertexCount).ToArray();
            mesh.ManagedBoneWeights = Enumerable.Repeat(new BoneWeight1 { boneIndex = 0, weight = 1 }, vertexCount).ToArray();
            mesh.blendShapes = new UMABlendShape[0];
        }

        private static BitArray Mask(int length, System.Func<int, bool> hidden)
        {
            var mask = new BitArray(length);
            for (int i = 0; i < length; i++) mask[i] = hidden(i);
            return mask;
        }

        private static IEnumerable<TestCaseData> Masks()
        {
            var random = new System.Random(4242);
            var noise = Enumerable.Range(0, 400).Select(_ => random.Next(0, 3) == 0).ToArray();
            yield return new TestCaseData(Mask(TriangleCount, i => false)).SetName("nothing hidden");
            yield return new TestCaseData(Mask(TriangleCount, i => i == 0)).SetName("first triangle");
            yield return new TestCaseData(Mask(TriangleCount, i => i == TriangleCount - 1)).SetName("last triangle");
            yield return new TestCaseData(Mask(TriangleCount, i => i == 31 || i == 32 || i == 63 || i == 64 || i == 127 || i == 128)).SetName("word borders");
            yield return new TestCaseData(Mask(TriangleCount, i => i % 2 == 0)).SetName("every other");
            yield return new TestCaseData(Mask(TriangleCount, i => noise[i])).SetName("scattered");
            yield return new TestCaseData(Mask(TriangleCount, i => i >= 32 && i < 96)).SetName("two whole words");
            yield return new TestCaseData(Mask(TriangleCount, i => i != 77)).SetName("all but one");
            // A mask shorter than the mesh hides nothing past its end; a longer one ignores its extra flags.
            yield return new TestCaseData(Mask(40, i => noise[i])).SetName("shorter than the mesh");
            yield return new TestCaseData(Mask(33, i => true)).SetName("short and all set");
            yield return new TestCaseData(Mask(400, i => noise[i])).SetName("longer than the mesh");
            yield return new TestCaseData(Mask(1, i => true)).SetName("one flag");
        }

        [TestCaseSource(nameof(Masks))]
        public void ExactlyTheFlaggedTrianglesAreLeftOut(BitArray mask)
        {
            using (var f = new UMAResourceReuseMeshTests.Fixture())
            {
                GiveStrip(f);
                var hide = f.Keep(ScriptableObject.CreateInstance<MeshHideAsset>());
                typeof(MeshHideAsset).GetField("_triangleFlags", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(hide, new[] { mask });
                var data = f.Avatar(false);
                var slot = data.umaRecipe.slotDataList[0];
                data.umaRecipe.MeshHideDictionary[slot.slotName] = new List<MeshHideAsset> { hide };

                f.BuildJobified(data);

                // What the combiner was given for this build.
                BitArray applied = slot.meshHideMask != null && slot.meshHideMask.Length > 0 ? slot.meshHideMask[0] : null;
                Assert.That(applied, Is.Not.Null, "The slot must have received a mask.");
                var expected = new List<int>();
                for (int triangle = 0; triangle < TriangleCount; triangle++)
                {
                    if (triangle < applied.Length && applied[triangle]) continue;
                    expected.Add(triangle * 3); expected.Add(triangle * 3 + 1); expected.Add(triangle * 3 + 2);
                }
                Assert.That(expected.Count, Is.GreaterThan(0), "Sanity: this case leaves something visible.");
                Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.EqualTo(expected.ToArray()));
                Assert.That(data.GetRenderer(0).sharedMesh.vertexCount, Is.EqualTo(TriangleCount * 3), "Hidden triangles keep their vertices.");
            }
        }

        private const int LowLODTriangleCount = 50;

        // A character left at internal LOD 1 (UMASimpleLOD, or its editor override) is rebuilt. The managed
        // combine copies LOD 0 triangles, so it must hide with the LOD 0 mask; the Mesh API combine copies
        // LOD 1 triangles and hides with the mask generated for LOD 1. A mask for the wrong level used to
        // log "MaskedCopyIntArrayAdd: mask count and source length do not match" and leave the slot's
        // indices unwritten.
        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void ARebuildAtALowerLODHidesTheTrianglesItCopies(bool useMeshAPI, bool severalSources)
        {
            var settings = UMASettings.GetSettingsFromResources();
            bool previousMeshAPI = settings.useMeshAPICombiner;
            try
            {
                settings.useMeshAPICombiner = useMeshAPI;
                using (var f = new UMAResourceReuseMeshTests.Fixture())
                {
                    var data = AvatarAtLOD1WithEveryOtherTriangleHidden(f);
                    // A live blendshape sends the managed combiner down its general path instead of the single-slot one.
                    if (severalSources) data.blendShapeSettings.blendShapes["Smile"] = new BlendShapeData { value = 0f };

                    data.gameObject.AddComponent<UMADefaultMeshCombiner>().UpdateUMAMesh(true, data, 256);

                    Assert.That(data.GetRenderer(0).sharedMesh.triangles,
                        Is.EqualTo(OddTriangles(useMeshAPI ? LowLODTriangleCount : TriangleCount)));
                }
            }
            finally
            {
                settings.useMeshAPICombiner = previousMeshAPI;
            }
        }

        // The jobified combiner never reads the Mesh API setting: it always copies the current LOD's triangles.
        [Test]
        public void AJobifiedRebuildAtALowerLODHidesThatLODsTriangles()
        {
            using (var f = new UMAResourceReuseMeshTests.Fixture())
            {
                var data = AvatarAtLOD1WithEveryOtherTriangleHidden(f);

                f.BuildJobified(data);

                Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.EqualTo(OddTriangles(LowLODTriangleCount)));
            }
        }

        // The managed combiner always builds LOD 0, so a rebuild used to leave a character that UMASimpleLOD holds
        // at LOD 1 showing LOD 0. The generator now has UMASimpleLOD put its level back when a build has finished.
        // That step only rewrites index buffers: it must not mark the character dirty (which would queue another
        // build), and it must do nothing when the mesh already holds the wanted level.
        [TestCase(false)]
        [TestCase(true)]
        public void UMASimpleLODPutsItsLevelBackAfterARebuildWithoutAskingForAnother(bool useMeshAPI)
        {
            var settings = UMASettings.GetSettingsFromResources();
            bool previousMeshAPI = settings.useMeshAPICombiner;
            try
            {
                settings.useMeshAPICombiner = useMeshAPI;
                using (var f = new UMAResourceReuseMeshTests.Fixture())
                {
                    var data = AvatarAtLOD1WithEveryOtherTriangleHidden(f);
                    var lod = data.gameObject.AddComponent<UMA.Examples.UMASimpleLOD>();
                    lod.editorOverrideLOD = true;
                    lod.editorForcedLOD = 1;
                    var combiner = data.gameObject.AddComponent<UMADefaultMeshCombiner>();

                    for (int build = 0; build < 2; build++)
                    {
                        combiner.UpdateUMAMesh(true, data, 256);
                        Assert.That(data.builtMeshLOD, Is.EqualTo(useMeshAPI ? 1 : 0), "The combiner records the level it built.");
                        var builtMesh = data.GetRenderer(0).sharedMesh;

                        UMA.Examples.UMASimpleLOD.ReapplyAfterBuild(data);

                        Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.EqualTo(OddTriangles(LowLODTriangleCount)));
                        Assert.That(data.builtMeshLOD, Is.EqualTo(1));
                        Assert.That(data.currentLODLevel, Is.EqualTo(1));
                        Assert.That(data.dirty || data.isMeshDirty || data.isTextureDirty || data.isShapeDirty, Is.False,
                            "Putting the level back must not ask for another build.");
                        if (useMeshAPI) Assert.That(data.GetRenderer(0).sharedMesh, Is.SameAs(builtMesh), "A mesh already at the level is left alone.");

                        // A second call finds the level in place and changes nothing.
                        var settled = data.GetRenderer(0).sharedMesh;
                        int[] before = settled.triangles;
                        UMA.Examples.UMASimpleLOD.ReapplyAfterBuild(data);
                        Assert.That(data.GetRenderer(0).sharedMesh, Is.SameAs(settled));
                        Assert.That(settled.triangles, Is.EqualTo(before));
                    }
                }
            }
            finally
            {
                settings.useMeshAPICombiner = previousMeshAPI;
            }
        }

        // UMAData.currentLODLevel is saved with the scene. With the editor override off nothing chooses a level
        // at edit time, so a level left there by an earlier preview kept every character on it once the
        // combiner was one that builds the current LOD. An edit-time build now ends on LOD 0.
        [Test]
        public void AnEditTimeBuildWithTheOverrideOffEndsOnLOD0()
        {
            using (var f = new UMAResourceReuseMeshTests.Fixture())
            {
                var data = AvatarAtLOD1WithEveryOtherTriangleHidden(f);
                var lod = data.gameObject.AddComponent<UMA.Examples.UMASimpleLOD>();
                lod.editorOverrideLOD = false;
                lod.editorForcedLOD = 1;

                for (int build = 0; build < 2; build++)
                {
                    f.BuildJobified(data);
                    Assert.That(data.builtMeshLOD, Is.EqualTo(0), "The level left behind is not built.");
                    Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.EqualTo(OddTriangles(TriangleCount)));

                    UMA.Examples.UMASimpleLOD.ReapplyAfterBuild(data);

                    Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.EqualTo(OddTriangles(TriangleCount)));
                    Assert.That(data.currentLODLevel, Is.EqualTo(0));
                    Assert.That(data.dirty || data.isMeshDirty, Is.False);
                }
            }
        }

        // With Use Internal Mesh LOD off the component never sets an internal level, so one left on the
        // character (by an earlier preview with the option on) must not be built.
        [Test]
        public void ABuildWithInternalMeshLODOffIsAlwaysLOD0()
        {
            using (var f = new UMAResourceReuseMeshTests.Fixture())
            {
                var data = AvatarAtLOD1WithEveryOtherTriangleHidden(f);
                var lod = data.gameObject.AddComponent<UMA.Examples.UMASimpleLOD>();
                lod.useInternalMeshLOD = false;
                lod.editorOverrideLOD = true;
                lod.editorForcedLOD = 1;

                f.BuildJobified(data);

                Assert.That(data.currentLODLevel, Is.EqualTo(0));
                Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.EqualTo(OddTriangles(TriangleCount)));
            }
        }

        // The Face Editor shows the LOD picked in it. While it holds the level, UMASimpleLOD neither picks
        // the level for a build nor moves the character afterwards.
        [Test]
        public void AToolHoldingTheLevelIsNotOverruled()
        {
            using (var f = new UMAResourceReuseMeshTests.Fixture())
            {
                var data = AvatarAtLOD1WithEveryOtherTriangleHidden(f);
                var lod = data.gameObject.AddComponent<UMA.Examples.UMASimpleLOD>();
                lod.editorOverrideLOD = false;
                data.lodLevelHeld = true;

                f.BuildJobified(data);
                UMA.Examples.UMASimpleLOD.ReapplyAfterBuild(data);

                Assert.That(data.currentLODLevel, Is.EqualTo(1));
                Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.EqualTo(OddTriangles(LowLODTriangleCount)));
            }
        }

        // The level is working state. Saved with a scene, one left by a preview outlived the preview, and a
        // character without UMASimpleLOD had nothing that could reset it.
        [Test]
        public void TheCurrentLODLevelIsNotSavedWithTheCharacter()
        {
            Assert.That(typeof(UMAData).GetField(nameof(UMAData.currentLODLevel)).IsNotSerialized, Is.True);
            var source = new GameObject("Stored LOD test");
            GameObject copy = null;
            try
            {
                source.SetActive(false);
                source.AddComponent<UMAData>().currentLODLevel = 2;
                copy = Object.Instantiate(source);
                Assert.That(copy.GetComponent<UMAData>().currentLODLevel, Is.EqualTo(0), "A copy goes through serialization, like a saved scene.");
            }
            finally
            {
                Object.DestroyImmediate(source);
                if (copy != null) Object.DestroyImmediate(copy);
            }
        }

        // The strip with a second LOD (its first 50 triangles again, appended after LOD 0), a mesh hide that
        // flags every even LOD 0 triangle, and the character left at LOD 1.
        private static UMAData AvatarAtLOD1WithEveryOtherTriangleHidden(UMAResourceReuseMeshTests.Fixture f)
        {
            GiveStrip(f);
            int lod0Indices = TriangleCount * 3, lod1Indices = LowLODTriangleCount * 3;
            f.Slot.meshData.submeshes = new[] { new SubMeshTriangles(
                Enumerable.Range(0, lod0Indices).Concat(Enumerable.Range(0, lod1Indices)).ToArray())
                { lodRanges = new List<UMALodRange> { new UMALodRange(0, (uint)lod0Indices), new UMALodRange((uint)lod0Indices, (uint)lod1Indices) } } };
            var hide = f.Keep(ScriptableObject.CreateInstance<MeshHideAsset>());
            typeof(MeshHideAsset).GetField("_triangleFlags", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(hide, new[] { Mask(TriangleCount, i => i % 2 == 0) });
            var data = f.Avatar(false);
            data.umaRecipe.MeshHideDictionary[data.umaRecipe.slotDataList[0].slotName] = new List<MeshHideAsset> { hide };
            data.currentLODLevel = 1;
            return data;
        }

        private static int[] OddTriangles(int triangleCount)
        {
            var indices = new List<int>();
            for (int triangle = 1; triangle < triangleCount; triangle += 2)
            {
                indices.Add(triangle * 3); indices.Add(triangle * 3 + 1); indices.Add(triangle * 3 + 2);
            }
            return indices.ToArray();
        }

        [Test]
        public void ASlotWithEveryTriangleHiddenContributesNoTriangles()
        {
            using (var f = new UMAResourceReuseMeshTests.Fixture())
            {
                GiveStrip(f);
                var hide = f.Keep(ScriptableObject.CreateInstance<MeshHideAsset>());
                typeof(MeshHideAsset).GetField("_triangleFlags", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(hide, new[] { Mask(TriangleCount, i => true) });
                var data = f.Avatar(false);
                data.umaRecipe.MeshHideDictionary[data.umaRecipe.slotDataList[0].slotName] = new List<MeshHideAsset> { hide };
                f.BuildJobified(data);
                Assert.That(data.GetRenderer(0).sharedMesh.triangles, Is.Empty);
            }
        }
    }
}
#endif
