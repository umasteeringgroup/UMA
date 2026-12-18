using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Mesh Hide Assets carried to another body by where the bodies lie (<see cref="UMAMeshHideSurfaceConverter"/>):
    /// the nearest-skin lookup and its bone guard on small hand-made sheets, the strategies, and which of the
    /// standard races can be put in one pose.
    /// </summary>
    public sealed class UMAMeshHideSurfaceConverterTests
    {
        // A one-metre square at a height, two triangles, facing up or down. Every vertex is moved by one bone.
        private static float AddSheet(UMAMeshHideSurfaceConverter.Surface surface, float height, bool facingUp, bool hidden, int bone, float fromX = 0f, float toX = 1f)
        {
            var positions = new[]
            {
                new Vector3(fromX, height, 0f), new Vector3(fromX, height, 1f), new Vector3(toX, height, 0f), new Vector3(toX, height, 1f),
            };
            Vector3 normal = facingUp ? Vector3.up : Vector3.down;
            var normals = new[] { normal, normal, normal, normal };
            int[] triangles = facingUp ? new[] { 0, 1, 2, 2, 1, 3 } : new[] { 0, 2, 1, 2, 3, 1 };
            int[][] bones = bone != 0 ? new[] { new[] { bone }, new[] { bone }, new[] { bone }, new[] { bone } } : null;
            return surface.Add(positions, normals, bones, triangles, new BitArray(2, hidden));
        }

        [Test]
        public void APointLandsOnTheNearestSkin()
        {
            var surface = new UMAMeshHideSurfaceConverter.Surface(null);
            // The left half hidden, the right half not.
            float area = AddSheet(surface, 0f, true, true, 0, 0f, 0.5f);
            AddSheet(surface, 0f, true, false, 0, 0.5f, 1f);
            Assert.AreEqual(0.5f, area, 1e-4f);

            Assert.IsTrue(surface.IsHidden(new Vector3(0.2f, 0.01f, 0.5f), Vector3.up, null));
            Assert.IsFalse(surface.IsHidden(new Vector3(0.8f, 0.01f, 0.5f), Vector3.up, null));
            // Too far from any skin to say.
            Assert.IsFalse(surface.IsHidden(new Vector3(0.2f, UMAMeshHideSurfaceConverter.MaxDistance + 0.05f, 0.5f), Vector3.up, null));
        }

        [Test]
        public void ASurfaceThatFacesAwayCountsAsFurther()
        {
            var surface = new UMAMeshHideSurfaceConverter.Surface(null);
            // Hidden skin just above the point, but facing down: the inside of the other leg. Visible skin below, facing up.
            AddSheet(surface, 0.01f, false, true, 0);
            AddSheet(surface, -0.03f, true, false, 0);

            Assert.IsFalse(surface.IsHidden(new Vector3(0.5f, 0f, 0.5f), Vector3.up, null));
            // With the point facing the other way the near sheet is the right one.
            Assert.IsTrue(surface.IsHidden(new Vector3(0.5f, 0f, 0.5f), Vector3.down, null));
        }

        [Test]
        public void APointOnlyTakesSkinOfItsOwnLimb()
        {
            var surface = new UMAMeshHideSurfaceConverter.Surface(null);
            // Two fingers side by side: the hidden one (bone 1) a little further from the point than the visible one (bone 2).
            AddSheet(surface, 0f, true, true, 1);
            AddSheet(surface, 0.02f, true, false, 2);
            var point = new Vector3(0.5f, 0.015f, 0.5f);

            Assert.IsFalse(surface.IsHidden(point, Vector3.up, null), "without bones the nearest skin wins");
            Assert.IsFalse(surface.IsHidden(point, Vector3.up, new[] { 2 }));
            Assert.IsTrue(surface.IsHidden(point, Vector3.up, new[] { 1 }), "the nearer skin is another limb's");
            // A point on a limb the surface does not have lands nowhere.
            Assert.IsFalse(surface.IsHidden(point, Vector3.up, new[] { 3 }));
        }

        [Test]
        public void TheStrategyCountsTheCornersThatLand()
        {
            // Four triangles in a row with 3, 2, 1 and 0 corners on hidden skin.
            var part = new UMAMeshHideSurfaceConverter.Part
            {
                Positions = new[]
                {
                    new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f),
                    new Vector3(1f, 0f, 1f), new Vector3(2f, 0f, 0f), new Vector3(2f, 0f, 1f),
                },
                Triangles = new[] { new[] { 0, 1, 2, 1, 2, 3, 1, 3, 4, 3, 4, 5 } },
            };
            var matches = new List<UMAMeshHideSurfaceConverter.Match>
            {
                new UMAMeshHideSurfaceConverter.Match { Part = part, Hidden = new[] { true, true, true, false, false, false } },
            };

            Assert.AreEqual(1, UMAMeshHideSurfaceConverter.Apply(matches, MeshHideAsset.TriangleHideStrategy.Strict)[0].Hidden);
            Assert.AreEqual(2, UMAMeshHideSurfaceConverter.Apply(matches, MeshHideAsset.TriangleHideStrategy.Weighted)[0].Hidden);
            List<UMAMeshHideUVConverter.SlotResult> conservative = UMAMeshHideSurfaceConverter.Apply(matches, MeshHideAsset.TriangleHideStrategy.Conservative);
            Assert.AreEqual(3, conservative[0].Hidden);
            Assert.AreEqual(4, conservative[0].Total);
            Assert.IsFalse(conservative[0].Flags[0][3]);
        }

        [Test]
        public void ASliverIsLeftOut()
        {
            var part = new UMAMeshHideSurfaceConverter.Part
            {
                Positions = new[] { new Vector3(0f, 0f, 0f), new Vector3(0.01f, 0f, 0f), new Vector3(0f, 0f, 0.01f) },
                Triangles = new[] { new[] { 0, 1, 2 } },
            };
            var matches = new List<UMAMeshHideSurfaceConverter.Match>
            {
                // One tiny triangle against a square metre of hidden skin.
                new UMAMeshHideSurfaceConverter.Match { Part = part, Hidden = new[] { true, true, true }, SourceArea = 1f },
            };
            Assert.AreEqual(0, UMAMeshHideSurfaceConverter.Apply(matches, MeshHideAsset.TriangleHideStrategy.Conservative).Count);
        }

        private static RaceData Race(string name)
        {
            return UMAAssetIndexer.Instance != null ? UMAAssetIndexer.Instance.GetAsset<RaceData>(name) : null;
        }

        [Test]
        public void AUma3RaceAndTheUma2RaceItReplacesArePutInOnePose()
        {
            RaceData newer = Race("Human Male 3.0"), older = Race("HumanMale");
            if (newer == null || older == null) Assert.Ignore("Human Male 3.0 and HumanMale are not both in the Global Library.");
            if (newer.GetLegacyRig(out _) == null) Assert.Ignore("Human Male 3.0 has no Legacy Rig.");

            // Either way round.
            Assert.IsTrue(UMAMeshHideSurfaceConverter.TryPlace(older, newer, out UMAMeshHideSurfaceConverter.Placement placement, out string problem), problem);
            Assert.IsTrue(placement.PartsOf(newer).Count > 0);
            List<UMAMeshHideSurfaceConverter.Part> olderParts = placement.PartsOf(older);
            Assert.IsTrue(olderParts.Exists(p => p.Slot.slotName == "MaleHands"));
            // Skin only: no eyes or mouth.
            Assert.IsFalse(olderParts.Exists(p => p.Slot.slotName == "MaleEyes"));
            foreach (UMAMeshHideSurfaceConverter.Part part in olderParts)
            {
                Assert.AreEqual(part.Slot.meshData.vertexCount, part.Positions.Length, part.Slot.slotName);
                Assert.IsNotNull(part.Bones, part.Slot.slotName);
            }

            // The hands of the two bodies lie on each other: a hide for all of the UMA 2 hands lands on the UMA 3 arms slot.
            UMAMeshHideSurfaceConverter.Part hands = olderParts.Find(p => p.Slot.slotName == "MaleHands");
            var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
            try
            {
                hide.hideFlags = HideFlags.HideAndDontSave;
                hide.asset = hands.Slot;
                var all = new BitArray[hands.Triangles.Length];
                for (int s = 0; s < all.Length; s++) all[s] = new BitArray(hands.Triangles[s].Length / 3, true);
                hide.SaveSelectionForLOD(all, 0);
                List<UMAMeshHideUVConverter.SlotResult> results =
                    UMAMeshHideSurfaceConverter.Convert(hide, hands.Slot, placement, newer, MeshHideAsset.TriangleHideStrategy.Weighted, out problem);
                Assert.IsNull(problem);
                Assert.AreEqual(1, results.Count, "only the arms slot has the hands");
                Assert.AreEqual("UMA30_Body_UDIM1005", UMAMeshHideAutoGenerator.BaseSlotName(results[0].Slot.slotName));
                Assert.Greater(results[0].Hidden, 500);
                Assert.Less(results[0].Hidden, results[0].Total);
            }
            finally
            {
                Object.DestroyImmediate(hide);
            }
        }

        [Test]
        public void RacesWithoutALegacyRigBetweenThemAreNotPlaced()
        {
            RaceData male = Race("Human Male 3.0"), female = Race("HumanFemale");
            if (male == null || female == null) Assert.Ignore("Human Male 3.0 and HumanFemale are not both in the Global Library.");
            Assert.IsFalse(UMAMeshHideSurfaceConverter.TryPlace(male, female, out UMAMeshHideSurfaceConverter.Placement placement, out string problem));
            Assert.IsNull(placement);
            Assert.IsNotNull(problem);
        }
    }
}
