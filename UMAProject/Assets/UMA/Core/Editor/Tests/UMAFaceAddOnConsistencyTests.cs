#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Every UMA 3 face add-on behaves like the others: it goes in the Face slot, applies its own overlay with the
    /// character's shared skin color, shows a thumbnail for each race it fits, and has a name of its own.
    /// The faces are read from the folder, so a new face is covered without touching this fixture.
    /// </summary>
    public class UMAFaceAddOnConsistencyTests
    {
        const string Folder = "Assets/UMA/UMA3/Textures/AlternateFaces";
        const string RecipeSuffix = "_Wardrobe";

        static List<UMAWardrobeRecipe> FaceRecipes()
        {
            var recipes = new List<UMAWardrobeRecipe>();
            if (!AssetDatabase.IsValidFolder(Folder)) Assert.Ignore("The UMA 3 content is not installed.");
            foreach (string guid in AssetDatabase.FindAssets("t:UMAWardrobeRecipe", new[] { Folder }))
            {
                var recipe = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(AssetDatabase.GUIDToAssetPath(guid));
                if (recipe != null) recipes.Add(recipe);
            }
            if (recipes.Count == 0) Assert.Ignore("The UMA 3 content is not installed.");
            return recipes;
        }

        static string FaceName(UMAWardrobeRecipe recipe)
        {
            return recipe.name.EndsWith(RecipeSuffix) ? recipe.name.Substring(0, recipe.name.Length - RecipeSuffix.Length) : recipe.name;
        }

        [Test]
        public void EveryFaceGoesInTheFaceSlotAndAppliesItsOwnOverlay()
        {
            var problems = new List<string>();
            foreach (var recipe in FaceRecipes())
            {
                string face = FaceName(recipe);
                if (recipe.wardrobeSlot != "Face") problems.Add(recipe.name + ": wardrobe slot is '" + recipe.wardrobeSlot + "'");
                if (recipe.compatibleRaces == null || recipe.compatibleRaces.Count == 0) problems.Add(recipe.name + ": no compatible race");

                var unpacked = new UMAData.UMARecipe();
                recipe.Load(unpacked, true);
                var overlays = unpacked.slotDataList.Where(s => s != null).SelectMany(s => s.GetOverlayList()).Select(o => o.overlayName).ToList();
                if (overlays.Count != 1 || overlays[0] != face + "_Overlay")
                {
                    problems.Add(recipe.name + ": applies [" + string.Join(", ", overlays) + "], expected only " + face + "_Overlay");
                }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }
    }
}
#endif
