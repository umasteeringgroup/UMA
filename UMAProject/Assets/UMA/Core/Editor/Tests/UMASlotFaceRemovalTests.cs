#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Removing faces from a slot's mesh data (the Vertex Editor's Delete Faces): the right faces go, the LOD
    /// ranges still fit the buffer, and a backup puts everything back.
    /// </summary>
    public sealed class UMASlotFaceRemovalTests
    {
        private static UMAMeshData MeshWith(int[] triangles, List<UMALodRange> ranges = null)
        {
            var mesh = new UMAMeshData();
            mesh.vertexCount = 12;
            mesh.subMeshCount = 1;
            mesh.submeshes = new[] { new SubMeshTriangles(triangles) };
            if (ranges != null)
            {
                mesh.submeshes[0].SetLodRanges(ranges);
            }
            return mesh;
        }

        [Test]
        public void RemovesTheGivenFacesAndKeepsTheOrderOfTheRest()
        {
            UMAMeshData mesh = MeshWith(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 });

            int removed = UMASlotFaceRemoval.RemoveFaces(mesh, 0, new HashSet<int> { 1, 3 }, out string message);

            Assert.That(removed, Is.EqualTo(2), message);
            Assert.That(mesh.submeshes[0].getManagedTriangles(-1), Is.EqualTo(new[] { 0, 1, 2, 6, 7, 8 }));
            Assert.That(mesh.vertexCount, Is.EqualTo(12), "vertices are left alone");
        }

        [Test]
        public void LowerLodsLoseOnlyTheSameFaceAndRangesStillFit()
        {
            // LOD 0: faces A (0,1,2), B (3,4,5), C (6,7,8). LOD 1: A with its corners in another order, and D (0,4,8).
            var ranges = new List<UMALodRange> { new UMALodRange(0, 9), new UMALodRange(9, 6) };
            UMAMeshData mesh = MeshWith(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 2, 0, 1, 0, 4, 8 }, ranges);

            int removed = UMASlotFaceRemoval.RemoveFaces(mesh, 0, new HashSet<int> { 0 }, out string message);

            Assert.That(removed, Is.EqualTo(1), message);
            SubMeshTriangles submesh = mesh.submeshes[0];
            Assert.That(submesh.getManagedTriangles(0), Is.EqualTo(new[] { 3, 4, 5, 6, 7, 8 }));
            Assert.That(submesh.getManagedTriangles(1), Is.EqualTo(new[] { 0, 4, 8 }));
            Assert.That(submesh.lodRanges[0].offset, Is.EqualTo(0u));
            Assert.That(submesh.lodRanges[0].count, Is.EqualTo(6u));
            Assert.That(submesh.lodRanges[1].offset, Is.EqualTo(6u));
            Assert.That(submesh.lodRanges[1].count, Is.EqualTo(3u));
            Assert.That(submesh.getManagedTriangles(-1).Length, Is.EqualTo(9));
        }

        [Test]
        public void RefusesToRemoveEveryFace()
        {
            UMAMeshData mesh = MeshWith(new[] { 0, 1, 2, 3, 4, 5 });

            int removed = UMASlotFaceRemoval.RemoveFaces(mesh, 0, new HashSet<int> { 0, 1 }, out string message);

            Assert.That(removed, Is.EqualTo(0));
            Assert.That(message, Is.Not.Null.And.Not.Empty);
            Assert.That(mesh.submeshes[0].getManagedTriangles(-1), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5 }));
        }

        [Test]
        public void IgnoresFacesThatAreNotInTheSubmesh()
        {
            UMAMeshData mesh = MeshWith(new[] { 0, 1, 2, 3, 4, 5 });

            Assert.That(UMASlotFaceRemoval.RemoveFaces(mesh, 0, new HashSet<int> { 7, -1 }, out string message), Is.EqualTo(0));
            Assert.That(message, Is.Not.Null.And.Not.Empty);
            Assert.That(UMASlotFaceRemoval.RemoveFaces(mesh, 3, new HashSet<int> { 0 }, out message), Is.EqualTo(0));
            Assert.That(mesh.submeshes[0].getManagedTriangles(-1).Length, Is.EqualTo(6));
        }

        [Test]
        public void RefusesALodRangeThatDoesNotFitTheBuffer()
        {
            var ranges = new List<UMALodRange> { new UMALodRange(0, 6), new UMALodRange(6, 9) };
            UMAMeshData mesh = MeshWith(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, ranges);

            Assert.That(UMASlotFaceRemoval.RemoveFaces(mesh, 0, new HashSet<int> { 0 }, out string message), Is.EqualTo(0));
            Assert.That(message, Does.Contain("LOD 1"));
            Assert.That(mesh.submeshes[0].getManagedTriangles(-1).Length, Is.EqualTo(9));
        }

        [Test]
        public void BackupPutsTrianglesAndRangesBack()
        {
            var ranges = new List<UMALodRange> { new UMALodRange(0, 9), new UMALodRange(9, 3) };
            int[] original = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 0, 1, 2 };
            UMAMeshData mesh = MeshWith((int[])original.Clone(), ranges);
            UMASlotFaceRemoval.SubmeshBackup backup = UMASlotFaceRemoval.Backup(mesh, 0);

            Assert.That(UMASlotFaceRemoval.RemoveFaces(mesh, 0, new HashSet<int> { 0, 2 }, out _), Is.EqualTo(2));
            Assert.That(mesh.submeshes[0].getManagedTriangles(-1).Length, Is.EqualTo(3));

            Assert.That(UMASlotFaceRemoval.Restore(mesh, 0, backup), Is.True);
            Assert.That(mesh.submeshes[0].getManagedTriangles(-1), Is.EqualTo(original));
            Assert.That(mesh.submeshes[0].lodRanges.Count, Is.EqualTo(2));
            Assert.That(mesh.submeshes[0].lodRanges[1].offset, Is.EqualTo(9u));
            Assert.That(mesh.submeshes[0].lodRanges[1].count, Is.EqualTo(3u));
        }

        [Test]
        public void DeleteFacesWorkflowIsRegistered()
        {
            Assert.That(VertexEditorWorkflows.Find(VertexEditorDeleteFacesWorkflow.WorkflowId),
                Is.SameAs(VertexEditorDeleteFacesWorkflow.Instance));
        }
    }
}
#endif
