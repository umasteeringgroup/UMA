using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Carries a Mesh Hide Asset over to the body of another race by where the two bodies lie: a triangle of the
    /// other body is hidden when the nearest part of the source body is hidden. This is for bodies whose texture
    /// layouts differ, where <see cref="UMAMeshHideUVConverter"/> cannot match them: a UMA 3 body and the UMA 2
    /// body it replaces, in either direction.
    /// </summary>
    /// <remarks>
    /// The two bodies have to stand in one place and pose first. One of the races must have a Legacy Rig the other
    /// race's body was built for; that body is then converted to the first race's rig (with its Legacy Rig Profile),
    /// which is what a UMA 2 slot goes through when the newer race wears it. Bone weights are the guard, not the
    /// measure: weights say too little about where along a limb a point is, but they do say which limb it is on,
    /// so a point only takes a nearest surface that is moved by the same bone, or by one a few steps up or down
    /// the skeleton from it. That keeps a finger from taking its neighbour and a forearm from taking the hip.
    /// </remarks>
    public static class UMAMeshHideSurfaceConverter
    {
        /// <summary>A body slot counts as built for a rig when at least this part of its bones sit where the rig has them.</summary>
        public const float RigMatch = 0.8f;
        /// <summary>A point further than this from every part of the source body it may take is not hidden. In metres.</summary>
        public const float MaxDistance = 0.1f;
        /// <summary>Extra distance, in metres, for a surface that faces away from the point's normal.</summary>
        public const float FacingPenalty = 0.05f;
        /// <summary>A bone counts for a vertex from this weight on.</summary>
        public const float BoneWeight = 0.15f;
        /// <summary>Two bones are on the same limb when one is the other, or at most this many steps above it in the skeleton.</summary>
        public const int BoneSteps = 3;

        /// <summary>One skin slot of a placed body.</summary>
        public sealed class Part
        {
            /// <summary>The slot a hide for this part names: the copy the race builds from when it has one of its own, else the base slot.</summary>
            public SlotDataAsset Slot;
            public SlotDataAsset BaseSlot;
            public Vector3[] Positions;
            public Vector3[] Normals;
            /// <summary>Base-LOD triangles of each submesh, in the order the slot's hide flags are in.</summary>
            public int[][] Triangles;
            /// <summary>For each vertex, the bones that move it (hashes); null when the slot's weights could not be read.</summary>
            public int[][] Bones;
        }

        /// <summary>Two bodies in one place and pose.</summary>
        public sealed class Placement
        {
            public RaceData First;
            public RaceData Second;
            public readonly List<Part> FirstParts = new List<Part>();
            public readonly List<Part> SecondParts = new List<Part>();
            /// <summary>The skeleton both bodies are on.</summary>
            public UMARigRestPose Rig;

            public List<Part> PartsOf(RaceData race)
            {
                return race == First ? FirstParts : race == Second ? SecondParts : null;
            }
        }

        /// <summary>
        /// Puts the bodies of two races in one place and pose. False, with the reason, when neither race has a
        /// Legacy Rig the other's body was built for.
        /// </summary>
        public static bool TryPlace(RaceData first, RaceData second, out Placement placement, out string problem)
        {
            placement = null;
            problem = null;
            if (first == null || second == null || first == second)
            {
                problem = "there are not two races";
                return false;
            }
            // The newer race is the one whose Legacy Rig the other's body fits.
            RaceData newer = null, older = null;
            UMARigRestPose legacyRig = null;
            UMASlotRigConversionProfile profile = null;
            foreach (RaceData candidate in new[] { second, first })
            {
                RaceData other = candidate == first ? second : first;
                UMARigRestPoseAsset rigAsset = candidate.GetLegacyRig(out UMASlotRigConversionProfile candidateProfile);
                UMARigRestPose candidateRig = rigAsset != null ? rigAsset.GetRestPose() : null;
                if (candidateRig == null || !IsBuiltFor(other, candidateRig, candidate)) continue;
                newer = candidate;
                older = other;
                legacyRig = candidateRig;
                profile = candidateProfile;
                break;
            }
            if (newer == null)
            {
                problem = "neither race has a Legacy Rig the other's body was built for, so the two bodies cannot be put in one pose";
                return false;
            }
            if (!UMARigRestPose.TryFromRace(newer, out UMARigRestPose rig, out problem))
            {
                return false;
            }

            placement = new Placement { First = first, Second = second, Rig = rig };
            List<Part> newerParts = placement.PartsOf(newer);
            List<Part> olderParts = placement.PartsOf(older);

            // The newer body, as the race builds it.
            foreach (UMAMeshHideAutoGenerator.BodySlot body in UMAMeshHideAutoGenerator.CollectBodySlots(newer, rig))
            {
                if (body.BaseSlot == null || !UMALegacyContentConverter.IsBodySlot(body.BaseSlot) || body.Positions == null || body.Triangles == null) continue;
                SlotDataAsset built = UMAAssetIndexer.Instance != null && body.BuiltSlotName != body.BaseSlot.slotName
                    ? UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(body.BuiltSlotName)
                    : null;
                SlotDataAsset named = built != null ? built : body.BaseSlot;
                UMAMeshData weights = named.meshData != null && named.meshData.vertexCount == body.Positions.Length ? named.meshData
                    : body.BaseSlot.meshData != null && body.BaseSlot.meshData.vertexCount == body.Positions.Length ? body.BaseSlot.meshData : null;
                newerParts.Add(new Part
                {
                    Slot = named, BaseSlot = body.BaseSlot, Positions = body.Positions, Normals = body.Normals, Triangles = body.Triangles, Bones = BonesOf(weights),
                });
            }

            // The older body, brought to the newer race's rig.
            var options = new UMASlotRigConversionOptions { Profile = profile };
            foreach (SlotData slot in UMAMeshHideUVConverter.BodySlots(older))
            {
                if (!UMALegacyContentConverter.IsBodySlot(slot.asset)) continue;
                options.ProfileSlotName = slot.asset.slotName;
                if (!UMASlotRigConverter.TryConvert(slot.asset.meshData, legacyRig, rig, options, null, out UMAMeshData converted, out _)) continue;
                if (!UMARigBodySurface.TryBakeToAvatar(converted, rig, out Vector3[] positions, out Vector3[] normals)) continue;
                int[][] triangles = TrianglesOf(converted);
                int[][] own = UMAMeshHideUVConverter.TrianglesOf(slot.asset);
                if (!SameCounts(triangles, own)) continue;
                olderParts.Add(new Part { Slot = slot.asset, BaseSlot = slot.asset, Positions = positions, Normals = normals, Triangles = triangles, Bones = BonesOf(converted) });
            }

            if (newerParts.Count == 0 || olderParts.Count == 0)
            {
                problem = "the body of " + (newerParts.Count == 0 ? newer.raceName : older.raceName) + " could not be built";
                placement = null;
                return false;
            }
            return true;
        }

        // True when the skin slots of a race's body sit on the rig: on average their bones are where the rig has them.
        private static bool IsBuiltFor(RaceData race, UMARigRestPose rig, RaceData rigOwner)
        {
            float sum = 0f;
            int count = 0;
            foreach (SlotData slot in UMAMeshHideUVConverter.BodySlots(race))
            {
                if (!UMALegacyContentConverter.IsBodySlot(slot.asset)) continue;
                float match = UMALegacySlotConverter.GetBoneMatch(slot.asset.meshData, rig, out int compared);
                if (compared == 0) continue;
                sum += match;
                count++;
            }
            return count > 0 && sum / count >= RigMatch;
        }

        private static int[][] TrianglesOf(UMAMeshData mesh)
        {
            int count = mesh != null && mesh.submeshes != null ? mesh.submeshes.Length : 0;
            var triangles = new int[count][];
            for (int s = 0; s < count; s++)
            {
                triangles[s] = mesh.submeshes[s] != null ? mesh.submeshes[s].getManagedTriangles(0) : null;
                if (triangles[s] == null) triangles[s] = Array.Empty<int>();
            }
            return triangles;
        }

        private static bool SameCounts(int[][] a, int[][] b)
        {
            if (a.Length != b.Length) return false;
            for (int s = 0; s < a.Length; s++)
            {
                if (a[s].Length != b[s].Length) return false;
            }
            return true;
        }

        /// <summary>For each vertex of a mesh, the hashes of the bones that carry at least <see cref="BoneWeight"/> of it. Null without weights.</summary>
        public static int[][] BonesOf(UMAMeshData mesh)
        {
            if (mesh == null || mesh.boneNameHashes == null || mesh.vertices == null) return null;
            int count = mesh.vertices.Length;
            int[] hashes = mesh.boneNameHashes;
            var result = new int[count][];
            var found = new List<int>(4);
            bool managed = mesh.ManagedBonesPerVertex != null && mesh.ManagedBonesPerVertex.Length == count && mesh.ManagedBoneWeights != null && mesh.ManagedBoneWeights.Length > 0;
            if (!managed && (mesh.boneWeights == null || mesh.boneWeights.Length != count)) return null;
            int cursor = 0;
            for (int v = 0; v < count; v++)
            {
                found.Clear();
                if (managed)
                {
                    int influences = mesh.ManagedBonesPerVertex[v];
                    for (int k = 0; k < influences && cursor < mesh.ManagedBoneWeights.Length; k++)
                    {
                        BoneWeight1 weight = mesh.ManagedBoneWeights[cursor++];
                        if (weight.weight >= BoneWeight && weight.boneIndex >= 0 && weight.boneIndex < hashes.Length) found.Add(hashes[weight.boneIndex]);
                    }
                }
                else
                {
                    UMABoneWeight weight = mesh.boneWeights[v];
                    if (weight.weight0 >= BoneWeight && weight.boneIndex0 >= 0 && weight.boneIndex0 < hashes.Length) found.Add(hashes[weight.boneIndex0]);
                    if (weight.weight1 >= BoneWeight && weight.boneIndex1 >= 0 && weight.boneIndex1 < hashes.Length) found.Add(hashes[weight.boneIndex1]);
                    if (weight.weight2 >= BoneWeight && weight.boneIndex2 >= 0 && weight.boneIndex2 < hashes.Length) found.Add(hashes[weight.boneIndex2]);
                    if (weight.weight3 >= BoneWeight && weight.boneIndex3 >= 0 && weight.boneIndex3 < hashes.Length) found.Add(hashes[weight.boneIndex3]);
                }
                result[v] = found.ToArray();
            }
            return result;
        }

        /// <summary>What the match found for one slot of the other body: which of its vertices land on hidden skin.</summary>
        public sealed class Match
        {
            public Part Part;
            /// <summary>For each vertex of the part: true when the nearest skin of the source body it may take is hidden.</summary>
            public bool[] Hidden;
            /// <summary>The area of the source's hidden triangles, to tell a real result from a sliver.</summary>
            public float SourceArea;
        }

        /// <summary>
        /// Carries a hide from one placed body to the other: flags for each slot of the other body that ends up
        /// with something hidden. Nothing is saved.
        /// </summary>
        /// <param name="sourceSlot">The slot the hide's flags were made for (a base slot or a race's baked copy of it).</param>
        public static List<UMAMeshHideUVConverter.SlotResult> Convert(MeshHideAsset hide, SlotDataAsset sourceSlot, Placement placement, RaceData targetRace,
            MeshHideAsset.TriangleHideStrategy strategy, out string problem)
        {
            return Apply(FindMatches(hide, sourceSlot, placement, targetRace, out problem), strategy);
        }

        /// <summary>
        /// The slow half of <see cref="Convert"/>: for every vertex of the other body, whether it lands on hidden
        /// skin of the source body. The result does not depend on the strategy, so it can be kept and given to
        /// <see cref="Apply"/> once for each.
        /// </summary>
        public static List<Match> FindMatches(MeshHideAsset hide, SlotDataAsset sourceSlot, Placement placement, RaceData targetRace, out string problem)
        {
            problem = null;
            var matches = new List<Match>();
            List<Part> targets = placement != null ? placement.PartsOf(targetRace) : null;
            List<Part> sources = targets == null ? null : targets == placement.FirstParts ? placement.SecondParts : placement.FirstParts;
            if (hide == null || sourceSlot == null || targets == null)
            {
                problem = "the two bodies are not placed";
                return matches;
            }
            string sourceName = UMAMeshHideAutoGenerator.BaseSlotName(sourceSlot.slotName);
            Part source = sources.Find(p => p.BaseSlot != null && p.BaseSlot.slotName == sourceName);
            BitArray[] flags = hide.triangleFlags;
            if (source == null)
            {
                problem = "the slot the hide acts on, '" + sourceSlot.slotName + "', is not part of the skin of the body it was placed with";
                return matches;
            }
            bool fits = flags != null && flags.Length == source.Triangles.Length;
            for (int s = 0; fits && s < flags.Length; s++)
            {
                fits = flags[s] != null && flags[s].Count == source.Triangles[s].Length / 3;
            }
            if (!fits)
            {
                problem = "the hide does not fit its slot '" + sourceSlot.slotName + "' any more";
                return matches;
            }

            // The whole skin of the source body, so a point of the other body that lies nearest a part that is not
            // hidden (another slot, or the rest of this one) stays visible.
            var surface = new Surface(placement.Rig);
            float sourceArea = 0f;
            foreach (Part part in sources)
            {
                for (int s = 0; s < part.Triangles.Length; s++)
                {
                    sourceArea += surface.Add(part, part.Triangles[s], part == source ? flags[s] : null);
                }
            }
            if (sourceArea <= 0f) return matches;

            foreach (Part target in targets)
            {
                var hidden = new bool[target.Positions.Length];
                bool any = false;
                for (int v = 0; v < hidden.Length; v++)
                {
                    hidden[v] = surface.IsHidden(target.Positions[v], target.Normals[v], target.Bones != null ? target.Bones[v] : null);
                    any |= hidden[v];
                }
                if (any) matches.Add(new Match { Part = target, Hidden = hidden, SourceArea = sourceArea });
            }
            return matches;
        }

        /// <summary>
        /// Hidden triangles from matched vertices: with Strict a triangle is hidden when all three of its corners
        /// land on hidden skin, with Weighted two, with Conservative one. A slot that would get less than
        /// <see cref="UMAMeshHideUVConverter.SmallestShare"/> of the source's hidden area gets nothing.
        /// </summary>
        public static List<UMAMeshHideUVConverter.SlotResult> Apply(List<Match> matches, MeshHideAsset.TriangleHideStrategy strategy)
        {
            var results = new List<UMAMeshHideUVConverter.SlotResult>();
            if (matches == null) return results;
            foreach (Match match in matches)
            {
                Part target = match.Part;
                var flags = new BitArray[target.Triangles.Length];
                int hidden = 0, total = 0;
                float area = 0f;
                for (int s = 0; s < target.Triangles.Length; s++)
                {
                    int[] triangles = target.Triangles[s];
                    flags[s] = new BitArray(triangles.Length / 3);
                    total += flags[s].Count;
                    for (int t = 0; t < flags[s].Count; t++)
                    {
                        int ia = triangles[t * 3], ib = triangles[t * 3 + 1], ic = triangles[t * 3 + 2];
                        int on = (match.Hidden[ia] ? 1 : 0) + (match.Hidden[ib] ? 1 : 0) + (match.Hidden[ic] ? 1 : 0);
                        bool hide = strategy == MeshHideAsset.TriangleHideStrategy.Strict ? on == 3
                            : strategy == MeshHideAsset.TriangleHideStrategy.Weighted ? on >= 2 : on >= 1;
                        if (!hide) continue;
                        flags[s][t] = true;
                        hidden++;
                        area += Vector3.Cross(target.Positions[ib] - target.Positions[ia], target.Positions[ic] - target.Positions[ia]).magnitude * 0.5f;
                    }
                }
                if (hidden == 0 || area < match.SourceArea * UMAMeshHideUVConverter.SmallestShare) continue;
                results.Add(new UMAMeshHideUVConverter.SlotResult { Slot = target.Slot, Flags = flags, Hidden = hidden, Total = total });
            }
            return results;
        }

        /// <summary>
        /// Triangles of a body, each hidden or not and with the bones that move it, and a lookup of the nearest
        /// one a point may take.
        /// </summary>
        public sealed class Surface
        {
            private readonly UMARigRestPose rig;
            private readonly List<Vector3> corners = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<bool> hidden = new List<bool>();
            // The bones of each triangle and, after them, the bones up to BoneSteps above those.
            private readonly List<int[]> bones = new List<int[]>();
            private readonly List<int[]> above = new List<int[]>();
            private readonly Dictionary<int, int[]> ancestors = new Dictionary<int, int[]>();

            // The box around the hidden triangles: a point further than MaxDistance from it cannot land on one.
            private Bounds hiddenBounds;
            private bool anyHidden;

            private Dictionary<long, List<int>> cells;
            private float cellSize;
            private int[] stamps;
            private int stamp;

            /// <param name="rig">The skeleton the bones are on; null to compare bones by name only.</param>
            public Surface(UMARigRestPose rig)
            {
                this.rig = rig;
            }

            public int TriangleCount => hidden.Count;

            /// <summary>Adds the triangles of one submesh of a part; returns the area of the hidden ones.</summary>
            public float Add(Part part, int[] triangles, BitArray flags)
            {
                return Add(part.Positions, part.Normals, part.Bones, triangles, flags);
            }

            /// <summary>Adds triangles; returns the area of the hidden ones.</summary>
            /// <param name="vertexBones">For each vertex the bones that move it, or null.</param>
            /// <param name="flags">One flag for each triangle, true when hidden; null for none hidden.</param>
            public float Add(Vector3[] positions, Vector3[] vertexNormals, int[][] vertexBones, int[] triangles, BitArray flags)
            {
                float area = 0f;
                if (positions == null || triangles == null) return area;
                var set = new List<int>(8);
                for (int t = 0; t * 3 + 2 < triangles.Length; t++)
                {
                    int ia = triangles[t * 3], ib = triangles[t * 3 + 1], ic = triangles[t * 3 + 2];
                    Vector3 a = positions[ia], b = positions[ib], c = positions[ic];
                    corners.Add(a);
                    corners.Add(b);
                    corners.Add(c);
                    Vector3 face = Vector3.Cross(b - a, c - a);
                    Vector3 n = vertexNormals != null ? vertexNormals[ia] + vertexNormals[ib] + vertexNormals[ic] : face;
                    normals.Add(n.normalized);
                    bool isHidden = flags != null && t < flags.Count && flags[t];
                    hidden.Add(isHidden);
                    if (isHidden)
                    {
                        area += face.magnitude * 0.5f;
                        if (!anyHidden) hiddenBounds = new Bounds(a, Vector3.zero);
                        anyHidden = true;
                        hiddenBounds.Encapsulate(a);
                        hiddenBounds.Encapsulate(b);
                        hiddenBounds.Encapsulate(c);
                    }
                    set.Clear();
                    if (vertexBones != null)
                    {
                        foreach (int index in new[] { ia, ib, ic })
                        {
                            foreach (int bone in vertexBones[index])
                            {
                                if (!set.Contains(bone)) set.Add(bone);
                            }
                        }
                    }
                    int[] own = set.ToArray();
                    bones.Add(own);
                    above.Add(Above(own));
                }
                cells = null;
                return area;
            }

            private int[] AncestorsOf(int bone)
            {
                if (!ancestors.TryGetValue(bone, out int[] list))
                {
                    var found = new List<int>(BoneSteps);
                    int at = bone;
                    for (int step = 0; rig != null && step < BoneSteps; step++)
                    {
                        if (!rig.Contains(at)) break;
                        int parent = rig.GetParentHash(at);
                        if (parent == 0 || parent == at || !rig.Contains(parent)) break;
                        found.Add(parent);
                        at = parent;
                    }
                    list = found.ToArray();
                    ancestors.Add(bone, list);
                }
                return list;
            }

            private int[] Above(int[] own)
            {
                var found = new List<int>(own.Length * BoneSteps);
                foreach (int bone in own)
                {
                    foreach (int ancestor in AncestorsOf(bone))
                    {
                        if (!found.Contains(ancestor)) found.Add(ancestor);
                    }
                }
                return found.ToArray();
            }

            // True when a point moved by pointBones may take triangle t: they share a bone, or a bone of one is a
            // few steps above a bone of the other. Without bones on either side there is nothing to refuse by.
            private bool SameLimb(int[] pointBones, int[] pointAbove, int t)
            {
                int[] own = bones[t];
                if (pointBones == null || pointBones.Length == 0 || own.Length == 0) return true;
                int[] up = above[t];
                for (int i = 0; i < pointBones.Length; i++)
                {
                    int bone = pointBones[i];
                    for (int k = 0; k < own.Length; k++) if (own[k] == bone) return true;
                    for (int k = 0; k < up.Length; k++) if (up[k] == bone) return true;
                }
                for (int i = 0; i < pointAbove.Length; i++)
                {
                    int bone = pointAbove[i];
                    for (int k = 0; k < own.Length; k++) if (own[k] == bone) return true;
                }
                return false;
            }

            /// <summary>True when the nearest triangle the point may take is a hidden one.</summary>
            public bool IsHidden(Vector3 point, Vector3 normal, int[] pointBones)
            {
                if (!anyHidden || hiddenBounds.SqrDistance(point) > MaxDistance * MaxDistance) return false;
                int t = Nearest(point, normal, pointBones, out _);
                return t >= 0 && hidden[t];
            }

            /// <summary>
            /// The nearest triangle on the same limb within <see cref="MaxDistance"/>, or -1. A triangle that
            /// faces away from <paramref name="normal"/> counts as <see cref="FacingPenalty"/> further.
            /// </summary>
            public int Nearest(Vector3 point, Vector3 normal, int[] pointBones, out float distance)
            {
                distance = float.MaxValue;
                if (hidden.Count == 0) return -1;
                EnsureGrid();
                stamp++;
                int[] pointAbove = pointBones != null ? Above(pointBones) : Array.Empty<int>();
                int hx = Mathf.FloorToInt(point.x / cellSize), hy = Mathf.FloorToInt(point.y / cellSize), hz = Mathf.FloorToInt(point.z / cellSize);
                int maxRing = Mathf.CeilToInt((MaxDistance + FacingPenalty) / cellSize) + 1;
                float bestScore = MaxDistance + FacingPenalty;
                int best = -1;
                for (int ring = 0; ring <= maxRing; ring++)
                {
                    // Everything outside the cube of cells already searched is at least this far away.
                    if (bestScore <= (ring - 1) * cellSize) break;
                    for (int x = -ring; x <= ring; x++)
                    {
                        for (int y = -ring; y <= ring; y++)
                        {
                            for (int z = -ring; z <= ring; z++)
                            {
                                if (Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(y), Mathf.Abs(z))) != ring) continue;
                                if (!cells.TryGetValue(Key(hx + x, hy + y, hz + z), out List<int> list)) continue;
                                foreach (int t in list)
                                {
                                    if (stamps[t] == stamp) continue;
                                    stamps[t] = stamp;
                                    float d = (point - UMALegacyRegionSurface.ClosestPointOnTriangle(point, corners[t * 3], corners[t * 3 + 1], corners[t * 3 + 2])).magnitude;
                                    if (d > MaxDistance) continue;
                                    float score = d + (Vector3.Dot(normal, normals[t]) < 0f ? FacingPenalty : 0f);
                                    if (score >= bestScore || !SameLimb(pointBones, pointAbove, t)) continue;
                                    bestScore = score;
                                    best = t;
                                    distance = d;
                                }
                            }
                        }
                    }
                }
                return best;
            }

            private void EnsureGrid()
            {
                if (cells != null) return;
                int count = hidden.Count;
                float edges = 0f;
                for (int t = 0; t < count; t++)
                {
                    edges += (corners[t * 3 + 1] - corners[t * 3]).magnitude;
                }
                // Cells a few triangles wide: two bodies lie a centimetre or two apart, and the search goes out one
                // layer of cells at a time, so small cells cost more to walk than large ones cost to test.
                cellSize = Mathf.Clamp(edges / Mathf.Max(1, count) * 3f, 0.02f, 0.05f);
                cells = new Dictionary<long, List<int>>();
                stamps = new int[count];
                stamp = 0;
                for (int t = 0; t < count; t++)
                {
                    Vector3 a = corners[t * 3], b = corners[t * 3 + 1], c = corners[t * 3 + 2];
                    Vector3 min = Vector3.Min(a, Vector3.Min(b, c)), max = Vector3.Max(a, Vector3.Max(b, c));
                    int x0 = Mathf.FloorToInt(min.x / cellSize), x1 = Mathf.FloorToInt(max.x / cellSize);
                    int y0 = Mathf.FloorToInt(min.y / cellSize), y1 = Mathf.FloorToInt(max.y / cellSize);
                    int z0 = Mathf.FloorToInt(min.z / cellSize), z1 = Mathf.FloorToInt(max.z / cellSize);
                    for (int x = x0; x <= x1; x++)
                    {
                        for (int y = y0; y <= y1; y++)
                        {
                            for (int z = z0; z <= z1; z++)
                            {
                                long key = Key(x, y, z);
                                if (!cells.TryGetValue(key, out List<int> list)) cells.Add(key, list = new List<int>(4));
                                list.Add(t);
                            }
                        }
                    }
                }
            }

            private static long Key(int x, int y, int z)
            {
                const long mask = (1L << 21) - 1;
                return ((x + (1L << 20)) & mask) | (((y + (1L << 20)) & mask) << 21) | (((z + (1L << 20)) & mask) << 42);
            }
        }
    }
}
