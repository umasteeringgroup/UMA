#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace UMA.Tests
{
    public class UMARandomAvatarPoolTests
    {
        private readonly List<Object> objects = new List<Object>();
        private Random.State randomState;
        private UMARandomAvatar controller;
        private RandomAvatar definition;
        private UMAWardrobeRecipe shirt, accessory;

        private T Keep<T>(T value) where T : Object { objects.Add(value); return value; }
        private GameObject InactiveObject(string name)
        {
            var go = Keep(new GameObject(name)); go.SetActive(false); return go;
        }
        private DynamicCharacterAvatar Avatar()
        {
            var avatar = InactiveObject("Pool test avatar").AddComponent<DynamicCharacterAvatar>();
            avatar.predefinedDNA = new UMAPredefinedDNA();
            return avatar;
        }
        private UMATextRecipe EmptyRecipe()
        {
            var recipe = Keep(ScriptableObject.CreateInstance<UMATextRecipe>());
            recipe.PackedSave(new UMAPackedRecipeBase.UMAPackRecipe { fColors = Array.Empty<UMAPackedRecipeBase.PackedOverlayColorDataV3>() });
            return recipe;
        }

        [SetUp]
        public void Setup()
        {
            randomState = Random.state;
            Random.InitState(719);
            controller = InactiveObject("Pool test controller").AddComponent<UMARandomAvatar>();
            var race = Keep(ScriptableObject.CreateInstance<RaceData>());
            race.name = "Pool test race";
            race.baseRaceRecipe = EmptyRecipe();
            definition = new RandomAvatar(race);
            definition.RandomDna.Add(new RandomDNA("height") { MinValue = .1f, MaxValue = .9f });
            var randomizer = Keep(ScriptableObject.CreateInstance<UMARandomizer>());
            randomizer.RandomAvatars.Add(definition);
            controller.Randomizers = new List<UMARandomizer> { randomizer };
            shirt = Keep(ScriptableObject.CreateInstance<UMAWardrobeRecipe>());
            shirt.name = "Pool shirt"; shirt.wardrobeSlot = "Chest";
            shirt.compatibleRaces.Add(race.name);
            // RandomWardrobeSlot's editor constructor reads the serialized color list.
            shirt.recipeString = ((UMATextRecipe)race.baseRaceRecipe).recipeString;
            accessory = Keep(ScriptableObject.CreateInstance<UMAWardrobeRecipe>());
            accessory.name = "Pool accessory"; accessory.wardrobeSlot = "Accessories";
            accessory.Appended = true; accessory.recipeString = shirt.recipeString;
            accessory.compatibleRaces.Add(race.name);
            definition.RandomWardrobeSlots.Add(new RandomWardrobeSlot(shirt, "Chest"));
            definition.RandomWardrobeSlots.Add(new RandomWardrobeSlot(accessory, "Accessories"));
            var table = Keep(ScriptableObject.CreateInstance<SharedColorTable>());
            table.colors = new[] { new OverlayColorData(3) { name = "Skin", color = Color.red }, new OverlayColorData(3) { name = "Skin", color = Color.blue } };
            foreach (var color in table.colors) color.SetColorProperty("_SkinTint", color.color);
            definition.SharedColors.Add(new RandomColors("Skin", table));
        }

        [TearDown]
        public void Cleanup()
        {
            for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear(); Random.state = randomState;
        }

        [TestCase(3)]
        public void RemainingCharactersUseOnlyTheFirstSetups(int limit)
        {
            controller.MaximumUniqueCharacters = limit;
            var signatures = new HashSet<string>();
            for (int i = 0; i < limit; i++) { var avatar = Avatar(); controller.Randomize(avatar); signatures.Add(Signature(avatar)); }
            var selected = new HashSet<string>();
            for (int i = 0; i < 30; i++)
            {
                var avatar = Avatar(); controller.Randomize(avatar);
                Assert.That(signatures.Contains(Signature(avatar)), Is.True);
                selected.Add(Signature(avatar));
            }
            Assert.That(controller.UniqueCharacterSetupCount, Is.EqualTo(limit));
            Assert.That(selected.Count, Is.EqualTo(limit), "Selection should reach all saved setups, not always use the last one.");
        }

        [Test]
        public void SnapshotSurvivesConsumedDnaEditsAndDestructionOfTheOriginalAvatar()
        {
            controller.MaximumUniqueCharacters = 1;
            var first = Avatar(); controller.Randomize(first);
            string expected = Signature(first);
            first.predefinedDNA.Clear(); // This also happens during a normal DCA build.
            first.characterColors.Colors[0].color = Color.green;
            first.characterColors.Colors[0].GetProperty<UMAColorProperty>("_SkinTint").Value = Color.green;
            first.AdditiveRecipes["Accessories"].Clear();
            first.WardrobeRecipes.Clear();
            Object.DestroyImmediate(first.gameObject);
            definition.RandomDna[0].MinValue = definition.RandomDna[0].MaxValue = .99f;
            var second = Avatar(); controller.Randomize(second);
            Assert.That(Signature(second), Is.EqualTo(expected));
            second.predefinedDNA.AddDNA("height", .98f);
            second.characterColors.Colors[0].color = Color.green;
            second.AdditiveRecipes["Accessories"].Clear();
            var third = Avatar(); controller.Randomize(third);
            Assert.That(Signature(third), Is.EqualTo(expected));
            Assert.That(third.characterColors.Colors[0], Is.Not.SameAs(second.characterColors.Colors[0]));
        }

        [Test]
        public void LimitChangesAndExplicitClearingAffectFutureCharactersOnly()
        {
            controller.MaximumUniqueCharacters = 3;
            var first = Avatar(); controller.Randomize(first);
            string original = Signature(first);
            controller.Randomize(Avatar()); controller.Randomize(Avatar());
            controller.MaximumUniqueCharacters = 1;
            var copy = Avatar(); controller.Randomize(copy);
            Assert.That(Signature(copy), Is.EqualTo(original));
            Assert.That(controller.UniqueCharacterSetupCount, Is.EqualTo(1));
            controller.ClearCharacterSetupPool();
            Assert.That(controller.UniqueCharacterSetupCount, Is.Zero);
            Assert.That(Signature(first), Is.EqualTo(original));
            controller.Randomize(Avatar());
            controller.MaximumUniqueCharacters = 0;
            controller.Randomize(Avatar());
            Assert.That(controller.UniqueCharacterSetupCount, Is.Zero);
        }

        [Test]
        public void CharacterOnlyPreservesUnselectedWardrobeAndDoesNotUsePool()
        {
            controller.MaximumUniqueCharacters = 1;
            controller.Randomize(Avatar());
            var avatar = Avatar();
            avatar.WardrobeRecipes["Feet"] = shirt;
            var collection = Keep(ScriptableObject.CreateInstance<UMAWardrobeCollection>());
            avatar.WardrobeCollections["Existing"] = collection;
            controller.Randomize(avatar, true, false);
            Assert.That(avatar.WardrobeRecipes["Feet"], Is.SameAs(shirt));
            Assert.That(avatar.WardrobeCollections["Existing"], Is.SameAs(collection));
            Assert.That(avatar.predefinedDNA.GetValue("height"), Is.InRange(.1f, .9f));
        }

        [Test]
        public void WardrobeOnlyKeepsRaceDnaAndHairAndReplacesAdditiveItems()
        {
            var avatar = Avatar();
            avatar.RacePreset = definition.RaceName;
            avatar.predefinedDNA.AddDNA("height", .42f);
            avatar.WardrobeRecipes["Hair"] = shirt;
            controller.WardrobeRandomizers = new List<UMARandomizer> { null, controller.Randomizers[0] };
            controller.Randomizers = new List<UMARandomizer>();
            controller.Randomize(avatar, false, true);
            controller.Randomize(avatar, false, true);
            Assert.That(avatar.RacePreset, Is.EqualTo(definition.RaceName));
            Assert.That(avatar.predefinedDNA.GetValue("height"), Is.EqualTo(.42f));
            Assert.That(avatar.WardrobeRecipes["Hair"], Is.SameAs(shirt));
            Assert.That(avatar.AdditiveRecipes["Accessories"], Has.Count.EqualTo(1));
        }

        [Test]
        public void GlobalColorsRespectToggleAndLocalColorsOverrideThem()
        {
            var source = controller.Randomizers[0];
            definition.SharedColors.Clear();
            var table = Keep(ScriptableObject.CreateInstance<SharedColorTable>());
            table.colors = new[] { new OverlayColorData(3) { color = Color.green } };
            source.Global.SharedColors.Add(new RandomColors("Skin", table));
            source.useGlobalColors = false;
            var avatar = Avatar();
            controller.Randomize(avatar);
            Assert.That(avatar.characterColors.Colors, Is.Empty);
            source.useGlobalColors = true;
            controller.Randomize(avatar);
            Assert.That(avatar.characterColors.Colors.Single().color, Is.EqualTo(Color.green));
            var local = Keep(ScriptableObject.CreateInstance<SharedColorTable>());
            local.colors = new[] { new OverlayColorData(3) { color = Color.blue } };
            definition.SharedColors.Add(new RandomColors("Skin", local));
            controller.Randomize(avatar);
            Assert.That(avatar.characterColors.Colors.Single().color, Is.EqualTo(Color.blue));
        }

        [Test]
        public void NullEntriesEmptyTablesAndNoneWardrobeAreHandled()
        {
            var avatar = Avatar();
            avatar.RacePreset = definition.RaceName;
            avatar.WardrobeRecipes["Chest"] = shirt;
            controller.Randomizers.Insert(0, null);
            definition.RandomWardrobeSlots.Clear();
            definition.RandomWardrobeSlots.Add(null);
            definition.RandomWardrobeSlots.Add(new RandomWardrobeSlot(null, "Chest"));
            definition.RandomDna.Add(null);
            definition.SharedColors.Add(null);
            definition.SharedColors.Add(new RandomColors("Empty", Keep(ScriptableObject.CreateInstance<SharedColorTable>())));
            Assert.DoesNotThrow(() => controller.Randomize(avatar, false, true));
            Assert.That(avatar.WardrobeRecipes.ContainsKey("Chest"), Is.False);
            Assert.That(controller.GetRandomWardrobe(null), Is.Null);
            Assert.That(controller.GetRandomWardrobe(new List<RandomWardrobeSlot>()), Is.Null);
            Assert.That(controller.GetRandomWardrobe(new List<RandomWardrobeSlot> { new RandomWardrobeSlot(null, "Chest") { Chance = 0 } }), Is.Null);
        }

        [Test]
        public void WeightedSelectionDoesNotBiasTheLastCandidate()
        {
            var source = controller.Randomizers[0];
            var definitions = new[] { definition, new RandomAvatar(definition.raceData), new RandomAvatar(definition.raceData) };
            source.RandomAvatars = definitions.ToList();
            var slots = Enumerable.Range(0, 3).Select(_ => new RandomWardrobeSlot(null, "Chest")).ToList();
            int[] races = new int[3], wardrobe = new int[3];
            for (int i = 0; i < 9000; i++)
            {
                races[Array.IndexOf(definitions, source.GetRandomAvatar(definition.RaceName))]++;
                wardrobe[slots.IndexOf(controller.GetRandomWardrobe(slots))]++;
            }
            foreach (int count in races.Concat(wardrobe)) Assert.That(count, Is.InRange(2700, 3300));
            definitions[0].Chance = definitions[1].Chance = 0;
            for (int i = 0; i < 20; i++) Assert.That(source.GetRandomAvatar(), Is.SameAs(definitions[2]));
            Assert.That(source.GetRandomAvatar("Missing race"), Is.Null);
        }

        [Test]
        public void WardrobeRerollRejectsRecipesForAnotherRace()
        {
            var avatar = Avatar();
            controller.Randomize(avatar);
            var wrongRace = Keep(ScriptableObject.CreateInstance<UMAWardrobeRecipe>());
            wrongRace.wardrobeSlot = "Chest";
            wrongRace.recipeString = shirt.recipeString;
            wrongRace.compatibleRaces.Add("Different race");
            definition.RandomWardrobeSlots.Add(new RandomWardrobeSlot(wrongRace, "Chest") { Chance = 100 });

            for (int i = 0; i < 100; i++)
            {
                controller.Randomize(avatar, false, true);
                Assert.That(avatar.WardrobeRecipes["Chest"], Is.SameAs(shirt));
            }

            definition.RandomWardrobeSlots.RemoveAll(slot => slot?.WardrobeSlot == shirt);
            controller.Randomize(avatar, false, true);
            Assert.That(avatar.WardrobeRecipes["Chest"], Is.SameAs(shirt),
                "A slot with no compatible candidates must retain its current recipe.");

            avatar.WardrobeRecipes["Chest"] = wrongRace;
            avatar.AdditiveRecipes["Other"] = new List<UMATextRecipe> { wrongRace };
            controller.Randomize(avatar, false, true);
            Assert.That(avatar.WardrobeRecipes.ContainsKey("Chest"), Is.False);
            Assert.That(avatar.AdditiveRecipes.ContainsKey("Other"), Is.False);
        }

        [Test]
        public void FullRerollClearsOldCollectionsAndAdditiveRecipes()
        {
            var avatar = Avatar();
            avatar.WardrobeCollections["Old"] = Keep(ScriptableObject.CreateInstance<UMAWardrobeCollection>());
            avatar.AdditiveRecipes["Old"] = new List<UMATextRecipe> { accessory };
            controller.Randomize(avatar);
            Assert.That(avatar.WardrobeCollections, Is.Empty);
            Assert.That(avatar.AdditiveRecipes.ContainsKey("Old"), Is.False);
        }

        [TestCase(false, true, false, false)]
        public void SelectiveRandomizationPreservesUncheckedCategories(bool race, bool dna, bool clothing, bool colors)
        {
            var avatar = Avatar();
            avatar.RacePreset = definition.RaceName;
            avatar.activeRace.data = definition.raceData;
            avatar.predefinedDNA.AddDNA("height", .99f);
            avatar.WardrobeRecipes["Feet"] = shirt;
            avatar.characterColors.SetRawColor("Skin", new OverlayColorData(3) { color = Color.green });
            string dnaBefore = JsonUtility.ToJson(avatar.predefinedDNA);
            string colorsBefore = JsonUtility.ToJson(avatar.characterColors);
            Assert.That(controller.RandomizeSelective(avatar, race, dna, clothing, colors), Is.True);
            Assert.That(avatar.RacePreset, Is.EqualTo(definition.RaceName));
            if (!dna) Assert.That(JsonUtility.ToJson(avatar.predefinedDNA), Is.EqualTo(dnaBefore));
            else Assert.That(avatar.predefinedDNA.GetValue("height"), Is.InRange(.1f, .9f));
            if (!colors) Assert.That(JsonUtility.ToJson(avatar.characterColors), Is.EqualTo(colorsBefore));
            else Assert.That(avatar.GetColor("Skin").color, Is.Not.EqualTo(Color.green));
            if (!clothing) Assert.That(avatar.WardrobeRecipes["Feet"], Is.SameAs(shirt));
            else Assert.That(avatar.WardrobeRecipes.ContainsKey("Feet"), Is.False);
        }

        [TestCase(true)]
        public void CharacterRerollUpdatesLiveDnaForNewDnaRace(bool hasExistingInstances)
        {
            var avatar = Avatar();
            var race = definition.raceData;
            var group = Keep(ScriptableObject.CreateInstance<DNAGroup>());
            var height = Keep(ScriptableObject.CreateInstance<DNA>());
            height.name = "height";
            group.dnaList.Add(height);
            race.useNewDNA = true;
            race.DNACollection = new DNACollection();
            race.DNACollection.DNAGroups.Add(group);
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            avatar.umaRecipe = new UMAData.UMARecipe { raceData = race };
            if (hasExistingInstances)
            {
                avatar.dnaInstanceCollection = new DNAInstanceCollection();
                avatar.dnaInstanceCollection.Initialize(race.DNACollection);
                avatar.dnaInstanceCollection.dnaInstances.Add(new DNAInstance("height", .99f, group));
            }
            avatar.predefinedDNA.AddDNA("height", .99f);
            controller.KeepExistingRace = true;

            controller.Randomize(avatar, true, false);
            float first = avatar.GetDNA()["height"].Value;
            Assert.That(first, Is.InRange(.1f, .9f));
            Assert.That(avatar.predefinedDNA.Count, Is.Zero);

            controller.Randomize(avatar, true, false);
            Assert.That(avatar.GetDNA()["height"].Value, Is.InRange(.1f, .9f));
            Assert.That(avatar.GetDNA()["height"].Value, Is.Not.EqualTo(first));
        }

        private static string Signature(DynamicCharacterAvatar avatar) => avatar.RacePreset + "/" +
            JsonUtility.ToJson(avatar.predefinedDNA) + "/" + JsonUtility.ToJson(avatar.characterColors) + "/" +
            string.Join(",", avatar.WardrobeRecipes.Select(pair => pair.Key + ":" + pair.Value.name)) + "/" +
            string.Join(",", avatar.AdditiveRecipes.Select(pair => pair.Key + ":" + string.Join("+", pair.Value.Select(recipe => recipe.name))));
    }
}
#endif
