using System.Collections.Generic;
using NUnit.Framework;
using UMA.Editors.RecipeBuilder;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The Content Doctor's sets: which folder a recipe belongs to, how the folders become the rows of the
    /// list, and what the window does with a set. On plain strings and in-memory recipes; nothing is written.
    /// </summary>
    public sealed class UMARecipeBuilderSetsTests
    {
        private const string Pack = "Assets/Pack";
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
        }

        [TestCase("Slots", true)]
        [TestCase("slot", true)]
        [TestCase("Overlay", true)]
        [TestCase("Overlays 1", true)]
        [TestCase("overlay_2", true)]
        [TestCase("FBX", true)]
        [TestCase("Generated", true)]
        [TestCase("Recipes", true)]
        [TestCase("Male", false)]
        [TestCase("M_Poor 2", false)]
        [TestCase("Slots of fun", false)]
        [TestCase("", false)]
        public void FoldersNamedAfterAKindOfAsset(string name, bool expected)
        {
            Assert.AreEqual(expected, UMARecipeBuilderSets.IsKindFolder(name));
        }

        [Test]
        public void ASlotFolderGivesTheFolderAboveSlots()
        {
            Assert.AreEqual("Dark Elf/Male", UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Dark Elf/Male/Slot/M_Boot" }, Pack));
            Assert.AreEqual("Dark Elf/Female", UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Dark Elf/Female/Slots/F_Boots" }, Pack + "/"));
            Assert.AreEqual("Body/female/Modular", UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Body/female/Modular/Slots/F_Feet" }, Pack));
        }

        [Test]
        public void SeveralSlotsGiveTheFolderTheyShare()
        {
            Assert.AreEqual("Cleric/Female", UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Cleric/Female/Slots/Top", Pack + "/Cleric/Female/Slots/Arms" }, Pack));
            Assert.AreEqual("Cleric", UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Cleric/Female/Slots/Top", Pack + "/Cleric/Male/Slots/Top" }, Pack));
            Assert.AreEqual(string.Empty, UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Cleric/Female/Slots/Top", Pack + "/Bard/Male/Slots/Hat" }, Pack));
            // Not the same folder because the names start alike.
            Assert.AreEqual(string.Empty, UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Poor 1/Slots/A", Pack + "/Poor 12/Slots/B" }, Pack));
        }

        [Test]
        public void FoldersOutsideTheScannedFolderDoNotCount()
        {
            Assert.AreEqual("Cleric/Male", UMARecipeBuilderSets.SetFolder(new[] { "Assets/Other/Body/Slots", Pack + "/Cleric/Male/Slots/Top" }, Pack));
            Assert.IsNull(UMARecipeBuilderSets.SetFolder(new[] { "Assets/Other/Body/Slots", "Assets/Pack 2/Cleric/Slots" }, Pack));
            Assert.IsNull(UMARecipeBuilderSets.SetFolder(new string[0], Pack));
            Assert.AreEqual(string.Empty, UMARecipeBuilderSets.SetFolder(new[] { Pack }, Pack));
            Assert.AreEqual(string.Empty, UMARecipeBuilderSets.SetFolder(new[] { Pack + "/Slots/Boot" }, Pack));
        }

        private static RecipeBuilderRecipe Recipe(int id, string name)
        {
            return new RecipeBuilderRecipe { id = id, name = name };
        }

        private static string[] Names(List<RecipeBuilderRecipe> recipes)
        {
            return recipes.ConvertAll(r => r.name).ToArray();
        }

        [Test]
        public void RecipesAreSortedIntoSetsByFolder()
        {
            var recipes = new List<RecipeBuilderRecipe>
            {
                Recipe(1, "F Boots"), Recipe(2, "M Boots"), Recipe(3, "F Helmet"), Recipe(4, "M Helmet"), Recipe(5, "Bard Hat"), Recipe(6, "Bard Belt"), Recipe(7, "Loose"),
            };
            var folders = new[] { "Dark Elf/Female", "Dark Elf/Male", "Dark Elf/Female", "Dark Elf/Male", "Bard/Male", "Bard/Male", "" };
            RecipeBuilderSet root = UMARecipeBuilderSets.Build(recipes, folders);

            Assert.AreEqual(7, root.Count);
            CollectionAssert.AreEqual(new[] { "Loose" }, Names(root.recipes));
            Assert.AreEqual(2, root.children.Count);

            // A folder with nothing but one folder in it shares its row.
            RecipeBuilderSet bard = root.children[0];
            Assert.AreEqual("Bard / Male", bard.name);
            Assert.AreEqual("Bard/Male", bard.path);
            CollectionAssert.AreEqual(new[] { "Bard Hat", "Bard Belt" }, Names(bard.recipes), "in list order");

            RecipeBuilderSet elf = root.children[1];
            Assert.AreEqual("Dark Elf", elf.name);
            Assert.AreEqual(0, elf.recipes.Count);
            CollectionAssert.AreEqual(new[] { "Female", "Male" }, elf.children.ConvertAll(c => c.name));
            CollectionAssert.AreEqual(new[] { "F Boots", "F Helmet", "M Boots", "M Helmet" }, Names(elf.AllRecipes()));
            Assert.AreSame(elf.children[1], root.Find("Dark Elf/Male"));
            Assert.IsNull(root.Find("Dark Elf/Child"));
        }

        [Test]
        public void AFolderWithOneRecipeIsNoSet()
        {
            var recipes = new List<RecipeBuilderRecipe> { Recipe(1, "Dragon"), Recipe(2, "Orc Fangs"), Recipe(3, "Orc Teeth"), Recipe(4, "Orc Mouth") };
            var folders = new[] { "Dragon", "Faces/Female/Orc", "Faces/Male/Orc", "Faces/Male/Orc" };
            RecipeBuilderSet root = UMARecipeBuilderSets.Build(recipes, folders);

            CollectionAssert.AreEqual(new[] { "Dragon" }, Names(root.recipes), "a set of one is listed loose");
            Assert.AreEqual(1, root.children.Count);
            RecipeBuilderSet faces = root.children[0];
            Assert.AreEqual("Faces", faces.name);
            CollectionAssert.AreEqual(new[] { "Orc Fangs" }, Names(faces.recipes), "the single recipe of Female/Orc moved up");
            Assert.AreEqual(1, faces.children.Count);
            Assert.AreEqual("Male / Orc", faces.children[0].name);
        }

        [Test]
        public void RecipesInOnePlaceGiveAFlatList()
        {
            var recipes = new List<RecipeBuilderRecipe> { Recipe(1, "A"), Recipe(2, "B") };
            RecipeBuilderSet root = UMARecipeBuilderSets.Build(recipes, new[] { "", "" });
            Assert.AreEqual(0, root.children.Count);
            CollectionAssert.AreEqual(new[] { "A", "B" }, Names(root.recipes));

            // In-memory slots have no folder: the plan's recipes are loose.
            var slot = ScriptableObject.CreateInstance<SlotDataAsset>();
            slot._oldSlotName = "RBSets_Slot";
            created.Add(slot);
            var plan = new UMARecipeBuilderPlan { folder = Pack };
            plan.Build(new[] { slot }, new OverlayDataAsset[0]);
            root = UMARecipeBuilderSets.Build(plan);
            Assert.AreEqual(0, root.children.Count);
            Assert.AreEqual(1, root.recipes.Count);
        }

        [Test]
        public void TheWindowTreatsASetRowAsNoRecipe()
        {
            var slotA = ScriptableObject.CreateInstance<SlotDataAsset>();
            slotA._oldSlotName = "RBSets_A";
            var slotB = ScriptableObject.CreateInstance<SlotDataAsset>();
            slotB._oldSlotName = "RBSets_B";
            created.Add(slotA);
            created.Add(slotB);
            var window = ScriptableObject.CreateInstance<UMARecipeBuilderWindow>();
            created.Add(window);
            window.Plan.Build(new[] { slotA, slotB }, new OverlayDataAsset[0]);
            RecipeBuilderRecipe a = window.Plan.recipes[0];
            RecipeBuilderRecipe b = window.Plan.recipes[1];
            var set = new RecipeBuilderSet { path = "Set", name = "Set" };
            set.recipes.Add(a);
            set.recipes.Add(b);
            var setNode = new UMARecipeBuilderWindow.Node { kind = UMARecipeBuilderWindow.NodeKind.Set, set = set };

            // The same row id every time, and another for another set.
            int id = window.SetId(set);
            Assert.AreEqual(id, window.SetId(set));
            Assert.AreNotEqual(id, window.SetId(new RecipeBuilderSet { path = "Other", name = "Other" }));

            // A recipe cannot be merged into a set, and an overlay has no slot there.
            var recipes = new UMARecipeBuilderWindow.DragPayload();
            recipes.recipes.Add(a);
            Assert.IsNull(window.ResolveDrop(recipes, DragAndDropPosition.OverItem, setNode, -1));

            // A slot dropped on a set, or between its recipes, starts a recipe of its own.
            window.Plan.Merge(new[] { a, b }, a);
            Assert.AreEqual(1, window.Plan.recipes.Count);
            var slots = new UMARecipeBuilderWindow.DragPayload();
            slots.slots.Add(a.slots[1]);
            System.Action drop = window.ResolveDrop(slots, DragAndDropPosition.BetweenItems, setNode, 1);
            Assert.IsNotNull(drop);
            drop();
            Assert.AreEqual(2, window.Plan.recipes.Count);

            // With no test avatar nothing is tested, and there is nothing to take off.
            Assert.AreEqual(0, window.TestAll(window.Plan.recipes, "Set", false));
            // That is a warning, so it is said at the bottom of the window; there are no rows to view.
            StringAssert.Contains("test avatar", window.Status);
            Assert.AreEqual(0, window.TestNotes.Count);
            Assert.AreEqual(0, window.RemoveTests(window.Plan.recipes, "Set"));
            Assert.IsFalse(window.IsTested(window.Plan.recipes[0]));
        }
    }
}
