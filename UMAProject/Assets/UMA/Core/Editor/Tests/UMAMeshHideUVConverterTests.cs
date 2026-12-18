using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Mesh Hide Assets carried to another mesh by texture coordinates (<see cref="UMAMeshHideUVConverter"/>): the
    /// triangle test on small grids, and which slots of the standard races a hide can be carried to.
    /// </summary>
    public sealed class UMAMeshHideUVConverterTests
    {
        // A square of n by n cells over the whole texture, two triangles a cell.
        private static void Grid(int n, out Vector2[] uv, out int[][] triangles)
        {
            uv = new Vector2[(n + 1) * (n + 1)];
            for (int y = 0; y <= n; y++)
            {
                for (int x = 0; x <= n; x++) uv[y * (n + 1) + x] = new Vector2(x / (float)n, y / (float)n);
            }
            var list = new List<int>();
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int a = y * (n + 1) + x, b = a + 1, c = a + n + 1, d = c + 1;
                    list.AddRange(new[] { a, b, c, b, d, c });
                }
            }
            triangles = new[] { list.ToArray() };
        }

        // The triangles whose middle is left of u.
        private static BitArray[] LeftOf(float u, Vector2[] uv, int[][] triangles)
        {
            var flags = new BitArray(triangles[0].Length / 3);
            for (int t = 0; t < flags.Count; t++)
            {
                float middle = (uv[triangles[0][t * 3]].x + uv[triangles[0][t * 3 + 1]].x + uv[triangles[0][t * 3 + 2]].x) / 3f;
                flags[t] = middle < u;
            }
            return new[] { flags };
        }

        [Test]
        public void TheSameMeshGetsTheSameHideWithEveryStrategy()
        {
            Grid(6, out Vector2[] uv, out int[][] triangles);
            // An uneven patch: every third triangle of the left two thirds.
            BitArray[] source = LeftOf(0.67f, uv, triangles);
            for (int t = 0; t < source[0].Count; t += 3) source[0][t] = false;
            int expected = 0;
            foreach (bool on in source[0]) expected += on ? 1 : 0;

            foreach (MeshHideAsset.TriangleHideStrategy strategy in System.Enum.GetValues(typeof(MeshHideAsset.TriangleHideStrategy)))
            {
                BitArray[] result = UMAMeshHideUVConverter.Transfer(uv, triangles, source, uv, triangles, strategy, out int hidden);
                Assert.AreEqual(expected, hidden, strategy.ToString());
                for (int t = 0; t < source[0].Count; t++) Assert.AreEqual(source[0][t], result[0][t], strategy + " triangle " + t);
            }
        }

        [Test]
        public void TheStrategyDecidesTheTrianglesAcrossTheEdge()
        {
            // Hidden: the left half of a coarse mesh. The other mesh has a column of cells across that edge.
            Grid(2, out Vector2[] sourceUV, out int[][] sourceTriangles);
            BitArray[] source = LeftOf(0.5f, sourceUV, sourceTriangles);
            Grid(3, out Vector2[] targetUV, out int[][] targetTriangles);

            UMAMeshHideUVConverter.Transfer(sourceUV, sourceTriangles, source, targetUV, targetTriangles, MeshHideAsset.TriangleHideStrategy.Strict, out int strict);
            UMAMeshHideUVConverter.Transfer(sourceUV, sourceTriangles, source, targetUV, targetTriangles, MeshHideAsset.TriangleHideStrategy.Weighted, out int weighted);
            UMAMeshHideUVConverter.Transfer(sourceUV, sourceTriangles, source, targetUV, targetTriangles, MeshHideAsset.TriangleHideStrategy.Conservative, out int conservative);

            // The left column whole; of the middle column, the triangles with two corners on the left, then all.
            Assert.AreEqual(6, strict);
            Assert.AreEqual(9, weighted);
            Assert.AreEqual(12, conservative);
        }

        [Test]
        public void NothingHiddenGivesNothing()
        {
            Grid(2, out Vector2[] uv, out int[][] triangles);
            var none = new[] { new BitArray(triangles[0].Length / 3) };
            BitArray[] result = UMAMeshHideUVConverter.Transfer(uv, triangles, none, uv, triangles, MeshHideAsset.TriangleHideStrategy.Conservative, out int hidden);
            Assert.AreEqual(0, hidden);
            Assert.AreEqual(triangles[0].Length / 3, result[0].Count);
        }

        private static RaceData Race(string name)
        {
            return UMAAssetIndexer.Instance != null ? UMAAssetIndexer.Instance.GetAsset<RaceData>(name) : null;
        }

        [Test]
        public void AUma2HandsHideGoesToTheBodySlotsOfAnotherUma2Race()
        {
            RaceData from = Race("HumanMale"), to = Race("HumanMale2");
            if (from == null || to == null) Assert.Ignore("HumanMale and HumanMale2 are not both in the Global Library.");
            SlotData hands = UMAMeshHideUVConverter.BodySlots(from).Find(s => s.slotName == "MaleHands");
            if (hands == null) Assert.Ignore("HumanMale has no MaleHands slot.");

            List<SlotDataAsset> targets = UMAMeshHideUVConverter.FindTargets(hands.asset, from, to, out string problem);
            Assert.IsNull(problem);
            // The slots that share the body texture, and not the head.
            Assert.IsTrue(targets.Exists(t => t.slotName == "M_Athletic_Hands"));
            Assert.IsTrue(targets.Exists(t => t.slotName == "M_Athletic_Torso"));
            Assert.IsFalse(targets.Exists(t => t.slotName == "M_Athletic_Head"));
        }

        [Test]
        public void ABodyWithAnotherLayoutIsRefused()
        {
            RaceData from = Race("HumanMale"), to = Race("Human Male 3.0");
            if (from == null || to == null) Assert.Ignore("HumanMale and Human Male 3.0 are not both in the Global Library.");
            SlotData legs = UMAMeshHideUVConverter.BodySlots(from).Find(s => s.slotName == "MaleLegs");
            if (legs == null) Assert.Ignore("HumanMale has no MaleLegs slot.");

            List<SlotDataAsset> targets = UMAMeshHideUVConverter.FindTargets(legs.asset, from, to, out string problem);
            Assert.IsNotNull(problem);
            Assert.AreEqual(0, targets.Count);
        }
    }
}
