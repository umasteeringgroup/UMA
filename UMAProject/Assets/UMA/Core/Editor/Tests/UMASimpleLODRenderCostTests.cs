using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA.Examples;
using UnityEngine;
using UnityEngine.Rendering;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// UMASimpleLOD's render cost levels: Clear Property Blocks at LOD (Expression Wrinkles paused, Hair Control
    /// disabled), Drop Second Pass at LOD (second-pass submeshes emptied and refilled) and Disable Shadows at LOD
    /// (shadow casting switched off and each renderer's mode put back).
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class UMASimpleLODRenderCostTests
    {
        private static readonly MethodInfo ApplyZone =
            typeof(UMASimpleLOD).GetMethod("ApplyLODZoneChange", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly MethodInfo ApplyManaged =
            typeof(UMASimpleLOD).GetMethod("ApplyManagedRuntimeFeatures", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly MethodInfo CopySecondPass =
            typeof(UMASimpleLOD).GetMethod("CopySecondPassSubmeshIndices", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo SecondPassField =
            typeof(UMAMaterial).GetField("_secondPass", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly List<Object> objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in objects)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            objects.Clear();
        }

        private T Track<T>(T o) where T : Object
        {
            objects.Add(o);
            return o;
        }

        private static void Zone(UMASimpleLOD lod, int level)
        {
            Assert.That(ApplyZone, Is.Not.Null, "UMASimpleLOD.ApplyLODZoneChange was renamed.");
            ApplyZone.Invoke(lod, new object[] { level });
        }

        // A character with UMAData and one skinned renderer: submesh 0 is a plain material, submesh 1 the first
        // pass of a material with a second pass, submesh 2 that second pass (the same triangle, as the combiner
        // lays it out).
        private UMASimpleLOD Character(out UMAData data, out SkinnedMeshRenderer renderer)
        {
            var root = Track(new GameObject("LODRenderCostTest") { hideFlags = HideFlags.HideAndDontSave });
            data = root.AddComponent<UMAData>();
            var child = new GameObject("Renderer") { hideFlags = HideFlags.HideAndDontSave };
            child.transform.SetParent(root.transform, false);
            renderer = child.AddComponent<SkinnedMeshRenderer>();

            var mesh = Track(new Mesh());
            mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.one, Vector3.forward, Vector3.back };
            mesh.subMeshCount = 3;
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            mesh.SetTriangles(new[] { 3, 4, 5 }, 1);
            mesh.SetTriangles(new[] { 3, 4, 5 }, 2);
            renderer.sharedMesh = mesh;
            data.SetRenderers(new[] { renderer });

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var plain = Track(ScriptableObject.CreateInstance<UMAMaterial>());
            var twoPass = Track(ScriptableObject.CreateInstance<UMAMaterial>());
            Assert.That(SecondPassField, Is.Not.Null, "UMAMaterial._secondPass was renamed.");
            SecondPassField.SetValue(twoPass, Track(new Material(shader)));
            data.generatedMaterials.materials.Add(new UMAData.GeneratedMaterial { umaMaterial = plain });
            data.generatedMaterials.materials.Add(new UMAData.GeneratedMaterial { umaMaterial = twoPass });

            return root.AddComponent<UMASimpleLOD>();
        }

        [Test]
        public void SecondPassIsEmptiedAtAndBeyondTheLevelAndRefilledBelowIt()
        {
            UMASimpleLOD lod = Character(out _, out SkinnedMeshRenderer renderer);
            lod.dropSecondPassAtLOD = 2;
            Mesh mesh = renderer.sharedMesh;

            Zone(lod, 1);
            Assert.That(mesh.GetSubMesh(2).indexCount, Is.EqualTo(3), "LOD 1 is below the level.");

            Zone(lod, 2);
            Assert.That(mesh.GetSubMesh(2).indexCount, Is.EqualTo(0), "The level itself drops the second pass.");
            Assert.That(mesh.GetSubMesh(1).indexCount, Is.EqualTo(3), "The first pass stays.");
            Assert.That(mesh.GetSubMesh(0).indexCount, Is.EqualTo(3), "A material without a second pass stays.");

            Zone(lod, 4);
            Assert.That(mesh.GetSubMesh(2).indexCount, Is.EqualTo(0));

            Zone(lod, 0);
            SubMeshDescriptor first = mesh.GetSubMesh(1), second = mesh.GetSubMesh(2);
            Assert.That(second.indexCount, Is.EqualTo(first.indexCount), "Coming closer draws the second pass again.");
            Assert.That(second.indexStart, Is.EqualTo(first.indexStart), "It draws the first pass's triangles.");
            CollectionAssert.AreEqual(mesh.GetTriangles(1), mesh.GetTriangles(2));
        }

        [Test]
        public void MinusOneLeavesTheSecondPassAlone()
        {
            UMASimpleLOD lod = Character(out _, out SkinnedMeshRenderer renderer);
            lod.dropSecondPassAtLOD = -1;

            Zone(lod, 5);
            Assert.That(renderer.sharedMesh.GetSubMesh(2).indexCount, Is.EqualTo(3));
        }

        [Test]
        public void InternalMeshLODKeepsADroppedSecondPassEmpty()
        {
            UMASimpleLOD lod = Character(out _, out _);
            Assert.That(CopySecondPass, Is.Not.Null, "UMASimpleLOD.CopySecondPassSubmeshIndices was renamed.");
            lod.dropSecondPassAtLOD = 2;

            List<int>[] Indices() => new[] { new List<int> { 0, 1, 2 }, new List<int> { 3, 4, 5 }, new List<int> { 9, 9, 9 } };

            Zone(lod, 3);
            var dropped = Indices();
            CopySecondPass.Invoke(lod, new object[] { 0, dropped });
            Assert.That(dropped[2], Is.Empty, "A dropped second pass gets no indices.");
            Assert.That(dropped[1], Is.EqualTo(new List<int> { 3, 4, 5 }));

            Zone(lod, 1);
            var drawn = Indices();
            CopySecondPass.Invoke(lod, new object[] { 0, drawn });
            Assert.That(drawn[2], Is.EqualTo(new List<int> { 3, 4, 5 }), "Closer in, the second pass copies the first.");
        }

        [Test]
        public void ShadowsGoOffAtTheLevelAndEachRendererGetsItsModeBack()
        {
            UMASimpleLOD lod = Character(out UMAData data, out SkinnedMeshRenderer renderer);
            var other = Track(new GameObject("ShadowsOnly") { hideFlags = HideFlags.HideAndDontSave }).AddComponent<SkinnedMeshRenderer>();
            data.SetRenderers(new[] { renderer, other });
            renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            other.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            lod.disableShadowsAtLOD = 2;

            Zone(lod, 1);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.TwoSided), "LOD 1 is below the level.");

            Zone(lod, 2);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(other.shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly), "Off would show a Shadows Only renderer.");

            Zone(lod, 0);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.TwoSided), "Coming closer puts the mode back.");
            Assert.That(other.shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly));
        }

        [Test]
        public void ShadowsFollowARebuildAndLeaveAModeSetByOthers()
        {
            UMASimpleLOD lod = Character(out _, out SkinnedMeshRenderer renderer);
            Assert.That(ApplyManaged, Is.Not.Null, "UMASimpleLOD.ApplyManagedRuntimeFeatures was renamed.");
            renderer.shadowCastingMode = ShadowCastingMode.On;
            lod.disableShadowsAtLOD = 1;

            Zone(lod, 2);
            // A build puts the renderer asset's mode back; the refresh after it switches shadows off again.
            renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            ApplyManaged.Invoke(lod, new object[] { 2 });
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Zone(lod, 0);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.TwoSided), "The mode from the rebuild comes back.");

            Zone(lod, 3);
            renderer.shadowCastingMode = ShadowCastingMode.On; // changed by someone else while far away
            Zone(lod, 0);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), "A mode set by others is left alone.");
        }

        [Test]
        public void MinusOneLeavesShadowsAlone()
        {
            UMASimpleLOD lod = Character(out _, out SkinnedMeshRenderer renderer);
            renderer.shadowCastingMode = ShadowCastingMode.On;
            lod.disableShadowsAtLOD = -1;

            Zone(lod, 5);
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
        }

        [Test]
        public void ClearPropertyBlocksPausesWrinklesAndDisablesHairControl()
        {
            UMASimpleLOD lod = Character(out UMAData data, out SkinnedMeshRenderer renderer);
            var wrinkles = lod.gameObject.AddComponent<UMAExpressionWrinkles>();
            var hair = renderer.gameObject.AddComponent<UMAHairControl>();
            lod.clearPropertyBlocksAtLOD = 2;

            Zone(lod, 1);
            Assert.That(wrinkles.PausedByLOD, Is.False, "LOD 1 is below the level.");
            Assert.That(hair.enabled, Is.True);

            Zone(lod, 2);
            Assert.That(wrinkles.PausedByLOD, Is.True);
            Assert.That(wrinkles.enabled, Is.True, "Paused, not disabled: disabling takes the overlay off the recipe.");
            Assert.That(hair.enabled, Is.False);

            Zone(lod, 0);
            Assert.That(wrinkles.PausedByLOD, Is.False, "Coming closer resumes the wrinkles.");
            Assert.That(hair.enabled, Is.True);
        }

        [Test]
        public void TheLowerOfTheHairLevelsDisablesHairControl()
        {
            UMASimpleLOD lod = Character(out _, out SkinnedMeshRenderer renderer);
            var hair = renderer.gameObject.AddComponent<UMAHairControl>();
            lod.disableHairControlAtLOD = 3;
            lod.clearPropertyBlocksAtLOD = 1;

            Zone(lod, 1);
            Assert.That(hair.enabled, Is.False, "Clear Property Blocks at 1 comes first.");

            Zone(lod, 0);
            lod.disableHairControlAtLOD = 1;
            lod.clearPropertyBlocksAtLOD = -1;
            Zone(lod, 2);
            Assert.That(hair.enabled, Is.False, "Disable Hair Control alone still works.");
        }
    }
}
