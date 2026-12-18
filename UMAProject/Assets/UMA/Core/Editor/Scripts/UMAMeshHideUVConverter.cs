using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Carries a Mesh Hide Asset over to the body of another race by texture coordinates: a triangle of the other
    /// body is hidden when it lies where the hidden triangles of the source slot lie in the texture. This works
    /// between bodies that share a UV layout (HumanMale and HumanMale2, or the male and female UMA 3 bodies), where
    /// the meshes differ but the same spot of the texture is the same spot of the body.
    /// </summary>
    /// <remarks>
    /// Several slots of a body can share one texture (the UMA 2 torso, hands, legs and feet), and the cut between
    /// them is not the same on every race. So a hide for one slot is tried on every slot of the other body that
    /// uses the same texture space (<see cref="FindTargets"/>), and can give a hide for more than one of them.
    /// </remarks>
    public static class UMAMeshHideUVConverter
    {
        /// <summary>How far the UV bounds of two slots of the same kind may differ and still count as one layout.</summary>
        public const float BoundsTolerance = 0.04f;

        /// <summary>
        /// A slot gets no hide when what would be hidden on it is less than this part of the source's hidden
        /// area in the texture: a triangle or two that only touch the edge of the hidden patch.
        /// </summary>
        public const float SmallestShare = 0.01f;

        // Sample points are pulled this far from a triangle's corners towards its middle. A corner lies on the edge
        // of every triangle around it, hidden or not; a point just inside does not, so meshes with the same
        // triangles give the same hide with every strategy.
        private const float Inset = 0.15f;
        private const int GridSize = 128;
        private const float Epsilon = 1e-5f;

        /// <summary>What a conversion gave for one slot of the other body.</summary>
        public sealed class SlotResult
        {
            public SlotDataAsset Slot;
            public BitArray[] Flags;
            public int Hidden;
            public int Total;
        }

        /// <summary>
        /// Hidden triangles for a mesh, from the hidden triangles of another mesh with the same UV layout. Three
        /// points of each triangle (near its corners) are looked up in the source's hidden triangles: with Strict
        /// all three must be on a hidden one, with Weighted two, with Conservative one.
        /// </summary>
        /// <param name="sourceTriangles">Triangle indices of each source submesh.</param>
        /// <param name="sourceFlags">One flag for each triangle of each source submesh: true when hidden.</param>
        /// <param name="targetTriangles">Triangle indices of each submesh of the mesh to make flags for.</param>
        public static BitArray[] Transfer(Vector2[] sourceUV, int[][] sourceTriangles, BitArray[] sourceFlags, Vector2[] targetUV, int[][] targetTriangles,
            MeshHideAsset.TriangleHideStrategy strategy, out int hidden)
        {
            hidden = 0;
            var result = new BitArray[targetTriangles != null ? targetTriangles.Length : 0];
            for (int s = 0; s < result.Length; s++)
            {
                result[s] = new BitArray(targetTriangles[s] != null ? targetTriangles[s].Length / 3 : 0);
            }
            if (sourceUV == null || targetUV == null || sourceTriangles == null || sourceFlags == null)
            {
                return result;
            }

            // The hidden source triangles, as UV corners.
            var corners = new List<Vector2>();
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int s = 0; s < sourceTriangles.Length && s < sourceFlags.Length; s++)
            {
                int[] triangles = sourceTriangles[s];
                BitArray flags = sourceFlags[s];
                if (triangles == null || flags == null) continue;
                for (int t = 0; t < flags.Count && t * 3 + 2 < triangles.Length; t++)
                {
                    if (!flags[t]) continue;
                    for (int c = 0; c < 3; c++)
                    {
                        int index = triangles[t * 3 + c];
                        Vector2 uv = index >= 0 && index < sourceUV.Length ? sourceUV[index] : Vector2.zero;
                        corners.Add(uv);
                        min = Vector2.Min(min, uv);
                        max = Vector2.Max(max, uv);
                    }
                }
            }
            if (corners.Count == 0)
            {
                return result;
            }

            // A grid over them, so a point is tested against the few triangles near it.
            Vector2 size = new Vector2(Mathf.Max(max.x - min.x, 1e-6f), Mathf.Max(max.y - min.y, 1e-6f));
            var cells = new List<int>[GridSize * GridSize];
            for (int t = 0; t < corners.Count / 3; t++)
            {
                Vector2 a = corners[t * 3], b = corners[t * 3 + 1], c = corners[t * 3 + 2];
                int x0 = Cell(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - Epsilon, min.x, size.x);
                int x1 = Cell(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + Epsilon, min.x, size.x);
                int y0 = Cell(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - Epsilon, min.y, size.y);
                int y1 = Cell(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + Epsilon, min.y, size.y);
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        List<int> cell = cells[y * GridSize + x];
                        if (cell == null) cells[y * GridSize + x] = cell = new List<int>();
                        cell.Add(t);
                    }
                }
            }

            for (int s = 0; s < result.Length; s++)
            {
                int[] triangles = targetTriangles[s];
                if (triangles == null) continue;
                for (int t = 0; t < result[s].Count; t++)
                {
                    int ia = triangles[t * 3], ib = triangles[t * 3 + 1], ic = triangles[t * 3 + 2];
                    if (ia < 0 || ib < 0 || ic < 0 || ia >= targetUV.Length || ib >= targetUV.Length || ic >= targetUV.Length) continue;
                    Vector2 a = targetUV[ia], b = targetUV[ib], c = targetUV[ic];
                    Vector2 middle = (a + b + c) / 3f;
                    int on = (OnHidden(Vector2.Lerp(a, middle, Inset), corners, cells, min, max, size) ? 1 : 0)
                             + (OnHidden(Vector2.Lerp(b, middle, Inset), corners, cells, min, max, size) ? 1 : 0)
                             + (OnHidden(Vector2.Lerp(c, middle, Inset), corners, cells, min, max, size) ? 1 : 0);
                    bool hide = strategy == MeshHideAsset.TriangleHideStrategy.Strict ? on == 3
                        : strategy == MeshHideAsset.TriangleHideStrategy.Weighted ? on >= 2 : on >= 1;
                    if (hide)
                    {
                        result[s][t] = true;
                        hidden++;
                    }
                }
            }
            return result;
        }

        private static int Cell(float value, float min, float size)
        {
            return Mathf.Clamp((int)((value - min) / size * GridSize), 0, GridSize - 1);
        }

        private static bool OnHidden(Vector2 point, List<Vector2> corners, List<int>[] cells, Vector2 min, Vector2 max, Vector2 size)
        {
            if (point.x < min.x - Epsilon || point.y < min.y - Epsilon || point.x > max.x + Epsilon || point.y > max.y + Epsilon) return false;
            List<int> cell = cells[Cell(point.y, min.y, size.y) * GridSize + Cell(point.x, min.x, size.x)];
            if (cell == null) return false;
            for (int i = 0; i < cell.Count; i++)
            {
                int t = cell[i] * 3;
                if (InTriangle(point, corners[t], corners[t + 1], corners[t + 2])) return true;
            }
            return false;
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b);
            float d2 = Cross(p, b, c);
            float d3 = Cross(p, c, a);
            bool negative = d1 < -1e-9f || d2 < -1e-9f || d3 < -1e-9f;
            bool positive = d1 > 1e-9f || d2 > 1e-9f || d3 > 1e-9f;
            return !(negative && positive);
        }

        private static float Cross(Vector2 p, Vector2 a, Vector2 b)
        {
            return (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        }

        /// <summary>The slots of a race's body (its base recipe) that have a mesh.</summary>
        public static List<SlotData> BodySlots(RaceData race)
        {
            var result = new List<SlotData>();
            UMAData.UMARecipe recipe = race != null && race.baseRaceRecipe != null ? race.baseRaceRecipe.GetCachedRecipe(true) : null;
            SlotData[] slots = recipe != null ? recipe.GetAllSlots() : null;
            for (int i = 0; slots != null && i < slots.Length; i++)
            {
                SlotData slot = slots[i];
                if (slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData) || slot.asset.meshData.uv == null) continue;
                if (!result.Exists(r => r.asset == slot.asset)) result.Add(slot);
            }
            return result;
        }

        /// <summary>True when the body of the race has the slot (a baked copy counts as its base slot).</summary>
        public static bool HasSlot(RaceData race, string slotName)
        {
            string name = UMAMeshHideAutoGenerator.BaseSlotName(slotName);
            return BodySlots(race).Exists(s => s.slotName == name);
        }

        // Slots that are drawn with the same first overlay share one texture, so one UV space.
        private static string SpaceOf(SlotData slot)
        {
            return slot.OverlayCount > 0 && slot.GetOverlay(0) != null && slot.GetOverlay(0).asset != null ? slot.GetOverlay(0).overlayName : "\n" + slot.slotName;
        }

        private static Rect BoundsOf(SlotDataAsset slot)
        {
            Vector2[] uv = slot.meshData.uv;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < uv.Length; i++)
            {
                min = Vector2.Min(min, uv[i]);
                max = Vector2.Max(max, uv[i]);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static bool SameBounds(Rect a, Rect b)
        {
            return Mathf.Abs(a.xMin - b.xMin) <= BoundsTolerance && Mathf.Abs(a.xMax - b.xMax) <= BoundsTolerance
                   && Mathf.Abs(a.yMin - b.yMin) <= BoundsTolerance && Mathf.Abs(a.yMax - b.yMax) <= BoundsTolerance;
        }

        /// <summary>
        /// The slots of another race's body that share the UV space of a slot: the ones a hide for the slot can
        /// be carried over to. Empty, with the reason, when the other body is laid out differently.
        /// </summary>
        /// <param name="sourceRace">A race whose body has <paramref name="sourceSlot"/>; null when none is known, then the slot stands alone.</param>
        public static List<SlotDataAsset> FindTargets(SlotDataAsset sourceSlot, RaceData sourceRace, RaceData targetRace, out string problem)
        {
            problem = null;
            var targets = new List<SlotDataAsset>();
            if (sourceSlot == null || UMAMeshData.IsNullOrEmptyMeshData(sourceSlot.meshData) || sourceSlot.meshData.uv == null)
            {
                problem = "the slot the hide acts on has no mesh";
                return targets;
            }
            string sourceName = UMAMeshHideAutoGenerator.BaseSlotName(sourceSlot.slotName);

            // The slots that share the source slot's texture on its own body.
            var sourceSpace = new List<SlotDataAsset>();
            List<SlotData> sourceBody = BodySlots(sourceRace);
            SlotData inBody = sourceBody.Find(s => s.slotName == sourceName);
            if (inBody != null)
            {
                string space = SpaceOf(inBody);
                foreach (SlotData slot in sourceBody)
                {
                    if (SpaceOf(slot) == space) sourceSpace.Add(slot.asset);
                }
            }
            else
            {
                sourceSpace.Add(sourceSlot);
            }

            List<SlotData> targetBody = BodySlots(targetRace);
            if (targetBody.Count == 0)
            {
                problem = "the race has no base recipe with slots";
                return targets;
            }
            var spaces = new List<string>();
            foreach (SlotData slot in targetBody)
            {
                if (!spaces.Contains(SpaceOf(slot))) spaces.Add(SpaceOf(slot));
            }

            // The same slots: the same layout for sure (the UMA 3 bodies).
            string found = null;
            foreach (string space in spaces)
            {
                if (targetBody.Exists(t => SpaceOf(t) == space && t.slotName == sourceName))
                {
                    found = space;
                    break;
                }
            }
            // Else slots of the same kind (Hands, Torso) that take up the same part of the texture.
            if (found == null)
            {
                foreach (string space in spaces)
                {
                    int same = 0, different = 0;
                    foreach (SlotData target in targetBody)
                    {
                        if (SpaceOf(target) != space) continue;
                        string label = UMAMeshHideAutoGenerator.SlotLabel(target.asset);
                        foreach (SlotDataAsset source in sourceSpace)
                        {
                            if (UMAMeshHideAutoGenerator.SlotLabel(source) != label) continue;
                            if (SameBounds(BoundsOf(source), BoundsOf(target.asset))) same++;
                            else different++;
                        }
                    }
                    if (same > 0 && different == 0)
                    {
                        found = space;
                        break;
                    }
                }
            }
            if (found == null)
            {
                problem = "its body is laid out differently in the texture, so texture coordinates cannot match the two";
                return targets;
            }
            foreach (SlotData target in targetBody)
            {
                if (SpaceOf(target) == found) targets.Add(target.asset);
            }
            return targets;
        }

        /// <summary>
        /// Carries a hide over to the body of another race: flags for each slot of that body that shares the
        /// hide's UV space and ends up with something hidden. Nothing is saved.
        /// </summary>
        /// <param name="sourceSlot">The slot the hide's flags were made for.</param>
        public static List<SlotResult> Convert(MeshHideAsset hide, SlotDataAsset sourceSlot, RaceData sourceRace, RaceData targetRace,
            MeshHideAsset.TriangleHideStrategy strategy, out string problem)
        {
            var results = new List<SlotResult>();
            List<SlotDataAsset> targets = FindTargets(sourceSlot, sourceRace, targetRace, out problem);
            if (problem != null || hide == null) return results;
            BitArray[] sourceFlags = hide.triangleFlags;
            int[][] sourceTriangles = TrianglesOf(sourceSlot);
            if (sourceFlags == null || sourceFlags.Length != sourceTriangles.Length)
            {
                problem = "the hide does not fit its slot '" + sourceSlot.slotName + "' any more";
                return results;
            }
            for (int s = 0; s < sourceFlags.Length; s++)
            {
                if (sourceFlags[s] == null || sourceFlags[s].Count != sourceTriangles[s].Length / 3)
                {
                    problem = "the hide does not fit its slot '" + sourceSlot.slotName + "' any more";
                    return results;
                }
            }
            float sourceArea = HiddenArea(sourceSlot.meshData.uv, sourceTriangles, sourceFlags);
            foreach (SlotDataAsset target in targets)
            {
                int[][] triangles = TrianglesOf(target);
                BitArray[] flags = Transfer(sourceSlot.meshData.uv, sourceTriangles, sourceFlags, target.meshData.uv, triangles, strategy, out int hidden);
                if (hidden == 0 || HiddenArea(target.meshData.uv, triangles, flags) < sourceArea * SmallestShare) continue;
                int total = 0;
                for (int s = 0; s < flags.Length; s++) total += flags[s].Count;
                results.Add(new SlotResult { Slot = target, Flags = flags, Hidden = hidden, Total = total });
            }
            return results;
        }

        /// <summary>The area the hidden triangles take up in the texture.</summary>
        public static float HiddenArea(Vector2[] uv, int[][] triangles, BitArray[] flags)
        {
            float area = 0f;
            for (int s = 0; uv != null && triangles != null && flags != null && s < triangles.Length && s < flags.Length; s++)
            {
                for (int t = 0; triangles[s] != null && flags[s] != null && t < flags[s].Count && t * 3 + 2 < triangles[s].Length; t++)
                {
                    if (!flags[s][t]) continue;
                    Vector2 a = uv[triangles[s][t * 3]], b = uv[triangles[s][t * 3 + 1]], c = uv[triangles[s][t * 3 + 2]];
                    area += Mathf.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) * 0.5f;
                }
            }
            return area;
        }

        /// <summary>The base-LOD triangles of each submesh of a slot.</summary>
        public static int[][] TrianglesOf(SlotDataAsset slot)
        {
            int count = slot != null && slot.meshData != null && slot.meshData.submeshes != null ? slot.meshData.submeshes.Length : 0;
            var triangles = new int[count][];
            for (int s = 0; s < count; s++)
            {
                triangles[s] = slot.meshData.submeshes[s] != null ? slot.meshData.submeshes[s].getManagedTriangles(0) : Array.Empty<int>();
                if (triangles[s] == null) triangles[s] = Array.Empty<int>();
            }
            return triangles;
        }
    }
}
