//Adapted to Jobs/Burst by Kenamis
/* 
 * The following code was adapted from: https://schemingdeveloper.com
 *
 * Visit our game studio website: http://stopthegnomes.com
 *
 * License: You may use this code however you see fit, as long as you include this notice
 *          without any modifications.
 *
 *          You may not publish a paid asset on Unity store if its main function is based on
 *          the following code, but you may publish a paid asset that uses this code.
 *
 *          If you intend to use this in a Unity store asset or a commercial project, it would
 *          be appreciated, but not required, if you let me know with a link to the asset. If I
 *          don't get back to you just go ahead and use it anyway!
 */
namespace UMA
{
#if UMA_BURSTCOMPILE
    using Unity.Collections;
    using Unity.Mathematics;
    using Unity.Jobs;
    using Unity.Burst;
    using UnityEngine;

    public static class MeshUtilities
    {
        public static JobHandle BakeOneFramePositionBlendShape(NativeArray<Vector3> vertices, NativeArray<Vector3> deltaVertices, float weight, JobHandle dependsOn = default)
        {
            var job = new BakeBlendShape
            {
                weight = weight,
                vertices = vertices,
                deltaVertices = deltaVertices
            };

            return job.Schedule(vertices.Length, 32, dependsOn);
        }

        public struct BakeBlendShape : IJobParallelFor
        {
            public float weight;
            public NativeArray<Vector3> vertices;
            [ReadOnly][DeallocateOnJobCompletion] public NativeArray<Vector3> deltaVertices;

            public void Execute(int index)
            {
                vertices[index] += (deltaVertices[index] * weight);
            }
        }

        /// <summary>
        /// Recalculates the normals of a mesh and writes them back. A convenience wrapper that copies the mesh
        /// arrays; code that already holds the data should call the NativeArray overload, which also returns
        /// the tangents.
        /// </summary>
        public static void RecalculateNormalsTangentsJobified(this Mesh mesh, float angle)
        {
            int vertexCount = mesh.vertexCount;
            Vector3[] meshNormals = mesh.normals;
            Vector2[] meshUVs = mesh.uv;
            Vector4[] meshTangents = mesh.tangents;

            NativeArray<Vector3> vertices = new NativeArray<Vector3>(mesh.vertices, Allocator.TempJob);
            NativeArray<Vector3> normals = meshNormals.Length == vertexCount ? new NativeArray<Vector3>(meshNormals, Allocator.TempJob) : new NativeArray<Vector3>(vertexCount, Allocator.TempJob);
            NativeArray<Vector2> uvs = meshUVs.Length == vertexCount ? new NativeArray<Vector2>(meshUVs, Allocator.TempJob) : new NativeArray<Vector2>(vertexCount, Allocator.TempJob);
            NativeArray<Vector4> tangents = meshTangents.Length == vertexCount ? new NativeArray<Vector4>(meshTangents, Allocator.TempJob) : new NativeArray<Vector4>(vertexCount, Allocator.TempJob);
            NativeArray<int> triangles = new NativeArray<int>(mesh.triangles, Allocator.TempJob);
            try
            {
                RecalculateNormalsTangentsJobified(vertices, normals, uvs, tangents, triangles, angle).Complete();
                mesh.SetNormals(normals);
            }
            finally
            {
                vertices.Dispose();
                normals.Dispose();
                uvs.Dispose();
                tangents.Dispose();
                triangles.Dispose();
            }
        }

        /// <summary>
        /// Schedules the recalculation of normals and tangents and returns the handle to complete.
        ///
        /// Vertices at the same position (to 1 / Tolerance) are smoothed together where their faces are within
        /// <paramref name="angle"/> degrees of each other, so seams between split vertices stay closed. The same
        /// input always gives the same output.
        ///
        /// <paramref name="normals"/> and <paramref name="tangents"/> are written; a vertex that no triangle uses
        /// keeps the normal it had. All five arrays must have one element per vertex (three per triangle for
        /// <paramref name="triangles"/>) and stay allocated until the handle has completed.
        /// </summary>
        public static JobHandle RecalculateNormalsTangentsJobified(NativeArray<Vector3> vertices, NativeArray<Vector3> normals, NativeArray<Vector2> uvs, NativeArray<Vector4> tangents, NativeArray<int> triangles, float angle, JobHandle dependsOn = default)
        {
            return ScheduleNormalsAndTangents(vertices, normals, uvs, tangents, triangles, angle, dependsOn, default);
        }

        internal static JobHandle ScheduleNormalsAndTangents(NativeArray<Vector3> vertices, NativeArray<Vector3> normals,
            NativeArray<Vector2> uvs, NativeArray<Vector4> tangents, NativeArray<int> triangles, float angle,
            JobHandle dependsOn, NativeArray<int> vertexTriangles)
        {
            int triangleCount = triangles.Length / 3;
            int cornerCount = triangleCount * 3;

            NativeArray<float3> triNormals = new NativeArray<float3>(triangleCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            // One entry per triangle corner; see RecalculateNormalsFirstJob.
            NativeArray<ulong> corners = new NativeArray<ulong>(cornerCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            NativeArray<ulong> sortScratch = new NativeArray<ulong>(cornerCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);

            var normalsFirstJob = new RecalculateNormalsFirstJob
            {
                triangles = triangles,
                vertices = vertices,
                triNormals = triNormals,
                corners = corners
            };
            var normalsFirstHandle = normalsFirstJob.Schedule(triangleCount, 64, dependsOn);

            var normalsSecondJob = new RecalculateNormalsSecondJob
            {
                corners = corners,
                scratch = sortScratch
            };
            var normalsSecondHandle = normalsSecondJob.Schedule(normalsFirstHandle);

            var normalsLastJob = new RecalculateNormalsLastJob
            {
                corners = corners,
                triangles = triangles,
                triNormals = triNormals,
                normals = normals,
                cosineThreshold = math.cos(angle * Mathf.Deg2Rad)
            };
            var normalsLastHandle = normalsLastJob.Schedule(cornerCount, 256, normalsSecondHandle);

            if (!tangents.IsCreated)
            {
                if (vertexTriangles.IsCreated) vertexTriangles.Dispose();
                return normalsLastHandle;
            }

            // Gather tangent sums alongside the normal sort and smoothing. The last pass needs both.
            var tan1 = new NativeArray<Vector3>(vertices.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var tan2 = new NativeArray<Vector3>(vertices.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var tangentSums = ScheduleTangentSums(vertices, uvs, triangles, tan1, tan2, vertexTriangles, dependsOn);
            var tangentsLastJob = new RecalculateTangentsLastJob
            {
                normals = normals,
                tan1 = tan1,
                tan2 = tan2,
                tangents = tangents
            };

            return tangentsLastJob.Schedule(uvs.Length, 32, JobHandle.CombineDependencies(normalsLastHandle, tangentSums));
        }

        // Change this if you require a different precision.
        private const int Tolerance = 100000;
        // Magic FNV values. Do not change these.
        private const long FNV32Init = 0x811c9dc5;
        private const long FNV32Prime = 0x01000193;

        public static int Vector3Hash(Vector3 vector)
        {
            long rv = FNV32Init;
            rv ^= (long)math.round(vector.x * Tolerance);
            rv *= FNV32Prime;
            rv ^= (long)math.round(vector.y * Tolerance);
            rv *= FNV32Prime;
            rv ^= (long)math.round(vector.z * Tolerance);
            rv *= FNV32Prime;

            return rv.GetHashCode();
        }

        // Works out the face normal of each triangle, and one sort key per triangle corner: the hash of the
        // corner's position in the high 32 bits and the corner's index (triangle * 3 + corner) in the low 32.
        [BurstCompile(CompileSynchronously = true)]
        public struct RecalculateNormalsFirstJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<int> triangles;
            [ReadOnly] public NativeArray<Vector3> vertices;
            [WriteOnly] public NativeArray<float3> triNormals;
            // Each triangle writes its own three corners.
            [WriteOnly][NativeDisableParallelForRestriction] public NativeArray<ulong> corners;

            public void Execute(int triIndex)
            {
                int corner = triIndex * 3;
                Vector3 v0 = vertices[triangles[corner]];
                Vector3 v1 = vertices[triangles[corner + 1]];
                Vector3 v2 = vertices[triangles[corner + 2]];

                float3 p1 = v1 - v0;
                float3 p2 = v2 - v0;
                float3 normal = math.cross(p1, p2);
                float magnitude = math.length(normal);
                if (magnitude > 0)
                {
                    normal /= magnitude;
                }

                triNormals[triIndex] = normal;

                corners[corner] = ((ulong)(uint)Vector3Hash(v0) << 32) | (uint)corner;
                corners[corner + 1] = ((ulong)(uint)Vector3Hash(v1) << 32) | (uint)(corner + 1);
                corners[corner + 2] = ((ulong)(uint)Vector3Hash(v2) << 32) | (uint)(corner + 2);
            }
        }

        // Sorts the corners by position hash, so that all corners at one position lie next to each other. A radix
        // sort on the hash, one byte at a time: it keeps the corners of one position in corner order, which is
        // what makes the result the same on every run.
        [BurstCompile(CompileSynchronously = true, DisableSafetyChecks = true)]
        public struct RecalculateNormalsSecondJob : IJob
        {
            public NativeArray<ulong> corners;
            [DeallocateOnJobCompletion] public NativeArray<ulong> scratch;

            public void Execute()
            {
                const int Passes = 4;
                const int Buckets = 256;
                int count = corners.Length;

                var offsets = new NativeArray<int>(Passes * Buckets, Allocator.Temp);
                for (int i = 0; i < count; i++)
                {
                    ulong key = corners[i];
                    offsets[(int)((key >> 32) & 0xFF)]++;
                    offsets[Buckets + (int)((key >> 40) & 0xFF)]++;
                    offsets[2 * Buckets + (int)((key >> 48) & 0xFF)]++;
                    offsets[3 * Buckets + (int)((key >> 56) & 0xFF)]++;
                }
                for (int pass = 0; pass < Passes; pass++)
                {
                    int sum = 0;
                    for (int bucket = 0; bucket < Buckets; bucket++)
                    {
                        int size = offsets[pass * Buckets + bucket];
                        offsets[pass * Buckets + bucket] = sum;
                        sum += size;
                    }
                }

                // An even number of passes, so the sorted corners end up back in 'corners'.
                NativeArray<ulong> source = corners;
                NativeArray<ulong> target = scratch;
                for (int pass = 0; pass < Passes; pass++)
                {
                    int shift = 32 + pass * 8;
                    int first = pass * Buckets;
                    for (int i = 0; i < count; i++)
                    {
                        ulong key = source[i];
                        int bucket = first + (int)((key >> shift) & 0xFF);
                        target[offsets[bucket]++] = key;
                    }
                    NativeArray<ulong> swap = source;
                    source = target;
                    target = swap;
                }
                offsets.Dispose();
            }
        }

        // Smooths the normals of one position at a time. Every index is visited, and the one that starts a run
        // of corners with the same position hash handles the whole run, so each position is done exactly once.
        [BurstCompile(CompileSynchronously = true)]
        public struct RecalculateNormalsLastJob : IJobParallelFor
        {
            [ReadOnly][DeallocateOnJobCompletion] public NativeArray<ulong> corners;
            [ReadOnly] public NativeArray<int> triangles;
            [ReadOnly][DeallocateOnJobCompletion] public NativeArray<float3> triNormals;
            // Two positions never share a vertex, so no two runs write the same element.
            [NativeDisableParallelForRestriction] public NativeArray<Vector3> normals;
            public float cosineThreshold;

            public void Execute(int index)
            {
                uint hash = (uint)(corners[index] >> 32);
                if (index > 0 && (uint)(corners[index - 1] >> 32) == hash)
                {
                    return; // inside a run that an earlier index handles
                }
                int end = index + 1;
                while (end < corners.Length && (uint)(corners[end] >> 32) == hash)
                {
                    end++;
                }

                for (int lhs = index; lhs < end; lhs++)
                {
                    int lhsCorner = (int)(uint)corners[lhs];
                    int vertex = triangles[lhsCorner];

                    // A vertex has one corner in the run for each of its triangles. Do it once, from its first
                    // triangle: where the triangles of one vertex meet at more than the angle, that is the
                    // triangle the faces of the other vertices are compared with. (The hash map this replaced
                    // left that to chance, and mostly landed on the first triangle.)
                    bool firstCornerOfVertex = true;
                    for (int earlier = index; earlier < lhs; earlier++)
                    {
                        if (triangles[(int)(uint)corners[earlier]] == vertex)
                        {
                            firstCornerOfVertex = false;
                            break;
                        }
                    }
                    if (!firstCornerOfVertex)
                    {
                        continue;
                    }

                    float3 lhsNormal = triNormals[lhsCorner / 3];
                    float3 sum = float3.zero;
                    for (int rhs = index; rhs < end; rhs++)
                    {
                        int rhsCorner = (int)(uint)corners[rhs];
                        float3 rhsNormal = triNormals[rhsCorner / 3];
                        // The vertex's own triangles always count. Those of another vertex at this position
                        // count when the faces are within the angle: the dot product is its cosine, and a
                        // larger cosine means a smaller angle.
                        if (triangles[rhsCorner] == vertex || math.dot(lhsNormal, rhsNormal) >= cosineThreshold)
                        {
                            sum += rhsNormal;
                        }
                    }

                    float length = math.length(sum);
                    normals[vertex] = length > 1e-5f ? (Vector3)(sum / length) : Vector3.zero;
                }
            }
        }

        // The first vertexCount + 1 entries delimit ranges in the same array. Each range lists
        // one triangle per incident corner of that vertex, in source triangle order.
        [BurstCompile(CompileSynchronously = true)]
        private struct BuildVertexTrianglesJob : IJob
        {
            [ReadOnly] public NativeArray<int> triangles;
            public int vertexCount;
            public NativeArray<int> vertexTriangles;

            public void Execute()
            {
                int cornerCount = triangles.Length / 3 * 3;
                for (int corner = 0; corner < cornerCount; corner++)
                    vertexTriangles[triangles[corner]]++;

                int end = vertexCount + 1;
                for (int vertex = 0; vertex < vertexCount; vertex++)
                {
                    end += vertexTriangles[vertex];
                    vertexTriangles[vertex] = end;
                }
                vertexTriangles[vertexCount] = end;
                // Filling backwards turns the end offsets into start offsets and preserves addition order.
                for (int corner = cornerCount - 1; corner >= 0; corner--)
                {
                    int vertex = triangles[corner];
                    int slot = vertexTriangles[vertex] - 1;
                    vertexTriangles[vertex] = slot;
                    vertexTriangles[slot] = corner / 3;
                }
            }
        }

        internal static int[] BuildVertexTriangles(NativeArray<int> triangles, int vertexCount)
        {
            using var lookup = new NativeArray<int>(vertexCount + 1 + triangles.Length, Allocator.TempJob);
            new BuildVertexTrianglesJob { triangles = triangles, vertexCount = vertexCount, vertexTriangles = lookup }.Run();
            return lookup.ToArray();
        }

        private struct TriangleDirections
        {
            public Vector3 tangent;
            public Vector3 bitangent;

            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            public static TriangleDirections Calculate(Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
            {
                Vector3 edge1 = b - a, edge2 = c - a;
                Vector2 uv1 = uvB - uvA, uv2 = uvC - uvA;
                float determinant = uv1.x * uv2.y - uv2.x * uv1.y;
                float r = determinant == 0f ? 0f : 1f / determinant;
                return new TriangleDirections
                {
                    tangent = (uv2.y * edge1 - uv1.y * edge2) * r,
                    bitangent = (uv1.x * edge2 - uv2.x * edge1) * r
                };
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct CalculateTriangleDirectionsJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<int> triangles;
            [ReadOnly] public NativeArray<Vector3> vertices;
            [ReadOnly] public NativeArray<Vector2> uvs;
            [WriteOnly] public NativeArray<TriangleDirections> directions;

            public void Execute(int triangle)
            {
                int corner = triangle * 3;
                int a = triangles[corner], b = triangles[corner + 1], c = triangles[corner + 2];
                directions[triangle] = TriangleDirections.Calculate(vertices[a], vertices[b], vertices[c], uvs[a], uvs[b], uvs[c]);
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct GatherVertexTangentsJob : IJobParallelFor
        {
            [ReadOnly][DeallocateOnJobCompletion] public NativeArray<int> vertexTriangles;
            [ReadOnly][DeallocateOnJobCompletion] public NativeArray<TriangleDirections> directions;
            [WriteOnly] public NativeArray<Vector3> tan1;
            [WriteOnly] public NativeArray<Vector3> tan2;

            public void Execute(int vertex)
            {
                Vector3 tangent = Vector3.zero, bitangent = Vector3.zero;
                int end = vertexTriangles[vertex + 1];
                for (int i = vertexTriangles[vertex]; i < end; i++)
                {
                    var face = directions[vertexTriangles[i]];
                    tangent += face.tangent;
                    bitangent += face.bitangent;
                }
                tan1[vertex] = tangent;
                tan2[vertex] = bitangent;
            }
        }

        private static JobHandle ScheduleTangentSums(NativeArray<Vector3> vertices, NativeArray<Vector2> uvs,
            NativeArray<int> triangles, NativeArray<Vector3> tan1, NativeArray<Vector3> tan2,
            NativeArray<int> vertexTriangles, JobHandle dependsOn)
        {
            int triangleCount = triangles.Length / 3;
            var directions = new NativeArray<TriangleDirections>(triangleCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var ready = new CalculateTriangleDirectionsJob
            {
                triangles = triangles, vertices = vertices, uvs = uvs, directions = directions
            }.Schedule(triangleCount, 64, dependsOn);

            // A lookup handed in (see BuildVertexTriangles) is freed by the gather job, like one built here.
            NativeArray<int> lookup = vertexTriangles;
            if (!lookup.IsCreated)
            {
                // Raw-array callers can supply indices produced by their incoming job.
                lookup = new NativeArray<int>(vertices.Length + 1 + triangles.Length, Allocator.TempJob);
                var built = new BuildVertexTrianglesJob
                {
                    triangles = triangles, vertexCount = vertices.Length, vertexTriangles = lookup
                }.Schedule(dependsOn);
                ready = JobHandle.CombineDependencies(ready, built);
            }

            return new GatherVertexTangentsJob
            {
                vertexTriangles = lookup, directions = directions, tan1 = tan1, tan2 = tan2
            }.Schedule(vertices.Length, 64, ready);
        }

        // Public single-job API for callers that accumulate into existing sums.
        [BurstCompile(CompileSynchronously = true)]
        public struct RecalculateTangentsFirstJob : IJob
        {
            [ReadOnly] public NativeArray<int> triangles;
            [ReadOnly] public NativeArray<Vector3> vertices;
            [ReadOnly] public NativeArray<Vector2> uvs;
            public NativeArray<Vector3> tan1;
            public NativeArray<Vector3> tan2;

            public void Execute()
            {
                for (int triangle = 0; triangle < triangles.Length / 3; triangle++)
                {
                    int corner = triangle * 3;
                    int i1 = triangles[corner], i2 = triangles[corner + 1], i3 = triangles[corner + 2];
                    var face = TriangleDirections.Calculate(vertices[i1], vertices[i2], vertices[i3], uvs[i1], uvs[i2], uvs[i3]);
                    tan1[i1] += face.tangent;
                    tan1[i2] += face.tangent;
                    tan1[i3] += face.tangent;
                    tan2[i1] += face.bitangent;
                    tan2[i2] += face.bitangent;
                    tan2[i3] += face.bitangent;
                }
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        public struct RecalculateTangentsLastJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Vector3> normals;
            [ReadOnly][DeallocateOnJobCompletion] public NativeArray<Vector3> tan1;
            [ReadOnly][DeallocateOnJobCompletion] public NativeArray<Vector3> tan2;
            public NativeArray<Vector4> tangents;

            public void Execute(int index)
            {
                Vector3 n = normals[index];
                Vector3 t = tan1[index];

                Vector3.OrthoNormalize(ref n, ref t);
                Vector4 tangent = new Vector4();
                tangent.x = t.x;
                tangent.y = t.y;
                tangent.z = t.z;
                tangent.w = (math.dot(math.cross(n, t), tan2[index]) < 0.0f) ? -1.0f : 1.0f;

                tangents[index] = tangent;
            }
        }
    }
#endif
}
