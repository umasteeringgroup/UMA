using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Automatic Mesh Hide Assets: the occlusion test on small hand-made geometry, and the whole
    /// generator on HumanMale30 wearing a copy of the UMA 2 Bard jacket recipe.
    /// </summary>
    public sealed class UMAMeshHideAutoGeneratorTests
    {
        private const string RacePath = "Assets/UMA/UMA3/Races/HumanMale30.asset";
        private const string RecipePath = UMA2ContentTestAssets.RpgStarter + "/Wardrobe/Bard/BardShirt.asset";
        private const string TempFolder = "Assets/UMA_MeshHideTestTemp";

        [TearDown]
        public void TearDown()
        {
            if (AssetDatabase.IsValidFolder(TempFolder))
            {
                AssetDatabase.DeleteAsset(TempFolder);
            }
        }

        // --- the occlusion test on its own -------------------------------------------------------

        /// <summary>A one-metre square at the given height. Facing up, its surface normal is +y.</summary>
        private static UMAMeshHideOcclusion.OccluderSet Sheet(float height, bool facingUp = true)
        {
            var positions = new[]
            {
                new Vector3(0f, height, 0f), new Vector3(0f, height, 1f), new Vector3(1f, height, 0f), new Vector3(1f, height, 1f),
            };
            int[] triangles = facingUp ? new[] { 0, 1, 2, 2, 1, 3 } : new[] { 0, 2, 1, 2, 3, 1 };
            var set = new UMAMeshHideOcclusion.OccluderSet();
            set.Add(positions, triangles);
            Assert.AreEqual(2, set.TriangleCount);
            return set;
        }

        // Skin lying flat at height zero, facing up: three vertices under the sheet, three beside it.
        private static readonly Vector3[] SkinPositions =
        {
            new Vector3(0.25f, 0f, 0.25f), new Vector3(0.75f, 0f, 0.25f), new Vector3(0.25f, 0f, 0.75f),
            new Vector3(2f, 0f, 0.5f), new Vector3(2.5f, 0f, 0.5f), new Vector3(2f, 0f, 1f),
        };

        private static Vector3[] SkinNormals()
        {
            var normals = new Vector3[SkinPositions.Length];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            return normals;
        }

        private static bool[] Covered(UMAMeshHideOcclusion.OccluderSet occluders, UMAMeshHideOcclusionSettings settings = null)
        {
            return UMAMeshHideOcclusion.FindCoveredVertices(SkinPositions, SkinNormals(), occluders, settings ?? new UMAMeshHideOcclusionSettings());
        }

        [Test]
        public void ClothingLyingOverTheSkinCoversOnlyWhatIsUnderIt()
        {
            CollectionAssert.AreEqual(new[] { true, true, true, false, false, false }, Covered(Sheet(0.03f)));
        }

        [Test]
        public void TheThreeStrategiesTurnCoveredVerticesIntoHiddenTriangles()
        {
            int[] triangles = { 0, 1, 2, 2, 1, 3, 3, 4, 5 };
            bool[] covered = { true, true, true, false, false, false };   // all three, two, none

            BitArray strict = UMAMeshHideOcclusion.FindHiddenTriangles(triangles, covered, MeshHideAsset.TriangleHideStrategy.Strict, out int strictCount);
            BitArray weighted = UMAMeshHideOcclusion.FindHiddenTriangles(triangles, covered, MeshHideAsset.TriangleHideStrategy.Weighted, out int weightedCount);
            UMAMeshHideOcclusion.FindHiddenTriangles(triangles, covered, MeshHideAsset.TriangleHideStrategy.Conservative, out int conservativeCount);

            Assert.AreEqual(1, strictCount);
            Assert.IsTrue(strict[0]);
            Assert.IsFalse(strict[1]);
            Assert.AreEqual(2, weightedCount);
            Assert.IsTrue(weighted[1]);
            Assert.AreEqual(2, conservativeCount);
            Assert.AreEqual(3, strict.Count, "one flag per triangle");

            covered[1] = false;
            covered[2] = false;   // only vertex 0 is covered now: triangle 0 has one covered vertex, the others none
            UMAMeshHideOcclusion.FindHiddenTriangles(triangles, covered, MeshHideAsset.TriangleHideStrategy.Weighted, out weightedCount);
            UMAMeshHideOcclusion.FindHiddenTriangles(triangles, covered, MeshHideAsset.TriangleHideStrategy.Conservative, out conservativeCount);
            Assert.AreEqual(0, weightedCount);
            Assert.AreEqual(1, conservativeCount);
        }

        // --- the generator on real data -----------------------------------------------------------

        private static int CountBits(BitArray[] masks)
        {
            int count = 0;
            if (masks == null) return 0;
            foreach (BitArray mask in masks)
            {
                if (mask == null) continue;
                for (int i = 0; i < mask.Count; i++)
                {
                    if (mask[i]) count++;
                }
            }
            return count;
        }

        [Test]
        public void TheJacketRecipeGetsHidesForTheBodyItCovers()
        {
            UMA2ContentTestAssets.RequireAsset(RecipePath);
            var race = AssetDatabase.LoadAssetAtPath<RaceData>(RacePath);
            Assert.IsNotNull(race, RacePath);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<UMATextRecipe>(RecipePath), RecipePath);
            Assert.IsTrue(UMARigRestPose.TryFromRace(race, out UMARigRestPose rig, out string reason), reason);

            // Work on a copy, so the project's own recipe is not touched.
            AssetDatabase.CreateFolder("Assets", "UMA_MeshHideTestTemp");
            string copyPath = TempFolder + "/JacketCopy.asset";
            Assert.IsTrue(AssetDatabase.CopyAsset(RecipePath, copyPath));
            var recipe = AssetDatabase.LoadAssetAtPath<UMATextRecipe>(copyPath);
            recipe.MeshHideAssets = new List<MeshHideAsset>();
            recipe.MeshHideAssetCollections = new List<MeshHideAssetCollection>();

            var messages = new List<string>();
            List<UMAMeshHideAutoGenerator.BodySlot> body = UMAMeshHideAutoGenerator.CollectBodySlots(race, rig, messages);
            Assert.That(body.Count, Is.GreaterThanOrEqualTo(5), string.Join(" | ", messages));
            int bakedBodySlots = 0;
            foreach (UMAMeshHideAutoGenerator.BodySlot slot in body)
            {
                Assert.IsTrue(EditorUtility.IsPersistent(slot.BaseSlot), slot.BaseSlot.slotName + " must be the project's base slot");
                StringAssert.DoesNotContain("_baked_", slot.BaseSlot.slotName);
                if (slot.BuiltSlotName.Contains("_baked_")) bakedBodySlots++;
            }
            Assert.That(bakedBodySlots, Is.GreaterThan(0), "HumanMale30 builds its body from baked slots; the test relies on that");

            var settings = new UMAMeshHideOcclusionSettings();
            UMAMeshHideAutoGenerator.RecipeResult result = UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, settings);
            AssetDatabase.SaveAssets();
            Debug.Log("[UMAMeshHideAutoGeneratorTests] " + result.Summary() + " | occluder triangles " + result.OccluderTriangles + " | " + string.Join(" | ", result.Messages));

            Assert.That(result.OccluderTriangles, Is.GreaterThan(1000), "the jacket's triangles");
            int bodyTriangles = 0;
            foreach (UMAMeshHideAutoGenerator.SlotResult slot in result.Slots) bodyTriangles += slot.TotalTriangles;
            Assert.That(result.HiddenTriangles, Is.InRange(bodyTriangles / 50, bodyTriangles * 4 / 5), "a jacket covers part of the body, not none of it and not nearly all");

            var created = new List<MeshHideAsset>();
            foreach (UMAMeshHideAutoGenerator.SlotResult slot in result.Slots)
            {
                if (slot.SlotName.Contains("Eye")) Assert.AreEqual(0, slot.HiddenTriangles, "a jacket does not cover the eyes");
                if (slot.HiddenTriangles == 0)
                {
                    Assert.IsNull(slot.Asset, slot.SlotName + ": no asset for a slot with nothing to hide");
                    continue;
                }
                Assert.IsNotNull(slot.Asset, slot.SlotName);
                StringAssert.StartsWith(TempFolder + "/" + UMAMeshHideAutoGenerator.FolderName + "/", AssetDatabase.GetAssetPath(slot.Asset));
                Assert.AreEqual(slot.SlotName, slot.Asset.AssetSlotName, "the hide names the base slot");
                StringAssert.DoesNotContain("_baked_", slot.Asset.AssetSlotName);
                Assert.AreEqual(slot.HiddenTriangles, slot.Asset.HiddenCount);
                CollectionAssert.Contains(recipe.MeshHideAssets, slot.Asset, "the hide is on the recipe");
                created.Add(slot.Asset);
            }
            Assert.That(created.Count, Is.GreaterThan(0));
            Assert.AreEqual(created.Count, recipe.MeshHideAssets.Count);

            // A HumanMale30 character is built from baked body slots. The avatar's own pass must give
            // those slots the masks, although the hides name the base slots.
            var avatarObject = new GameObject("MeshHideTestAvatar") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var avatar = avatarObject.AddComponent<DynamicCharacterAvatar>();
                avatar.editorTimeGeneration = false;
                avatar.showPlaceholder = false;
                avatar.activeRace.name = race.raceName;
                avatar.activeRace.data = race;
                avatar.predefinedDNA = new UMAPredefinedDNA();
                avatar.GenerateNow();
                avatar.enabled = false;
                UMAData.UMARecipe built = avatar.umaData.umaRecipe;
                var dictionary = new Dictionary<string, List<MeshHideAsset>>();
                MethodInfo process = typeof(DynamicCharacterAvatar).GetMethod("ProcessMeshHides", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.IsNotNull(process, "DynamicCharacterAvatar.ProcessMeshHides");
                process.Invoke(null, new object[] { dictionary, new List<UMATextRecipe> { recipe }, built });
                Assert.AreEqual(created.Count, dictionary.Count, "every hide found its slot in the character");
                built.MeshHideDictionary = dictionary;
                built.UpdateMeshHideMasks();
                int masked = 0;
                foreach (SlotData slot in built.slotDataList)
                {
                    if (slot == null || slot.meshHideMask == null) continue;
                    StringAssert.Contains("_baked_", slot.slotName, "the masked slots are the baked copies");
                    masked += CountBits(slot.meshHideMask);
                }
                Assert.AreEqual(result.HiddenTriangles, masked, "the character hides exactly the triangles the generator chose");
                try { avatar.CleanupGeneratedData(); } catch { }
            }
            finally
            {
                Object.DestroyImmediate(avatarObject);
            }

            // Running again updates the same assets and does not add them twice.
            var guids = new List<string>();
            foreach (MeshHideAsset asset in created) guids.Add(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)));
            settings.strategy = MeshHideAsset.TriangleHideStrategy.Conservative;
            UMAMeshHideAutoGenerator.RecipeResult conservative = UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, settings);
            AssetDatabase.SaveAssets();
            Assert.That(conservative.HiddenTriangles, Is.GreaterThan(result.HiddenTriangles), "Conservative hides more than Strict");
            foreach (MeshHideAsset asset in created)
            {
                CollectionAssert.Contains(guids, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)), "the asset kept its identity");
            }
            var unique = new HashSet<MeshHideAsset>(recipe.MeshHideAssets);
            Assert.AreEqual(unique.Count, recipe.MeshHideAssets.Count, "no hide is on the recipe twice");
            Assert.That(recipe.MeshHideAssets.Count, Is.GreaterThanOrEqualTo(created.Count));
        }

        // --- painted corrections and locks ---------------------------------------------------------

        /// <summary>A copy of the jacket recipe in the temp folder, with hides generated for it.</summary>
        private static UMATextRecipe MakeRecipeWithHides(out RaceData race, out UMARigRestPose rig, out List<UMAMeshHideAutoGenerator.BodySlot> body,
            out UMAMeshHideAutoGenerator.RecipeResult result)
        {
            UMA2ContentTestAssets.RequireAsset(RecipePath);
            race = AssetDatabase.LoadAssetAtPath<RaceData>(RacePath);
            Assert.IsNotNull(race, RacePath);
            Assert.IsTrue(UMARigRestPose.TryFromRace(race, out rig, out string reason), reason);
            AssetDatabase.CreateFolder("Assets", "UMA_MeshHideTestTemp");
            string copyPath = TempFolder + "/JacketCopy.asset";
            Assert.IsTrue(AssetDatabase.CopyAsset(RecipePath, copyPath));
            var recipe = AssetDatabase.LoadAssetAtPath<UMATextRecipe>(copyPath);
            recipe.MeshHideAssets = new List<MeshHideAsset>();
            recipe.MeshHideAssetCollections = new List<MeshHideAssetCollection>();
            body = UMAMeshHideAutoGenerator.CollectBodySlots(race, rig);
            result = UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, new UMAMeshHideOcclusionSettings());
            AssetDatabase.SaveAssets();
            Assert.That(result.HiddenTriangles, Is.GreaterThan(100));
            return recipe;
        }

        private static bool[][] Snapshot(BitArray[] flags)
        {
            var copy = new bool[flags.Length][];
            for (int s = 0; s < flags.Length; s++)
            {
                copy[s] = new bool[flags[s].Count];
                flags[s].CopyTo(copy[s], 0);
            }
            return copy;
        }

        [Test]
        public void PaintedMarksSurviveRegenerationAndALockedHideIsLeftAlone()
        {
            UMATextRecipe recipe = MakeRecipeWithHides(out RaceData race, out UMARigRestPose rig, out List<UMAMeshHideAutoGenerator.BodySlot> body,
                out UMAMeshHideAutoGenerator.RecipeResult first);

            // The hide with the most hidden triangles, and in it one hidden and one visible triangle.
            UMAMeshHideAutoGenerator.SlotResult chosen = null;
            foreach (UMAMeshHideAutoGenerator.SlotResult slot in first.Slots)
            {
                if (slot.Asset != null && (chosen == null || slot.HiddenTriangles > chosen.HiddenTriangles)) chosen = slot;
            }
            Assert.IsNotNull(chosen);
            MeshHideAsset hide = chosen.Asset;
            BitArray flags = hide.triangleFlags[0];
            int hiddenTriangle = -1, visibleTriangle = -1;
            for (int t = 0; t < flags.Count && (hiddenTriangle < 0 || visibleTriangle < 0); t++)
            {
                if (flags[t] && hiddenTriangle < 0) hiddenTriangle = t;
                if (!flags[t] && visibleTriangle < 0) visibleTriangle = t;
            }
            Assert.That(hiddenTriangle, Is.GreaterThanOrEqualTo(0));
            Assert.That(visibleTriangle, Is.GreaterThanOrEqualTo(0));

            // Paint the hidden one visible and the visible one hidden, then generate again.
            Assert.IsTrue(hide.SetAutoCorrection(0, hiddenTriangle, false));
            Assert.IsTrue(hide.SetAutoCorrection(0, visibleTriangle, true));
            UMAMeshHideAutoGenerator.RecipeResult second = UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, new UMAMeshHideOcclusionSettings());
            UMAMeshHideAutoGenerator.SlotResult again = second.Slots.Find(s => s.SlotName == chosen.SlotName);
            Assert.AreSame(hide, again.Asset);
            Assert.AreEqual(2, again.Corrections);
            Assert.IsFalse(hide.triangleFlags[0][hiddenTriangle], "the generator would hide it; the never-hide mark wins");
            Assert.IsTrue(hide.triangleFlags[0][visibleTriangle], "the generator would show it; the always-hide mark wins");
            Assert.AreEqual(chosen.HiddenTriangles, again.HiddenTriangles, "one fewer and one more");
            Assert.AreEqual(again.HiddenTriangles, hide.HiddenCount);
            StringAssert.Contains("2 painted", second.Summary());
            Assert.IsFalse(EditorUtility.IsDirty(hide), "a regenerated hide is saved at once");
            Assert.AreEqual(chosen.SlotName, hide.AssetSlotName);

            // A strategy that hides more still leaves the never-hide triangle alone.
            var conservative = new UMAMeshHideOcclusionSettings { strategy = MeshHideAsset.TriangleHideStrategy.Conservative };
            UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, conservative);
            Assert.IsFalse(hide.triangleFlags[0][hiddenTriangle]);
            Assert.That(hide.HiddenCount, Is.GreaterThan(again.HiddenTriangles));

            // Locked: nothing about the hide changes, whatever the settings, and it stays on the recipe.
            hide.autoGenerationLocked = true;
            bool[][] before = Snapshot(hide.triangleFlags);
            UMAMeshHideAutoGenerator.RecipeResult locked = UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, new UMAMeshHideOcclusionSettings());
            UMAMeshHideAutoGenerator.SlotResult lockedSlot = locked.Slots.Find(s => s.SlotName == chosen.SlotName);
            Assert.IsTrue(lockedSlot.Locked);
            Assert.AreSame(hide, lockedSlot.Asset);
            CollectionAssert.AreEqual(before, Snapshot(hide.triangleFlags), "a locked hide keeps the Conservative result it had");
            CollectionAssert.Contains(recipe.MeshHideAssets, hide);
            StringAssert.Contains("locked", locked.Summary());

            // Even with nothing covering the body, a locked hide is neither emptied nor taken off.
            var nothing = new UMAMeshHideOcclusionSettings { outwardDistance = 0f, inwardDistance = 0f };
            UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, nothing);
            CollectionAssert.AreEqual(before, Snapshot(hide.triangleFlags));
            CollectionAssert.Contains(recipe.MeshHideAssets, hide);

            // Unlocked, the same settings empty it except for the always-hide mark, which keeps it on the recipe.
            hide.autoGenerationLocked = false;
            UMAMeshHideAutoGenerator.Generate(recipe, race, rig, body, null, nothing);
            Assert.AreEqual(1, hide.HiddenCount, "only the triangle painted hidden");
            Assert.IsTrue(hide.triangleFlags[0][visibleTriangle]);
            CollectionAssert.Contains(recipe.MeshHideAssets, hide);
        }

        /// <summary>A ray in avatar space that meets the given triangle of a body part before anything else, or null.</summary>
        private static Ray? RayOnto(UMAMeshHidePainter painter, UMAMeshHidePainter.BodyPart part, int submesh, int triangle)
        {
            int[] triangles = part.Triangles[submesh];
            int a = triangles[triangle * 3], b = triangles[triangle * 3 + 1], c = triangles[triangle * 3 + 2];
            Vector3 centre = (part.Positions[a] + part.Positions[b] + part.Positions[c]) / 3f;
            Vector3 normal = (part.Normals[a] + part.Normals[b] + part.Normals[c]).normalized;
            var ray = new Ray(centre + normal * 0.05f, -normal);
            if (painter.Raycast(ray, out UMAMeshHidePainter.Hit hit) && hit.Part == part && hit.Submesh == submesh && hit.Triangle == triangle)
            {
                return ray;
            }
            return null;
        }

        /// <summary>The first triangle of a part in the wanted state that a ray from outside can reach.</summary>
        private static Ray FindRay(UMAMeshHidePainter painter, UMAMeshHidePainter.BodyPart part, bool hidden, out int submesh, out int triangle, int skip = 0)
        {
            for (submesh = 0; submesh < part.Hidden.Length; submesh++)
            {
                for (triangle = 0; triangle < part.Hidden[submesh].Count; triangle++)
                {
                    if (part.Hidden[submesh][triangle] != hidden)
                    {
                        continue;
                    }
                    Ray? ray = RayOnto(painter, part, submesh, triangle);
                    if (ray.HasValue && skip-- <= 0)
                    {
                        return ray.Value;
                    }
                }
            }
            Assert.Fail("no reachable " + (hidden ? "hidden" : "visible") + " triangle on " + part.BaseSlotName);
            submesh = triangle = -1;
            return default;
        }
    }
}
