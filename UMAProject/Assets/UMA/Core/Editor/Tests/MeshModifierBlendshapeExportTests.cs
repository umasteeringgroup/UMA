using System.Collections.Generic;
using NUnit.Framework;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The Vertex Editor's "Export All Blendshapes" writes one Mesh Modifier per blendshape, named after it,
    /// into one folder, without asking per blendshape and without changing a recipe.
    /// </summary>
    public class MeshModifierBlendshapeExportTests
    {
        private static KeyValuePair<string, List<MeshModifier.Modifier>> Shape(string name, params string[] slots)
        {
            var mods = new List<MeshModifier.Modifier>();
            foreach (string slot in slots)
            {
                mods.Add(new MeshModifier.Modifier { ModifierName = name, SlotName = slot, DNAName = "Manual" });
            }
            return new KeyValuePair<string, List<MeshModifier.Modifier>>(name, mods);
        }

        [Test]
        public void EachBlendshapeGetsOneFileWithAllItsSlotsInOrder()
        {
            var shapes = new List<KeyValuePair<string, List<MeshModifier.Modifier>>>
            {
                Shape("Smile", "Head", "Teeth"),
                Shape("Fat", "Body", "Shirt"),
            };

            List<MeshModifierRecipeSavePlanner.Plan> plans = MeshModifierRecipeSavePlanner.PlanBlendshapeExport(shapes, "Assets/Export/");

            Assert.AreEqual(2, plans.Count);
            Assert.AreEqual("Assets/Export/Smile.asset", plans[0].path);
            CollectionAssert.AreEqual(shapes[0].Value, plans[0].modifiers, "both slots of the shape, in one file");
            Assert.AreEqual("Assets/Export/Fat.asset", plans[1].path);
            CollectionAssert.AreEqual(shapes[1].Value, plans[1].modifiers, "a body slot and a wardrobe slot stay together");
            Assert.IsNull(plans[0].recipe, "the export changes no recipe");
            Assert.IsNull(plans[1].recipe);
        }

        [Test]
        public void ABlendshapeThatMovesNothingGetsNoFile()
        {
            var shapes = new List<KeyValuePair<string, List<MeshModifier.Modifier>>>
            {
                Shape("Unused"),
                new KeyValuePair<string, List<MeshModifier.Modifier>>("Null", null),
                Shape("Blink", "Head"),
            };

            List<MeshModifierRecipeSavePlanner.Plan> plans = MeshModifierRecipeSavePlanner.PlanBlendshapeExport(shapes, "Assets/Export");

            Assert.AreEqual(1, plans.Count);
            Assert.AreEqual("Assets/Export/Blink.asset", plans[0].path);
        }

        [Test]
        public void NamesBecomeValidAndNeverShareAFile()
        {
            var shapes = new List<KeyValuePair<string, List<MeshModifier.Modifier>>>
            {
                Shape("Expressions/Smile", "Head"),
                Shape("Expressions:Smile", "Head"),
                Shape("BLINK", "Head"),
                Shape("blink", "Head"),
                Shape(" .Hidden. ", "Head"),
                Shape("...", "Head"),
            };

            List<MeshModifierRecipeSavePlanner.Plan> plans = MeshModifierRecipeSavePlanner.PlanBlendshapeExport(shapes, "Assets/Export");

            Assert.AreEqual(6, plans.Count);
            Assert.AreEqual("Assets/Export/Expressions_Smile.asset", plans[0].path);
            Assert.AreEqual("Assets/Export/Expressions_Smile 2.asset", plans[1].path, "the same file name after the invalid character is replaced");
            Assert.AreEqual("Assets/Export/BLINK.asset", plans[2].path);
            Assert.AreEqual("Assets/Export/blink 2.asset", plans[3].path, "names differing only in case are one file on Windows");
            Assert.AreEqual("Assets/Export/Hidden.asset", plans[4].path, "leading and trailing dots and spaces are dropped");
            Assert.AreEqual("Assets/Export/Blendshape.asset", plans[5].path, "a name with nothing left gets a stand-in");
        }

        [Test]
        public void AFileThatIsNotAMeshModifierIsPassedOver()
        {
            var shapes = new List<KeyValuePair<string, List<MeshModifier.Modifier>>> { Shape("Smile", "Head") };
            var taken = new HashSet<string> { "Assets/Export/Smile.asset", "Assets/Export/Smile 2.asset" };

            List<MeshModifierRecipeSavePlanner.Plan> plans = MeshModifierRecipeSavePlanner.PlanBlendshapeExport(shapes, "Assets/Export", taken.Contains);

            Assert.AreEqual("Assets/Export/Smile 3.asset", plans[0].path);
        }

        [TestCase("C:/Proj/Assets/Export", "C:/Proj", "Assets/Export")]
        [TestCase("C:\\Proj\\Assets\\Export\\", "C:\\Proj", "Assets/Export")]
        [TestCase("c:/proj/assets/Export", "C:/Proj", "Assets/Export")]
        [TestCase("C:/Proj/Assets", "C:/Proj", "Assets")]
        [TestCase("C:/Proj/Packages/Mine", "C:/Proj", null)]
        [TestCase("C:/Proj/AssetsOther", "C:/Proj", null)]
        [TestCase("D:/Elsewhere/Assets/Export", "C:/Proj", null)]
        public void OnlyAFolderInsideAssetsIsAccepted(string picked, string projectRoot, string expected)
        {
            Assert.AreEqual(expected, MeshModifierEditor.ProjectRelativeFolder(picked, projectRoot));
        }
    }
}
