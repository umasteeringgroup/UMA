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
        [TestCase("HumanFemale2", true)]
        [TestCase("HumanMale2", true)]
        [TestCase("Athletic Human Female 2 RaceData SSS", false)]
        public void Uma2RacesAreKnownByName(string race, bool expected)
        {
            Assert.That(UMA2ImportPrompt.IsUma2Race(race), Is.EqualTo(expected));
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
