using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class UMA2ImportPromptTests
    {
        private readonly List<UnityEngine.Object> created = new();
        private Func<bool> isPluginMissing;
        private Func<string, bool> ask;
        private Action openPluginsPage;
        private bool declined, allowed;
        private string asked;
        private int opened;

        [SetUp]
        public void SetUp()
        {
            isPluginMissing = UMA2ImportPrompt.IsPluginMissing;
            ask = UMA2ImportPrompt.Ask;
            openPluginsPage = UMA2ImportPrompt.OpenPluginsPage;
            declined = UMA2ImportPrompt.DeclinedThisSession;
            allowed = UMA2ImportPrompt.AllowDuringTestRuns;
            UMA2ImportPrompt.DeclinedThisSession = false;
            UMA2ImportPrompt.AllowDuringTestRuns = true;
            UMA2ImportPrompt.IsPluginMissing = () => true;
            UMA2ImportPrompt.OpenPluginsPage = () => opened++;
            asked = null;
            opened = 0;
        }

        [TearDown]
        public void TearDown()
        {
            UMA2ImportPrompt.IsPluginMissing = isPluginMissing;
            UMA2ImportPrompt.Ask = ask;
            UMA2ImportPrompt.OpenPluginsPage = openPluginsPage;
            UMA2ImportPrompt.DeclinedThisSession = declined;
            UMA2ImportPrompt.AllowDuringTestRuns = allowed;
            foreach (var item in created) UnityEngine.Object.DestroyImmediate(item);
            created.Clear();
        }

        [TestCase("HumanMale", true)]
        [TestCase("HumanFemale", true)]
        [TestCase("HumanMaleDCS", true)]
        [TestCase("HumanFemaleHighPoly", true)]
        [TestCase("Elf Male", true)]
        [TestCase("Human Male 3.0", false)]
        [TestCase("ElfMale30", false)]
        [TestCase("humanmale", false)]
        [TestCase("DCS", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void Uma2RacesAreKnownByName(string race, bool expected)
        {
            Assert.That(UMA2ImportPrompt.IsUma2Race(race), Is.EqualTo(expected));
        }

        [Test]
        public void EveryRaceOfTheInstalledPluginIsListed()
        {
            if (!UMAPathUtility.IsUma2ContentInstalled) Assert.Ignore("UMA2Compatibility is not installed.");
            var missing = AssetDatabase.FindAssets("t:RaceData", new[] { UMAPathUtility.Uma2ContentRoot })
                .Select(guid => AssetDatabase.LoadAssetAtPath<RaceData>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(race => race != null && !UMA2ImportPrompt.IsUma2Race(race.raceName))
                .Select(race => race.raceName).ToArray();
            Assert.That(missing, Is.Empty, "Add these races to UMA2ImportPrompt.Uma2RaceNames.");
        }

        [Test]
        public void RaceCountsByItsNameOrACrossCompatibleRace()
        {
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Race("HumanMale")), Is.EqualTo("HumanMale"));
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Race("MyOrc", "Human Male 3.0", "HumanMale")), Is.EqualTo("HumanMale"));
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Race("MyOrc", "Human Male 3.0")), Is.Null);
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Race("Human Male 3.0")), Is.Null);
        }

        [Test]
        public void OldRaceIsReadWithoutConvertingIt()
        {
            RaceData race = Race("OldDwarf");
#pragma warning disable 618
            race.backwardsCompatibleWith.Add("HumanMaleDCS");
            int dirtyCount = EditorUtility.GetDirtyCount(race);
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(race), Is.EqualTo("HumanMaleDCS"));
            Assert.That(race.backwardsCompatibleWith, Is.EqualTo(new[] { "HumanMaleDCS" }), "The check must not convert (and save) an old race.");
#pragma warning restore 618
            Assert.That(EditorUtility.GetDirtyCount(race), Is.EqualTo(dirtyCount));
        }

        [Test]
        public void RecipeCountsByACompatibleRaceOrTheRaceItWasSavedFor()
        {
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Recipe(null, "Human Female 3.0", "HumanFemale")), Is.EqualTo("HumanFemale"));
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Recipe(null, "Human Female 3.0")), Is.Null);
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Recipe("{\"version\":3,\"race\":\"HumanGirl\",\"slotsV3\":[]}")), Is.EqualTo("HumanGirl"));
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Recipe("{\"version\":3,\"race\":\"Human Female 3.0\"}")), Is.Null);
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Recipe("not json")), Is.Null);
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(Recipe(null)), Is.Null);
        }

        [Test]
        public void OtherAssetsAreNotUma2Content()
        {
            var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            created.Add(material);
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(material), Is.Null);
            Assert.That(UMA2ImportPrompt.Uma2RaceOf(null), Is.Null);
        }

        [Test]
        public void AcceptingOpensThePluginsPageAndKeepsAsking()
        {
            UMA2ImportPrompt.Ask = message => { asked = message; return true; };
            Assert.That(UMA2ImportPrompt.Prompt(new UnityEngine.Object[] { Recipe(null, "HumanMale") }), Is.True);
            Assert.That(opened, Is.EqualTo(1));
            Assert.That(asked, Does.Contain("UMA2Compatibility plugin, which is not installed"));
            Assert.That(UMA2ImportPrompt.DeclinedThisSession, Is.False);
            Assert.That(UMA2ImportPrompt.CanRun(), Is.True);
        }

        [Test]
        public void NotNowStopsTheQuestionForTheSession()
        {
            int questions = 0;
            UMA2ImportPrompt.Ask = message => { questions++; return false; };
            var assets = new UnityEngine.Object[] { Race("HumanMale") };
            Assert.That(UMA2ImportPrompt.Prompt(assets), Is.False);
            Assert.That(UMA2ImportPrompt.Prompt(assets), Is.False);
            Assert.That(questions, Is.EqualTo(1));
            Assert.That(opened, Is.Zero);
            Assert.That(UMA2ImportPrompt.DeclinedThisSession, Is.True);
            Assert.That(UMA2ImportPrompt.CanRun(), Is.False);
        }

        [Test]
        public void NothingIsAskedWithoutUma2Content()
        {
            UMA2ImportPrompt.Ask = message => { asked = message; return true; };
            Assert.That(UMA2ImportPrompt.Prompt(new UnityEngine.Object[0]), Is.False);
            Assert.That(asked, Is.Null);
            Assert.That(opened, Is.Zero);
        }

        [Test]
        public void InstalledPluginSwitchesTheCheckOff()
        {
            UMA2ImportPrompt.IsPluginMissing = () => false;
            Assert.That(UMA2ImportPrompt.CanRun(), Is.False);
        }

        [Test]
        public void TestRunsAreLeftAloneUnlessAllowed()
        {
            // Run by reflection outside the Test Runner there is no active run to detect.
            if (!UMAGlobalLibraryAutoRegistration.IsTestRunActive()) Assert.Ignore("No Test Runner run is active.");
            UMA2ImportPrompt.AllowDuringTestRuns = false;
            Assert.That(UMA2ImportPrompt.CanRun(), Is.False);
        }

        [Test]
        public void QuestionNamesTheAssetsAndShortensALongList()
        {
            var assets = new List<UnityEngine.Object> { Race("HumanFemale") };
            for (int i = 0; i < 9; i++)
            {
                UMAWardrobeRecipe recipe = Recipe(null, "HumanMale");
                recipe.name = "Shirt " + i;
                assets.Add(recipe);
            }
            string text = UMA2ImportPrompt.Describe(assets);
            Assert.That(text, Does.StartWith("10 imported assets are UMA 2 content:"));
            Assert.That(text, Does.Contain("HumanFemale (race, HumanFemale)"));
            Assert.That(text, Does.Contain("Shirt 4 (recipe, HumanMale)"));
            Assert.That(text, Does.Not.Contain("Shirt 5"));
            Assert.That(text, Does.Contain("...and 4 more"));
            Assert.That(text, Does.EndWith("Open the Plugins page to install it?"));
            Assert.That(UMA2ImportPrompt.Describe(new[] { assets[0] }), Does.StartWith("The imported asset is UMA 2 content:"));
        }

        [Test]
        public void OnlyRaceAndRecipeAssetsAreQueued()
        {
            Assert.That(UMA2ImportPrompt.IsCandidatePath(null), Is.False);
            Assert.That(UMA2ImportPrompt.IsCandidatePath("Assets/Missing.asset"), Is.False);
            Assert.That(UMA2ImportPrompt.IsCandidatePath("Packages/com.unity.ugui/package.json"), Is.False);
            string settings = AssetDatabase.GetAssetPath(UMASettings.GetSettings());
            Assert.That(UMA2ImportPrompt.IsCandidatePath(settings), Is.False, "UMASettings is neither a race nor a recipe.");
            string race = AssetDatabase.FindAssets("t:RaceData").Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(path => path.StartsWith("Assets/", StringComparison.Ordinal));
            if (race != null) Assert.That(UMA2ImportPrompt.IsCandidatePath(race), Is.True);
        }

        private RaceData Race(string name, params string[] crossCompatible)
        {
            var race = ScriptableObject.CreateInstance<RaceData>();
            race.name = name;
            race._oldRaceName = name;
            if (crossCompatible.Length > 0) race.SetCrossCompatibleRaces(crossCompatible.ToList());
            created.Add(race);
            return race;
        }

        private UMAWardrobeRecipe Recipe(string recipeString, params string[] compatibleRaces)
        {
            var recipe = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            recipe.name = "Recipe";
            recipe.recipeString = recipeString;
            recipe.compatibleRaces = compatibleRaces.ToList();
            created.Add(recipe);
            return recipe;
        }
    }
}
