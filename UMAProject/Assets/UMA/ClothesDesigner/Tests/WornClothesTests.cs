#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UMA.CharacterSystem;
using UMA.Editors;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>
    /// Worn Underneath: wardrobe clothes put on the designer's body, so new clothes are made over them. They are
    /// collided with, but kept out of the weights a bake copies.
    /// </summary>
    public sealed class WornClothesTests
    {
        private readonly List<Object> made = new List<Object>();

        [TearDown]
        public void Clean()
        {
            foreach (Object o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        private UMAWardrobeRecipe Recipe(string name, string wardrobeSlot, params string[] races)
        {
            var recipe = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            recipe.name = name;
            recipe.wardrobeSlot = wardrobeSlot;
            recipe.compatibleRaces = new List<string>(races);
            made.Add(recipe);
            return recipe;
        }

        private RaceData Race(string name, params string[] crossCompatible)
        {
            var race = ScriptableObject.CreateInstance<RaceData>();
            race.name = name;
            race._oldRaceName = name;
            race.SetCrossCompatibleRaces(new List<string>(crossCompatible));
            made.Add(race);
            return race;
        }

        [Test]
        public void IsCompatible_FollowsTheAvatarsRule()
        {
            RaceData elf = Race("Test Elf", "Test Human");
            Assert.That(WornClothes.IsCompatible(Recipe("Own", "Chest", "Test Elf"), elf), Is.True);
            Assert.That(WornClothes.IsCompatible(Recipe("Cross", "Chest", "Test Human"), elf), Is.True, "a race it is cross-compatible with");
            Assert.That(WornClothes.IsCompatible(Recipe("Any", "Chest"), elf), Is.True, "no compatible races: any race");
            Assert.That(WornClothes.IsCompatible(Recipe("Other", "Chest", "Test Dwarf"), elf), Is.False);
            Assert.That(WornClothes.IsCompatible(Recipe("Nowhere", "None", "Test Elf"), elf), Is.False, "the wardrobe slot None is never worn");
            Assert.That(WornClothes.IsCompatible(null, elf), Is.False);
            Assert.That(WornClothes.IsCompatible(Recipe("No race", "Chest"), null), Is.False);
        }

        [Test]
        public void WithAdded_TakesOffWhatIsWornInTheSameWardrobeSlot_AndWithRemovedTakesOneOff()
        {
            UMAWardrobeRecipe shirt = Recipe("Shirt", "Chest"), trousers = Recipe("Trousers", "Legs"), tee = Recipe("Tee", "Chest");
            var worn = new List<UMAWardrobeRecipe> { shirt, null, trousers };
            List<UMAWardrobeRecipe> added = WornClothes.WithAdded(worn, tee);
            Assert.That(added, Is.EqualTo(new[] { trousers, tee }), "one recipe a wardrobe slot, as on a character; missing ones dropped");
            Assert.That(worn, Is.EqualTo(new[] { shirt, null, trousers }), "the list given is not changed (Undo records the fit's own)");
            Assert.That(WornClothes.WithAdded(added, tee), Is.EqualTo(new[] { trousers, tee }), "wearing it again changes nothing");
            Assert.That(WornClothes.WithRemoved(added, trousers), Is.EqualTo(new[] { tee }));
            Assert.That(WornClothes.Same(added, new List<UMAWardrobeRecipe> { trousers, tee }), Is.True);
            Assert.That(WornClothes.Same(added, new List<UMAWardrobeRecipe> { tee, trousers }), Is.False);
            Assert.That(WornClothes.Same(null, new List<UMAWardrobeRecipe>()), Is.True);
        }

        [Test]
        public void WeightDonor_LeavesWornClothesOut_AndArmTrianglesFollowTheDonorsNumbers()
        {
            using (var capsule = new CapsuleBodyFixture())
            {
                BodyReference body = capsule.Body;
                UMASlotSkinTransfer.TriangleInfo[] triangles = body.Surface.Triangles;
                // The upper half of the capsule stands for a shirt worn underneath, and every third triangle is "arm".
                var marked = new UMASlotSkinTransfer.TriangleInfo[triangles.Length];
                float middle = (CapsuleBodyFixture.Bottom + CapsuleBodyFixture.Top) * 0.5f;
                int wornCount = 0;
                for (int t = 0; t < triangles.Length; t++)
                {
                    UMASlotSkinTransfer.TriangleInfo o = triangles[t];
                    bool worn = (o.A.y + o.B.y + o.C.y) / 3f > middle;
                    if (worn) wornCount++;
                    marked[t] = new UMASlotSkinTransfer.TriangleInfo(o.RendererIndex, o.RendererName, o.SlotIndex, worn ? "Test Shirt" : "Test Body", o.SubmeshIndex, o.SubmeshTriangleIndex,
                        o.Index0, o.Index1, o.Index2, o.A, o.B, o.C);
                }
                body.Surface.Triangles = marked;
                body.ArmVertex = new bool[body.Surface.VertexWeights.Length];
                for (int v = 0; v < body.ArmVertex.Length; v++) body.ArmVertex[v] = v % 3 == 0;
                body.WornSlots.Add("Test Shirt");
                Assume.That(wornCount, Is.GreaterThan(0).And.LessThan(marked.Length));

                UMA.Editors.Weighting.UMAWeightDonor donor = body.WeightDonor;
                Assert.That(donor.TriangleCount, Is.EqualTo(marked.Length - wornCount), "the worn triangles give no weights");
                int d = 0;
                for (int t = 0; t < marked.Length; t++)
                {
                    if (body.IsWorn(marked[t])) continue;
                    Assert.That(donor.Triangles[3 * d], Is.EqualTo(marked[t].Index0));
                    Assert.That(body.DonorTriangleIsArm(d), Is.EqualTo(body.IsArmTriangle(t)), "donor triangle " + d + " is surface triangle " + t);
                    d++;
                }
                Assert.That(d, Is.EqualTo(donor.TriangleCount));
                Assert.That(body.Collider.TriangleCount, Is.EqualTo(triangles.Length), "the cloth still collides with them");
            }
        }

        [Test]
        public void WeightDonor_WithNothingWorn_IsTheWholeBody()
        {
            using (var capsule = new CapsuleBodyFixture())
            {
                Assert.That(capsule.Body.WeightDonor.TriangleCount, Is.EqualTo(capsule.Body.Surface.Triangles.Length));
                Assert.That(capsule.Body.DonorTriangleIsArm(0), Is.EqualTo(capsule.Body.IsArmTriangle(0)));
                Assert.That(capsule.Body.BakeSkin, Is.SameAs(capsule.Body.Skin), "nothing worn: the bake uses the skin as it is");
            }
        }

        /// <summary>
        /// On a real race (needs the project's content: Human Male 3.0 and its white T-shirt): the shirt is put on through
        /// the wardrobe, the body read with it collides with it and measures over it, its weights come from the body
        /// alone, and taking it off gives back the character as it was.
        /// </summary>
        [Test]
        public void Dress_PutsAShirtOnARaceAndTakesItOff()
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            RaceData race = indexer != null ? indexer.GetRace("Human Male 3.0") : null;
            UMAGenerator generator = indexer != null ? indexer.Generator : null;
            if (race == null || generator == null) Assert.Ignore("Needs Human Male 3.0 and a UMA generator in the Global Library.");
            var go = new GameObject("Worn Clothes Test Character (temporary)") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.position = new Vector3(3000f, 0f, 0f);
            try
            {
                var avatar = go.AddComponent<DynamicCharacterAvatar>();
                avatar.editorTimeGeneration = false;
                avatar.showPlaceholder = false;
                avatar.activeRace.name = race.raceName;
                avatar.activeRace.data = race;
                if (avatar.predefinedDNA == null) avatar.predefinedDNA = new UMAPredefinedDNA();
                avatar.ignoreMeshHideAssets = true;
                avatar.GenerateNow();
                avatar.enabled = false;
                Assume.That(avatar.umaData != null && avatar.umaData.umaRecipe != null, "the character was generated");

                BodyReference bare = BodyReference.Capture(avatar);
                int bareSlots = avatar.umaData.umaRecipe.slotDataList.Length;
                // Loaded after the first build: a build lets go of assets only a local holds.
                UMAWardrobeRecipe shirt = indexer.GetAsset<UMAWardrobeRecipe>("male_tshirt_white_Recipe");
                if (shirt == null) Assert.Ignore("Needs the male_tshirt_white_Recipe wardrobe recipe.");
                Assert.That(WornClothes.CompatibleRecipes(race), Has.Member(shirt));
                string shirtSlot = shirt.wardrobeSlot;

                var wardrobeSlots = new List<string>();
                var notes = new List<string>();
                HashSet<string> worn = WornClothes.Dress(avatar, new List<UMAWardrobeRecipe> { shirt }, wardrobeSlots, notes);
                Assert.That(notes, Is.Empty);
                Assert.That(wardrobeSlots, Is.EqualTo(new[] { shirtSlot }));
                Assert.That(worn, Is.Not.Empty, "the shirt's slots are on the character");
                avatar.umaData.Dirty(true, true, true);
                generator.GenerateSingleUMA(avatar.umaData, false);

                BodyReference dressed = BodyReference.Capture(avatar, worn, true);
                Assert.That(dressed.Surface.Triangles.Length, Is.GreaterThan(bare.Surface.Triangles.Length), "the cloth collides with the shirt");
                Assert.That(dressed.WeightDonor.TriangleCount, Is.EqualTo(bare.Surface.Triangles.Length), "weights come from the body alone");
                Assert.That(dressed.Landmarks.chestCm, Is.GreaterThan(bare.Landmarks.chestCm), "sized over the shirt");
                Assert.That(dressed.Landmarks.bareHeightCm, Is.EqualTo(bare.Landmarks.heightCm).Within(0.5f), "the height is the body's own");

                // A slot baked over the shirt lists the body's skeleton, not the shirt's.
                var bareBones = new HashSet<int>(bare.Skin.BoneNameHashes);
                UMASlotSkinTransfer.TargetData bakeSkin = dressed.BakeSkin;
                Assert.That(bakeSkin.Bones.Length, Is.EqualTo(bakeSkin.BindPoses.Length).And.EqualTo(bakeSkin.BoneNameHashes.Length).And.EqualTo(bakeSkin.CurrentSkinMatrices.Length));
                foreach (int hash in bakeSkin.BoneNameHashes) Assert.That(bareBones, Has.Member(hash), "every bone of the bake is the body's");
                var chest = new UMASlotSkinTransfer.WeightTransferResult { BonesPerVertex = new byte[] { 1 }, BoneWeights = new[] { new BoneWeight1 { boneIndex = dressed.FallbackBone, weight = 1f } } };
                Assert.That(bakeSkin.Bones[dressed.ToBakeSkin(chest).BoneWeights[0].boneIndex], Is.SameAs(dressed.Skin.Bones[dressed.FallbackBone]), "weights follow their bone");

                worn = WornClothes.Dress(avatar, new List<UMAWardrobeRecipe>(), wardrobeSlots, notes);
                Assert.That(worn, Is.Empty);
                Assert.That(wardrobeSlots, Is.Empty);
                Assert.That(avatar.WardrobeRecipes.Count, Is.Zero, "nothing left in the wardrobe");
                Assert.That(avatar.umaData.umaRecipe.slotDataList.Length, Is.EqualTo(bareSlots), "the character is as it was");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
#endif
