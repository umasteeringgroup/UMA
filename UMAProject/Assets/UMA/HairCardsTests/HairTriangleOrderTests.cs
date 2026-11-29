#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace UMA.HairCards.Editor.Tests
{
    public sealed class HairTriangleOrderTests
    {
        private static readonly Vector3[] Directions = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        // Card k: vertices 4k..4k+3, two root vertices on a unit "scalp" around the origin, tip at 1 + length.
        // Opposite directions keep the root centroid at the origin exactly.
        private static Mesh BuildCards(float[] lengths, int[][] submeshCards, bool strandUvs = true,
            int padding = 0, IndexFormat format = IndexFormat.UInt16)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> uv0 = new List<Vector2>();
            List<Vector2> uv1 = new List<Vector2>();
            List<Color> colors = new List<Color>();
            for (int i = 0; i < padding; i++)
            {
                vertices.Add(Vector3.zero); normals.Add(Vector3.up); uv0.Add(Vector2.zero);
                uv1.Add(new Vector2(.5f, -1)); colors.Add(Color.black);
            }
            for (int card = 0; card < lengths.Length; card++)
            {
                Vector3 direction = Directions[card % Directions.Length];
                Vector3 side = Vector3.Cross(direction, Vector3.up) * .1f;
                Vector3 tip = direction * (1 + lengths[card]);
                vertices.Add(direction - side); vertices.Add(direction + side);
                vertices.Add(tip + side); vertices.Add(tip - side);
                for (int i = 0; i < 4; i++)
                {
                    normals.Add(Vector3.up);
                    uv0.Add(new Vector2(i & 1, i >> 1));
                    uv1.Add(new Vector2(i < 2 ? 0 : 1, card));
                    colors.Add(new Color(card * .1f, i * .2f, 0, 1));
                }
            }
            Mesh mesh = new Mesh { indexFormat = format };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv0);
            if (strandUvs) mesh.SetUVs(1, uv1);
            mesh.SetColors(colors);
            mesh.subMeshCount = submeshCards.Length;
            for (int s = 0; s < submeshCards.Length; s++)
            {
                List<int> triangles = new List<int>();
                foreach (int card in submeshCards[s])
                {
                    int v = padding + card * 4;
                    triangles.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
                }
                mesh.SetTriangles(triangles, s);
            }
            return mesh;
        }

        private static int[] CardOrder(Mesh mesh, int submesh, int padding = 0)
        {
            int[] triangles = mesh.GetTriangles(submesh);
            List<int> order = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int card = (triangles[i] - padding) / 4;
                Assert.That((triangles[i + 1] - padding) / 4, Is.EqualTo(card));
                Assert.That((triangles[i + 2] - padding) / 4, Is.EqualTo(card));
                if (order.Count == 0 || order[order.Count - 1] != card) order.Add(card);
            }
            return order.ToArray();
        }

        private static List<(int, int, int)> TriangleSet(Mesh mesh, int submesh)
        {
            int[] triangles = mesh.GetTriangles(submesh);
            List<(int, int, int)> set = new List<(int, int, int)>();
            for (int i = 0; i < triangles.Length; i += 3) set.Add((triangles[i], triangles[i + 1], triangles[i + 2]));
            return set.OrderBy(t => t.Item1).ThenBy(t => t.Item2).ThenBy(t => t.Item3).ToList();
        }

        [Test]
        public void SortsCardsInnerToOuterAndKeepsEachCardsTrianglesInOrder()
        {
            Mesh mesh = BuildCards(new[] { 3f, 1f, 4f, 2f }, new[] { new[] { 0, 1, 2, 3 } });
            try
            {
                int[] before = mesh.GetTriangles(0);
                Assert.That(HairTriangleOrder.ReferencePoint(mesh).magnitude, Is.LessThan(1e-6f));
                Assert.That(HairTriangleOrder.SortInnerToOuter(mesh), Is.EqualTo(1));
                Assert.That(CardOrder(mesh, 0), Is.EqualTo(new[] { 1, 3, 0, 2 }));
                int[] after = mesh.GetTriangles(0);
                int[] expected = new[] { 1, 3, 0, 2 }.SelectMany(card => before.Skip(card * 6).Take(6)).ToArray();
                Assert.That(after, Is.EqualTo(expected));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void EqualKeysKeepOriginalTriangleOrder()
        {
            // Cards 0/1 and 2/3 are mirror images with bitwise-equal keys; the submesh lists 1 before 0, 3 before 2.
            Mesh mesh = BuildCards(new[] { 2f, 2f, .5f, .5f }, new[] { new[] { 1, 0, 3, 2 } });
            try
            {
                HairTriangleOrder.SortInnerToOuter(mesh);
                Assert.That(CardOrder(mesh, 0), Is.EqualTo(new[] { 3, 2, 1, 0 }));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SortingKeepsTriangleSetsAndCountsPerSubmesh()
        {
            // Submesh 1 reuses the same vertices, like a second pass.
            Mesh mesh = BuildCards(new[] { 3f, 1f, 4f, 2f }, new[] { new[] { 0, 1, 2, 3 }, new[] { 2, 0, 3, 1 } });
            try
            {
                var set0 = TriangleSet(mesh, 0); var set1 = TriangleSet(mesh, 1);
                uint count0 = mesh.GetIndexCount(0), count1 = mesh.GetIndexCount(1);
                Assert.That(HairTriangleOrder.SortInnerToOuter(mesh, new[] { 0, 1 }), Is.EqualTo(2));
                Assert.That(mesh.subMeshCount, Is.EqualTo(2));
                Assert.That(mesh.GetIndexCount(0), Is.EqualTo(count0));
                Assert.That(mesh.GetIndexCount(1), Is.EqualTo(count1));
                Assert.That(TriangleSet(mesh, 0), Is.EqualTo(set0));
                Assert.That(TriangleSet(mesh, 1), Is.EqualTo(set1));
                Assert.That(CardOrder(mesh, 0), Is.EqualTo(new[] { 1, 3, 0, 2 }));
                Assert.That(CardOrder(mesh, 1), Is.EqualTo(new[] { 1, 3, 0, 2 }));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SortingLeavesVertexStreamsUnchanged()
        {
            Mesh mesh = BuildCards(new[] { 3f, 1f, 4f, 2f }, new[] { new[] { 0, 1, 2, 3 } });
            try
            {
                Vector3[] vertices = mesh.vertices; Vector3[] normals = mesh.normals; Color[] colors = mesh.colors;
                List<Vector2> uv0 = new List<Vector2>(), uv1 = new List<Vector2>();
                mesh.GetUVs(0, uv0); mesh.GetUVs(1, uv1);
                int vertexCount = mesh.vertexCount; IndexFormat format = mesh.indexFormat;
                HairTriangleOrder.SortInnerToOuter(mesh);
                List<Vector2> afterUv0 = new List<Vector2>(), afterUv1 = new List<Vector2>();
                mesh.GetUVs(0, afterUv0); mesh.GetUVs(1, afterUv1);
                Assert.That(mesh.vertexCount, Is.EqualTo(vertexCount));
                Assert.That(mesh.indexFormat, Is.EqualTo(format));
                Assert.That(mesh.vertices, Is.EqualTo(vertices));
                Assert.That(mesh.normals, Is.EqualTo(normals));
                Assert.That(mesh.colors, Is.EqualTo(colors));
                Assert.That(afterUv0, Is.EqualTo(uv0));
                Assert.That(afterUv1, Is.EqualTo(uv1));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SortingIsDeterministicAndIdempotent()
        {
            float[] lengths = { 3f, 1f, 4f, 2f, 1.5f, 1.5f, .25f, 5f };
            int[][] cards = { new[] { 5, 2, 7, 0, 4, 1, 6, 3 } };
            Mesh first = BuildCards(lengths, cards), second = BuildCards(lengths, cards);
            try
            {
                HairTriangleOrder.SortInnerToOuter(first);
                HairTriangleOrder.SortInnerToOuter(second);
                int[] sorted = first.GetTriangles(0);
                Assert.That(second.GetTriangles(0), Is.EqualTo(sorted));
                Assert.That(HairTriangleOrder.SortInnerToOuter(first), Is.Zero);
                Assert.That(first.GetTriangles(0), Is.EqualTo(sorted));
            }
            finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); }
        }

        [Test]
        public void UnselectedSubmeshIsUntouched()
        {
            Mesh mesh = BuildCards(new[] { 3f, 1f, 4f, 2f }, new[] { new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 } });
            try
            {
                int[] before = mesh.GetTriangles(0);
                Assert.That(HairTriangleOrder.SortInnerToOuter(mesh, new[] { 1 }), Is.EqualTo(1));
                Assert.That(mesh.GetTriangles(0), Is.EqualTo(before));
                Assert.That(CardOrder(mesh, 1), Is.EqualTo(new[] { 1, 3, 0, 2 }));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void MissingStrandUvsFallBackToBoundsCentre()
        {
            // No UV1: the reference is the bounds centre (x = 3.5), so the middle cards come first.
            Mesh mesh = new Mesh();
            float[] centres = { 0, 7, 3.5f, 5 };
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            for (int card = 0; card < centres.Length; card++)
            {
                int v = vertices.Count;
                vertices.Add(new Vector3(centres[card] - .1f, 0, -.1f)); vertices.Add(new Vector3(centres[card] + .1f, 0, -.1f));
                vertices.Add(new Vector3(centres[card] + .1f, 0, .1f)); vertices.Add(new Vector3(centres[card] - .1f, 0, .1f));
                triangles.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
            }
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            try
            {
                Vector3 centre = mesh.bounds.center;
                Assert.That(Vector3.Distance(HairTriangleOrder.ReferencePoint(mesh), centre), Is.LessThan(1e-5f));
                HairTriangleOrder.SortInnerToOuter(mesh);
                int[] order = CardOrder(mesh, 0);
                Assert.That(order.Take(2), Is.EqualTo(new[] { 2, 3 }));
                Assert.That(order.Skip(2).OrderBy(c => c), Is.EqualTo(new[] { 0, 1 }));

                // UV1 present but without roots also falls back.
                mesh.SetUVs(1, Enumerable.Repeat(new Vector2(.5f, 0), vertices.Count).ToList());
                Assert.That(Vector3.Distance(HairTriangleOrder.ReferencePoint(mesh), centre), Is.LessThan(1e-5f));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SortsThirtyTwoBitIndicesAboveSixtyFiveThousandVertices()
        {
            const int padding = 66000;
            Mesh mesh = BuildCards(new[] { 3f, 1f, 4f, 2f }, new[] { new[] { 0, 1, 2, 3 } }, padding: padding,
                format: IndexFormat.UInt32);
            try
            {
                int vertexCount = mesh.vertexCount;
                var set = TriangleSet(mesh, 0);
                Assert.That(HairTriangleOrder.SortInnerToOuter(mesh), Is.EqualTo(1));
                Assert.That(mesh.indexFormat, Is.EqualTo(IndexFormat.UInt32));
                Assert.That(mesh.vertexCount, Is.EqualTo(vertexCount));
                Assert.That(TriangleSet(mesh, 0), Is.EqualTo(set));
                Assert.That(CardOrder(mesh, 0, padding), Is.EqualTo(new[] { 1, 3, 0, 2 }));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void BakeSortsOnlyBlendedSubmeshes()
        {
            Shader shader = Shader.Find("Hidden/InternalErrorShader");
            Material cutout = new Material(shader) { renderQueue = (int)RenderQueue.AlphaTest };
            Material blended = new Material(shader) { renderQueue = (int)RenderQueue.Transparent };
            int[][] cards = { new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 } };
            using HairCardMeshBuildResult build = new HairCardMeshBuildResult { mesh = BuildCards(new[] { 3f, 1f, 4f, 2f }, cards) };
            try
            {
                build.materials.Add(cutout); build.materials.Add(blended); build.materials.Add(null);
                int[] cutoutBefore = build.mesh.GetTriangles(0), nullBefore = build.mesh.GetTriangles(2);
                Assert.That(HairBakePipeline.SortBlendedCards(build), Is.EqualTo(1));
                Assert.That(build.mesh.GetTriangles(0), Is.EqualTo(cutoutBefore));
                Assert.That(build.mesh.GetTriangles(2), Is.EqualTo(nullBefore));
                Assert.That(CardOrder(build.mesh, 1), Is.EqualTo(new[] { 1, 3, 0, 2 }));
            }
            finally { Object.DestroyImmediate(cutout); Object.DestroyImmediate(blended); }
        }
    }
}
#endif
