using System.Collections.Generic;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Removes faces (triangles) from a slot's mesh data. Vertices are left as they are, also the ones no face
    /// uses any more, so everything that is kept per vertex (blendshapes, bone weights, normal sides, Mesh
    /// Modifiers) stays valid.
    /// </summary>
    public static class UMASlotFaceRemoval
    {
        /// <summary>The triangle buffer and LOD ranges of one submesh, as they were before faces were removed.</summary>
        public sealed class SubmeshBackup
        {
            public int[] triangles;
            public List<UMALodRange> lodRanges;
        }

        /// <summary>Copies a submesh's triangle buffer and LOD ranges, for <see cref="Restore"/>.</summary>
        public static SubmeshBackup Backup(UMAMeshData mesh, int submesh)
        {
            if (mesh == null || mesh.submeshes == null || submesh < 0 || submesh >= mesh.submeshes.Length || mesh.submeshes[submesh] == null)
            {
                return null;
            }
            SubMeshTriangles source = mesh.submeshes[submesh];
            int[] all = source.getManagedTriangles(-1);
            var backup = new SubmeshBackup { triangles = all != null ? (int[])all.Clone() : null };
            if (source.lodRanges != null)
            {
                backup.lodRanges = new List<UMALodRange>(source.lodRanges.Count);
                for (int i = 0; i < source.lodRanges.Count; i++)
                {
                    backup.lodRanges.Add(new UMALodRange(source.lodRanges[i].offset, source.lodRanges[i].count));
                }
            }
            return backup;
        }

        /// <summary>Puts a submesh back as <see cref="Backup"/> found it.</summary>
        public static bool Restore(UMAMeshData mesh, int submesh, SubmeshBackup backup)
        {
            if (backup == null || backup.triangles == null || mesh == null || mesh.submeshes == null ||
                submesh < 0 || submesh >= mesh.submeshes.Length || mesh.submeshes[submesh] == null)
            {
                return false;
            }
            SubMeshTriangles target = mesh.submeshes[submesh];
            target.SetTriangles((int[])backup.triangles.Clone());
            List<UMALodRange> ranges = null;
            if (backup.lodRanges != null)
            {
                ranges = new List<UMALodRange>(backup.lodRanges.Count);
                for (int i = 0; i < backup.lodRanges.Count; i++)
                {
                    ranges.Add(new UMALodRange(backup.lodRanges[i].offset, backup.lodRanges[i].count));
                }
            }
            target.SetLodRanges(ranges);
            return true;
        }

        /// <summary>
        /// Removes faces from one submesh of a slot.
        /// </summary>
        /// <param name="mesh">The slot's mesh data.</param>
        /// <param name="submesh">Index into <c>mesh.submeshes</c>.</param>
        /// <param name="faces">
        /// Face numbers in the submesh's most detailed level (LOD 0): face n is the three indices from 3n on.
        /// </param>
        /// <param name="message">Why nothing was removed, when the result is 0.</param>
        /// <returns>The number of LOD 0 faces removed.</returns>
        /// <remarks>
        /// A slot can hold lower levels of detail behind LOD 0 in the same buffer. A lower level is a mesh of
        /// its own, so only a face that uses exactly the same three vertices as a removed LOD 0 face is removed
        /// from it; the LOD ranges are then moved up to fit. At least one face must be left in LOD 0.
        /// </remarks>
        public static int RemoveFaces(UMAMeshData mesh, int submesh, ICollection<int> faces, out string message)
        {
            message = null;
            if (mesh == null || mesh.submeshes == null || submesh < 0 || submesh >= mesh.submeshes.Length || mesh.submeshes[submesh] == null)
            {
                message = "The slot has no such submesh.";
                return 0;
            }
            if (faces == null || faces.Count == 0)
            {
                message = "No faces were given.";
                return 0;
            }

            SubMeshTriangles target = mesh.submeshes[submesh];
            int[] all = target.getManagedTriangles(-1);
            if (all == null || all.Length < 3)
            {
                message = "The submesh has no faces.";
                return 0;
            }

            List<UMALodRange> ranges = target.lodRanges;
            bool hasLods = ranges != null && ranges.Count > 0;
            int levelCount = hasLods ? ranges.Count : 1;
            var starts = new int[levelCount];
            var counts = new int[levelCount];
            for (int level = 0; level < levelCount; level++)
            {
                long start = hasLods ? ranges[level].offset : 0;
                long count = hasLods ? ranges[level].count : all.Length;
                if (start + count > all.Length || (count % 3) != 0)
                {
                    message = "The submesh's LOD " + level + " range does not fit its triangle buffer.";
                    return 0;
                }
                starts[level] = (int)start;
                counts[level] = (int)count;
            }

            int lod0Faces = counts[0] / 3;
            int toRemove = 0;
            foreach (int face in faces)
            {
                if (face >= 0 && face < lod0Faces)
                {
                    toRemove++;
                }
            }
            if (toRemove == 0)
            {
                message = "None of the faces are in the submesh.";
                return 0;
            }
            if (toRemove >= lod0Faces)
            {
                message = "At least one face must be left in the submesh.";
                return 0;
            }

            var removedTriples = new HashSet<(int, int, int)>();
            var kept = new List<int>(all.Length);
            var newRanges = hasLods ? new List<UMALodRange>(levelCount) : null;
            int removed = 0;
            for (int level = 0; level < levelCount; level++)
            {
                int newStart = kept.Count;
                int end = starts[level] + counts[level];
                for (int i = starts[level]; i < end; i += 3)
                {
                    int a = all[i];
                    int b = all[i + 1];
                    int c = all[i + 2];
                    bool drop;
                    if (level == 0)
                    {
                        drop = faces.Contains((i - starts[0]) / 3);
                        if (drop)
                        {
                            removedTriples.Add(SortedTriple(a, b, c));
                            removed++;
                        }
                    }
                    else
                    {
                        drop = removedTriples.Contains(SortedTriple(a, b, c));
                    }
                    if (!drop)
                    {
                        kept.Add(a);
                        kept.Add(b);
                        kept.Add(c);
                    }
                }
                if (hasLods)
                {
                    newRanges.Add(new UMALodRange((uint)newStart, (uint)(kept.Count - newStart)));
                }
            }

            target.SetTriangles(kept.ToArray());
            if (hasLods)
            {
                target.SetLodRanges(newRanges);
            }
            return removed;
        }

        private static (int, int, int) SortedTriple(int a, int b, int c)
        {
            if (a > b) { int t = a; a = b; b = t; }
            if (b > c) { int t = b; b = c; c = t; }
            if (a > b) { int t = a; a = b; b = t; }
            return (a, b, c);
        }
    }
}
