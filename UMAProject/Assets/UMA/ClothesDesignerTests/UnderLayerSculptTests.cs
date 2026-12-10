#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>
    /// Publish and Sculpt Under Layer: clothes baked over clothes worn underneath hand over to Sculpt with the clothes
    /// underneath editable, and the Mesh Modifier saved there goes on the new clothes' wardrobe recipe, so it changes the
    /// clothes underneath only on characters that wear both.
    /// </summary>
    public sealed class UnderLayerSculptTests
    {
        private readonly List<Object> made = new List<Object>();

        [TearDown]
        public void Clean()
        {
            foreach (Object o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        private T Keep<T>(T o) where T : Object
        {
            // Kept from the generator's unloading of assets only a local holds.
            o.hideFlags = HideFlags.HideAndDontSave;
            made.Add(o);
            return o;
        }

        private UMAWardrobeRecipe Recipe(string name, string wardrobeSlot)
        {
            var recipe = Keep(ScriptableObject.CreateInstance<UMAWardrobeRecipe>());
            recipe.name = name;
            recipe.wardrobeSlot = wardrobeSlot;
            return recipe;
        }

        [Test]
        public void NewClothesInTheWardrobeSlotOfWhatIsWornUnderThemCannotGoOverIt()
        {
            UMAWardrobeRecipe shirt = Recipe("Shirt", "Chest");
            UMAWardrobeRecipe boots = Recipe("Boots", "Feet");
            var worn = new List<UMAWardrobeRecipe> { boots, null, shirt };

            Assert.That(WornClothes.SharingWardrobeSlot("Chest", worn), Is.SameAs(shirt), "a hoodie in Chest would replace the shirt");
            Assert.That(WornClothes.SharingWardrobeSlot("Shoulders", worn), Is.Null, "a hoodie in Shoulders goes over it");
            Assert.That(WornClothes.SharingWardrobeSlot(null, worn), Is.Null);
            Assert.That(WornClothes.SharingWardrobeSlot("Chest", null), Is.Null);
        }

        [Test]
        public void TheVertexEditorCharacterGetsTheSlotsOfTheClothesUnderneathWithTheirOverlays()
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            UMAWardrobeRecipe shirt = indexer != null ? indexer.GetAsset<UMAWardrobeRecipe>("male_tshirt_white_Recipe") : null;
            if (shirt == null) Assert.Ignore("Needs the male_tshirt_white_Recipe wardrobe recipe.");

            var slots = new List<SlotDataAsset>();
            var overlays = new List<OverlayDataAsset>();
            WornClothes.MeshSlots(new[] { shirt, null, shirt }, slots, overlays);

            Assert.That(slots, Is.Not.Empty);
            Assert.That(overlays.Count, Is.EqualTo(slots.Count), "an overlay (or null) for each slot");
            Assert.That(slots.ConvertAll(s => s.slotName), Is.Unique, "each slot once, though the recipe is listed twice");
            Assert.That(slots.ConvertAll(s => s.slotName), Has.Member("male_tshirt_white_slot"));
            Assert.That(overlays, Has.All.Not.Null, "the shirt's own overlay draws it");
            foreach (SlotDataAsset s in slots) Assert.That(s.meshData != null && s.meshData.vertexCount > 0, s.slotName + " has a mesh");
        }

        [Test]
        public void AModifierOnTheNewClothesRecipeChangesTheClothesUnderneathOnlyWhenBothAreWorn()
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            RaceData race = indexer != null ? indexer.GetRace("Human Male 3.0") : null;
            UMAWardrobeRecipe shirt = indexer != null ? indexer.GetAsset<UMAWardrobeRecipe>("male_tshirt_white_Recipe") : null;
            if (race == null || shirt == null || indexer.Generator == null) Assert.Ignore("Needs Human Male 3.0, male_tshirt_white_Recipe and a generator.");
            // The new clothes: any recipe the race wears in another wardrobe slot stands in for them (feet first: they hide nothing of a shirt).
            UMAWardrobeRecipe other = null;
            foreach (UMAWardrobeRecipe r in WornClothes.CompatibleRecipes(race))
            {
                if (r.wardrobeSlot == shirt.wardrobeSlot) continue;
                if (other == null || (r.wardrobeSlot == "Feet" && other.wardrobeSlot != "Feet")) other = r;
            }
            if (other == null) Assert.Ignore("Needs a second recipe Human Male 3.0 can wear.");

            SlotDataAsset shirtSlot = null;
            foreach (SlotData s in shirt.GetCachedRecipe().slotDataList) if (s != null && s.asset != null && s.asset.meshData != null && s.asset.meshData.vertexCount > 0) { shirtSlot = s.asset; break; }
            Assume.That(shirtSlot, Is.Not.Null);
            int shirtVertices = shirtSlot.meshData.vertexCount;

            // What Save as Mesh Modifier writes from the Vertex Editor: the shirt pushed 3 cm, on the new clothes' recipe.
            MeshModifier pushIn = Keep(ScriptableObject.CreateInstance<MeshModifier>());
            var deltas = new VertexDeltaAdjustmentCollection();
            for (int i = 0; i < shirtVertices; i++) deltas.vertexAdjustments.Add(new VertexDeltaAdjustment { vertexIndex = i, delta = new Vector3(0f, 0f, 0.03f) });
            pushIn.RuntimeModifiers.Add(new MeshModifier.Modifier { SlotName = shirtSlot.slotName, adjustments = deltas });
            UMAWardrobeRecipe carrying = Keep(Object.Instantiate(other));
            carrying.MeshModifiers = new List<MeshModifier> { pushIn };
            UMAWardrobeRecipe plain = Keep(Object.Instantiate(other));
            plain.MeshModifiers = new List<MeshModifier>();

            Vector3[] withModifier = Build(race, indexer, shirt, carrying);
            Vector3[] without = Build(race, indexer, shirt, plain);
            Assert.That(withModifier.Length, Is.EqualTo(without.Length), "the same slots either way");
            int moved = 0;
            for (int i = 0; i < without.Length; i++)
            {
                float d = (withModifier[i] - without[i]).magnitude;
                if (d > 1e-4f) { moved++; Assert.That(d, Is.EqualTo(0.03f).Within(0.002f), "vertex " + i + " moved by the push"); }
            }
            Assert.That(moved, Is.EqualTo(shirtVertices), "every shirt vertex, and nothing else, moved when both are worn");

            // Worn without the shirt the modifier has nothing to change; the shirt without the new clothes is as it was.
            Assert.That(ModifiersOn(race, indexer, shirtSlot.slotName, carrying), Is.EqualTo(-1), "no shirt, no change");
            Assert.That(ModifiersOn(race, indexer, shirtSlot.slotName, shirt), Is.EqualTo(0), "the shirt alone is not modified");
            Assert.That(ModifiersOn(race, indexer, shirtSlot.slotName, shirt, carrying), Is.EqualTo(1));
        }

        private DynamicCharacterAvatar Dress(RaceData race, UMAAssetIndexer indexer, params UMAWardrobeRecipe[] recipes)
        {
            var go = Keep(new GameObject("UnderLayerSculptTests (temporary)"));
            go.transform.position = new Vector3(3000f, 0f, 0f);
            var avatar = go.AddComponent<DynamicCharacterAvatar>();
            avatar.editorTimeGeneration = false;
            avatar.showPlaceholder = false;
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            avatar.GenerateNow();
            foreach (UMAWardrobeRecipe r in recipes) avatar.SetSlot(r);
            avatar.BuildCharacter(false, true);
            avatar.umaData.Dirty(true, true, true);
            indexer.Generator.GenerateSingleUMA(avatar.umaData, false);
            return avatar;
        }

        private Vector3[] Build(RaceData race, UMAAssetIndexer indexer, params UMAWardrobeRecipe[] recipes)
        {
            DynamicCharacterAvatar avatar = Dress(race, indexer, recipes);
            Assert.That(avatar.WardrobeRecipes.Count, Is.EqualTo(recipes.Length), "every recipe is worn");
            return avatar.umaData.GetRenderer(0).sharedMesh.vertices;
        }

        /// <summary>The modifiers the build gave a slot; -1 when the character has no such slot.</summary>
        private int ModifiersOn(RaceData race, UMAAssetIndexer indexer, string slotName, params UMAWardrobeRecipe[] recipes)
        {
            DynamicCharacterAvatar avatar = Dress(race, indexer, recipes);
            foreach (SlotData s in avatar.umaData.umaRecipe.slotDataList)
            {
                if (s != null && s.slotName == slotName) return s.meshModifiers != null ? s.meshModifiers.Count : 0;
            }
            return -1;
        }
    }
}
#endif
