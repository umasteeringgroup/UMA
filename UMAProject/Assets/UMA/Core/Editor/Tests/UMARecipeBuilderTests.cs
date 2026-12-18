using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UMA.CharacterSystem;
using UMA.Editors.RecipeBuilder;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The Content Doctor: name matching on plain strings, the plan's edits on in-memory slots and overlays,
    /// what a drop in the tree does, and the recipe assets Process writes (to a temporary folder, with made-up
    /// race names so nothing is added to the Global Library).
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class UMARecipeBuilderTests
    {
        private sealed class FakeRaces : IRecipeBuilderRaces
        {
            public List<string> RacesFor(RecipeBuilderGender gender)
            {
                if (gender == RecipeBuilderGender.Female) return new List<string> { "RBTestFemale", "RBTestFemale3" };
                if (gender == RecipeBuilderGender.Male) return new List<string> { "RBTestMale" };
                return new List<string>();
            }

            public List<string> WardrobeSlotsFor(IList<string> raceNames)
            {
                return new List<string> { "None", "Helmet", "Shoulders", "Chest", "Hands", "Waist", "Cape", "Legs", "Feet" };
            }

            public List<string> AllRaceNames()
            {
                return new List<string> { "RBTestFemale", "RBTestFemale3", "RBTestMale" };
            }

            // UMA 2 race -> the UMA 3 race that replaces it. Empty unless a test fills it.
            public readonly Dictionary<string, string> replacements = new Dictionary<string, string>();

            public string ReplacementFor(string raceName)
            {
                return raceName != null && replacements.TryGetValue(raceName, out string replacement) ? replacement : null;
            }

            public List<string> LegacyRaces()
            {
                return new List<string>(replacements.Keys);
            }

            // Races a test made, by name. Empty unless a test fills it: then no race is known.
            public readonly Dictionary<string, RaceData> known = new Dictionary<string, RaceData>();

            public RaceData Find(string raceName)
            {
                return raceName != null && known.TryGetValue(raceName, out RaceData race) ? race : null;
            }
        }

        private readonly List<Object> created = new List<Object>();
        private string tempFolder;

        // The filter the maintainer's own Add Overlays dialog remembers: the tests start without one and put it back.
        private string rememberedOverlayFilter;

        [SetUp]
        public void SetUpOverlayFilter()
        {
            rememberedOverlayFilter = UMARecipeBuilderAddOverlaysWindow.RememberedFilter;
            UMARecipeBuilderAddOverlaysWindow.RememberedFilter = string.Empty;
        }

        [TearDown]
        public void TearDown()
        {
            UMARecipeBuilderAddOverlaysWindow.RememberedFilter = rememberedOverlayFilter;
            foreach (Object o in created)
            {
                if (o != null && !EditorUtility.IsPersistent(o)) Object.DestroyImmediate(o);
            }
            created.Clear();
            if (!string.IsNullOrEmpty(tempFolder) && AssetDatabase.IsValidFolder(tempFolder))
            {
                AssetDatabase.DeleteAsset(tempFolder);
            }
            tempFolder = null;
        }

        private SlotDataAsset Slot(string name)
        {
            var slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            slot.name = name;
            created.Add(slot);
            return slot;
        }

        private OverlayDataAsset Overlay(string name, UMAMaterial material = null)
        {
            var overlay = ScriptableObject.CreateInstance<OverlayDataAsset>();
            overlay.name = name;
            overlay.material = material;
            created.Add(overlay);
            return overlay;
        }

        private UMARecipeBuilderPlan Plan(string[] slots, string[] overlays)
        {
            var slotAssets = new List<SlotDataAsset>();
            foreach (string name in slots) slotAssets.Add(Slot(name));
            var overlayAssets = new List<OverlayDataAsset>();
            foreach (string name in overlays) overlayAssets.Add(Overlay(name));
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces() };
            plan.Build(slotAssets, overlayAssets);
            return plan;
        }

        private static RecipeBuilderRecipe Recipe(UMARecipeBuilderPlan plan, string name)
        {
            RecipeBuilderRecipe found = plan.recipes.Find(r => r.name == name);
            Assert.IsNotNull(found, "no recipe named " + name + "; have: " + string.Join(", ", plan.recipes.ConvertAll(r => r.name)));
            return found;
        }

        private static List<string> OverlayNames(RecipeBuilderSlot slot)
        {
            return slot.overlays.ConvertAll(o => o.overlayName);
        }

        // The names of the content the tool was written for.
        private static readonly string[] PoorSlots =
        {
            "F_Poor 1 Belt", "F_Poor 1 Gloves", "F_Poor 1 Top", "F_Poor 2 Belt", "F_Poor 2 Cap", "F_Poor 2 cape", "F_Poor 2 Dress", "F_Poor 2 Neck", "F_Poor 2 shin"
        };

        private static readonly string[] PoorOverlays =
        {
            "F_Poor 1 belt Color", "F_Poor 1 belt", "F_Poor 1 Top Color", "F_Poor 1 Top", "F_Poor 1Glove", "Cape F_Poor 2 Overlay",
            "F_Poor 2 belt Color", "F_Poor 2 belt", "F_Poor 2 cap Color", "F_Poor 2 cap", "F_Poor 2 dress Color", "F_Poor 2 dress", "Hair_F_Poor 2 Overlay"
        };

        // --- names -------------------------------------------------------------------------------------

        [Test]
        public void NamesAreSplitIntoWords()
        {
            CollectionAssert.AreEqual(new[] { "f", "poor", "1", "glove" }, UMARecipeBuilderNames.Tokens("F_Poor 1Glove"));
            CollectionAssert.AreEqual(new[] { "f", "poor", "1", "glove" }, UMARecipeBuilderNames.Tokens("F_Poor 1 Gloves_Slot"));
            CollectionAssert.AreEqual(new[] { "uma", "female", "2", "shirt" }, UMARecipeBuilderNames.Tokens("UMAFemale2Shirt"));
            CollectionAssert.AreEqual(new[] { "cape", "f", "poor", "2" }, UMARecipeBuilderNames.Tokens("Cape F_Poor 2 Overlay"));
            CollectionAssert.AreEqual(new[] { "dress" }, UMARecipeBuilderNames.Tokens("Dress"), "a double s is not a plural");
        }

        [Test]
        public void AColorWordMarksAnAccentOverlay()
        {
            List<string> tokens = UMARecipeBuilderNames.Tokens("F_Poor 1 Top Color", out bool accent);
            Assert.IsTrue(accent);
            CollectionAssert.AreEqual(new[] { "f", "poor", "1", "top" }, tokens);
            UMARecipeBuilderNames.Tokens("F_Poor 1 Top", out accent);
            Assert.IsFalse(accent);
        }

        [Test]
        public void GenderComesFromAWordOrALeadingLetter()
        {
            Assert.AreEqual(RecipeBuilderGender.Female, UMARecipeBuilderNames.GuessGender("F_Poor 1 Top"));
            Assert.AreEqual(RecipeBuilderGender.Male, UMARecipeBuilderNames.GuessGender("M_Chainmail Helmet"));
            Assert.AreEqual(RecipeBuilderGender.Female, UMARecipeBuilderNames.GuessGender("UMA Fem Poor set"));
            Assert.AreEqual(RecipeBuilderGender.Male, UMARecipeBuilderNames.GuessGender("MaleShirt01"));
            Assert.AreEqual(RecipeBuilderGender.Unknown, UMARecipeBuilderNames.GuessGender("Size M Shirt"));
            Assert.AreEqual(RecipeBuilderGender.Unknown, UMARecipeBuilderNames.GuessGender("Robe"));
        }

        [TestCase("F_Poor 1 Top", "Chest")]
        [TestCase("F_Poor 1 Gloves", "Hands")]
        [TestCase("F_Poor 1 Lowerbody", "Legs")]
        [TestCase("Lower Body Wrap", "Legs")]
        [TestCase("F_Poor 2 Cap", "Helmet")]
        [TestCase("F_Poor 2 cape", "Cape")]
        [TestCase("F_Poor 1 Shawl", "Shoulders")]
        [TestCase("Leather Armor Boots", "Feet")]
        [TestCase("F_Poor 2 Neck", "None")]
        [TestCase("F_Steel Upper_Slot", "Chest")]
        [TestCase("M_Plate Lower", "Legs")]
        [TestCase("Barmaid 1 Upper Lower", "Chest")]
        [TestCase("F_Wolf Armor Lower", "Legs")]
        [TestCase("Lower Arm Wrap", "Arms")]
        [TestCase("F_Upper Neck", "None")]
        [TestCase("F_Upper 3 Amulet_Slot", "Accessory")]
        [TestCase("F_Upper 3 Cuffs_Slot", "Arms")]
        [TestCase("F_Upper 1 Headwear", "Helmet")]
        [TestCase("M_Wolf Armor Sword", "Weapon")]
        [TestCase("M_Dark Elf armor Shield", "Shield")]
        [TestCase("M_Ranger_knife", "Weapon")]
        [TestCase("M_Bard Lute string", "Weapon")]
        [TestCase("M_Ranger_scabbard_Slot", "Accessory")]
        [TestCase("F_Wanderer Bag2", "Accessory")]
        [TestCase("M_Wanderer Backpack2", "Cape")]
        [TestCase("F_Northern Leather 1_Back Fur", "Cape")]
        [TestCase("F_Upper 2 Belt Accessory", "Waist")]
        [TestCase("Hip Accessory", "Accessory")]
        public void TheWardrobeSlotComesFromTheName(string slotName, string expected)
        {
            Assert.AreEqual(expected, UMARecipeBuilderNames.GuessWardrobeSlot(slotName));
        }

        [Test]
        public void RacesGetShortNames()
        {
            Dictionary<string, string> names = UMARecipeBuilderNames.RaceAbbreviations(new[]
            {
                "HumanMale", "HumanFemale", "HumanMale2", "Human Male 3.0", "ElfMale30", "HumanMaleDCS", "HumanMaleHighPoly",
                "Orc", "SpriteFemale30", "SylvanFemale30", "Anime Elf Female 3.0", "HumanMale"
            });
            Assert.AreEqual("HM", names["HumanMale"]);
            Assert.AreEqual("HF", names["HumanFemale"]);
            Assert.AreEqual("HM2", names["HumanMale2"]);
            Assert.AreEqual("HM3", names["Human Male 3.0"]);
            Assert.AreEqual("EM3", names["ElfMale30"]);
            Assert.AreEqual("HMDCS", names["HumanMaleDCS"]);
            Assert.AreEqual("HMHP", names["HumanMaleHighPoly"]);
            Assert.AreEqual("Orc", names["Orc"], "one word keeps its first letters");
            Assert.AreEqual("SpF3", names["SpriteFemale30"], "two races with the same letters take more of the first word");
            Assert.AreEqual("SyF3", names["SylvanFemale30"]);
            Assert.AreEqual("AEF3", names["Anime Elf Female 3.0"]);
            Assert.AreEqual(11, names.Count);
        }

        [Test]
        public void ARecipeRowNamesItsRacesInShort()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            var none = new string[0];
            Assert.AreEqual("HM, −HMDCS, +HM3", window.RacesShort(new[] { "HumanMale", "HumanMaleDCS" }, new[] { "Human Male 3.0" }, new[] { "HumanMaleDCS" }));
            Assert.AreEqual("any race", window.RacesShort(none, none, none));
            Assert.AreEqual("HM, HF, HM2, HF2, … 3 more",
                window.RacesShort(new[] { "HumanMale", "HumanFemale", "HumanMale2", "HumanFemale2", "HumanBoy", "HumanGirl", "Orc" }, none, none));
            string full = window.RacesLong(new[] { "HumanMale", "HumanMaleDCS" }, new[] { "Human Male 3.0" }, new[] { "HumanMaleDCS" });
            StringAssert.Contains("HM  =  HumanMale", full);
            StringAssert.Contains("+HM3  =  Human Male 3.0", full);
            StringAssert.Contains("HumanMaleDCS  (Process takes it off)", full);
        }

        [Test]
        public void ASlotFromTheNotUsedListGetsARecipeOfItsOwnOrOneWithTheOthers()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            plan.RemoveRecipe(Recipe(plan, "F_Poor 1 Top_Recipe"));
            plan.RemoveRecipe(Recipe(plan, "F_Poor 2 Cap_Recipe"));
            List<SlotDataAsset> unused = plan.UnusedSlots();
            Assert.AreEqual(2, unused.Count);
            int before = plan.recipes.Count;

            window.NewRecipesFor(unused, true);
            Assert.AreEqual(0, plan.UnusedSlots().Count);
            Assert.AreEqual(before + 1, plan.recipes.Count, "one recipe with both slots");

            RecipeBuilderRecipe together = plan.recipes.Find(r => r.slots.Exists(s => s.slot == unused[0]));
            Assert.AreEqual(2, together.slots.Count);
            plan.RemoveRecipe(together);
            window.NewRecipesFor(unused, false);
            Assert.AreEqual(before + 2, plan.recipes.Count, "a recipe each");
        }

        [Test]
        public void ARecipeDroppedOnTheMeshHidesGivesTheHidesTheRecipeDoesNotHave()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            RecipeBuilderRecipe recipe = Recipe(window.Plan, "F_Poor 1 Top_Recipe");
            var hides = new List<MeshHideAsset>();
            for (int i = 0; i < 3; i++)
            {
                var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
                hide.name = "RBTest Hide " + i;
                created.Add(hide);
                hides.Add(hide);
            }
            var own = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            var first = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            var second = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            created.Add(own);
            created.Add(first);
            created.Add(second);
            own.MeshHideAssets = new List<MeshHideAsset> { hides[0] };
            first.MeshHideAssets = new List<MeshHideAsset> { hides[0], hides[1], null };
            second.MeshHideAssets = new List<MeshHideAsset> { hides[1], hides[2] };

            Assert.AreEqual(0, window.HidesToCopy(recipe, new UMATextRecipe[] { first }).Count, "a recipe that is not saved gets none");
            recipe.asset = own;
            CollectionAssert.AreEqual(new[] { hides[1] }, window.HidesToCopy(recipe, new UMATextRecipe[] { first }), "the one it has already is skipped");
            CollectionAssert.AreEqual(new[] { hides[1], hides[2] }, window.HidesToCopy(recipe, new UMATextRecipe[] { first, second }), "each hide once");
            Assert.AreEqual(0, window.HidesToCopy(recipe, new UMATextRecipe[] { own }).Count, "the recipe itself is not a source");
            Assert.AreEqual(1, own.MeshHideAssets.Count, "looking changes nothing");
        }

        [Test]
        public void ASlotCopiesTheOverlaysItDoesNotHaveFromAnotherSlot()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderSlot top = Recipe(plan, "F_Poor 1 Top_Recipe").slots[0];
            RecipeBuilderSlot dress = Recipe(plan, "F_Poor 2 Dress_Recipe").slots[0];
            Assert.Greater(dress.overlays.Count, 0);
            var before = new List<OverlayDataAsset>(top.overlays);
            var theirs = new List<OverlayDataAsset>(dress.overlays);
            // One they share: it is not added a second time, and stays where it is.
            plan.AddOverlay(top, theirs[0], 0);
            before.Insert(0, theirs[0]);

            UMARecipeBuilderWindow.CopyChoice choice = window.CopyOverlayChoices(top).Find(c => c.slot == dress);
            Assert.IsNotNull(choice, "the dress is offered");
            Assert.AreEqual(theirs.Count - 1, choice.count);
            StringAssert.Contains("F_Poor 2 Dress_Recipe", choice.path);
            Assert.IsFalse(window.CopyOverlayChoices(top).Exists(c => c.slot == top), "the slot itself is not offered");

            Assert.AreEqual(theirs.Count - 1, window.CopyOverlaysFrom(top, dress));
            var expected = new List<OverlayDataAsset>(before);
            expected.AddRange(theirs.GetRange(1, theirs.Count - 1));
            CollectionAssert.AreEqual(expected, top.overlays, "its own first and as they were, then the new ones in their order");
            CollectionAssert.AreEqual(theirs, dress.overlays, "the other slot is not changed");
            Assert.AreEqual(0, window.CopyOverlaysFrom(top, dress), "a second copy adds nothing");
            Assert.IsFalse(window.CopyOverlayChoices(top).Exists(c => c.slot == dress), "and the dress is no longer offered");
        }

        [Test]
        public void ARecipeCopiesMeshHidesFromTheRecipesThatHaveOnesItLacks()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderRecipe recipe = Recipe(plan, "F_Poor 1 Top_Recipe");
            RecipeBuilderRecipe other = Recipe(plan, "F_Poor 2 Dress_Recipe");
            var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
            hide.name = "RBTest Hide";
            created.Add(hide);
            Assert.AreEqual(0, window.CopyHideChoices(recipe).Count, "a recipe that is not saved has no menu");
            recipe.asset = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            other.asset = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            created.Add(recipe.asset);
            created.Add(other.asset);
            Assert.AreEqual(0, window.CopyHideChoices(recipe).Count, "no recipe has a hide");

            other.asset.MeshHideAssets = new List<MeshHideAsset> { hide };
            List<UMARecipeBuilderWindow.CopyChoice> choices = window.CopyHideChoices(recipe);
            Assert.AreEqual(1, choices.Count);
            Assert.AreSame(other, choices[0].recipe);
            Assert.AreEqual(1, choices[0].count);
            StringAssert.Contains("F_Poor 2 Dress_Recipe", choices[0].path);

            recipe.asset.MeshHideAssets = new List<MeshHideAsset> { hide };
            Assert.AreEqual(0, window.CopyHideChoices(recipe).Count, "it has that hide now");
        }

        [Test]
        public void AnIgnoredMeshHideIsLeftOutOfTheTestedRecipeOnly()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            RecipeBuilderRecipe recipe = Recipe(window.Plan, "F_Poor 1 Top_Recipe");
            RecipeBuilderRecipe other = Recipe(window.Plan, "F_Poor 2 Dress_Recipe");
            var hides = new List<MeshHideAsset>();
            for (int i = 0; i < 2; i++)
            {
                var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
                hide.name = "RBTest Hide " + i;
                created.Add(hide);
                hides.Add(hide);
            }
            var saved = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            var preview = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            created.Add(saved);
            created.Add(preview);
            saved.MeshHideAssets = new List<MeshHideAsset>(hides);
            recipe.asset = saved;

            Assert.IsFalse(window.IsHideIgnored(recipe, hides[0]), "nothing is ignored to start with");
            preview.MeshHideAssets = new List<MeshHideAsset>(hides);
            window.ApplyIgnoredHides(recipe, preview);
            Assert.AreEqual(2, preview.MeshHideAssets.Count);

            window.SetHideIgnored(recipe, hides[0], true);
            Assert.IsTrue(window.IsHideIgnored(recipe, hides[0]));
            Assert.IsFalse(window.IsHideIgnored(recipe, hides[1]));
            Assert.IsFalse(window.IsHideIgnored(other, hides[0]), "on this recipe only");
            window.ApplyIgnoredHides(recipe, preview);
            CollectionAssert.AreEqual(new[] { hides[1] }, preview.MeshHideAssets);
            CollectionAssert.AreEqual(hides, saved.MeshHideAssets, "the recipe itself keeps its hides");

            window.SetHideIgnored(recipe, hides[0], false);
            Assert.IsFalse(window.IsHideIgnored(recipe, hides[0]));
            preview.MeshHideAssets = new List<MeshHideAsset>(hides);
            window.ApplyIgnoredHides(recipe, preview);
            Assert.AreEqual(2, preview.MeshHideAssets.Count, "included again");
        }

        [TestCase("F_Poor 1 Top Color", "", true)]
        [TestCase("F_Poor 1 Top Color", "top", true)]
        [TestCase("F_Poor 1 Top Color", "color POOR", true)]
        [TestCase("F_Poor 1 Top Color", "  top   1 ", true)]
        [TestCase("F_Poor 1 Top Color", "top belt", false)]
        [TestCase("F_Poor 1 Top Color", "dress", false)]
        [TestCase(null, "top", false)]
        public void TheOverlayFilterWantsEveryWordInTheName(string name, string filter, bool expected)
        {
            Assert.AreEqual(expected, UMARecipeBuilderAddOverlaysWindow.Matches(name, filter));
        }

        [Test]
        public void TheAddOverlaysDialogAddsTheTickedOverlaysInTheOrderTheyWereTicked()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderSlot top = Recipe(plan, "F_Poor 1 Top_Recipe").slots[0];
            var own = new List<OverlayDataAsset>(top.overlays);
            Assert.Greater(own.Count, 0);
            OverlayDataAsset cap = plan.allOverlays.Find(o => o.name == "F_Poor 2 cap");
            OverlayDataAsset belt = plan.allOverlays.Find(o => o.name == "F_Poor 1 belt");

            var dialog = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(dialog);
            dialog.Set(window, top);
            Assert.AreEqual(plan.allOverlays.Count, dialog.Shown.Count, "every overlay of the folder is listed");
            dialog.SetFilter("poor 2 CAP");
            Assert.AreEqual(3, dialog.Shown.Count, "the cap, its colour and the cape");
            dialog.SetTicked(cap, true);
            dialog.SetFilter("belt");
            Assert.IsFalse(dialog.Shown.Contains(cap));
            CollectionAssert.AreEqual(new[] { cap }, dialog.Ticked, "what is ticked stays ticked when the filter hides it");
            dialog.SetTicked(belt, true);
            dialog.SetTicked(own[0], true);
            CollectionAssert.AreEqual(new[] { cap, belt }, dialog.Ticked, "one the slot has cannot be ticked");
            dialog.SetTicked(belt, false);
            dialog.SetTicked(belt, true);

            Assert.AreEqual(2, window.AddOverlays(top, new List<OverlayDataAsset>(dialog.Ticked)));
            var expected = new List<OverlayDataAsset>(own) { cap, belt };
            CollectionAssert.AreEqual(expected, top.overlays, "on top of its own, in the order ticked");
            Assert.AreEqual(0, window.AddOverlays(top, new List<OverlayDataAsset> { cap, own[0] }), "nothing is added twice");
            CollectionAssert.AreEqual(expected, top.overlays);
        }

        [Test]
        public void TheAddOverlaysDialogOpensWithTheFilterItWasLastLeftWith()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderSlot top = Recipe(plan, "F_Poor 1 Top_Recipe").slots[0];

            var dialog = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(dialog);
            dialog.Set(window, top);
            Assert.AreEqual(plan.allOverlays.Count, dialog.Shown.Count, "no filter to start with");
            dialog.SetFilter("poor 2 CAP");
            Assert.AreEqual("poor 2 CAP", UMARecipeBuilderAddOverlaysWindow.RememberedFilter);

            // The next dialog, also one that replaces, lists what the last one did.
            var next = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(next);
            next.Set(window, top);
            Assert.AreEqual(3, next.Shown.Count, "the cap, its colour and the cape");
            next = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(next);
            next.Set(window, top, 0);
            Assert.AreEqual(3, next.Shown.Count);

            // A cleared filter is remembered too.
            next.SetFilter(string.Empty);
            var last = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(last);
            last.Set(window, top);
            Assert.AreEqual(plan.allOverlays.Count, last.Shown.Count);
        }

        [Test]
        public void MeshHidesMadeForARecipeAreFoundByTheNoteOnThemOrByTheirFileName()
        {
            var recipe = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            recipe.name = "ChainPants";
            created.Add(recipe);
            MeshHideAsset Hide(string name, params string[] madeFor)
            {
                var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
                hide.name = name;
                foreach (string r in madeFor) hide.AddMadeFor(r);
                created.Add(hide);
                return hide;
            }
            MeshHideAsset noted = Hide("Some hide", "OtherRecipe", "ChainPants");
            MeshHideAsset named = Hide("ChainPants_Legs");
            MeshHideAsset onIt = Hide("ChainPants_Torso", "ChainPants");
            MeshHideAsset longer = Hide("ChainPantsM_Legs");
            MeshHideAsset other = Hide("Shirt_Torso", "Shirt");
            recipe.MeshHideAssets = new List<MeshHideAsset> { onIt };

            Assert.IsTrue(noted.IsMadeFor("ChainPants"));
            Assert.IsFalse(noted.AddMadeFor("ChainPants"), "a name is noted once");
            Assert.IsFalse(named.IsMadeFor("ChainPants"));
            List<MeshHideAsset> found = UMARecipeBuilderWindow.HidesMadeFor(recipe, new[] { other, longer, onIt, noted, named, noted });
            CollectionAssert.AreEqual(new[] { named, noted }, found, "the noted one and the one named after the recipe; not the one it has, nor one of a recipe with a longer name");
            Assert.AreEqual(0, UMARecipeBuilderWindow.HidesMadeFor(null, new[] { noted }).Count);
        }

        [Test]
        public void ACompletelyHiddenMeshHideHasEveryTriangleOfEverySubmeshHidden()
        {
            System.Collections.BitArray[] flags = UMARecipeBuilderWindow.AllHidden(new[] { 5, 0, 3 });
            Assert.AreEqual(3, flags.Length);
            Assert.AreEqual(5, flags[0].Length);
            Assert.AreEqual(0, flags[1].Length);
            Assert.AreEqual(3, flags[2].Length);
            foreach (System.Collections.BitArray submesh in flags) foreach (bool hidden in submesh) Assert.IsTrue(hidden);
            Assert.AreEqual(0, UMARecipeBuilderWindow.AllHidden(null).Length);

            var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
            created.Add(hide);
            hide.SaveSelectionForLOD(flags, 0);
            Assert.AreEqual(8, hide.HiddenCount, "all of them count as hidden");

            var choice = new UMARecipeBuilderWindow.EmptyHideChoice { race = "HumanFemale", path = "Empty, for/HumanFemale/Legs  (FemaleLegs)" };
            Assert.AreEqual("Completely hidden, for/HumanFemale/Legs  (FemaleLegs)", UMARecipeBuilderWindow.FullHidePath(choice));
            choice.hasOne = true;
            choice.path += "  -  has one: opens it";
            Assert.AreEqual("Completely hidden, for/HumanFemale/Legs  (FemaleLegs)  -  has one: hides all of it", UMARecipeBuilderWindow.FullHidePath(choice));
        }

        [Test]
        public void AScannedFolderThatWasMovedIsFoundAgainFromWhereItsAssetsAre()
        {
            // Moved to another parent: the folder of the same name the assets are under.
            Assert.AreEqual("Assets/UMA/CONTENT/Pack 2", UMARecipeBuilderSets.MovedFolder("Assets/UMAContent/Pack 2", new[]
            {
                "Assets/UMA/CONTENT/Pack 2/Set A/Male/Slots/Boots/Boots_Slot.asset",
                "Assets/UMA/CONTENT/Pack 2/Set B/Overlay/Shirt.asset",
                "Assets/UMA/CONTENT/Pack 2/Wardrobes/Shirt.asset",
                // One of another pack does not change that.
                "Assets/UMA/CONTENT/Pack 1/Set C/Slots/Hat_Slot.asset",
            }));
            // Renamed: no folder of the old name is left, so it is the folder the assets share.
            Assert.AreEqual("Assets/Packs/Second", UMARecipeBuilderSets.MovedFolder("Assets/Packs/Pack 2", new[]
            {
                "Assets/Packs/Second/Set A/Slots/Boots_Slot.asset",
                "Assets/Packs/Second/Set B/Overlay/Shirt.asset",
            }));
            // A folder of the same name further down is not it.
            Assert.AreEqual("Assets/New/Wardrobe", UMARecipeBuilderSets.MovedFolder("Assets/Old/Wardrobe", new[] { "Assets/New/Wardrobe/Set/Wardrobe/Shirt.asset" }));
            Assert.IsNull(UMARecipeBuilderSets.MovedFolder("Assets/Old/Pack", new string[0]));
            Assert.IsNull(UMARecipeBuilderSets.MovedFolder(string.Empty, new[] { "Assets/a/b.asset" }));
        }

        [Test]
        public void SuppressRulesAddWhatTheRecipesOfAWardrobeSlotSuppress()
        {
            RecipeBuilderRecipe Recipe(string name, string wardrobeSlot, params string[] suppresses)
            {
                // Not saved: the lists stay with the recipe, nothing is written.
                var recipe = new RecipeBuilderRecipe { name = name, wardrobeSlot = wardrobeSlot };
                foreach (string slot in suppresses) UMARecipeBuilderPlan.SetSuppressed(recipe, slot, true);
                return recipe;
            }
            RecipeBuilderRecipe shirt = Recipe("Shirt", "Chest");
            RecipeBuilderRecipe robe = Recipe("Robe", "Chest", "Legs", "Underwear");
            RecipeBuilderRecipe pants = Recipe("Pants", "Legs");
            RecipeBuilderRecipe hat = Recipe("Hat", "Helmet", "Hair");
            RecipeBuilderRecipe vest = Recipe("Vest", "Chest");
            // Taken off by hand and kept off: a rule does not put it back.
            vest.declinedSuppresses.Add("TopUnderlayer");
            var recipes = new List<RecipeBuilderRecipe> { shirt, robe, pants, hat, vest };

            List<RecipeBuilderSuppressRule> rules = UMARecipeBuilderSuppressRules.Defaults();
            Assert.AreEqual("Chest=Underwear,TopUnderlayer\nLegs=Underwear,BottomUnderlayer", UMARecipeBuilderSuppressRules.Format(rules));
            List<RecipeBuilderSuppressRule> read = UMARecipeBuilderSuppressRules.Parse(UMARecipeBuilderSuppressRules.Format(rules) + "\nnot a rule\nHelmet=");
            Assert.AreEqual(3, read.Count);
            Assert.AreEqual("Legs", read[1].wardrobeSlot);
            CollectionAssert.AreEqual(new[] { "Underwear", "BottomUnderlayer" }, read[1].suppresses);
            Assert.AreEqual(0, read[2].suppresses.Count);
            Assert.AreEqual(3, UMARecipeBuilderSuppressRules.RecipesFor(rules[0], recipes).Count);

            RecipeBuilderSuppressResult result = UMARecipeBuilderSuppressRules.Apply(rules, recipes);
            CollectionAssert.AreEqual(new[] { "Underwear", "TopUnderlayer" }, UMARecipeBuilderPlan.Suppresses(shirt));
            CollectionAssert.AreEqual(new[] { "Legs", "Underwear", "TopUnderlayer" }, UMARecipeBuilderPlan.Suppresses(robe), "what it had stays, the rest is added");
            CollectionAssert.AreEqual(new[] { "Underwear", "BottomUnderlayer" }, UMARecipeBuilderPlan.Suppresses(pants));
            CollectionAssert.AreEqual(new[] { "Hair" }, UMARecipeBuilderPlan.Suppresses(hat), "no rule for its slot");
            CollectionAssert.AreEqual(new[] { "Underwear" }, UMARecipeBuilderPlan.Suppresses(vest));
            Assert.AreEqual(6, result.added);
            Assert.AreEqual(1, result.keptOff);
            CollectionAssert.AreEquivalent(new[] { shirt, robe, pants, vest }, result.changed);

            // A second time there is nothing left to add, and a recipe never suppresses its own slot.
            Assert.AreEqual(0, UMARecipeBuilderSuppressRules.Apply(rules, recipes).added);
            var own = new RecipeBuilderSuppressRule("Legs", "Legs", "None");
            Assert.AreEqual(0, UMARecipeBuilderSuppressRules.ToAdd(own, pants, out _).Count);
        }

        [Test]
        public void SuppressesAndHidesOfARecipeThatIsNotSavedYetStayWithTheList()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe recipe = Recipe(plan, "F_Poor 1 Top_Recipe");
            // An asset that is not a file: nothing to save to.
            var memory = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            created.Add(memory);
            recipe.asset = memory;
            Assert.IsFalse(UMARecipeBuilderPlan.IsSaved(recipe));

            Assert.IsTrue(UMARecipeBuilderPlan.SetSuppressed(recipe, "Legs", true));
            Assert.IsTrue(UMARecipeBuilderPlan.SetHidden(recipe, "FemaleTorso", true));
            Assert.IsTrue(UMARecipeBuilderPlan.SetHideTag(recipe, "Body", true));
            Assert.IsTrue(recipe.ownSuppresses && recipe.ownHides && recipe.ownHideTags, "kept with the list for Process");
            CollectionAssert.AreEqual(new[] { "Legs" }, UMARecipeBuilderPlan.Suppresses(recipe));
            CollectionAssert.AreEqual(new[] { "FemaleTorso" }, UMARecipeBuilderPlan.Hides(recipe));
            Assert.IsFalse(UMARecipeBuilderPlan.SaveOwnLists(recipe));
            Assert.IsTrue(memory.suppressWardrobeSlots == null || memory.suppressWardrobeSlots.Count == 0, "the asset is not touched");
        }

        [Test]
        public void ADoubleClickInTheDialogAddsThatOverlayAndInReplaceModePutsItInThePlaceOfTheOther()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderSlot top = Recipe(plan, "F_Poor 1 Top_Recipe").slots[0];
            var own = new List<OverlayDataAsset>(top.overlays);
            Assert.Greater(own.Count, 0);
            OverlayDataAsset cap = plan.allOverlays.Find(o => o.name == "F_Poor 2 cap");
            OverlayDataAsset belt = plan.allOverlays.Find(o => o.name == "F_Poor 1 belt");

            // Adding: the double-clicked overlay goes on with what was ticked before it.
            var dialog = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(dialog);
            dialog.Set(window, top);
            Assert.IsFalse(dialog.Replacing);
            Assert.AreEqual(0, dialog.Choose(own[0]), "one the slot has does nothing");
            dialog.SetTicked(belt, true);
            Assert.AreEqual(2, dialog.Choose(cap));
            var expected = new List<OverlayDataAsset>(own) { belt, cap };
            CollectionAssert.AreEqual(expected, top.overlays);

            // Replacing: the double-clicked overlay takes the place of the one the dialog was opened on.
            OverlayDataAsset dress = plan.allOverlays.Find(o => o.name == "F_Poor 2 dress");
            dialog = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(dialog);
            int at = expected.IndexOf(belt);
            dialog.Set(window, top, at);
            Assert.IsTrue(dialog.Replacing);
            Assert.AreSame(belt, dialog.Previewed, "it starts on the overlay that is replaced");
            Assert.AreEqual(0, dialog.Choose(cap), "one the slot has cannot take the place");
            dialog = ScriptableObject.CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            created.Add(dialog);
            dialog.Set(window, top, at);
            Assert.AreEqual(1, dialog.Choose(dress));
            expected[at] = dress;
            CollectionAssert.AreEqual(expected, top.overlays, "in the same place, the others as they were");

            Assert.IsFalse(window.ReplaceOverlay(top, 99, belt), "no such place");
            Assert.IsFalse(window.ReplaceOverlay(top, 0, dress), "the slot has it already");
            Assert.IsFalse(window.RetestIfTested(Recipe(plan, "F_Poor 1 Top_Recipe")), "a recipe that is not on an avatar is not built");
        }

        [Test]
        public void TheSlotOutlineHasOnlyTheEdgesAroundAnIslandOnEveryFaceOfTheCube()
        {
            // A square of two triangles, and a triangle in the next tile over.
            var uv = new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(1.25f, 0.25f), new Vector2(1.75f, 0.25f), new Vector2(1.5f, 0.75f) };
            var triangles = new List<int[]> { new[] { 0, 1, 2, 0, 2, 3 }, new[] { 4, 5, 6 } };
            Mesh lines = UMA.Editors.OverlayDataAssetInspector.CreateCubeUVOutline(uv.ToArray(), triangles);
            Assert.IsNotNull(lines);
            created.Add(lines);
            // The 4 sides of the square (not its diagonal) and the 3 of the triangle, two ends each, on six faces.
            Assert.AreEqual(7 * 2 * 6, lines.vertexCount);
            Assert.AreEqual(MeshTopology.Lines, lines.GetTopology(0));
            // Every line lies on the cube, the other tile included: nothing sticks out past a face.
            Assert.LessOrEqual(lines.bounds.extents.x, 0.51f);
            Assert.LessOrEqual(lines.bounds.extents.y, 0.51f);
            Assert.LessOrEqual(lines.bounds.extents.z, 0.51f);
            Assert.Greater(lines.bounds.extents.x, 0.5f, "just above the faces");

            // The diagonal is still inside when its two triangles do not share vertices (split for a normal).
            uv.Add(new Vector2(0f, 0f));
            uv.Add(new Vector2(1f, 1f));
            Mesh split = UMA.Editors.OverlayDataAssetInspector.CreateCubeUVOutline(uv.ToArray(), new List<int[]> { new[] { 0, 1, 2, 7, 8, 3 } });
            created.Add(split);
            Assert.AreEqual(4 * 2 * 6, split.vertexCount, "split vertices make no outline");

            // A second square on top of the first, mirrored (the other boot): the outline stays, once.
            Mesh stacked = UMA.Editors.OverlayDataAssetInspector.CreateCubeUVOutline(uv.ToArray(), new List<int[]> { new[] { 0, 1, 2, 0, 2, 3, 2, 1, 0, 3, 2, 0 } });
            created.Add(stacked);
            Assert.AreEqual(4 * 2 * 6, stacked.vertexCount, "islands on top of each other keep their outline");

            Assert.IsNull(UMA.Editors.OverlayDataAssetInspector.CreateCubeUVOutline(new Vector2[0], triangles), "no UVs, no lines");
            Assert.IsNull(UMARecipeBuilderAddOverlaysWindow.MakeWireframe(Slot("RBTest No Mesh")), "a slot without a mesh has none");
        }

        [Test]
        public void ANewRaceGetsCapeAndAccessoryByDefault()
        {
            RaceData race = ScriptableObject.CreateInstance<RaceData>();
            try
            {
                race.wardrobeSlots = new List<string>();
                race.AddDefaultWardrobeSlots();
                CollectionAssert.Contains(race.wardrobeSlots, "Cape");
                CollectionAssert.Contains(race.wardrobeSlots, "Accessory");
                CollectionAssert.Contains(UMARecipeBuilderLibraryRaces.StandardWardrobeSlots, "Accessory");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(race);
            }
        }

        [Test]
        public void AWardrobeSlotTheRaceDoesNotHaveIsNotGuessed()
        {
            Assert.AreEqual("None", UMARecipeBuilderNames.GuessWardrobeSlot("Wool Cape", new[] { "None", "Chest" }));
            Assert.AreEqual("chest", UMARecipeBuilderNames.GuessWardrobeSlot("Wool Shirt", new[] { "None", "chest" }), "the race's own spelling is used");
        }

        [Test]
        public void TheRecipeNameComesFromTheSlotName()
        {
            Assert.AreEqual("F_Poor 1 Top_Recipe", UMARecipeBuilderNames.RecipeName("F_Poor 1 Top_Slot"));
            Assert.AreEqual("F_Poor 1 Top_Recipe", UMARecipeBuilderNames.RecipeName("F_Poor 1 Top"));
            Assert.AreEqual("MaleShirt_Recipe", UMARecipeBuilderNames.RecipeName("MaleShirt Slot"));
        }

        // --- matching ----------------------------------------------------------------------------------

        [Test]
        public void EachSlotGetsTheOverlaysNamedForItWithTheColorOneLast()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            Assert.AreEqual(PoorSlots.Length, plan.recipes.Count);

            CollectionAssert.AreEqual(new[] { "F_Poor 1 belt", "F_Poor 1 belt Color" }, OverlayNames(Recipe(plan, "F_Poor 1 Belt_Recipe").slots[0]));
            CollectionAssert.AreEqual(new[] { "F_Poor 1 Top", "F_Poor 1 Top Color" }, OverlayNames(Recipe(plan, "F_Poor 1 Top_Recipe").slots[0]));
            CollectionAssert.AreEqual(new[] { "F_Poor 1Glove" }, OverlayNames(Recipe(plan, "F_Poor 1 Gloves_Recipe").slots[0]));
            CollectionAssert.AreEqual(new[] { "F_Poor 2 belt", "F_Poor 2 belt Color" }, OverlayNames(Recipe(plan, "F_Poor 2 Belt_Recipe").slots[0]));
            CollectionAssert.AreEqual(new[] { "F_Poor 2 cap", "F_Poor 2 cap Color" }, OverlayNames(Recipe(plan, "F_Poor 2 Cap_Recipe").slots[0]));
            CollectionAssert.AreEqual(new[] { "Cape F_Poor 2 Overlay" }, OverlayNames(Recipe(plan, "F_Poor 2 cape_Recipe").slots[0]));
            CollectionAssert.AreEqual(new[] { "F_Poor 2 dress", "F_Poor 2 dress Color" }, OverlayNames(Recipe(plan, "F_Poor 2 Dress_Recipe").slots[0]));
        }

        [Test]
        public void ASlotWithNoOverlayOfItsOwnGetsNoneAndAnOverlayForNothingStaysUnused()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            Assert.AreEqual(0, Recipe(plan, "F_Poor 2 Neck_Recipe").slots[0].overlays.Count);
            Assert.AreEqual(0, Recipe(plan, "F_Poor 2 shin_Recipe").slots[0].overlays.Count);
            CollectionAssert.AreEqual(new[] { "Hair_F_Poor 2 Overlay" }, plan.UnusedOverlays().ConvertAll(o => o.overlayName));
            Assert.AreEqual(0, plan.UnusedSlots().Count);
        }

        [Test]
        public void ASingleSlotTakesAnOverlayWhoseNameExtendsIts()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "Shirt_Slot" }, new[] { "Shirt Blue", "Trousers" });
            CollectionAssert.AreEqual(new[] { "Shirt Blue" }, OverlayNames(plan.recipes[0].slots[0]));
        }

        [Test]
        public void AnOverlayThatFitsTwoSlotsEquallyGoesOnBoth()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "Robe", "robe_slot" }, new[] { "Robe Overlay" });
            Assert.AreEqual(2, plan.recipes.Count);
            Assert.AreEqual(1, plan.recipes[0].slots[0].overlays.Count);
            Assert.AreEqual(1, plan.recipes[1].slots[0].overlays.Count);
            Assert.AreNotEqual(plan.recipes[0].name, plan.recipes[1].name, "recipe names are unique");
        }

        [Test]
        public void ANewRecipeGetsItsWardrobeSlotAndRacesFromTheSlotName()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe top = Recipe(plan, "F_Poor 1 Top_Recipe");
            Assert.AreEqual("Chest", top.wardrobeSlot);
            CollectionAssert.AreEqual(new[] { "RBTestFemale", "RBTestFemale3" }, top.races);
            Assert.AreEqual("None", Recipe(plan, "F_Poor 2 Neck_Recipe").wardrobeSlot);

            UMARecipeBuilderPlan other = Plan(new[] { "M_Boots", "Robe" }, new string[0]);
            CollectionAssert.AreEqual(new[] { "RBTestMale" }, Recipe(other, "M_Boots_Recipe").races);
            Assert.AreEqual(0, Recipe(other, "Robe_Recipe").races.Count, "no races means any race");
        }

        // --- edits -------------------------------------------------------------------------------------

        [Test]
        public void MergingKeepsTheFirstRecipeAndTakesTheSlotsOfTheOthers()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe dress = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderRecipe neck = Recipe(plan, "F_Poor 2 Neck_Recipe");
            RecipeBuilderRecipe shin = Recipe(plan, "F_Poor 2 shin_Recipe");
            int before = plan.recipes.Count;

            RecipeBuilderRecipe merged = plan.Merge(new[] { shin, neck, dress });
            Assert.AreSame(dress, merged, "the first in list order is kept, whatever the order given");
            Assert.AreEqual(before - 2, plan.recipes.Count);
            CollectionAssert.AreEqual(new[] { "F_Poor 2 Dress", "F_Poor 2 Neck", "F_Poor 2 shin" }, merged.slots.ConvertAll(s => s.slot.slotName));
            Assert.AreEqual("Chest", merged.wardrobeSlot);
            Assert.AreEqual(2, merged.slots[0].overlays.Count, "the slots keep their overlays");
            Assert.IsNull(plan.Merge(new[] { dress }), "one recipe is nothing to merge");
        }

        [Test]
        public void MergingIntoANamedRecipeKeepsThatOneAndFillsAMissingWardrobeSlot()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe dress = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderRecipe neck = Recipe(plan, "F_Poor 2 Neck_Recipe");
            neck.races.Add("RBTestMale");

            RecipeBuilderRecipe merged = plan.Merge(new[] { dress, neck }, neck);
            Assert.AreSame(neck, merged);
            Assert.AreEqual("F_Poor 2 Neck_Recipe", merged.name);
            Assert.AreEqual("Chest", merged.wardrobeSlot, "None is replaced by the other recipe's wardrobe slot");
            CollectionAssert.AreEqual(new[] { "F_Poor 2 Neck", "F_Poor 2 Dress" }, merged.slots.ConvertAll(s => s.slot.slotName));
            CollectionAssert.AreEquivalent(new[] { "RBTestFemale", "RBTestFemale3", "RBTestMale" }, merged.races);
            Assert.IsFalse(plan.recipes.Contains(dress));
        }

        [Test]
        public void ASlotMovesToAnotherRecipeWithItsOverlaysAndAnEmptyRecipeGoes()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe dress = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderRecipe belt = Recipe(plan, "F_Poor 2 Belt_Recipe");
            RecipeBuilderSlot beltSlot = belt.slots[0];

            Assert.AreSame(dress, plan.MoveSlot(beltSlot, dress, 0));
            Assert.IsFalse(plan.recipes.Contains(belt));
            Assert.AreSame(beltSlot, dress.slots[0]);
            Assert.AreEqual(2, beltSlot.overlays.Count);

            // Back out to a recipe of its own.
            RecipeBuilderRecipe split = plan.MoveSlot(beltSlot, null);
            Assert.AreNotSame(dress, split);
            Assert.AreEqual("F_Poor 2 Belt_Recipe", split.name);
            Assert.AreEqual("Waist", split.wardrobeSlot);
            Assert.AreEqual(1, dress.slots.Count);
            Assert.AreSame(split, plan.MoveSlot(beltSlot, null), "a slot already alone stays where it is");
        }

        [Test]
        public void ASlotCanBeReorderedInsideItsRecipe()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "A", "B", "C" }, new string[0]);
            RecipeBuilderRecipe merged = plan.Merge(plan.recipes.ToArray());
            RecipeBuilderSlot a = merged.slots[0];
            plan.MoveSlot(a, merged, 3);
            CollectionAssert.AreEqual(new[] { "B", "C", "A" }, merged.slots.ConvertAll(s => s.slot.slotName));
            plan.MoveSlot(a, merged, 1);
            CollectionAssert.AreEqual(new[] { "B", "A", "C" }, merged.slots.ConvertAll(s => s.slot.slotName));
        }

        [Test]
        public void ARemovedSlotIsListedAsUnusedAndComesBackWithItsOverlays()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe top = Recipe(plan, "F_Poor 1 Top_Recipe");
            SlotDataAsset asset = top.slots[0].slot;
            plan.RemoveSlot(top.slots[0]);
            Assert.IsFalse(plan.recipes.Contains(top));
            CollectionAssert.AreEqual(new[] { asset }, plan.UnusedSlots());
            Assert.AreEqual(3, plan.UnusedOverlays().Count, "its two overlays are unused too");

            RecipeBuilderSlot back = plan.AddSlot(asset, null);
            CollectionAssert.AreEqual(new[] { "F_Poor 1 Top", "F_Poor 1 Top Color" }, OverlayNames(back));
            Assert.AreEqual("F_Poor 1 Top_Recipe", plan.RecipeOf(back).name);
            Assert.AreEqual(0, plan.UnusedSlots().Count);
        }

        [Test]
        public void OverlaysCanBeAddedMovedReorderedAndRemoved()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderSlot neck = Recipe(plan, "F_Poor 2 Neck_Recipe").slots[0];
            RecipeBuilderSlot dress = Recipe(plan, "F_Poor 2 Dress_Recipe").slots[0];
            OverlayDataAsset dressBase = dress.overlays[0];
            OverlayDataAsset dressColor = dress.overlays[1];

            plan.AddOverlay(neck, dressBase);
            CollectionAssert.AreEqual(new[] { dressBase }, neck.overlays);
            Assert.AreEqual(2, dress.overlays.Count, "adding does not take it from the other slot");
            plan.AddOverlay(neck, dressBase);
            Assert.AreEqual(1, neck.overlays.Count, "never twice on one slot");

            plan.MoveOverlay(dress, dressColor, neck);
            CollectionAssert.AreEqual(new[] { dressBase, dressColor }, neck.overlays);
            CollectionAssert.AreEqual(new[] { dressBase }, dress.overlays);

            plan.AddOverlay(neck, dressColor, 0);
            CollectionAssert.AreEqual(new[] { dressColor, dressBase }, neck.overlays);
            plan.AddOverlay(neck, dressColor, 2);
            CollectionAssert.AreEqual(new[] { dressBase, dressColor }, neck.overlays);

            plan.RemoveOverlay(neck, dressBase);
            CollectionAssert.AreEqual(new[] { dressColor }, neck.overlays);
        }

        [Test]
        public void RenamingKeepsNamesUniqueAndFileSafe()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "A", "B" }, new string[0]);
            plan.Rename(plan.recipes[0], "  Poor Outfit  ");
            Assert.AreEqual("Poor Outfit", plan.recipes[0].name);
            plan.Rename(plan.recipes[1], "poor outfit");
            Assert.AreEqual("poor outfit 2", plan.recipes[1].name);
            plan.Rename(plan.recipes[1], "Top/Bottom");
            Assert.AreEqual("Top_Bottom", plan.recipes[1].name);
            plan.Rename(plan.recipes[1], "   ");
            Assert.AreEqual("Top_Bottom", plan.recipes[1].name, "an empty name is ignored");
        }

        [Test]
        public void IssuesNameWhatIsMissing()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            Assert.AreEqual(0, plan.Issues(Recipe(plan, "F_Poor 1 Top_Recipe")).Count);
            List<string> neck = plan.Issues(Recipe(plan, "F_Poor 2 Neck_Recipe"));
            Assert.AreEqual(2, neck.Count);
            StringAssert.Contains("wardrobe slot", neck[0]);
            StringAssert.Contains("no overlay", neck[1]);
        }

        [Test]
        public void OverlaysWithDifferentMaterialsOnOneSlotAreReported()
        {
            var materialA = ScriptableObject.CreateInstance<UMAMaterial>();
            materialA.name = "MaterialA";
            var materialB = ScriptableObject.CreateInstance<UMAMaterial>();
            materialB.name = "MaterialB";
            created.Add(materialA);
            created.Add(materialB);
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces() };
            plan.Build(new[] { Slot("F_Cap") }, new[] { Overlay("F_Cap", materialA), Overlay("F_Cap Color", materialA), Overlay("Hair", materialB) });
            RecipeBuilderRecipe cap = plan.recipes[0];
            Assert.AreEqual(0, plan.Issues(cap).Count);

            plan.AddOverlay(cap.slots[0], plan.UnusedOverlays()[0]);
            List<string> issues = plan.Issues(cap);
            Assert.AreEqual(1, issues.Count);
            StringAssert.Contains("MaterialB", issues[0]);
        }

        [Test]
        public void SettingARaceTwiceKeepsOneEntry()
        {
            var recipe = new RecipeBuilderRecipe();
            UMARecipeBuilderPlan.SetRace(recipe, "A", true);
            UMARecipeBuilderPlan.SetRace(recipe, "A", true);
            UMARecipeBuilderPlan.SetRace(recipe, "B", true);
            CollectionAssert.AreEqual(new[] { "A", "B" }, recipe.races);
            UMARecipeBuilderPlan.SetRace(recipe, "A", false);
            CollectionAssert.AreEqual(new[] { "B" }, recipe.races);
        }

        // --- drops in the tree -------------------------------------------------------------------------

        private UMARecipeBuilderWindow Window(UMARecipeBuilderPlan source)
        {
            var window = ScriptableObject.CreateInstance<UMARecipeBuilderWindow>();
            created.Add(window);
            window.Plan.Races = new FakeRaces();
            window.Plan.Build(source.allSlots, source.allOverlays);
            return window;
        }

        private static UMARecipeBuilderWindow.Node RecipeNode(RecipeBuilderRecipe recipe)
        {
            return new UMARecipeBuilderWindow.Node { kind = UMARecipeBuilderWindow.NodeKind.Recipe, recipe = recipe };
        }

        private static UMARecipeBuilderWindow.Node SlotNode(RecipeBuilderRecipe recipe, RecipeBuilderSlot slot)
        {
            return new UMARecipeBuilderWindow.Node { kind = UMARecipeBuilderWindow.NodeKind.Slot, recipe = recipe, slot = slot };
        }

        private static UMARecipeBuilderWindow.Node OverlayNode(RecipeBuilderRecipe recipe, RecipeBuilderSlot slot, OverlayDataAsset overlay)
        {
            return new UMARecipeBuilderWindow.Node { kind = UMARecipeBuilderWindow.NodeKind.Overlay, recipe = recipe, slot = slot, overlay = overlay };
        }

        private static readonly UMARecipeBuilderWindow.Node UnusedNode = new UMARecipeBuilderWindow.Node { kind = UMARecipeBuilderWindow.NodeKind.UnusedGroup };

        [Test]
        public void DroppingSlotsOnARecipeMovesThemThereAndOutsideTheRowsStartsOneNewRecipe()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderRecipe dress = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderSlot neck = Recipe(plan, "F_Poor 2 Neck_Recipe").slots[0];
            RecipeBuilderSlot shin = Recipe(plan, "F_Poor 2 shin_Recipe").slots[0];
            int before = plan.recipes.Count;

            var payload = new UMARecipeBuilderWindow.DragPayload();
            payload.slots.Add(neck);
            payload.slots.Add(shin);
            System.Action drop = window.ResolveDrop(payload, DragAndDropPosition.OverItem, RecipeNode(dress), -1);
            Assert.IsNotNull(drop);
            drop();
            CollectionAssert.AreEqual(new[] { "F_Poor 2 Dress", "F_Poor 2 Neck", "F_Poor 2 shin" }, dress.slots.ConvertAll(s => s.slot.slotName));
            Assert.AreEqual(before - 2, plan.recipes.Count);

            // Both out again, dropped under the list: one new recipe holds both.
            drop = window.ResolveDrop(payload, DragAndDropPosition.OutsideItems, null, -1);
            Assert.IsNotNull(drop);
            drop();
            Assert.AreEqual(before - 1, plan.recipes.Count);
            Assert.AreSame(plan.RecipeOf(neck), plan.RecipeOf(shin));
            Assert.AreNotSame(dress, plan.RecipeOf(neck));
            Assert.AreEqual(1, dress.slots.Count);
        }

        [Test]
        public void DroppingASlotBetweenTheSlotsOfARecipePutsItAtThatPosition()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderRecipe dress = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderSlot neck = Recipe(plan, "F_Poor 2 Neck_Recipe").slots[0];

            var payload = new UMARecipeBuilderWindow.DragPayload();
            payload.slots.Add(neck);
            window.ResolveDrop(payload, DragAndDropPosition.BetweenItems, RecipeNode(dress), 0)();
            CollectionAssert.AreEqual(new[] { "F_Poor 2 Neck", "F_Poor 2 Dress" }, dress.slots.ConvertAll(s => s.slot.slotName));
        }

        [Test]
        public void DroppingAnOverlayOnASlotMovesItThereAndOnAnOverlayPutsItRightAboveThatOne()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderRecipe dressRecipe = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderRecipe neckRecipe = Recipe(plan, "F_Poor 2 Neck_Recipe");
            RecipeBuilderSlot dress = dressRecipe.slots[0];
            RecipeBuilderSlot neck = neckRecipe.slots[0];
            OverlayDataAsset dressBase = dress.overlays[0];
            OverlayDataAsset dressColor = dress.overlays[1];

            var payload = new UMARecipeBuilderWindow.DragPayload();
            payload.overlays.Add(new KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>(dress, dressColor));
            window.ResolveDrop(payload, DragAndDropPosition.OverItem, SlotNode(neckRecipe, neck), -1)();
            CollectionAssert.AreEqual(new[] { dressColor }, neck.overlays);
            CollectionAssert.AreEqual(new[] { dressBase }, dress.overlays);

            // An unused overlay dropped on the base overlay lands between it and nothing: right above it.
            OverlayDataAsset hair = plan.UnusedOverlays().Find(o => o.overlayName.StartsWith("Hair"));
            payload = new UMARecipeBuilderWindow.DragPayload();
            payload.overlays.Add(new KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>(null, hair));
            window.ResolveDrop(payload, DragAndDropPosition.OverItem, OverlayNode(dressRecipe, dress, dressBase), -1)();
            CollectionAssert.AreEqual(new[] { dressBase, hair }, dress.overlays);

            // A recipe with one slot takes the overlay on that slot.
            payload = new UMARecipeBuilderWindow.DragPayload();
            payload.overlays.Add(new KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>(neck, dressColor));
            window.ResolveDrop(payload, DragAndDropPosition.OverItem, RecipeNode(dressRecipe), -1)();
            CollectionAssert.AreEqual(new[] { dressBase, hair, dressColor }, dress.overlays);
            Assert.AreEqual(0, neck.overlays.Count);

            // Dropped on Not used, it comes off.
            window.ResolveDrop(payload = OverlayPayload(dress, hair), DragAndDropPosition.OverItem, UnusedNode, -1)();
            CollectionAssert.AreEqual(new[] { dressBase, dressColor }, dress.overlays);
        }

        private static UMARecipeBuilderWindow.DragPayload OverlayPayload(RecipeBuilderSlot slot, OverlayDataAsset overlay)
        {
            var payload = new UMARecipeBuilderWindow.DragPayload();
            payload.overlays.Add(new KeyValuePair<RecipeBuilderSlot, OverlayDataAsset>(slot, overlay));
            return payload;
        }

        [Test]
        public void DroppingARecipeOnAnotherMergesIntoTheOneDroppedOn()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderRecipe dress = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderRecipe neck = Recipe(plan, "F_Poor 2 Neck_Recipe");

            var payload = new UMARecipeBuilderWindow.DragPayload();
            payload.recipes.Add(dress);
            window.ResolveDrop(payload, DragAndDropPosition.OverItem, RecipeNode(neck), -1)();
            Assert.IsFalse(plan.recipes.Contains(dress));
            CollectionAssert.AreEqual(new[] { "F_Poor 2 Neck", "F_Poor 2 Dress" }, neck.slots.ConvertAll(s => s.slot.slotName));
        }

        [Test]
        public void DropsThatMakeNoSenseAreRefused()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            RecipeBuilderRecipe dress = Recipe(plan, "F_Poor 2 Dress_Recipe");
            RecipeBuilderRecipe neck = Recipe(plan, "F_Poor 2 Neck_Recipe");

            var recipes = new UMARecipeBuilderWindow.DragPayload();
            recipes.recipes.Add(dress);
            Assert.IsNull(window.ResolveDrop(recipes, DragAndDropPosition.OverItem, RecipeNode(dress), -1), "a recipe onto itself");
            Assert.IsNull(window.ResolveDrop(recipes, DragAndDropPosition.OutsideItems, null, -1), "a recipe outside the rows");
            Assert.IsNull(window.ResolveDrop(recipes, DragAndDropPosition.OverItem, SlotNode(neck, neck.slots[0]), -1), "a recipe onto a slot");

            UMARecipeBuilderWindow.DragPayload overlay = OverlayPayload(dress.slots[0], dress.slots[0].overlays[0]);
            Assert.IsNull(window.ResolveDrop(overlay, DragAndDropPosition.OutsideItems, null, -1), "an overlay outside the rows");
            plan.Merge(new[] { dress, neck });
            Assert.IsNull(window.ResolveDrop(overlay, DragAndDropPosition.OverItem, RecipeNode(dress), -1), "an overlay onto a recipe with two slots");
            Assert.IsNull(window.ResolveDrop(null, DragAndDropPosition.OverItem, RecipeNode(dress), -1));
        }

        // --- the recipes written -----------------------------------------------------------------------

        private static UMAPackedRecipeBase.PackedSlotDataV3[] PackedSlots(UMATextRecipe recipe)
        {
            var packed = JsonUtility.FromJson<UMAPackedRecipeBase.UMAPackRecipe>(recipe.recipeString);
            return UMAScanRepairUtility.GetRecipeSlotsForScan(packed);
        }

        [Test]
        public void ABuiltRecipeHasItsSlotsOverlaysWardrobeSlotAndRaces()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe dress = plan.Merge(new[] { Recipe(plan, "F_Poor 2 Dress_Recipe"), Recipe(plan, "F_Poor 2 Neck_Recipe") });
            plan.AddOverlay(dress.slots[1], dress.slots[0].overlays[0]);

            UMAWardrobeRecipe recipe = UMARecipeBuilderPlan.BuildRecipe(dress);
            created.Add(recipe);
            Assert.AreEqual("F_Poor 2 Dress_Recipe", recipe.name);
            Assert.AreEqual("F Poor 2 Dress", recipe.DisplayValue);
            Assert.AreEqual("Wardrobe", recipe.recipeType);
            Assert.AreEqual("Chest", recipe.wardrobeSlot);
            CollectionAssert.AreEqual(new[] { "RBTestFemale", "RBTestFemale3" }, recipe.compatibleRaces);

            UMAPackedRecipeBase.PackedSlotDataV3[] slots = PackedSlots(recipe);
            Assert.AreEqual(2, slots.Length);
            Assert.AreEqual("F_Poor 2 Dress", slots[0].id);
            Assert.AreEqual("F_Poor 2 Neck", slots[1].id);
            Assert.AreEqual(2, slots[0].overlays.Length);
            Assert.AreEqual("F_Poor 2 dress", slots[0].overlays[0].id, "the base overlay first");
            Assert.AreEqual("F_Poor 2 dress Color", slots[0].overlays[1].id, "the color overlay on top");
            Assert.AreEqual(1, slots[1].overlays.Length);
            Assert.AreEqual("F_Poor 2 dress", slots[1].overlays[0].id);
        }

        [Test]
        public void ProcessWritesTheRecipesAndASecondRunUpdatesThemInPlace()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "F_RBTest Top", "F_RBTest Neck" }, new[] { "F_RBTest Top", "F_RBTest Top Color" });
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder + "/Recipes";
            plan.addToGlobalLibrary = false;

            RecipeBuilderResult first = plan.Process();
            Assert.AreEqual(2, first.Created.Count);
            Assert.AreEqual(0, first.Updated.Count);
            string topPath = plan.outputFolder + "/F_RBTest Top_Recipe.asset";
            Assert.IsTrue(File.Exists(topPath), topPath);
            var top = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(topPath);
            Assert.IsNotNull(top);
            Assert.AreEqual("Chest", top.wardrobeSlot);
            Assert.IsFalse(EditorUtility.IsDirty(top), "the recipe is saved");
            Assert.AreEqual(2, PackedSlots(top)[0].overlays.Length);
            string guid = AssetDatabase.AssetPathToGUID(topPath);

            // Change, rename and run again: the same asset is updated and renamed.
            RecipeBuilderRecipe entry = Recipe(plan, "F_RBTest Top_Recipe");
            Assert.AreSame(top, entry.asset);
            plan.RemoveOverlay(entry.slots[0], entry.slots[0].overlays[1]);
            entry.wardrobeSlot = "Shoulders";
            plan.Rename(entry, "F_RBTest Shirt");
            RecipeBuilderResult second = plan.Process();
            Assert.AreEqual(0, second.Created.Count);
            Assert.AreEqual(1, second.Updated.Count);
            Assert.AreEqual(1, second.Unchanged.Count, "the recipe nothing was changed on is not written again");
            string shirtPath = plan.outputFolder + "/F_RBTest Shirt.asset";
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(shirtPath), "renamed, not recreated");
            Assert.IsFalse(File.Exists(topPath));
            top = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(shirtPath);
            Assert.AreEqual("Shoulders", top.wardrobeSlot);
            Assert.AreEqual(1, PackedSlots(top)[0].overlays.Length);
        }

        [Test]
        public void ProcessCanWriteOnlySomeOfTheRecipes()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "F_RBTest Top", "F_RBTest Neck" }, new[] { "F_RBTest Top", "F_RBTest Top Color" });
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder + "/Recipes";
            plan.addToGlobalLibrary = false;
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            RecipeBuilderRecipe neck = Recipe(plan, "F_RBTest Neck_Recipe");

            RecipeBuilderResult result = plan.Process(false, new List<RecipeBuilderRecipe> { top });
            Assert.AreEqual(1, result.Created.Count);
            Assert.AreEqual(1, result.Recipes.Count);
            Assert.IsNotNull(top.asset);
            Assert.IsNull(neck.asset, "the recipe that was not chosen is not written");
            Assert.IsFalse(File.Exists(plan.AssetPath(neck)));

            // The rest follows with its own run, and the first is left as it is.
            result = plan.Process(false, new List<RecipeBuilderRecipe> { neck });
            Assert.AreEqual(1, result.Created.Count);
            Assert.AreEqual(0, result.Unchanged.Count + result.Updated.Count);
            Assert.IsNotNull(neck.asset);
            Assert.AreEqual(2, plan.Process().Unchanged.Count);
        }

        [Test]
        public void ProcessCanLeaveOutRecipesThatAreNotCompleteAndUpdatesAFileAlreadyThere()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "F_RBTest Top", "F_RBTest Neck" }, new[] { "F_RBTest Top" });
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder;
            plan.addToGlobalLibrary = false;

            RecipeBuilderResult result = plan.Process(true);
            Assert.AreEqual(1, result.Created.Count);
            Assert.AreEqual(1, result.Skipped.Count);
            StringAssert.Contains("F_RBTest Neck_Recipe", result.Skipped[0]);
            Assert.IsFalse(File.Exists(tempFolder + "/F_RBTest Neck_Recipe.asset"));

            // A fresh plan over the same folder finds the file and updates it, keeping what else was set on it.
            string path = tempFolder + "/F_RBTest Top_Recipe.asset";
            string guid = AssetDatabase.AssetPathToGUID(path);
            var existing = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(path);
            existing.Hides = new List<string> { "KeepMe" };
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);

            UMARecipeBuilderPlan again = Plan(new[] { "F_RBTest Top" }, new[] { "F_RBTest Top" });
            again.outputFolder = tempFolder;
            again.addToGlobalLibrary = false;
            Assert.AreEqual(1, again.RecipesThatExist().Count);
            again.recipes[0].wardrobeSlot = "Cape";
            result = again.Process();
            Assert.AreEqual(1, result.Updated.Count);
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(path));
            existing = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(path);
            Assert.AreEqual("Cape", existing.wardrobeSlot);
            CollectionAssert.AreEqual(new[] { "KeepMe" }, existing.Hides);
        }

        // --- recipes that are already in the folder ----------------------------------------------------

        // Writes two recipes (a top with two overlays, a neck with none) and returns them with their slots and overlays.
        private List<UMAWardrobeRecipe> SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays)
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "F_RBTest Top", "F_RBTest Neck" }, new[] { "F_RBTest Top", "F_RBTest Top Color" });
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder + "/Recipes";
            plan.addToGlobalLibrary = false;
            Recipe(plan, "F_RBTest Neck_Recipe").wardrobeSlot = "Shoulders";
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(2, result.Created.Count);
            slots = plan.allSlots;
            overlays = plan.allOverlays;
            return result.Recipes;
        }

        [Test]
        public void RecipesThatExistAreTheListInsteadOfNewOnes()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            slots.Add(Slot("F_RBTest Belt"));

            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false };
            plan.BuildFromRecipes(slots, overlays, saved);
            Assert.AreEqual(2, plan.recipes.Count, "no recipe is planned for the belt");
            Assert.AreEqual(2, plan.recipesRead);
            CollectionAssert.AreEqual(new[] { "F_RBTest Belt" }, plan.UnusedSlots().ConvertAll(s => s.slotName));

            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            Assert.AreSame(saved.Find(r => r.name == "F_RBTest Top_Recipe"), top.asset);
            Assert.AreEqual("Chest", top.wardrobeSlot);
            CollectionAssert.AreEqual(new[] { "RBTestFemale", "RBTestFemale3" }, top.races);
            Assert.AreEqual(1, top.slots.Count);
            Assert.AreEqual("F_RBTest Top", top.slots[0].slot.slotName);
            CollectionAssert.AreEqual(new[] { "F_RBTest Top", "F_RBTest Top Color" }, OverlayNames(top.slots[0]));
            Assert.AreEqual(0, top.notFound.Count);
            Assert.AreEqual("Shoulders", Recipe(plan, "F_RBTest Neck_Recipe").wardrobeSlot, "the wardrobe slot is the saved one, not a guess from the name");

            // Nothing was changed, so nothing is written.
            string path = AssetDatabase.GetAssetPath(top.asset);
            string before = File.ReadAllText(path);
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(0, result.Created.Count);
            Assert.AreEqual(0, result.Updated.Count);
            Assert.AreEqual(2, result.Unchanged.Count);
            Assert.AreEqual(before, File.ReadAllText(path));
        }

        [Test]
        public void ARecipeThatExistsKeepsItsSlotsUntilTheyAreChangedHere()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            string slotsBefore = top.asset.recipeString;
            top.asset.DisplayValue = "My Top";
            top.asset.Hides = new List<string> { "KeepMe" };

            // The wardrobe slot alone: the slots of the recipe are not written again.
            top.wardrobeSlot = "Cape";
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(1, result.Updated.Count);
            Assert.AreEqual(1, result.Unchanged.Count);
            Assert.AreEqual("Cape", top.asset.wardrobeSlot);
            Assert.AreEqual(slotsBefore, top.asset.recipeString);
            Assert.AreEqual("My Top", top.asset.DisplayValue, "its own display name stays");
            Assert.IsFalse(EditorUtility.IsDirty(top.asset), "the recipe is saved");

            // An overlay taken off: now they are.
            plan.RemoveOverlay(top.slots[0], top.slots[0].overlays[1]);
            result = plan.Process();
            Assert.AreEqual(1, result.Updated.Count);
            Assert.AreEqual(1, PackedSlots(top.asset)[0].overlays.Length);
            CollectionAssert.AreEqual(new[] { "KeepMe" }, top.asset.Hides);
            Assert.AreEqual(0, plan.Process().Updated.Count, "and after that it is as planned again");
        }

        [Test]
        public void ScanningAFolderWithRecipesReadsThemAndReportsWhatItCannotFind()
        {
            SavedRecipes(out _, out _);
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false };
            plan.Scan(tempFolder);
            Assert.AreEqual(2, plan.recipesRead);
            Assert.AreEqual(0, plan.allSlots.Count, "the folder has no slot assets");

            // The slots were never assets, so the recipe names slots that are nowhere.
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            Assert.AreEqual(0, top.slots.Count);
            CollectionAssert.AreEqual(new[] { "slot 'F_RBTest Top'" }, top.notFound);
            StringAssert.Contains("F_RBTest Top", string.Join("\n", plan.Issues(top)));

            string path = AssetDatabase.GetAssetPath(top.asset);
            string before = File.ReadAllText(path);
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(2, result.Skipped.Count, "a recipe whose slots were not found is left alone");
            Assert.AreEqual(before, File.ReadAllText(path));
        }

        [Test]
        public void ATestOfARecipeThatExistsIsACopyOfIt()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            top.asset.Hides = new List<string> { "KeepMe" };
            top.wardrobeSlot = "Cape";

            UMAWardrobeRecipe preview = UMARecipeBuilderPlan.BuildRecipe(top);
            created.Add(preview);
            Assert.AreNotSame(top.asset, preview);
            Assert.IsFalse(EditorUtility.IsPersistent(preview));
            Assert.AreEqual("Cape", preview.wardrobeSlot);
            Assert.AreEqual("Chest", top.asset.wardrobeSlot, "the asset is not touched by a test");
            Assert.AreEqual(top.asset.recipeString, preview.recipeString);
            CollectionAssert.AreEqual(new[] { "KeepMe" }, preview.Hides);
        }

        [Test]
        public void ARecipeWithOnlyWildcardSlotsIsCompleteAndKeepsThem()
        {
            // Body hair: an overlay for the body slots of another recipe, carried by a wildcard slot.
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(tempFolder));
            var saved = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            saved.recipeType = "Wardrobe";
            saved.wardrobeSlot = "Chest";
            saved.compatibleRaces = new List<string> { "RBTestMale" };
            SlotData wildcard = SlotData.CreatePlaceholder("RBTest Wildcard", new[] { "Torso" });
            wildcard.SetOverlayList(new List<OverlayData> { new OverlayData(Overlay("RBTest Body Hair")) });
            var recipe = new UMAData.UMARecipe();
            recipe.SetSlots(new[] { wildcard });
            saved.Save(recipe);
            AssetDatabase.CreateAsset(saved, tempFolder + "/RBTest Body Hair.asset");
            AssetDatabase.SaveAssetIfDirty(saved);

            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false };
            plan.BuildFromRecipes(new List<SlotDataAsset>(), new List<OverlayDataAsset>(), new List<UMAWardrobeRecipe> { saved });
            RecipeBuilderRecipe entry = Recipe(plan, "RBTest Body Hair");
            Assert.AreEqual(0, entry.slots.Count, "a wildcard slot has no slot asset to show");
            Assert.AreEqual(1, entry.wildcardSlots);
            Assert.IsTrue(UMARecipeBuilderPlan.OnlyWildcardSlots(entry));
            Assert.AreEqual(0, plan.Issues(entry).Count, "it is complete as it is");

            string slotsBefore = saved.recipeString;
            RecipeBuilderResult result = plan.Process(true);
            Assert.AreEqual(0, result.Skipped.Count);
            Assert.AreEqual(1, result.Unchanged.Count);

            // What can be set here is written; its slots stay as saved.
            entry.wardrobeSlot = "Legs";
            result = plan.Process(true);
            Assert.AreEqual(1, result.Updated.Count);
            Assert.AreEqual("Legs", saved.wardrobeSlot);
            Assert.AreEqual(slotsBefore, saved.recipeString);
            Assert.IsTrue(PackedSlots(saved)[0].isPlaceholderSlot);
        }

        // --- races missing from the library ------------------------------------------------------------

        // Which slots fit which UMA 2 rig, and the body slots of each race, as a test sets them.
        private sealed class FakeBodies : IRecipeBuilderLegacyBodies
        {
            public readonly Dictionary<string, HashSet<string>> fits = new Dictionary<string, HashSet<string>>();
            public readonly Dictionary<string, List<string>> bodies = new Dictionary<string, List<string>>();

            public bool BuiltFor(SlotDataAsset slot, string legacyRace)
            {
                return slot != null && fits.TryGetValue(legacyRace, out HashSet<string> names) && names.Contains(slot.slotName);
            }

            public List<string> BodySlots(string raceName)
            {
                return bodies.TryGetValue(raceName, out List<string> names) ? new List<string>(names) : new List<string>();
            }
        }

        [Test]
        public void ARecipeForAMissingRaceGetsTheRaceItsSlotsWereBuiltForAndItsHidesByBodyPart()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            UMAWardrobeRecipe topAsset = saved.Find(r => r.name == "F_RBTest Top_Recipe");
            UMAWardrobeRecipe neckAsset = saved.Find(r => r.name == "F_RBTest Neck_Recipe");
            foreach (UMAWardrobeRecipe asset in saved)
            {
                // Made for a race this project does not have, as UMA Human 2 content is (HumanFemale2).
                asset.compatibleRaces = new List<string> { "RBTestFemale2" };
                EditorUtility.SetDirty(asset);
            }
            topAsset.Hides = new List<string> { "F_Base2_Torso", "F_Base2_Legs", "F_Base2_Ears", "RBFemaleFeet", "F_Base2_Hands" };
            AssetDatabase.SaveAssetIfDirty(topAsset);
            AssetDatabase.SaveAssetIfDirty(neckAsset);

            var races = new FakeRaces();
            races.replacements["RBTestFemale"] = "RBTestFemale3";
            races.replacements["RBTestMale"] = "RBTestMale3";
            var bodies = new FakeBodies();
            bodies.fits["RBTestFemale"] = new HashSet<string> { "F_RBTest Top", "F_RBTest Neck" };
            bodies.fits["RBTestMale"] = new HashSet<string>();
            // Feet is there already; Hands ends two body slots, so it is not guessed; Ears ends none.
            bodies.bodies["RBTestFemale"] = new List<string> { "RBFemaleTorso", "RBFemaleLegs", "RBFemaleFeet", "RBFemaleHands", "RBFemaleTwoHands", "F_High poly head" };
            var plan = new UMARecipeBuilderPlan { Races = races, LegacyBodies = bodies, addToGlobalLibrary = false, MeshHides = HidesFor("RBFemaleTorso", "LegacyRBTestFemale_RBFemaleTorso_Body1") };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            RecipeBuilderRecipe neck = Recipe(plan, "F_RBTest Neck_Recipe");

            Assert.AreEqual("RBTestFemale", plan.LegacyRaceToAdd(top));
            CollectionAssert.AreEqual(new[] { "RBTestFemale", "RBTestFemale3" }, plan.RacesToAdd(top), "the race the slots fit, then the UMA 3 race that replaces it");
            List<KeyValuePair<string, string>> hides = plan.HidesToAdd(top);
            CollectionAssert.AreEqual(new[] { "F_Base2_Torso", "F_Base2_Legs" }, hides.ConvertAll(h => h.Key));
            CollectionAssert.AreEqual(new[] { "RBFemaleTorso", "RBFemaleLegs" }, hides.ConvertAll(h => h.Value));
            Assert.AreEqual(1, plan.MeshHidesToAdd(top).Count, "the mesh hides go by the body slots it will hide");
            Assert.AreEqual(0, plan.HidesToAdd(neck).Count, "a recipe that hides nothing gets no hides");

            // Not guessed: a slot that fits no rig, two rigs that fit, a race the library has, or no race at all.
            bodies.fits["RBTestFemale"].Remove("F_RBTest Neck");
            Assert.IsNull(plan.LegacyRaceToAdd(neck), "its slot fits no rig");
            bodies.fits["RBTestFemale"].Add("F_RBTest Neck");
            bodies.fits["RBTestMale"].Add("F_RBTest Neck");
            Assert.IsNull(plan.LegacyRaceToAdd(neck), "two rigs fit");
            bodies.fits["RBTestMale"].Clear();
            var known = ScriptableObject.CreateInstance<RaceData>();
            created.Add(known);
            races.known["RBTestFemale2"] = known;
            Assert.IsNull(plan.LegacyRaceToAdd(top), "a race the library has");
            CollectionAssert.IsEmpty(plan.RacesToAdd(top), "nothing is added for it");
            races.known.Clear();
            neck.races.Clear();
            Assert.IsNull(plan.LegacyRaceToAdd(neck), "a recipe for any race");
            neck.races.Add("RBTestFemale2");

            // A test copy has them; the saved recipe does not.
            UMAWardrobeRecipe preview = UMARecipeBuilderPlan.BuildRecipe(top, null, true);
            created.Add(preview);
            Assert.AreEqual(2, plan.ApplyHides(top, preview).Count);
            CollectionAssert.AreEqual(new[] { "F_Base2_Torso", "F_Base2_Legs", "F_Base2_Ears", "RBFemaleFeet", "F_Base2_Hands", "RBFemaleTorso", "RBFemaleLegs" }, preview.Hides);
            Assert.AreEqual(5, topAsset.Hides.Count);

            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(2, result.Updated.Count);
            Assert.AreEqual(2, result.MissingRacesFixed.Count);
            Assert.AreEqual(2, result.RacesAdded.Count, "the UMA 3 race is counted on its own");
            Assert.AreEqual(1, result.HidesAdded.Count);
            StringAssert.Contains("RBFemaleTorso (for F_Base2_Torso)", result.Summary());
            StringAssert.Contains("race their slots were built for added to 2 recipes", result.Counts());
            CollectionAssert.AreEqual(new[] { "RBTestFemale2", "RBTestFemale", "RBTestFemale3" }, topAsset.compatibleRaces, "its own race stays");
            CollectionAssert.AreEqual(new[] { "RBTestFemale2", "RBTestFemale", "RBTestFemale3" }, neckAsset.compatibleRaces);
            CollectionAssert.AreEqual(new[] { "F_Base2_Torso", "F_Base2_Legs", "F_Base2_Ears", "RBFemaleFeet", "F_Base2_Hands", "RBFemaleTorso", "RBFemaleLegs" }, topAsset.Hides);
            Assert.AreEqual(1, topAsset.MeshHideAssets.Count);
            Assert.IsFalse(EditorUtility.IsDirty(topAsset), "the recipe is saved");

            // Once: it has the race now.
            Assert.IsNull(plan.LegacyRaceToAdd(top));
            result = plan.Process();
            Assert.AreEqual(0, result.Updated.Count);
            Assert.AreEqual(0, result.MissingRacesFixed.Count);
            Assert.AreEqual(0, result.HidesAdded.Count);
        }

        [Test]
        public void ARecipeForARaceWithABodyOfItsOwnGetsTheUma2RaceAndHidesOnBothBodies()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            UMAWardrobeRecipe topAsset = saved.Find(r => r.name == "F_RBTest Top_Recipe");
            UMAWardrobeRecipe neckAsset = saved.Find(r => r.name == "F_RBTest Neck_Recipe");
            foreach (UMAWardrobeRecipe asset in saved)
            {
                // Made for a race with a body of its own on the UMA 2 rig, as the athletic HumanFemale2 is.
                asset.compatibleRaces = new List<string> { "RBTestFemale2" };
                EditorUtility.SetDirty(asset);
            }
            topAsset.Hides = new List<string> { "F_Base2_Torso", "F_Base2_Feet" };
            AssetDatabase.SaveAssetIfDirty(topAsset);
            AssetDatabase.SaveAssetIfDirty(neckAsset);

            var races = new FakeRaces();
            races.replacements["RBTestFemale"] = "RBTestFemale3";
            RaceData own = Race("RBTestFemale2", new[] { "None", "Chest" });
            own.SetCrossCompatibleRaces(new List<string> { "RBTestFemale" });
            races.known["RBTestFemale2"] = own;
            var bodies = new FakeBodies();
            bodies.fits["RBTestFemale"] = new HashSet<string> { "F_RBTest Top", "F_RBTest Neck" };
            bodies.bodies["RBTestFemale"] = new List<string> { "RBFemaleTorso", "RBFemaleLegs", "RBFemaleFeet" };
            bodies.bodies["RBTestFemale2"] = new List<string> { "RBAthletic_Torso", "RBAthletic_Legs", "RBAthletic_Feet" };
            var plan = new UMARecipeBuilderPlan { Races = races, LegacyBodies = bodies, addToGlobalLibrary = false, MeshHides = new FakeHides() };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");

            Assert.AreEqual("RBTestFemale", plan.LegacyRaceToAdd(top));
            CollectionAssert.AreEqual(new[] { "RBTestFemale2" }, plan.OwnBodyRaces(top, "RBTestFemale"));
            CollectionAssert.AreEqual(new[] { "RBTestFemale", "RBTestFemale3" }, plan.RacesToAdd(top));
            List<KeyValuePair<string, string>> hides = plan.HidesToAdd(top);
            CollectionAssert.AreEqual(new[] { "RBFemaleTorso", "RBFemaleFeet", "RBAthletic_Torso", "RBAthletic_Feet" }, hides.ConvertAll(h => h.Value),
                "the UMA 2 body first, then the race's own body");

            // Not guessed: a race that wears the UMA 2 body (an elf made with DNA), or one that is not cross-compatible with it.
            bodies.bodies["RBTestFemale2"].Add("RBFemaleTorso");
            Assert.IsNull(plan.LegacyRaceToAdd(top), "it wears the UMA 2 body");
            bodies.bodies["RBTestFemale2"].Remove("RBFemaleTorso");
            own.SetCrossCompatibleRaces(new List<string>());
            Assert.IsNull(plan.LegacyRaceToAdd(top), "it is not cross-compatible with the UMA 2 race");
            CollectionAssert.IsEmpty(plan.OwnBodyRaces(top, "RBTestFemale"));
            own.SetCrossCompatibleRaces(new List<string> { "RBTestFemale" });

            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(2, result.MissingRacesFixed.Count);
            Assert.AreEqual(1, result.HidesAdded.Count);
            StringAssert.Contains("RBAthletic_Feet (for F_Base2_Feet)", result.Summary());
            CollectionAssert.AreEqual(new[] { "RBTestFemale2", "RBTestFemale", "RBTestFemale3" }, topAsset.compatibleRaces, "its own race stays");
            CollectionAssert.AreEqual(new[] { "F_Base2_Torso", "F_Base2_Feet", "RBFemaleTorso", "RBFemaleFeet", "RBAthletic_Torso", "RBAthletic_Feet" }, topAsset.Hides);

            // Once: it lists the UMA 2 race now.
            Assert.IsNull(plan.LegacyRaceToAdd(top));
            Assert.AreEqual(0, plan.Process().Updated.Count);
        }

        // --- suppressed underwear ----------------------------------------------------------------------

        // A complete saved recipe (a wildcard slot) that suppresses the given wardrobe slots.
        private UMAWardrobeRecipe SavedSuppressing(string name, params string[] suppressed)
        {
            if (tempFolder == null)
            {
                tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(tempFolder));
            }
            var saved = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            saved.recipeType = "Wardrobe";
            saved.wardrobeSlot = "Chest";
            saved.compatibleRaces = new List<string> { "RBTestMale" };
            saved.suppressWardrobeSlots = new List<string>(suppressed);
            SlotData wildcard = SlotData.CreatePlaceholder(name + " Wildcard", new[] { "Torso" });
            wildcard.SetOverlayList(new List<OverlayData> { new OverlayData(Overlay(name + " Overlay")) });
            var recipe = new UMAData.UMARecipe();
            recipe.SetSlots(new[] { wildcard });
            saved.Save(recipe);
            AssetDatabase.CreateAsset(saved, tempFolder + "/" + name + ".asset");
            AssetDatabase.SaveAssetIfDirty(saved);
            return saved;
        }

        [Test]
        public void ARecipeThatSuppressesUnderwearAlsoSuppressesTheUma3UnderlayersWhenProcessed()
        {
            UMAWardrobeRecipe robe = SavedSuppressing("RBTest Robe", "Legs", "underwear");
            UMAWardrobeRecipe halfDone = SavedSuppressing("RBTest Half Done", "Underwear", "TopUnderlayer");
            UMAWardrobeRecipe plain = SavedSuppressing("RBTest Plain", "Legs");

            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false };
            plan.BuildFromRecipes(new List<SlotDataAsset>(), new List<OverlayDataAsset>(), new List<UMAWardrobeRecipe> { robe, halfDone, plain });
            CollectionAssert.AreEqual(UMARecipeBuilderPlan.UnderlayerSlots, plan.SuppressionsToAdd(Recipe(plan, "RBTest Robe")), "the name is matched without case");
            Assert.AreEqual(0, plan.SuppressionsToAdd(Recipe(plan, "RBTest Half Done")).Count, "a recipe that suppresses one underlayer was given it on purpose");
            Assert.AreEqual(0, plan.SuppressionsToAdd(Recipe(plan, "RBTest Plain")).Count, "a recipe that does not suppress Underwear is left alone");

            // A test copy gets them; the saved recipe does not.
            UMAWardrobeRecipe preview = UMARecipeBuilderPlan.BuildRecipe(Recipe(plan, "RBTest Robe"), null, true);
            created.Add(preview);
            CollectionAssert.AreEqual(UMARecipeBuilderPlan.UnderlayerSlots, plan.ApplySuppressions(Recipe(plan, "RBTest Robe"), preview));
            CollectionAssert.AreEqual(new[] { "Legs", "underwear", "TopUnderlayer", "BottomUnderlayer" }, preview.suppressWardrobeSlots);
            CollectionAssert.AreEqual(new[] { "Legs", "underwear" }, robe.suppressWardrobeSlots);

            RecipeBuilderResult result = plan.Process(true);
            Assert.AreEqual(1, result.Updated.Count, "the one that suppresses Underwear and no underlayer is written");
            Assert.AreEqual(2, result.Unchanged.Count);
            Assert.AreEqual(1, result.SuppressionsAdded.Count);
            StringAssert.Contains("underlayers suppressed on 1 recipe", result.Counts());
            CollectionAssert.AreEqual(new[] { "Legs", "underwear", "TopUnderlayer", "BottomUnderlayer" }, robe.suppressWardrobeSlots, "what it had stays");
            CollectionAssert.AreEqual(new[] { "Underwear", "TopUnderlayer" }, halfDone.suppressWardrobeSlots);
            CollectionAssert.AreEqual(new[] { "Legs" }, plain.suppressWardrobeSlots);
            Assert.AreEqual(0, plan.SuppressionsToAdd(Recipe(plan, "RBTest Robe")).Count);

            result = plan.Process(true);
            Assert.AreEqual(3, result.Unchanged.Count, "nothing is added twice");
            Assert.AreEqual(0, result.SuppressionsAdded.Count);
        }

        // --- mesh hides for hidden slots ---------------------------------------------------------------

        // Hides by hidden slot name, as the project's legacy hides give them for a UMA 2 recipe.
        private sealed class FakeHides : IRecipeBuilderHides
        {
            public readonly Dictionary<string, List<MeshHideAsset>> bySlot = new Dictionary<string, List<MeshHideAsset>>();
            public IList<string> lastRaces;

            public List<MeshHideAsset> HidesFor(IList<string> raceNames, IList<string> hiddenSlots, bool usesLegacyHead, IList<MeshHideAsset> present, List<string> withoutMeshHide)
            {
                lastRaces = raceNames;
                var result = new List<MeshHideAsset>();
                foreach (string hidden in hiddenSlots)
                {
                    if (!bySlot.TryGetValue(hidden, out List<MeshHideAsset> hides))
                    {
                        withoutMeshHide?.Add(hidden);
                        continue;
                    }
                    foreach (MeshHideAsset hide in hides)
                    {
                        if ((present == null || !present.Contains(hide)) && !result.Contains(hide)) result.Add(hide);
                    }
                }
                return result;
            }
        }

        // Mesh Hide Assets in the temp folder (assets, so a saved recipe can reference them).
        private FakeHides HidesFor(string hiddenSlot, params string[] names)
        {
            var hides = new FakeHides();
            var list = new List<MeshHideAsset>();
            foreach (string name in names)
            {
                var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
                AssetDatabase.CreateAsset(hide, tempFolder + "/" + name + ".asset");
                list.Add(hide);
            }
            hides.bySlot[hiddenSlot] = list;
            return hides;
        }

        [Test]
        public void ARecipeGetsTheMeshHidesMadeForTheBodySlotsItHides()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            UMAWardrobeRecipe topAsset = saved.Find(r => r.name == "F_RBTest Top_Recipe");
            topAsset.Hides = new List<string> { "RBTestTorso", "RBTestBrow" };
            EditorUtility.SetDirty(topAsset);
            AssetDatabase.SaveAssetIfDirty(topAsset);

            FakeHides hides = HidesFor("RBTestTorso", "LegacyRBTest_RBTestTorso_Body1", "LegacyRBTest_RBTestTorso_Body2");
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false, MeshHides = hides };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");

            var without = new List<string>();
            Assert.AreEqual(2, plan.MeshHidesToAdd(top, null, without).Count);
            CollectionAssert.AreEqual(new[] { "RBTestBrow" }, without, "a hidden slot without a mesh hide is named, not guessed");
            CollectionAssert.AreEqual(top.races, (System.Collections.ICollection)hides.lastRaces, "they go by the races planned here");
            Assert.AreEqual(0, plan.MeshHidesToAdd(Recipe(plan, "F_RBTest Neck_Recipe")).Count, "a recipe that hides nothing gets none");

            string slotsBefore = topAsset.recipeString;
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(1, result.Updated.Count);
            Assert.AreEqual(1, result.Unchanged.Count);
            Assert.AreEqual(2, result.MeshHidesAdded);
            Assert.AreEqual(1, result.MeshHideRecipes.Count);
            StringAssert.Contains("2 mesh hides added to 1 recipe", result.Counts());
            CollectionAssert.AreEqual(hides.bySlot["RBTestTorso"], topAsset.MeshHideAssets);
            CollectionAssert.AreEqual(new[] { "RBTestTorso", "RBTestBrow" }, topAsset.Hides, "its own hides stay");
            Assert.AreEqual(slotsBefore, topAsset.recipeString);
            Assert.IsFalse(EditorUtility.IsDirty(topAsset), "the recipe is saved");

            // Once: a second run finds them on the recipe.
            result = plan.Process();
            Assert.AreEqual(0, result.Updated.Count);
            Assert.AreEqual(0, result.MeshHidesAdded);
            Assert.AreEqual(2, topAsset.MeshHideAssets.Count);
        }

        [Test]
        public void MeshHidesAreLeftAloneWhenTheOptionIsOffAndATestCopyHasThemToo()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            UMAWardrobeRecipe topAsset = saved.Find(r => r.name == "F_RBTest Top_Recipe");
            topAsset.Hides = new List<string> { "RBTestTorso" };
            EditorUtility.SetDirty(topAsset);
            AssetDatabase.SaveAssetIfDirty(topAsset);

            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false, MeshHides = HidesFor("RBTestTorso", "LegacyRBTest_RBTestTorso_Body1") };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");

            // A recipe on a test avatar is a copy with the hides; the asset is not touched.
            UMAWardrobeRecipe preview = UMARecipeBuilderPlan.BuildRecipe(top);
            created.Add(preview);
            Assert.AreEqual(1, plan.ApplyMeshHides(top, preview));
            Assert.AreEqual(1, preview.MeshHideAssets.Count);
            Assert.AreEqual(0, topAsset.MeshHideAssets != null ? topAsset.MeshHideAssets.Count : 0);

            plan.applyMeshHides = false;
            Assert.AreEqual(0, plan.MeshHidesToAdd(top).Count);
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(0, result.Updated.Count);
            Assert.AreEqual(0, result.MeshHidesAdded);
            Assert.AreEqual(0, topAsset.MeshHideAssets != null ? topAsset.MeshHideAssets.Count : 0);
        }

        // --- the UMA 3 race ----------------------------------------------------------------------------

        [Test]
        public void ASuppressedSlotAddedByProcessCanBeKeptOff()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Top" }, new[] { "M_RBTest Top" });
            RecipeBuilderRecipe top = Recipe(plan, "M_RBTest Top_Recipe");
            UMARecipeBuilderPlan.SetSuppressed(top, "Underwear", true);
            CollectionAssert.AreEqual(new[] { "TopUnderlayer", "BottomUnderlayer" }, plan.SuppressionsToAdd(top));

            Assert.IsTrue(UMARecipeBuilderPlan.SetDeclinedSuppress(top, "TopUnderlayer", true));
            Assert.IsFalse(UMARecipeBuilderPlan.SetDeclinedSuppress(top, "TopUnderlayer", true), "it is off already");
            CollectionAssert.AreEqual(new[] { "BottomUnderlayer" }, plan.SuppressionsToAdd(top));
            CollectionAssert.AreEqual(new[] { "TopUnderlayer", "BottomUnderlayer" }, plan.SuppressionsToAdd(top, null, true));
            CollectionAssert.AreEqual(new[] { "TopUnderlayer" }, plan.SuppressionsDeclined(top));

            // As Process writes it and a test shows it: the slot stays off, and the recipe says so.
            UMAWardrobeRecipe built = UMARecipeBuilderPlan.BuildRecipe(top);
            created.Add(built);
            CollectionAssert.AreEqual(new[] { "TopUnderlayer" }, built.declinedSuppressSlots);
            CollectionAssert.AreEqual(new[] { "BottomUnderlayer" }, plan.ApplySuppressions(top, built));
            CollectionAssert.AreEqual(new[] { "Underwear", "BottomUnderlayer" }, built.suppressWardrobeSlots);

            // It is kept with the window's list.
            var kept = new UMARecipeBuilderPlan();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(plan), kept);
            CollectionAssert.AreEqual(new[] { "TopUnderlayer" }, kept.recipes.Find(r => r.name == top.name).declinedSuppresses);

            Assert.IsTrue(UMARecipeBuilderPlan.SetDeclinedSuppress(top, "TopUnderlayer", false));
            CollectionAssert.AreEqual(new[] { "TopUnderlayer", "BottomUnderlayer" }, plan.SuppressionsToAdd(top));

            // Chosen by hand: no longer kept off.
            UMARecipeBuilderPlan.SetDeclinedSuppress(top, "BottomUnderlayer", true);
            UMARecipeBuilderPlan.SetSuppressed(top, "BottomUnderlayer", true);
            Assert.AreEqual(0, top.declinedSuppresses.Count);
        }

        [Test]
        public void HiddenSlotsAndTagsCanBeSetForARecipe()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Top" }, new[] { "M_RBTest Top" });
            RecipeBuilderRecipe top = Recipe(plan, "M_RBTest Top_Recipe");
            Assert.AreEqual(0, UMARecipeBuilderPlan.Hides(top).Count);
            Assert.AreEqual(0, UMARecipeBuilderPlan.HideTags(top).Count);

            Assert.IsTrue(UMARecipeBuilderPlan.SetHidden(top, "RBTestTorso", true));
            Assert.IsFalse(UMARecipeBuilderPlan.SetHidden(top, "RBTestTorso", true), "it is hidden already");
            Assert.IsTrue(UMARecipeBuilderPlan.SetHidden(top, "RBTestArms", true));
            Assert.IsTrue(UMARecipeBuilderPlan.SetHideTag(top, "Hair", true));
            Assert.IsFalse(UMARecipeBuilderPlan.SetHideTag(top, "Hair", true));
            CollectionAssert.AreEqual(new[] { "RBTestTorso", "RBTestArms" }, UMARecipeBuilderPlan.Hides(top));
            CollectionAssert.AreEqual(new[] { "Hair" }, UMARecipeBuilderPlan.HideTags(top));

            // Process writes them.
            UMAWardrobeRecipe built = UMARecipeBuilderPlan.BuildRecipe(top);
            created.Add(built);
            CollectionAssert.AreEqual(new[] { "RBTestTorso", "RBTestArms" }, built.Hides);
            CollectionAssert.AreEqual(new[] { "Hair" }, built.HideTags);

            // They are kept with the window's list.
            var kept = new UMARecipeBuilderPlan();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(plan), kept);
            RecipeBuilderRecipe keptTop = kept.recipes.Find(r => r.name == top.name);
            CollectionAssert.AreEqual(new[] { "RBTestTorso", "RBTestArms" }, UMARecipeBuilderPlan.Hides(keptTop));
            CollectionAssert.AreEqual(new[] { "Hair" }, UMARecipeBuilderPlan.HideTags(keptTop));

            Assert.IsTrue(UMARecipeBuilderPlan.SetHidden(top, "RBTestTorso", false));
            Assert.IsTrue(UMARecipeBuilderPlan.SetHideTag(top, "Hair", false));
            CollectionAssert.AreEqual(new[] { "RBTestArms" }, UMARecipeBuilderPlan.Hides(top));
            Assert.AreEqual(0, UMARecipeBuilderPlan.HideTags(top).Count);

            // A saved recipe: its own lists count until they are changed here, and it is not changed before Process.
            var saved = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            created.Add(saved);
            saved.Hides = new List<string> { "RBTestFeet" };
            saved.HideTags = new List<string> { "Beard" };
            var entry = new RecipeBuilderRecipe { name = "RBTest Saved", asset = saved };
            CollectionAssert.AreEqual(new[] { "RBTestFeet" }, UMARecipeBuilderPlan.Hides(entry));
            CollectionAssert.AreEqual(new[] { "Beard" }, UMARecipeBuilderPlan.HideTags(entry));
            Assert.IsTrue(UMARecipeBuilderPlan.SetHidden(entry, "RBTestFeet", false));
            Assert.AreEqual(0, UMARecipeBuilderPlan.Hides(entry).Count);
            CollectionAssert.AreEqual(new[] { "RBTestFeet" }, saved.Hides);
            CollectionAssert.AreEqual(new[] { "Beard" }, UMARecipeBuilderPlan.HideTags(entry), "the tags were not touched");
        }

        [Test]
        public void TestAllPutsSavedRecipesOnAfterPlannedOnes()
        {
            var savedAsset = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            created.Add(savedAsset);
            var pants = new RecipeBuilderRecipe { name = "RBTest Pants", wardrobeSlot = "Legs", asset = savedAsset };
            var shoes = new RecipeBuilderRecipe { name = "RBTest Shoes", wardrobeSlot = "Feet", asset = savedAsset };
            var plannedLegs = new RecipeBuilderRecipe { name = "RBTest Lowerbody_Recipe", wardrobeSlot = "Legs" };
            var plannedHat = new RecipeBuilderRecipe { name = "RBTest Hat_Recipe", wardrobeSlot = "Helmet" };

            // The last one put on has the wardrobe slot: the saved pants, not the recipe planned for a slot without one.
            List<RecipeBuilderRecipe> order = UMARecipeBuilderWindow.TestOrder(new[] { pants, plannedLegs, null, shoes, plannedHat });
            CollectionAssert.AreEqual(new[] { plannedLegs, plannedHat, pants, shoes }, order);
        }

        [Test]
        public void SuppressedWardrobeSlotsCanBeSetForARecipe()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Top" }, new[] { "M_RBTest Top" });
            RecipeBuilderRecipe top = Recipe(plan, "M_RBTest Top_Recipe");
            Assert.AreEqual(0, UMARecipeBuilderPlan.Suppresses(top).Count);
            Assert.IsFalse(UMARecipeBuilderPlan.SetSuppressed(top, "None", true));

            Assert.IsTrue(UMARecipeBuilderPlan.SetSuppressed(top, "Legs", true));
            Assert.IsFalse(UMARecipeBuilderPlan.SetSuppressed(top, "Legs", true), "it is suppressed already");
            Assert.IsTrue(UMARecipeBuilderPlan.SetSuppressed(top, "Underwear", true));
            CollectionAssert.AreEqual(new[] { "Legs", "Underwear" }, UMARecipeBuilderPlan.Suppresses(top));
            CollectionAssert.AreEqual(UMARecipeBuilderPlan.UnderlayerSlots, plan.SuppressionsToAdd(top), "Underwear set here brings the UMA 3 underlayers");

            // Process writes it.
            UMAWardrobeRecipe built = UMARecipeBuilderPlan.BuildRecipe(top);
            created.Add(built);
            CollectionAssert.AreEqual(new[] { "Legs", "Underwear" }, built.suppressWardrobeSlots);

            // It is kept with the window's list.
            var kept = new UMARecipeBuilderPlan();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(plan), kept);
            CollectionAssert.AreEqual(new[] { "Legs", "Underwear" }, UMARecipeBuilderPlan.Suppresses(kept.recipes.Find(r => r.name == top.name)));

            // A saved recipe: its own list counts until it is changed here, and what is not changed here is not written.
            var saved = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            created.Add(saved);
            saved.suppressWardrobeSlots = new List<string> { "Feet" };
            var entry = new RecipeBuilderRecipe { name = "RBTest Saved", asset = saved };
            CollectionAssert.AreEqual(new[] { "Feet" }, UMARecipeBuilderPlan.Suppresses(entry));
            Assert.IsFalse(entry.ownSuppresses);
            Assert.IsTrue(UMARecipeBuilderPlan.SetSuppressed(entry, "Hands", true));
            Assert.IsTrue(UMARecipeBuilderPlan.SetSuppressed(entry, "Feet", false));
            CollectionAssert.AreEqual(new[] { "Hands" }, UMARecipeBuilderPlan.Suppresses(entry));
            CollectionAssert.AreEqual(new[] { "Feet" }, saved.suppressWardrobeSlots, "the recipe is not changed before Process");
            Assert.IsTrue(UMARecipeBuilderPlan.ClearSuppressed(entry));
            Assert.AreEqual(0, UMARecipeBuilderPlan.Suppresses(entry).Count);
        }

        [Test]
        public void ARaceRemovedFromTheRacesToAddStaysOff()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Top" }, new[] { "M_RBTest Top" });
            ((FakeRaces)plan.Races).replacements["RBTestMale"] = "RBTestMale3";
            plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestMale", newRace = "RBTestOrc" });
            RecipeBuilderRecipe male = Recipe(plan, "M_RBTest Top_Recipe");
            CollectionAssert.AreEqual(new[] { "RBTestMale3", "RBTestOrc" }, plan.RacesToAdd(male));
            Assert.AreEqual(0, plan.RacesDeclined(male).Count);

            Assert.IsTrue(UMARecipeBuilderPlan.SetDeclinedRace(male, "RBTestMale3", true));
            Assert.IsFalse(UMARecipeBuilderPlan.SetDeclinedRace(male, "RBTestMale3", true), "it is off already");
            CollectionAssert.AreEqual(new[] { "RBTestOrc" }, plan.RacesToAdd(male));
            CollectionAssert.AreEqual(new[] { "RBTestMale3", "RBTestOrc" }, plan.RacesToAdd(male, true));
            CollectionAssert.AreEqual(new[] { "RBTestMale3" }, plan.RacesDeclined(male));
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestOrc" }, plan.RacesAfterProcess(male));

            // Process writes the list of races kept off to the recipe.
            UMAWardrobeRecipe built = UMARecipeBuilderPlan.BuildRecipe(male);
            created.Add(built);
            CollectionAssert.AreEqual(new[] { "RBTestMale3" }, built.declinedRaces);

            // It is kept with the window's list.
            var kept = new UMARecipeBuilderPlan();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(plan), kept);
            CollectionAssert.AreEqual(new[] { "RBTestMale3" }, kept.recipes.Find(r => r.name == male.name).declinedRaces);

            Assert.IsTrue(UMARecipeBuilderPlan.SetDeclinedRace(male, "RBTestMale3", false));
            CollectionAssert.AreEqual(new[] { "RBTestMale3", "RBTestOrc" }, plan.RacesToAdd(male));

            // Chosen by hand as a compatible race: no longer kept off.
            UMARecipeBuilderPlan.SetDeclinedRace(male, "RBTestOrc", true);
            UMARecipeBuilderPlan.SetRace(male, "RBTestOrc", true);
            Assert.AreEqual(0, male.declinedRaces.Count);
        }

        [Test]
        public void ARecipeForAUma2RaceGetsTheUma3RaceThatReplacesIt()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Top", "F_RBTest Top" }, new[] { "M_RBTest Top", "F_RBTest Top" });
            var races = (FakeRaces)plan.Races;
            races.replacements["RBTestMale"] = "RBTestMale3";
            races.replacements["RBTestFemale"] = "RBTestFemale3";
            RecipeBuilderRecipe male = Recipe(plan, "M_RBTest Top_Recipe");
            RecipeBuilderRecipe female = Recipe(plan, "F_RBTest Top_Recipe");

            CollectionAssert.AreEqual(new[] { "RBTestMale3" }, plan.RacesToAdd(male));
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMale3" }, plan.RacesAfterProcess(male));
            Assert.AreEqual(0, plan.RacesToAdd(female).Count, "it lists the UMA 3 race already");
            CollectionAssert.AreEqual(new[] { "RBTestMale" }, male.races, "asking does not change the list");

            plan.addUma3Race = false;
            Assert.AreEqual(0, plan.RacesToAdd(male).Count);
            CollectionAssert.AreEqual(new[] { "RBTestMale" }, plan.RacesAfterProcess(male));
            plan.addUma3Race = true;

            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder + "/Recipes";
            plan.addToGlobalLibrary = false;
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(2, result.Created.Count);
            CollectionAssert.AreEqual(new[] { "M_RBTest Top_Recipe: +RBTestMale3" }, result.RacesAdded);
            StringAssert.Contains("UMA 3 race added to 1 recipe", result.Counts());
            UMAWardrobeRecipe maleAsset = result.Recipes.Find(r => r.name == "M_RBTest Top_Recipe");
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMale3" }, maleAsset.compatibleRaces);
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMale3" }, male.races, "the list shows what was written");

            // Once: a second run has nothing to add and writes nothing.
            result = plan.Process();
            Assert.AreEqual(0, result.RacesAdded.Count);
            Assert.AreEqual(0, result.Updated.Count);
            Assert.AreEqual(2, result.Unchanged.Count);
        }

        [Test]
        public void ASavedRecipeGetsTheUma3RaceAndARecipeOnTheUma2HeadDoesNot()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            var races = new FakeRaces();
            races.replacements["RBTestFemale"] = "RBTestHuman3";
            var plan = new UMARecipeBuilderPlan { Races = races, addToGlobalLibrary = false };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            CollectionAssert.AreEqual(new[] { "RBTestHuman3" }, plan.RacesToAdd(top));

            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(2, result.Updated.Count, "both saved recipes are for the UMA 2 race");
            Assert.AreEqual(2, result.RacesAdded.Count);
            CollectionAssert.AreEqual(new[] { "RBTestFemale", "RBTestFemale3", "RBTestHuman3" }, top.asset.compatibleRaces);
            Assert.IsFalse(EditorUtility.IsDirty(top.asset), "the recipe is saved");

            // A piece on the UMA 2 head would put a second head on a UMA 3 character.
            UMARecipeBuilderPlan heads = Plan(new[] { "F_High poly head", "F_RBTest Belt" }, new string[0]);
            ((FakeRaces)heads.Races).replacements["RBTestFemale"] = "RBTestHuman3";
            RecipeBuilderRecipe head = heads.recipes.Find(r => r.slots.Exists(x => UMARecipeBuilderPlan.SlotName(x.slot) == "F_High poly head"));
            RecipeBuilderRecipe belt = heads.recipes.Find(r => r.slots.Exists(x => UMARecipeBuilderPlan.SlotName(x.slot) == "F_RBTest Belt"));
            Assert.IsNotNull(head);
            Assert.IsNotNull(belt);
            Assert.IsTrue(UMARecipeBuilderPlan.IsOnLegacyHead(head));
            Assert.AreEqual(0, heads.RacesToAdd(head).Count);
            Assert.IsFalse(UMARecipeBuilderPlan.IsOnLegacyHead(belt));
            CollectionAssert.AreEqual(new[] { "RBTestHuman3" }, heads.RacesToAdd(belt));
        }

        [Test]
        public void AWildcardSlotForTheUma2HeadKeepsTheUma3RaceOffToo()
        {
            // A hair recipe: its own slot, and an overlay for the UMA 2 head carried by a wildcard slot of that name.
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(tempFolder));
            var saved = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            saved.recipeType = "Wardrobe";
            saved.wardrobeSlot = "Helmet";
            saved.compatibleRaces = new List<string> { "RBTestMale" };
            SlotData wildcard = SlotData.CreatePlaceholder("M_High poly Head", new string[0]);
            wildcard.SetOverlayList(new List<OverlayData> { new OverlayData(Overlay("RBTest Scalp")) });
            var recipe = new UMAData.UMARecipe();
            recipe.SetSlots(new[] { wildcard });
            saved.Save(recipe);
            AssetDatabase.CreateAsset(saved, tempFolder + "/RBTest Hair.asset");
            AssetDatabase.SaveAssetIfDirty(saved);

            var races = new FakeRaces();
            races.replacements["RBTestMale"] = "RBTestMale3";
            var plan = new UMARecipeBuilderPlan { Races = races, addToGlobalLibrary = false };
            plan.BuildFromRecipes(new List<SlotDataAsset>(), new List<OverlayDataAsset>(), new List<UMAWardrobeRecipe> { saved });
            RecipeBuilderRecipe entry = Recipe(plan, "RBTest Hair");
            Assert.AreEqual(1, entry.wildcardSlots);
            Assert.IsTrue(UMARecipeBuilderPlan.IsOnLegacyHead(entry));
            Assert.AreEqual(0, plan.RacesToAdd(entry).Count);

            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(0, result.RacesAdded.Count);
            CollectionAssert.AreEqual(new[] { "RBTestMale" }, saved.compatibleRaces);
        }

        // --- race pairs, retired races and warnings ------------------------------------------------------

        // A race in memory. legacyRigFrom: it has a Legacy Rig baked from that UMA 2 race.
        private RaceData Race(string name, string[] wardrobeSlots, string legacyRigFrom = null)
        {
            var race = ScriptableObject.CreateInstance<RaceData>();
            race.name = name;
            race.wardrobeSlots = new List<string>(wardrobeSlots);
            if (legacyRigFrom != null)
            {
                var rig = ScriptableObject.CreateInstance<UMARigRestPoseAsset>();
                rig.sourceRaceName = legacyRigFrom;
                created.Add(rig);
                race.legacyRig = rig;
            }
            created.Add(race);
            return race;
        }

        [Test]
        public void ARaceSetByHandGetsTheRecipesOfAUma2RaceToo()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Top", "F_RBTest Top" }, new[] { "M_RBTest Top", "F_RBTest Top" });
            var races = (FakeRaces)plan.Races;
            races.replacements["RBTestMale"] = "RBTestMale3";
            RecipeBuilderRecipe male = Recipe(plan, "M_RBTest Top_Recipe");
            RecipeBuilderRecipe female = Recipe(plan, "F_RBTest Top_Recipe");

            plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestMale", newRace = "RBTestOrc" });
            plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestFemale", newRace = "RBTestOrc" });
            plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestFemale", newRace = string.Empty });
            plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestFemale", newRace = "RBTestFemale" });
            Assert.IsFalse(plan.racePairs[2].IsComplete);
            Assert.IsFalse(plan.racePairs[3].IsComplete, "a race does not replace itself");

            CollectionAssert.AreEqual(new[] { "RBTestMale3", "RBTestOrc" }, plan.ReplacementsFor("RBTestMale"), "the race from the Legacy Rig first, then the pair");
            CollectionAssert.AreEqual(new[] { "RBTestOrc" }, plan.ReplacementsFor("RBTestFemale"), "a race without a Legacy Rig pair has the one set by hand");
            Assert.AreEqual(0, plan.ReplacementsFor("RBTestOrc").Count);
            CollectionAssert.AreEqual(new[] { "RBTestMale3", "RBTestOrc" }, plan.RacesToAdd(male));
            CollectionAssert.AreEqual(new[] { "RBTestOrc" }, plan.RacesToAdd(female));

            plan.addUma3Race = false;
            Assert.AreEqual(0, plan.RacesToAdd(male).Count, "the option covers the pairs set by hand as well");
            plan.addUma3Race = true;

            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder + "/Recipes";
            plan.addToGlobalLibrary = false;
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(2, result.RacesAdded.Count);
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMale3", "RBTestOrc" }, male.asset.compatibleRaces);
            CollectionAssert.AreEqual(new[] { "RBTestFemale", "RBTestFemale3", "RBTestOrc" }, female.asset.compatibleRaces);

            // A pair taken away again leaves the recipes as they are.
            plan.racePairs.Clear();
            Assert.AreEqual(0, plan.RacesToAdd(male).Count);
            result = plan.Process();
            Assert.AreEqual(0, result.Updated.Count);
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMale3", "RBTestOrc" }, male.asset.compatibleRaces);
        }

        [Test]
        public void TheRetiredNameOfAUma2RaceIsTakenOffARecipeThatListsTheRaceToo()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Top", "M_RBTest Belt", "M_RBTest Boots" }, new[] { "M_RBTest Top", "M_RBTest Belt", "M_RBTest Boots" });
            var races = (FakeRaces)plan.Races;
            races.replacements["RBTestMale"] = "RBTestMale3";
            RecipeBuilderRecipe top = Recipe(plan, "M_RBTest Top_Recipe");
            RecipeBuilderRecipe belt = Recipe(plan, "M_RBTest Belt_Recipe");
            RecipeBuilderRecipe boots = Recipe(plan, "M_RBTest Boots_Recipe");
            top.races = new List<string> { "RBTestMale", "RBTestMaleDCS" };
            belt.races = new List<string> { "RBTestMaleDCS" };
            boots.races = new List<string> { "RBTestOther", "RBTestOtherDCS", "DCS" };

            CollectionAssert.AreEqual(new[] { "RBTestMaleDCS" }, plan.RacesToRemove(top));
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMale3" }, plan.RacesAfterProcess(top));
            Assert.AreEqual(0, plan.RacesToRemove(belt).Count, "only the retired name: without it the recipe would be for any race");
            Assert.AreEqual(0, plan.RacesToRemove(boots).Count, "no race replaces RBTestOther, so its recipes are left alone");
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMaleDCS" }, top.races, "asking does not change the list");

            // A race that still has the retired name keeps its recipes.
            races.known["RBTestMaleDCS"] = Race("RBTestMaleDCS", new[] { "None", "Chest" });
            Assert.AreEqual(0, plan.RacesToRemove(top).Count);
            races.known.Clear();

            plan.removeRetiredRaces = false;
            Assert.AreEqual(0, plan.RacesToRemove(top).Count);
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMaleDCS", "RBTestMale3" }, plan.RacesAfterProcess(top));
            plan.removeRetiredRaces = true;

            // A pair set by hand makes a race a replaced UMA 2 race too.
            plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestOther", newRace = "RBTestOrc" });
            CollectionAssert.AreEqual(new[] { "RBTestOtherDCS" }, plan.RacesToRemove(boots));
            plan.racePairs.Clear();

            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder + "/Recipes";
            plan.addToGlobalLibrary = false;
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(1, result.RacesRemoved.Count);
            StringAssert.Contains("retired race removed from 1 recipe", result.Counts());
            StringAssert.Contains("M_RBTest Top_Recipe: -RBTestMaleDCS", result.Summary());
            CollectionAssert.AreEqual(new[] { "RBTestMale", "RBTestMale3" }, top.asset.compatibleRaces);
            CollectionAssert.AreEqual(new[] { "RBTestMaleDCS" }, belt.asset.compatibleRaces);
            CollectionAssert.AreEqual(new[] { "RBTestOther", "RBTestOtherDCS", "DCS" }, boots.asset.compatibleRaces);

            // Once: a second run has nothing to take off and writes nothing.
            result = plan.Process();
            Assert.AreEqual(0, result.RacesRemoved.Count);
            Assert.AreEqual(0, result.Updated.Count);
        }

        [Test]
        public void ASavedRecipeLosesItsRetiredRaceAndKeepsItsSlots()
        {
            List<UMAWardrobeRecipe> saved = SavedRecipes(out List<SlotDataAsset> slots, out List<OverlayDataAsset> overlays);
            UMAWardrobeRecipe topAsset = saved.Find(r => r.name == "F_RBTest Top_Recipe");
            topAsset.compatibleRaces = new List<string> { "RBTestFemale", "RBTestFemaleDCS" };
            EditorUtility.SetDirty(topAsset);
            AssetDatabase.SaveAssetIfDirty(topAsset);

            var races = new FakeRaces();
            races.replacements["RBTestFemale"] = "RBTestHuman3";
            var plan = new UMARecipeBuilderPlan { Races = races, addToGlobalLibrary = false, addUma3Race = false };
            plan.BuildFromRecipes(slots, overlays, saved);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            CollectionAssert.AreEqual(new[] { "RBTestFemaleDCS" }, plan.RacesToRemove(top));

            string slotsBefore = topAsset.recipeString;
            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(1, result.Updated.Count, "only the recipe with the retired race is written");
            Assert.AreEqual(1, result.Unchanged.Count);
            Assert.AreEqual(0, result.RacesAdded.Count, "the two options are independent");
            CollectionAssert.AreEqual(new[] { "RBTestFemale" }, topAsset.compatibleRaces);
            Assert.AreEqual(slotsBefore, topAsset.recipeString, "only its races are written");
            Assert.IsFalse(EditorUtility.IsDirty(topAsset), "the recipe is saved");
        }

        [Test]
        public void ARecipeIsWarnedAboutAReplacingRaceThatCannotWearOrConvertIt()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "M_RBTest Cape", "M_RBTest Top" }, new[] { "M_RBTest Cape", "M_RBTest Top" });
            var races = (FakeRaces)plan.Races;
            races.replacements["RBTestMale"] = "RBTestMale3";
            RecipeBuilderRecipe cape = Recipe(plan, "M_RBTest Cape_Recipe");
            RecipeBuilderRecipe top = Recipe(plan, "M_RBTest Top_Recipe");
            Assert.AreEqual("Cape", cape.wardrobeSlot);
            Assert.AreEqual("Chest", top.wardrobeSlot);

            Assert.AreEqual(0, plan.Warnings(cape).Count, "a race that is not known is not judged");

            // The replacing race has no Cape, and converts RBTestMale slots with its Legacy Rig.
            races.known["RBTestMale3"] = Race("RBTestMale3", new[] { "None", "Chest", "Legs" }, "RBTestMale");
            List<string> warnings = plan.Warnings(cape);
            Assert.AreEqual(1, warnings.Count, string.Join(" | ", warnings));
            StringAssert.Contains("Wardrobe slot 'Cape' is not one of RBTestMale3's wardrobe slots", warnings[0]);
            Assert.AreEqual(0, plan.Warnings(top).Count);
            Assert.AreEqual(0, plan.Issues(cape).Count, "a warning does not make the recipe incomplete");

            // Nothing to warn about while the race is neither on the recipe nor about to be added.
            plan.addUma3Race = false;
            Assert.AreEqual(0, plan.Warnings(cape).Count);
            cape.races.Add("RBTestMale3");
            Assert.AreEqual(1, plan.Warnings(cape).Count, "it lists the race already");
            cape.races.Remove("RBTestMale3");
            plan.addUma3Race = true;

            // A race paired by hand that has no Legacy Rig from the UMA 2 race.
            races.known["RBTestOrc"] = Race("RBTestOrc", new[] { "None", "Chest", "Cape" });
            plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestMale", newRace = "RBTestOrc" });
            warnings = plan.Warnings(top);
            Assert.AreEqual(1, warnings.Count, string.Join(" | ", warnings));
            StringAssert.Contains("RBTestOrc has no Legacy Rig baked from RBTestMale", warnings[0]);
            Assert.AreEqual(2, plan.Warnings(cape).Count, "the wardrobe slot on RBTestMale3 and the Legacy Rig of RBTestOrc");

            // A Legacy Rig baked from another race does not convert these slots either.
            races.known["RBTestOrc"] = Race("RBTestOrc", new[] { "None", "Chest", "Cape" }, "RBTestFemale");
            Assert.AreEqual(1, plan.Warnings(top).Count);
            Assert.IsFalse(plan.ConvertsSlotsOf(races.known["RBTestOrc"], "RBTestMale"));
            Assert.IsTrue(plan.ConvertsSlotsOf(races.known["RBTestOrc"], "RBTestFemale"));

            // With the right one the warning is gone.
            races.known["RBTestOrc"] = Race("RBTestOrc", new[] { "None", "Chest", "Cape" }, "RBTestMale");
            Assert.AreEqual(0, plan.Warnings(top).Count);

            // Process writes a recipe with a warning like any other.
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder + "/Recipes";
            plan.addToGlobalLibrary = false;
            RecipeBuilderResult result = plan.Process(true);
            Assert.AreEqual(2, result.Created.Count);
            Assert.AreEqual(0, result.Skipped.Count);
        }

        [Test]
        public void TheWindowListsThePairsAndKeepsTheOnesSetByHand()
        {
            UMARecipeBuilderWindow window = Window(Plan(new[] { "M_RBTest Top" }, new[] { "M_RBTest Top" }));
            var races = (FakeRaces)window.Plan.Races;
            races.replacements["RBTestMale"] = "RBTestMale3";
            List<KeyValuePair<string, string>> rigPairs = window.RigPairs();
            Assert.AreEqual(1, rigPairs.Count);
            Assert.AreEqual("RBTestMale", rigPairs[0].Key);
            Assert.AreEqual("RBTestMale3", rigPairs[0].Value);

            UMARecipeBuilderSettings.Scope = "Tests_";
            try
            {
                UMARecipeBuilderSettings.Clear();
                var fresh = new UMARecipeBuilderPlan { Races = new FakeRaces() };
                UMARecipeBuilderSettings.Load(fresh, out _, out _);
                Assert.IsTrue(fresh.removeRetiredRaces, "nothing kept: the default stays");
                Assert.AreEqual(0, fresh.racePairs.Count);

                var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), removeRetiredRaces = false };
                plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestMale", newRace = "RBTest Orc 3.0" });
                plan.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestFemale", newRace = string.Empty });
                UMARecipeBuilderSettings.Save(plan);

                var loaded = new UMARecipeBuilderPlan { Races = new FakeRaces() };
                loaded.racePairs.Add(new RecipeBuilderRacePair { legacyRace = "RBTestOld", newRace = "RBTestGone" });
                UMARecipeBuilderSettings.Load(loaded, out _, out _);
                Assert.IsFalse(loaded.removeRetiredRaces);
                Assert.AreEqual(1, loaded.racePairs.Count, "the kept pairs replace the list, and an unfinished pair is not kept");
                Assert.AreEqual("RBTestMale", loaded.racePairs[0].legacyRace);
                Assert.AreEqual("RBTest Orc 3.0", loaded.racePairs[0].newRace);
            }
            finally
            {
                UMARecipeBuilderSettings.Clear();
                UMARecipeBuilderSettings.Scope = string.Empty;
            }
        }

        // --- settings that are kept ----------------------------------------------------------------------

        [Test]
        public void TheOptionsTheMaterialAndTheFoldersAreKeptBetweenSessions()
        {
            SavedRecipes(out _, out _); // makes the temp folder
            var material = ScriptableObject.CreateInstance<UMAMaterial>();
            AssetDatabase.CreateAsset(material, tempFolder + "/RBTest Kept Material.asset");

            UMARecipeBuilderSettings.Scope = "Tests_";
            try
            {
                UMARecipeBuilderSettings.Clear();
                var fresh = new UMARecipeBuilderPlan { Races = new FakeRaces() };
                UMARecipeBuilderSettings.Load(fresh, out string folder, out string outputFolder);
                Assert.IsTrue(fresh.addToGlobalLibrary && fresh.addUma3Race && fresh.applyMeshHides, "nothing kept: the defaults stay");
                Assert.IsNull(fresh.material);
                Assert.AreEqual(string.Empty, folder);
                Assert.AreEqual(string.Empty, outputFolder);

                var plan = new UMARecipeBuilderPlan
                {
                    Races = new FakeRaces(), addToGlobalLibrary = false, addUma3Race = false, applyMeshHides = false, material = material,
                    folder = tempFolder, outputFolder = tempFolder + "/Recipes"
                };
                UMARecipeBuilderSettings.Save(plan);

                var loaded = new UMARecipeBuilderPlan { Races = new FakeRaces() };
                UMARecipeBuilderSettings.Load(loaded, out folder, out outputFolder);
                Assert.IsFalse(loaded.addToGlobalLibrary);
                Assert.IsFalse(loaded.addUma3Race);
                Assert.IsFalse(loaded.applyMeshHides);
                Assert.AreSame(material, loaded.material);
                Assert.AreEqual(tempFolder, folder);
                Assert.AreEqual(tempFolder + "/Recipes", outputFolder);
                Assert.AreEqual(string.Empty, loaded.folder, "the folder is handed to the window, which scans it");

                // A window opened from the menu reads them; the folder only when asked to.
                UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
                Assert.IsTrue(window.Plan.addUma3Race, "a window a test made does not read them by itself");
                window.LoadSettings(false);
                Assert.IsFalse(window.Plan.addUma3Race);
                Assert.IsFalse(window.Plan.applyMeshHides);
                Assert.AreSame(material, window.Plan.material);
                Assert.AreEqual(string.Empty, window.Plan.folder);
                Assert.AreEqual(0, window.TestAvatars.Count, "avatars belong to a scene and are not kept");

                // A material that is gone leaves the plan's own.
                AssetDatabase.DeleteAsset(tempFolder + "/RBTest Kept Material.asset");
                var later = new UMARecipeBuilderPlan { Races = new FakeRaces() };
                UMARecipeBuilderSettings.Load(later, out folder, out outputFolder);
                Assert.IsTrue(later.material == null);
                Assert.IsFalse(later.addUma3Race);
            }
            finally
            {
                UMARecipeBuilderSettings.Clear();
                UMARecipeBuilderSettings.Scope = string.Empty;
            }
        }

        // --- test avatars --------------------------------------------------------------------------------

        // Inactive avatars in a preview scene: they are never built, and the open scene is not touched.
        private static DynamicCharacterAvatar Avatar(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent.transform, false);
            return go.AddComponent<DynamicCharacterAvatar>();
        }

        [Test]
        public void TestAvatarsComeFromADroppedParentAndAreTakenOffTheListAgain()
        {
            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                var parent = new GameObject("RBTest Crowd");
                parent.SetActive(false);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(parent, scene);
                DynamicCharacterAvatar first = Avatar(parent, "RBTest Avatar 1");
                var group = new GameObject("RBTest Group");
                group.transform.SetParent(parent.transform, false);
                DynamicCharacterAvatar second = Avatar(group, "RBTest Avatar 2");

                Assert.AreEqual(0, UMARecipeBuilderWindow.AvatarsIn(new Object[] { parent }).Count, "an avatar that is switched off cannot be built");
                CollectionAssert.AreEqual(new[] { first, second }, UMARecipeBuilderWindow.AvatarsIn(new Object[] { parent }, true), "children and their children, in hierarchy order");
                CollectionAssert.AreEqual(new[] { second, first },
                    UMARecipeBuilderWindow.AvatarsIn(new Object[] { second, parent, Slot("RBTest Not In A Scene"), null }, true), "a component counts, each avatar once, an asset does not");
                Assert.AreEqual(0, UMARecipeBuilderWindow.AvatarsIn(null).Count);

                UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
                Assert.AreEqual(2, window.AddAvatars(UMARecipeBuilderWindow.AvatarsIn(new Object[] { parent }, true)));
                Assert.AreEqual(0, window.AddAvatars(new[] { first, null }), "an avatar is on the list once");
                CollectionAssert.AreEqual(new[] { first, second }, window.TestAvatars);

                // Without a tested recipe nothing is built for a new avatar or one that leaves.
                window.RemoveAvatar(first);
                CollectionAssert.AreEqual(new[] { second }, window.TestAvatars);
                Object.DestroyImmediate(second.gameObject);
                Assert.AreEqual(0, window.TestAvatars.Count, "an avatar that was deleted drops off the list");
                Assert.IsFalse(window.Test(window.Plan.recipes[0], false), "no avatar, no test");

                // What an avatar can wear goes by the wardrobe slot and the races.
                Assert.IsFalse(UMARecipeBuilderWindow.CanWear(first, "None", null, out string reason));
                StringAssert.Contains("wardrobe slot", reason);
                Assert.IsTrue(UMARecipeBuilderWindow.CanWear(first, "Chest", new List<string> { "RBTestFemale" }, out reason), "an avatar without a race is not held back");
                Assert.IsNull(reason);
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // --- UMA Material ------------------------------------------------------------------------------

        private UMAMaterial Material(string name, int channels)
        {
            var material = ScriptableObject.CreateInstance<UMAMaterial>();
            material.name = name;
            material.channels = new UMAMaterial.MaterialChannel[channels];
            created.Add(material);
            return material;
        }

        private UMARecipeBuilderPlan PlanWithMaterial(UMAMaterial material)
        {
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces(), addToGlobalLibrary = false };
            plan.Build(new[] { Slot("F_RBTest Top"), Slot("F_RBTest Cap") },
                new[] { Overlay("F_RBTest Top", material), Overlay("F_RBTest Top Color", material), Overlay("F_RBTest Cap", material) });
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder;
            return plan;
        }

        [Test]
        public void ProcessPutsTheNewUMAMaterialOnTheOverlaysOfEverySlot()
        {
            UMAMaterial old = Material("RBOld", 1);
            UMAMaterial fresh = Material("RBNew", 1);
            UMARecipeBuilderPlan plan = PlanWithMaterial(old);
            Assert.AreEqual(0, plan.MaterialChanges().Count, "with no UMA Material set, nothing changes");

            plan.material = fresh;
            Assert.AreEqual(3, plan.MaterialChanges().Count);
            Assert.AreSame(old, plan.allOverlays[0].material, "nothing is changed before Process");
            Assert.AreEqual(0, plan.Issues(plan.recipes[0]).Count);

            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(3, result.MaterialsSet.Count);
            foreach (OverlayDataAsset overlay in plan.allOverlays)
            {
                Assert.AreSame(fresh, overlay.material);
                Assert.AreEqual("RBNew", overlay.materialName);
            }
            Assert.AreEqual(0, plan.MaterialChanges().Count);
            result = plan.Process();
            Assert.AreEqual(0, result.MaterialsSet.Count);
            Assert.AreEqual(2, result.Unchanged.Count, "a new material alone does not rewrite the recipes");
        }

        [Test]
        public void ARecipeCanHaveItsOwnUMAMaterialAndASkippedRecipeKeepsWhatItHas()
        {
            UMAMaterial old = Material("RBOld", 1);
            UMAMaterial fresh = Material("RBNew", 1);
            UMAMaterial hair = Material("RBHair", 1);
            UMARecipeBuilderPlan plan = PlanWithMaterial(old);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            RecipeBuilderRecipe cap = Recipe(plan, "F_RBTest Cap_Recipe");
            plan.material = fresh;
            cap.material = hair;
            Assert.AreSame(fresh, plan.MaterialFor(top));
            Assert.AreSame(hair, plan.MaterialFor(cap));

            // The top is not complete, so it is left out, with its overlays.
            top.wardrobeSlot = "None";
            RecipeBuilderResult result = plan.Process(true);
            Assert.AreEqual(1, result.Skipped.Count);
            Assert.AreEqual(1, result.MaterialsSet.Count);
            Assert.AreSame(hair, cap.slots[0].overlays[0].material);
            Assert.AreSame(old, top.slots[0].overlays[0].material);
            Assert.AreSame(old, top.slots[0].overlays[1].material);
        }

        [Test]
        public void IssuesNameAnOverlayThatDoesNotFitTheNewUMAMaterialOrIsSharedWithAnotherOne()
        {
            UMAMaterial old = Material("RBOld", 1);
            UMAMaterial three = Material("RBThree", 3);
            UMAMaterial other = Material("RBOther", 1);
            UMARecipeBuilderPlan plan = PlanWithMaterial(old);
            RecipeBuilderRecipe top = Recipe(plan, "F_RBTest Top_Recipe");
            RecipeBuilderRecipe cap = Recipe(plan, "F_RBTest Cap_Recipe");

            plan.material = three;
            List<string> issues = plan.Issues(cap);
            Assert.AreEqual(1, issues.Count);
            StringAssert.Contains("1 texture", issues[0]);
            StringAssert.Contains("3 channels", issues[0]);

            // The cap's overlay on the top as well, with another material for the cap.
            plan.material = old;
            plan.AddOverlay(top.slots[0], cap.slots[0].overlays[0]);
            Assert.AreEqual(0, plan.Issues(top).Count);
            cap.material = other;
            issues = plan.Issues(cap);
            Assert.AreEqual(1, issues.Count);
            StringAssert.Contains("F_RBTest Top_Recipe", issues[0]);
            Assert.AreEqual(1, plan.Issues(top).Count, "both recipes say so");
            Assert.AreEqual(1, plan.MaterialChanges().Count, "the overlay is changed once, to the material of the recipe that comes first");
        }

        [Test]
        public void ATestedRecipeCarriesItsNewUMAMaterialInMemoryOnlyAndGetsTheOldOneBack()
        {
            UMAMaterial old = Material("RBOld", 1);
            UMAMaterial fresh = Material("RBNew", 1);
            UMARecipeBuilderPlan source = PlanWithMaterial(old);
            foreach (OverlayDataAsset overlay in source.allOverlays) overlay.materialName = "RBOld";
            UMARecipeBuilderWindow window = Window(source);
            RecipeBuilderRecipe top = Recipe(window.Plan, "F_RBTest Top_Recipe");
            RecipeBuilderRecipe cap = Recipe(window.Plan, "F_RBTest Cap_Recipe");
            window.Plan.material = fresh;

            // As Test does for a recipe it puts on the avatar.
            var tested = (List<int>)typeof(UMARecipeBuilderWindow).GetField("previewIds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(window);
            tested.Add(top.id);
            window.ApplyTestMaterials();
            Assert.AreSame(fresh, top.slots[0].overlays[0].material);
            Assert.AreSame(fresh, top.slots[0].overlays[1].material);
            Assert.AreSame(old, cap.slots[0].overlays[0].material, "a recipe that is not on the avatar is left alone");

            window.RestoreTestMaterials();
            Assert.AreSame(old, top.slots[0].overlays[0].material);
            Assert.AreEqual("RBOld", top.slots[0].overlays[0].materialName);
            Assert.AreSame(old, top.slots[0].overlays[1].material);
            tested.Clear();
        }

        [Test]
        public void UnusedSlotsGetRecipesInOneGo()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            UMARecipeBuilderPlan plan = window.Plan;
            plan.RemoveRecipe(Recipe(plan, "F_Poor 1 Top_Recipe"));
            plan.RemoveRecipe(Recipe(plan, "F_Poor 2 Cap_Recipe"));
            Assert.AreEqual(2, plan.UnusedSlots().Count);

            window.NewRecipesForUnusedSlots();
            Assert.AreEqual(0, plan.UnusedSlots().Count);
            CollectionAssert.AreEqual(new[] { "F_Poor 1 Top", "F_Poor 1 Top Color" }, OverlayNames(Recipe(plan, "F_Poor 1 Top_Recipe").slots[0]));
        }

        // --- test colours ------------------------------------------------------------------------------

        private static short[] PackedColor(UMATextRecipe recipe, int slotIndex, int overlayIndex)
        {
            var packed = JsonUtility.FromJson<UMAPackedRecipeBase.UMAPackRecipe>(recipe.recipeString);
            UMAPackedRecipeBase.PackedSlotDataV3[] slots = UMAScanRepairUtility.GetRecipeSlotsForScan(packed);
            return packed.fColors[slots[slotIndex].overlays[overlayIndex].colorIdx].colors;
        }

        private static void AssertColor(Color32 expected, short[] packed, string message)
        {
            Assert.AreEqual(expected.r, packed[0], 1, message + " (red)");
            Assert.AreEqual(expected.g, packed[1], 1, message + " (green)");
            Assert.AreEqual(expected.b, packed[2], 1, message + " (blue)");
        }

        [Test]
        public void ThePaletteIsSevenGreensThenSevenBrowns()
        {
            Assert.AreEqual(14, RecipeBuilderTestPalette.Colors.Length);
            Assert.AreEqual(RecipeBuilderTestPalette.Colors.Length, RecipeBuilderTestPalette.Names.Length);
            for (int i = 0; i < RecipeBuilderTestPalette.Colors.Length; i++)
            {
                Color32 c = RecipeBuilderTestPalette.Colors[i];
                string name = RecipeBuilderTestPalette.Names[i];
                if (i < RecipeBuilderTestPalette.GreenCount) Assert.IsTrue(c.g > c.r && c.g > c.b, name + " is a green");
                else Assert.IsTrue(c.r > c.g && c.g > c.b, name + " is a brown");
                Assert.AreEqual(name, RecipeBuilderTestPalette.NameOf(c));
            }
            Assert.IsNull(RecipeBuilderTestPalette.NameOf(Color.white));
        }

        [Test]
        public void ATestColourTintsTheRecipeBuiltForTheAvatarAndNoOther()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderRecipe top = Recipe(plan, "F_Poor 1 Top_Recipe");
            RecipeBuilderSlot slot = top.slots[0];
            Color32 moss = RecipeBuilderTestPalette.Colors[3];
            slot.SetTestColor(slot.overlays[1], moss);

            UMAWardrobeRecipe forAvatar = UMARecipeBuilderPlan.BuildRecipe(top, null, true);
            created.Add(forAvatar);
            AssertColor(new Color32(255, 255, 255, 255), PackedColor(forAvatar, 0, 0), "the base overlay stays untinted");
            AssertColor(moss, PackedColor(forAvatar, 0, 1), "the colour overlay is tinted");

            UMAWardrobeRecipe forDisk = UMARecipeBuilderPlan.BuildRecipe(top);
            created.Add(forDisk);
            AssertColor(new Color32(255, 255, 255, 255), PackedColor(forDisk, 0, 1), "without the flag no test colour is used");
        }

        [Test]
        public void ProcessDoesNotWriteTestColours()
        {
            UMARecipeBuilderPlan plan = Plan(new[] { "F_RBTest Top" }, new[] { "F_RBTest Top", "F_RBTest Top Color" });
            tempFolder = "Assets/__UMARecipeBuilderTests_" + System.Guid.NewGuid().ToString("N");
            plan.outputFolder = tempFolder;
            plan.addToGlobalLibrary = false;
            RecipeBuilderSlot slot = plan.recipes[0].slots[0];
            slot.SetTestColor(slot.overlays[1], RecipeBuilderTestPalette.Colors[9]);

            RecipeBuilderResult result = plan.Process();
            Assert.AreEqual(1, result.Created.Count);
            AssertColor(new Color32(255, 255, 255, 255), PackedColor(result.Recipes[0], 0, 1), "the saved recipe is untinted");
            Assert.IsTrue(slot.TryGetTestColor(slot.overlays[1], out _), "the test colour stays in the list for the next test");
        }

        [Test]
        public void ATestColourFollowsItsOverlayToAnotherSlotAndGoesWhenTheOverlayIsRemoved()
        {
            UMARecipeBuilderPlan plan = Plan(PoorSlots, PoorOverlays);
            RecipeBuilderSlot dress = Recipe(plan, "F_Poor 2 Dress_Recipe").slots[0];
            RecipeBuilderSlot neck = Recipe(plan, "F_Poor 2 Neck_Recipe").slots[0];
            OverlayDataAsset overlay = dress.overlays[1];
            Color32 rust = RecipeBuilderTestPalette.Colors[10];
            dress.SetTestColor(overlay, rust);
            dress.SetTestColor(overlay, rust);
            Assert.AreEqual(1, dress.testColors.Count, "one entry per overlay");

            plan.MoveOverlay(dress, overlay, neck);
            Assert.IsFalse(dress.TryGetTestColor(overlay, out _));
            Assert.IsTrue(neck.TryGetTestColor(overlay, out Color moved));
            Assert.AreEqual("Rust", RecipeBuilderTestPalette.NameOf(moved));

            plan.RemoveOverlay(neck, overlay);
            Assert.IsFalse(neck.TryGetTestColor(overlay, out _));
        }

        [Test]
        public void TheWindowSetsAndClearsATestColourByPaletteIndex()
        {
            UMARecipeBuilderWindow window = Window(Plan(PoorSlots, PoorOverlays));
            RecipeBuilderRecipe top = Recipe(window.Plan, "F_Poor 1 Top_Recipe");
            RecipeBuilderSlot slot = top.slots[0];

            window.SetTestColor(slot, slot.overlays[1], 0);
            Assert.IsTrue(slot.TryGetTestColor(slot.overlays[1], out Color color));
            Assert.AreEqual("Pine", RecipeBuilderTestPalette.NameOf(color));
            Assert.IsFalse(window.IsTested(top), "choosing a colour does not put the recipe on an avatar");
            Assert.IsFalse(window.RemoveTest(top), "nothing to take off");

            window.SetTestColor(slot, slot.overlays[1], -1);
            Assert.IsFalse(slot.TryGetTestColor(slot.overlays[1], out _));
        }

        // --- coverage ----------------------------------------------------------------------------------

        // A 4 x 4 texture whose left half is opaque and whose right half is transparent.
        private Texture2D HalfOpaque()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[16];
            for (int i = 0; i < 16; i++) pixels[i] = new Color32(200, 200, 200, (byte)(i % 4 < 2 ? 255 : 0));
            texture.SetPixels32(pixels);
            texture.filterMode = FilterMode.Point;
            texture.Apply();
            created.Add(texture);
            return texture;
        }

        private SlotDataAsset SlotWithUVs(string name, params Vector2[] uv)
        {
            SlotDataAsset slot = Slot(name);
            slot.meshData = new UMAMeshData { uv = uv, vertexCount = uv.Length };
            return slot;
        }

        [Test]
        public void CoverageIsTheShareOfVerticesWhereTheOverlayIsOpaque()
        {
            UMARecipeBuilderCoverage.Clear();
            OverlayDataAsset overlay = Overlay("Half Color");
            overlay.textureList = new Texture[] { HalfOpaque() };

            SlotDataAsset onBoth = SlotWithUVs("Both", new Vector2(0.1f, 0.2f), new Vector2(0.3f, 0.8f), new Vector2(0.7f, 0.5f), new Vector2(0.9f, 0.1f));
            Assert.AreEqual(0.5f, UMARecipeBuilderCoverage.Measure(onBoth, overlay), 1e-4f);
            Assert.IsFalse(UMARecipeBuilderCoverage.DrawsNothing(onBoth, overlay));

            SlotDataAsset onTransparent = SlotWithUVs("Right", new Vector2(0.6f, 0.2f), new Vector2(0.9f, 0.9f), new Vector2(1.8f, 0.5f));
            Assert.AreEqual(0f, UMARecipeBuilderCoverage.Measure(onTransparent, overlay), 1e-4f);
            Assert.IsTrue(UMARecipeBuilderCoverage.DrawsNothing(onTransparent, overlay), "UVs outside 0-1 wrap");

            SlotDataAsset onOpaque = SlotWithUVs("Left", new Vector2(0.1f, 0.1f), new Vector2(0.4f, 0.9f));
            Assert.AreEqual(1f, UMARecipeBuilderCoverage.Measure(onOpaque, overlay), 1e-4f);
        }

        [Test]
        public void CoverageUsesTheAlphaMaskWhenTheOverlayHasOneAndIsUnknownWithoutUVsOrTextures()
        {
            UMARecipeBuilderCoverage.Clear();
            var opaque = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            opaque.SetPixels32(new[] { new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255) });
            opaque.Apply();
            created.Add(opaque);

            SlotDataAsset slot = SlotWithUVs("Right", new Vector2(0.7f, 0.2f), new Vector2(0.9f, 0.9f));
            OverlayDataAsset masked = Overlay("Masked");
            masked.textureList = new Texture[] { HalfOpaque() };
            masked.alphaMask = opaque;
            Assert.AreEqual(1f, UMARecipeBuilderCoverage.Measure(slot, masked), 1e-4f, "the mask decides, not the texture's own alpha");

            OverlayDataAsset noTexture = Overlay("Empty");
            Assert.AreEqual(-1f, UMARecipeBuilderCoverage.Measure(slot, noTexture));
            Assert.IsFalse(UMARecipeBuilderCoverage.DrawsNothing(slot, noTexture), "unknown is not the same as nothing");

            OverlayDataAsset half = Overlay("Half");
            half.textureList = new Texture[] { HalfOpaque() };
            Assert.AreEqual(-1f, UMARecipeBuilderCoverage.Measure(Slot("NoMesh"), half));

            OverlayDataAsset partial = Overlay("Decal");
            partial.textureList = new Texture[] { HalfOpaque() };
            partial.rect = new Rect(10, 10, 64, 64);
            Assert.AreEqual(-1f, UMARecipeBuilderCoverage.Measure(slot, partial), "an overlay on a rectangle of the slot is not measured");
        }

        [Test]
        public void ABuiltRecipeHasAColorChannelForEachTextureOfAnOverlay()
        {
            OverlayDataAsset overlay = Overlay("F_Cap");
            var texture = new Texture2D(2, 2);
            created.Add(texture);
            overlay.textureList = new Texture[] { texture, texture, texture };
            var plan = new UMARecipeBuilderPlan { Races = new FakeRaces() };
            plan.Build(new[] { Slot("F_Cap") }, new[] { overlay });
            plan.recipes[0].slots[0].SetTestColor(overlay, RecipeBuilderTestPalette.Colors[0]);

            UMAWardrobeRecipe recipe = UMARecipeBuilderPlan.BuildRecipe(plan.recipes[0], null, true);
            created.Add(recipe);
            short[] colors = PackedColor(recipe, 0, 0);
            Assert.AreEqual(3 * 8, colors.Length, "three channels are stored, eight values each");
            AssertColor(RecipeBuilderTestPalette.Colors[0], colors, "the test colour is on the first channel");
            Assert.AreEqual(255, colors[8], 1, "the second channel is white");
            Assert.AreEqual(255, colors[16], 1, "the third channel is white");
        }
    }
}
