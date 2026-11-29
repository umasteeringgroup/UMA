using System;
using System.Collections.Generic;
using UnityEngine;

namespace UMA.HairCards
{
    /// <summary>
    /// Reorders alpha-blended card triangles so cards nearest the head draw first. Blended cards do not
    /// write a reliable depth, so draw order decides which card ends up on top.
    /// </summary>
    public static class HairTriangleOrder
    {
        // UV1.x is normalized root-to-tip length; roots are written as exactly 0.
        private const float RootEpsilon = 1e-4f;

        /// <summary>Head reference: centroid of card roots (UV1.x == 0), else the mesh bounds centre.</summary>
        public static Vector3 ReferencePoint(Mesh mesh)
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            List<Vector3> vertices = new List<Vector3>(mesh.vertexCount);
            mesh.GetVertices(vertices);
            return ReferencePoint(mesh, vertices);
        }

        /// <summary>Sorts every triangle submesh. Returns how many submeshes changed order.</summary>
        public static int SortInnerToOuter(Mesh mesh)
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            int[] all = new int[mesh.subMeshCount];
            for (int i = 0; i < all.Length; i++) all[i] = i;
            return SortInnerToOuter(mesh, all);
        }

        /// <summary>
        /// Sorts the cards (connected triangle islands) of the given submeshes ascending by mean vertex distance
        /// from <see cref="ReferencePoint(Mesh)"/>, ties kept in original order. Only index order within each
        /// submesh changes. Returns how many submeshes changed order.
        /// </summary>
        public static int SortInnerToOuter(Mesh mesh, IReadOnlyList<int> submeshes)
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            int vertexCount = mesh.vertexCount;
            if (submeshes == null || submeshes.Count == 0 || vertexCount == 0) return 0;

            Scratch scratch = null;
            bool[] seen = new bool[mesh.subMeshCount];
            int changed = 0;
            for (int i = 0; i < submeshes.Count; i++)
            {
                int submesh = submeshes[i];
                if (submesh < 0 || submesh >= seen.Length || seen[submesh]) continue;
                seen[submesh] = true;
                if (mesh.GetTopology(submesh) != MeshTopology.Triangles) continue;
                int[] indices = mesh.GetIndices(submesh, false);
                if (indices.Length < 6) continue;
                int baseVertex = (int)mesh.GetBaseVertex(submesh);
                if (scratch == null)
                {
                    List<Vector3> vertices = new List<Vector3>(vertexCount);
                    mesh.GetVertices(vertices);
                    scratch = new Scratch(vertices, ReferencePoint(mesh, vertices));
                }
                if (!SortIndices(indices, baseVertex, scratch)) continue;
                // Keep the existing bounds: vertices did not move.
                mesh.SetIndices(indices, MeshTopology.Triangles, submesh, false, baseVertex);
                changed++;
            }
            return changed;
        }

        private static Vector3 ReferencePoint(Mesh mesh, List<Vector3> vertices)
        {
            List<Vector2> strand = new List<Vector2>(vertices.Count);
            mesh.GetUVs(1, strand);
            if (strand.Count == vertices.Count)
            {
                double x = 0, y = 0, z = 0;
                int roots = 0;
                for (int v = 0; v < vertices.Count; v++)
                {
                    if (Mathf.Abs(strand[v].x) > RootEpsilon) continue;
                    x += vertices[v].x; y += vertices[v].y; z += vertices[v].z;
                    roots++;
                }
                if (roots > 0) return new Vector3((float)(x / roots), (float)(y / roots), (float)(z / roots));
            }
            return mesh.bounds.center;
        }

        private sealed class Scratch
        {
            public readonly float[] distance;
            public readonly int[] parent;
            public readonly int[] island;

            public Scratch(List<Vector3> vertices, Vector3 reference)
            {
                distance = new float[vertices.Count];
                for (int v = 0; v < distance.Length; v++) distance[v] = Vector3.Distance(vertices[v], reference);
                parent = new int[vertices.Count];
                island = new int[vertices.Count];
            }
        }

        private static int Find(int[] parent, int v)
        {
            while (parent[v] != v)
            {
                parent[v] = parent[parent[v]];
                v = parent[v];
            }
            return v;
        }

        private static void Union(int[] parent, int a, int b)
        {
            a = Find(parent, a);
            b = Find(parent, b);
            if (a == b) return;
            // Lower index wins so the result does not depend on union order.
            if (a < b) parent[b] = a;
            else parent[a] = b;
        }

        private static void Touch(int[] parent, int v)
        {
            if (parent[v] < 0) parent[v] = v;
        }

        // Rewrites indices in place; returns false when the order is already inner-to-outer.
        private static bool SortIndices(int[] indices, int baseVertex, Scratch scratch)
        {
            int vertexCount = scratch.parent.Length;
            int triangleCount = indices.Length / 3;
            for (int i = 0; i < triangleCount * 3; i++)
            {
                int v = indices[i] + baseVertex;
                if ((uint)v >= (uint)vertexCount) return false;
            }

            // Islands by shared vertex index. Cards never share vertices, so each island is one card.
            int[] parent = scratch.parent;
            Array.Fill(parent, -1);
            for (int t = 0; t < triangleCount; t++)
            {
                int a = indices[t * 3] + baseVertex, b = indices[t * 3 + 1] + baseVertex, c = indices[t * 3 + 2] + baseVertex;
                Touch(parent, a); Touch(parent, b); Touch(parent, c);
                Union(parent, a, b);
                Union(parent, a, c);
            }

            // Island ids by first appearance, so equal keys keep the original card order.
            int[] islandOfRoot = scratch.island;
            Array.Fill(islandOfRoot, -1);
            int[] triangleIsland = new int[triangleCount];
            int islandCount = 0;
            for (int t = 0; t < triangleCount; t++)
            {
                int root = Find(parent, indices[t * 3] + baseVertex);
                if (islandOfRoot[root] < 0) islandOfRoot[root] = islandCount++;
                triangleIsland[t] = islandOfRoot[root];
            }
            if (islandCount < 2) return false;

            // Each referenced vertex counts once, however many triangles use it.
            double[] sums = new double[islandCount];
            int[] counts = new int[islandCount];
            for (int v = 0; v < vertexCount; v++)
            {
                if (parent[v] < 0) continue;
                int id = islandOfRoot[Find(parent, v)];
                sums[id] += scratch.distance[v];
                counts[id]++;
            }
            double[] keys = new double[islandCount];
            int[] order = new int[islandCount];
            for (int i = 0; i < islandCount; i++)
            {
                keys[i] = sums[i] / counts[i];
                order[i] = i;
            }
            Array.Sort(order, (x, y) =>
            {
                int compare = keys[x].CompareTo(keys[y]);
                return compare != 0 ? compare : x.CompareTo(y);
            });

            int[] start = new int[islandCount];
            for (int t = 0; t < triangleCount; t++) start[triangleIsland[t]]++;
            int running = 0;
            for (int i = 0; i < islandCount; i++)
            {
                int id = order[i];
                int size = start[id];
                start[id] = running;
                running += size;
            }

            int[] sorted = new int[triangleCount * 3];
            bool moved = false;
            for (int t = 0; t < triangleCount; t++)
            {
                int target = start[triangleIsland[t]]++;
                if (target != t) moved = true;
                sorted[target * 3] = indices[t * 3];
                sorted[target * 3 + 1] = indices[t * 3 + 1];
                sorted[target * 3 + 2] = indices[t * 3 + 2];
            }
            if (!moved) return false;
            Array.Copy(sorted, indices, sorted.Length);
            return true;
        }
    }
}
