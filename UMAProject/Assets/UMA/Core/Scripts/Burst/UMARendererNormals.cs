#if UMA_BURSTCOMPILE
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace UMA
{
    /// <summary>
    /// Rebuilds shading from the current signed blendshape weights. The jobs still smooth the deformed
    /// positions, including vertices split at seams.
    ///
    /// Each readable mesh keeps only what it cannot give back cheaply: the triangles around each vertex (for
    /// the tangent sums) and the nonzero position offsets of the blendshape frames used so far. Both are 16-bit
    /// when the mesh is small enough. Positions, normals, UVs and indices are read from the mesh on every call;
    /// the content fingerprint checked first proves they are the ones the cache was built from.
    /// </summary>
    [BurstCompile]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal static unsafe class UMARendererNormals
    {
        // The nonzero offsets of one blendshape frame. Vertex numbers are 16-bit when the mesh has 65,536
        // vertices or fewer, otherwise 32-bit; exactly one of the two arrays is set.
        private sealed class Frame
        {
            public ulong content;
            public ushort[] vertices16;
            public int[] vertices32;
            public Vector3[] offsets;
        }

        private struct WeightedFrame
        {
            public Frame frame;
            public float weight;
        }

        // Everything retained between calls is managed. Replacing or collecting a mesh releases it without a
        // finalizer, outstanding jobs or persistent native allocations.
        private sealed class State
        {
            public readonly int vertexCount;
            public readonly bool hasUVs;
            public readonly int triangleIndexCount;
            // The triangles around each vertex, in source order: vertex v's are ids[starts[v] .. starts[v + 1]).
            // Triangle numbers are 16-bit when the mesh has 65,536 triangles or fewer. Null without UVs.
            public readonly int[] starts;
            public readonly ushort[] ids16;
            public readonly int[] ids32;
            public readonly Frame[][] frames;
            public readonly List<WeightedFrame> active = new List<WeightedFrame>();
            public ulong inputs;
            public ulong content;
            public bool hasResult;

            public State(Mesh mesh)
            {
                vertexCount = mesh.vertexCount;
                hasUVs = mesh.HasVertexAttribute(VertexAttribute.TexCoord0);
                frames = new Frame[mesh.blendShapeCount][];

                using var read = Mesh.AcquireReadOnlyMeshData(mesh);
                using var indices = ReadTriangles(read[0]);
                triangleIndexCount = indices.Length;
                if (!hasUVs) return;

                int[] lookup = MeshUtilities.BuildVertexTriangles(indices, vertexCount);
                // BuildVertexTriangles gives vertexCount + 1 starts followed by the triangle numbers, with
                // starts counted from the beginning of the whole array. Keep the starts as they are.
                starts = new int[vertexCount + 1];
                System.Array.Copy(lookup, starts, vertexCount + 1);
                int idCount = lookup.Length - (vertexCount + 1);
                if (indices.Length / 3 <= 65536)
                {
                    ids16 = new ushort[idCount];
                    fixed (int* source = lookup)
                    fixed (ushort* target = ids16)
                    {
                        if (idCount > 0) NarrowIds(source + vertexCount + 1, target, idCount);
                    }
                }
                else
                {
                    ids32 = new int[idCount];
                    System.Array.Copy(lookup, vertexCount + 1, ids32, 0, idCount);
                }
            }

            // The lookup in the layout the tangent job reads (see MeshUtilities.BuildVertexTriangles).
            public NativeArray<int> ExpandLookup()
            {
                var lookup = new NativeArray<int>(starts.Length + (ids16 != null ? ids16.Length : ids32.Length), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                NativeArray<int>.Copy(starts, 0, lookup, 0, starts.Length);
                int* target = (int*)NativeArrayUnsafeUtility.GetUnsafePtr(lookup) + starts.Length;
                if (ids16 != null)
                {
                    fixed (ushort* source = ids16)
                    {
                        if (ids16.Length > 0) WidenIds(source, target, ids16.Length);
                    }
                }
                else if (ids32.Length > 0)
                {
                    NativeArray<int>.Copy(ids32, 0, lookup, starts.Length, ids32.Length);
                }
                return lookup;
            }

            public ulong ReadWeights(Mesh mesh, SkinnedMeshRenderer renderer, string prefix, float angle)
            {
                active.Clear();
                ulong hash = Mix(math.asuint(angle), HashString(prefix));
                for (int shape = 0; shape < frames.Length; shape++)
                {
                    float weight = renderer.GetBlendShapeWeight(shape);
                    int count = mesh.GetBlendShapeFrameCount(shape);
                    if (count == 0 || !math.isfinite(weight) || (weight == 0f && count == 1)) continue;
                    float first = mesh.GetBlendShapeFrameWeight(shape, 0);
                    if (weight == 0f && first >= 0f) continue;
                    if (!mesh.GetBlendShapeName(shape).StartsWith(prefix, System.StringComparison.Ordinal)) continue;

                    if (count == 1 || weight <= first)
                    {
                        // Unity scales the first frame from the base pose, including negative weights.
                        if (first != 0f) AddFrame(mesh, shape, count, 0, weight / first, ref hash);
                        continue;
                    }
                    int upper = 1;
                    while (upper < count - 1 && weight > mesh.GetBlendShapeFrameWeight(shape, upper)) upper++;
                    float low = mesh.GetBlendShapeFrameWeight(shape, upper - 1);
                    float high = mesh.GetBlendShapeFrameWeight(shape, upper);
                    float t = (weight - low) / (high - low);
                    // Beyond the last key Unity extrapolates its contribution alone.
                    if (t < 1f) AddFrame(mesh, shape, count, upper - 1, 1f - t, ref hash);
                    AddFrame(mesh, shape, count, upper, t, ref hash);
                }
                return hash;
            }

            private void AddFrame(Mesh mesh, int shape, int count, int index, float weight, ref ulong hash)
            {
                if (weight == 0f) return;
                // Unity has no public CPU revision for blendshape frames. A tool can replace only the
                // offsets, preserving the mesh, names, counts and weights. Validate active frames in one
                // shared buffer. Allocate and pack the sparse copy only on first use or a content change.
                // GetBlendShapeFrameVertices needs an array of exactly the vertex count.
                if (frameBuffer == null || frameBuffer.Length != vertexCount) frameBuffer = new Vector3[vertexCount];
                mesh.GetBlendShapeFrameVertices(shape, index, frameBuffer, null, null);
                var cached = frames[shape];
                if (cached == null || cached.Length != count) frames[shape] = cached = new Frame[count];
                var frame = cached[index];
                fixed (Vector3* dense = frameBuffer)
                {
                    ulong fingerprint = HashBytes(dense, (long)vertexCount * sizeof(Vector3));
                    if (frame == null || frame.content != fingerprint)
                    {
                        int length = CountDeltas(dense, vertexCount);
                        frame = new Frame { content = fingerprint, offsets = new Vector3[length] };
                        if (vertexCount <= 65536) frame.vertices16 = new ushort[length];
                        else frame.vertices32 = new int[length];
                        if (length > 0)
                        {
                            fixed (Vector3* offsets = frame.offsets)
                            {
                                if (frame.vertices16 != null)
                                {
                                    fixed (ushort* vertices = frame.vertices16) PackDeltas16(dense, vertexCount, vertices, offsets);
                                }
                                else
                                {
                                    fixed (int* vertices = frame.vertices32) PackDeltas32(dense, vertexCount, vertices, offsets);
                                }
                            }
                        }
                        cached[index] = frame;
                    }
                }
                active.Add(new WeightedFrame { frame = frame, weight = weight });
                hash = Mix(hash, ((ulong)(uint)shape << 32) | (uint)index);
                hash = Mix(Mix(hash, math.asuint(weight)), frame.content);
            }
        }

        private static readonly ConditionalWeakTable<Mesh, State> states = new ConditionalWeakTable<Mesh, State>();

        // Shared by every mesh: only needed while a frame is read, so it is not kept per mesh.
        private static Vector3[] frameBuffer;

        internal static void Invalidate(Mesh mesh)
        {
            if (!ReferenceEquals(mesh, null)) states.Remove(mesh);
        }

        /// <returns>True if normals were written. The observer receives them before the job buffers are released.</returns>
        internal static bool Recalculate(SkinnedMeshRenderer smr, float angle, string blendShapeNameStartsWith, System.Action<NativeArray<Vector3>> recalculated = null)
        {
            Mesh mesh = smr != null ? smr.sharedMesh : null;
            if (mesh == null || mesh.vertexCount == 0 || !mesh.isReadable) return false;

            // This also detects external changes to positions, UVs, LOD indices, or the output normals and
            // tangents on the same Mesh instance. Ordinary DNA updates only change renderer weights.
            if (!states.TryGetValue(mesh, out State state) || !state.hasResult ||
                state.frames.Length != mesh.blendShapeCount || state.content != HashContent(mesh))
            {
                Invalidate(mesh);
                state = new State(mesh);
                states.Add(mesh, state);
            }
            ulong inputs = state.ReadWeights(mesh, smr, blendShapeNameStartsWith ?? string.Empty, angle);
            if (state.hasResult && state.inputs == inputs) return false;

            state.hasResult = false;
            int vertexCount = state.vertexCount;
            NativeArray<Vector3> vertices, normals;
            NativeArray<Vector2> uvs;
            NativeArray<int> triangles;
            using (var read = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                Mesh.MeshData data = read[0];
                vertices = new NativeArray<Vector3>(vertexCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                data.GetVertices(vertices);
                // A vertex no triangle uses keeps the normal it has; a mesh without normals starts from zeros.
                bool hasNormals = data.HasVertexAttribute(VertexAttribute.Normal);
                normals = new NativeArray<Vector3>(vertexCount, Allocator.TempJob, hasNormals ? NativeArrayOptions.UninitializedMemory : NativeArrayOptions.ClearMemory);
                if (hasNormals) data.GetNormals(normals);
                uvs = new NativeArray<Vector2>(state.hasUVs ? vertexCount : 0, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                if (state.hasUVs) data.GetUVs(0, uvs);
                triangles = ReadTriangles(data);
            }
            using (vertices)
            using (normals)
            using (uvs)
            using (triangles)
            using (var tangents = state.hasUVs
                ? new NativeArray<Vector4>(vertexCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory)
                : default)
            {
                var xyz = (Vector3*)NativeArrayUnsafeUtility.GetUnsafePtr(vertices);
                foreach (var weighted in state.active)
                {
                    Frame frame = weighted.frame;
                    if (frame.offsets.Length == 0) continue;
                    fixed (Vector3* offsets = frame.offsets)
                    {
                        if (frame.vertices16 != null)
                        {
                            fixed (ushort* indices = frame.vertices16) ApplyDeltas16(xyz, indices, offsets, frame.offsets.Length, weighted.weight);
                        }
                        else
                        {
                            fixed (int* indices = frame.vertices32) ApplyDeltas32(xyz, indices, offsets, frame.offsets.Length, weighted.weight);
                        }
                    }
                }

                // The tangent job takes over the lookup and frees it when it completes.
                var lookup = state.hasUVs ? state.ExpandLookup() : default;
                MeshUtilities.ScheduleNormalsAndTangents(vertices, normals, uvs, tangents, triangles, angle, default, lookup).Complete();
                mesh.SetNormals(normals);
                if (state.hasUVs) mesh.SetTangents(tangents);
                state.content = HashContent(mesh);
                state.inputs = inputs;
                state.hasResult = true;
                recalculated?.Invoke(normals);
            }
            return true;
        }

        // Every triangle of every triangle submesh, in submesh order, as Mesh.triangles returns them
        // (GetIndices applies each submesh's base vertex). The caller disposes the array.
        private static NativeArray<int> ReadTriangles(Mesh.MeshData data)
        {
            int count = 0;
            for (int i = 0; i < data.subMeshCount; i++)
            {
                var sub = data.GetSubMesh(i);
                if (sub.topology == MeshTopology.Triangles) count += sub.indexCount;
            }
            var indices = new NativeArray<int>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            int start = 0;
            for (int i = 0; i < data.subMeshCount; i++)
            {
                var sub = data.GetSubMesh(i);
                if (sub.topology != MeshTopology.Triangles || sub.indexCount == 0) continue;
                data.GetIndices(indices.GetSubArray(start, sub.indexCount), i);
                start += sub.indexCount;
            }
            return indices;
        }

        [BurstCompile]
        private static void NarrowIds(int* source, ushort* target, int count)
        {
            for (int i = 0; i < count; i++) target[i] = (ushort)source[i];
        }

        [BurstCompile]
        private static void WidenIds(ushort* source, int* target, int count)
        {
            for (int i = 0; i < count; i++) target[i] = source[i];
        }

        [BurstCompile]
        private static int CountDeltas(Vector3* source, int count)
        {
            int written = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 delta = source[i];
                if (delta.x != 0f || delta.y != 0f || delta.z != 0f) written++;
            }
            return written;
        }

        [BurstCompile]
        private static void PackDeltas16(Vector3* source, int count, ushort* vertices, Vector3* offsets)
        {
            int written = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 delta = source[i];
                if (delta.x == 0f && delta.y == 0f && delta.z == 0f) continue;
                vertices[written] = (ushort)i;
                offsets[written] = delta;
                written++;
            }
        }

        [BurstCompile]
        private static void PackDeltas32(Vector3* source, int count, int* vertices, Vector3* offsets)
        {
            int written = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 delta = source[i];
                if (delta.x == 0f && delta.y == 0f && delta.z == 0f) continue;
                vertices[written] = i;
                offsets[written] = delta;
                written++;
            }
        }

        // Apply in authored order, once per affected vertex, before the parallel shading jobs.
        [BurstCompile(FloatMode = FloatMode.Strict)]
        private static void ApplyDeltas16(Vector3* positions, ushort* vertices, Vector3* offsets, int count, float weight)
        {
            for (int i = 0; i < count; i++)
                positions[vertices[i]] += offsets[i] * weight;
        }

        [BurstCompile(FloatMode = FloatMode.Strict)]
        private static void ApplyDeltas32(Vector3* positions, int* vertices, Vector3* offsets, int count, float weight)
        {
            for (int i = 0; i < count; i++)
                positions[vertices[i]] += offsets[i] * weight;
        }

        // Fingerprint of everything in the mesh that the recalculation reads or writes: all vertex streams, the
        // index data, the submesh ranges and where the attributes it uses live.
        private static ulong HashContent(Mesh mesh)
        {
            return HashMesh(mesh, true);
        }

        /// <summary>
        /// Fingerprint of a readable mesh's vertex and index data without its normals and tangents, which a
        /// recalculation rewrites. Used to tell whether anything else has written to a mesh since it was built.
        /// </summary>
        internal static ulong HashGeometry(Mesh mesh)
        {
            return HashMesh(mesh, false);
        }

        private static ulong HashMesh(Mesh mesh, bool withNormalsAndTangents)
        {
            using (var meshDataArray = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                Mesh.MeshData data = meshDataArray[0];
                ulong hash = Mix((ulong)data.vertexCount, (ulong)data.subMeshCount);
                hash = MixAttribute(hash, data, VertexAttribute.Position);
                hash = MixAttribute(hash, data, VertexAttribute.Normal);
                hash = MixAttribute(hash, data, VertexAttribute.Tangent);
                hash = MixAttribute(hash, data, VertexAttribute.TexCoord0);

                for (int stream = 0; stream < data.vertexBufferCount; stream++)
                {
                    NativeArray<byte> bytes = data.GetVertexData<byte>(stream);
                    hash = Mix(hash, (ulong)bytes.Length);
                    if (bytes.Length == 0)
                    {
                        continue;
                    }

                    void* pointer = NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(bytes);
                    int stride = data.GetVertexBufferStride(stream);
                    int normalStart = 0, normalEnd = 0, tangentStart = 0, tangentEnd = 0;
                    if (!withNormalsAndTangents)
                    {
                        AttributeRange(data, VertexAttribute.Normal, stream, out normalStart, out normalEnd);
                        AttributeRange(data, VertexAttribute.Tangent, stream, out tangentStart, out tangentEnd);
                    }
                    if (normalEnd == normalStart && tangentEnd == tangentStart)
                    {
                        hash = Mix(hash, HashBytes(pointer, bytes.Length));
                    }
                    else if (stride > 0)
                    {
                        hash = Mix(hash, HashVerticesWithout(pointer, bytes.Length / stride, stride, normalStart, normalEnd, tangentStart, tangentEnd));
                    }
                }

                if (data.indexFormat == IndexFormat.UInt16)
                {
                    NativeArray<ushort> indices = data.GetIndexData<ushort>();
                    hash = Mix(hash, (ulong)indices.Length);
                    if (indices.Length > 0)
                    {
                        hash = Mix(hash, HashBytes(NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(indices), (long)indices.Length * sizeof(ushort)));
                    }
                }
                else
                {
                    NativeArray<uint> indices = data.GetIndexData<uint>();
                    hash = Mix(hash, (ulong)indices.Length);
                    if (indices.Length > 0)
                    {
                        hash = Mix(hash, HashBytes(NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(indices), (long)indices.Length * sizeof(uint)));
                    }
                }

                for (int subMesh = 0; subMesh < data.subMeshCount; subMesh++)
                {
                    SubMeshDescriptor descriptor = data.GetSubMesh(subMesh);
                    hash = Mix(hash, ((ulong)(uint)descriptor.indexStart << 32) | (uint)descriptor.indexCount);
                    hash = Mix(hash, ((ulong)(uint)descriptor.baseVertex << 32) | (uint)descriptor.topology);
                }
                return hash;
            }
        }

        // The bytes an attribute occupies inside each vertex of a stream; an empty range when it is not in that stream.
        private static void AttributeRange(Mesh.MeshData data, VertexAttribute attribute, int stream, out int start, out int end)
        {
            start = end = 0;
            if (!data.HasVertexAttribute(attribute) || data.GetVertexAttributeStream(attribute) != stream)
            {
                return;
            }
            start = data.GetVertexAttributeOffset(attribute);
            end = start + data.GetVertexAttributeDimension(attribute) * FormatSize(data.GetVertexAttributeFormat(attribute));
        }

        private static int FormatSize(VertexAttributeFormat format)
        {
            switch (format)
            {
                case VertexAttributeFormat.Float32:
                case VertexAttributeFormat.UInt32:
                case VertexAttributeFormat.SInt32:
                    return 4;
                case VertexAttributeFormat.Float16:
                case VertexAttributeFormat.UNorm16:
                case VertexAttributeFormat.SNorm16:
                case VertexAttributeFormat.UInt16:
                case VertexAttributeFormat.SInt16:
                    return 2;
                default:
                    return 1;
            }
        }

        private static ulong MixAttribute(ulong hash, Mesh.MeshData data, VertexAttribute attribute)
        {
            if (!data.HasVertexAttribute(attribute))
            {
                return Mix(hash, 0xFFFFFFFFUL);
            }
            ulong layout = (ulong)(uint)data.GetVertexAttributeStream(attribute)
                | ((ulong)(uint)data.GetVertexAttributeOffset(attribute) << 8)
                | ((ulong)(uint)data.GetVertexAttributeDimension(attribute) << 32)
                | ((ulong)(uint)data.GetVertexAttributeFormat(attribute) << 40);
            return Mix(hash, layout);
        }

        private static ulong HashString(string text)
        {
            ulong hash = (ulong)text.Length;
            for (int i = 0; i < text.Length; i++)
            {
                hash = Mix(hash, text[i]);
            }
            return hash;
        }

        private static ulong Mix(ulong hash, ulong value)
        {
            hash ^= value + 0x9E3779B97F4A7C15UL + (hash << 6) + (hash >> 2);
            return hash * 0xFF51AFD7ED558CCDUL;
        }

        // Burst-compiled: the vertex data of a character is a few megabytes.
        [BurstCompile]
        private static ulong HashBytes(void* data, long length)
        {
            uint2 hash = xxHash3.Hash64(data, length);
            return ((ulong)hash.y << 32) | hash.x;
        }

        // Every byte of every vertex except the two given ranges (normal and tangent) inside each vertex. The
        // bytes that count are packed into one block first, so they can be hashed in a single pass.
        [BurstCompile]
        private static ulong HashVerticesWithout(void* data, int vertexCount, int stride, int skipStartA, int skipEndA, int skipStartB, int skipEndB)
        {
            // Put the two skipped ranges in order; an empty one sits at the end of the vertex.
            if (skipEndA == skipStartA) { skipStartA = skipEndA = stride; }
            if (skipEndB == skipStartB) { skipStartB = skipEndB = stride; }
            if (skipStartB < skipStartA)
            {
                int start = skipStartA, end = skipEndA;
                skipStartA = skipStartB; skipEndA = skipEndB;
                skipStartB = start; skipEndB = end;
            }

            // The three pieces that are kept: before the first range, between the two, after the second.
            int firstLength = math.max(0, skipStartA);
            int middleStart = math.min(skipEndA, stride);
            int middleLength = math.max(0, skipStartB - middleStart);
            int lastStart = math.min(math.max(skipEndB, middleStart), stride);
            int lastLength = math.max(0, stride - lastStart);
            int kept = firstLength + middleLength + lastLength;
            if (kept == 0 || vertexCount == 0)
            {
                return 0xCBF29CE484222325UL;
            }

            long total = (long)vertexCount * kept;
            byte* packed = (byte*)UnsafeUtility.Malloc(total, 16, Allocator.Temp);
            byte* source = (byte*)data;
            byte* target = packed;
            for (int vertex = 0; vertex < vertexCount; vertex++)
            {
                if (firstLength > 0) { UnsafeUtility.MemCpy(target, source, firstLength); target += firstLength; }
                if (middleLength > 0) { UnsafeUtility.MemCpy(target, source + middleStart, middleLength); target += middleLength; }
                if (lastLength > 0) { UnsafeUtility.MemCpy(target, source + lastStart, lastLength); target += lastLength; }
                source += stride;
            }
            uint2 hash = xxHash3.Hash64(packed, total);
            UnsafeUtility.Free(packed, Allocator.Temp);
            return ((ulong)hash.y << 32) | hash.x;
        }
    }
}
#endif
