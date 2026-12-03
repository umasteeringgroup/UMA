using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>A slot's "only add for these races" list also lets in a race that is cross-compatible with a listed race.</summary>
    public sealed class SlotRaceFilterTests
    {
        private readonly List<Object> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object item in created) Object.DestroyImmediate(item);
            created.Clear();
        }

        [Test]
        public void SlotWithoutFilterIsForEveryRace()
        {
            RaceData race = Race("Athletic", "HumanMale");
            Assert.That(Slot().HasRace("Athletic", race), Is.True);
            Assert.That(Slot().HasRace("Athletic", null), Is.True);
            Assert.That(new SlotData { Races = null }.HasRace("Athletic", race), Is.True);
        }

        [Test]
        public void ListedRaceMatchesByName()
        {
            Assert.That(Slot("HumanMale", "Athletic").HasRace("Athletic", Race("Athletic")), Is.True);
            Assert.That(Slot("Athletic").HasRace("Athletic", null), Is.True);
        }

        [Test]
        public void RaceCompatibleWithAListedRaceMatches()
        {
            RaceData race = Race("Athletic", "HumanMale");
            Assert.That(Slot("HumanMale").HasRace("Athletic", race), Is.True);
            Assert.That(Slot("Elf", "HumanMale").HasRace("Athletic", race), Is.True);
        }

        [Test]
        public void UnrelatedRaceIsStillLeftOut()
        {
            Assert.That(Slot("HumanFemale").HasRace("Athletic", Race("Athletic", "HumanMale")), Is.False);
            Assert.That(Slot("HumanMale").HasRace("Athletic", Race("Athletic")), Is.False);
            Assert.That(Slot("HumanMale").HasRace("Athletic", null), Is.False, "Without the race there is no compatibility to look up.");
        }

        [Test]
        public void CompatibilityRunsOneWayOnly()
        {
            // The athletic race wears HumanMale recipes; HumanMale does not wear the athletic race's.
            Assert.That(Slot("Athletic").HasRace("HumanMale", Race("HumanMale")), Is.False);
        }

        [Test]
        public void NameOnlyCheckKeepsItsMeaning()
        {
            Assert.That(Slot("HumanMale").HasRace("Athletic"), Is.False);
            Assert.That(Slot("HumanMale").HasRace("HumanMale"), Is.True);
            Assert.That(Slot().HasRace("Athletic"), Is.True);
        }

        [Test]
        public void MergeAddsSlotsLimitedToACompatibleRace()
        {
            RaceData race = Race("Athletic", "HumanMale");
            var character = new UMAData.UMARecipe { raceData = race, slotDataList = new SlotData[0] };
            var wardrobe = new UMAData.UMARecipe
            {
                slotDataList = new[]
                {
                    SlotData.CreatePlaceholder("ForHumanMale", new[] { "Head" }, new[] { "HumanMale" }),
                    SlotData.CreatePlaceholder("ForHumanFemale", new[] { "Head" }, new[] { "HumanFemale" }),
                    SlotData.CreatePlaceholder("ForEveryone", new[] { "Head" }),
                    SlotData.CreatePlaceholder("ForAthletic", new[] { "Head" }, new[] { "Athletic" })
                }
            };

            character.Merge(wardrobe, false, true, false, "Athletic");

            string[] merged = character.slotDataList.Where(slot => slot != null).Select(slot => slot.slotName).ToArray();
            Assert.That(merged, Is.EquivalentTo(new[] { "ForHumanMale", "ForEveryone", "ForAthletic" }));
        }

        [Test]
        public void MergeForARaceWithoutCompatibilityOnlyTakesItsOwnSlots()
        {
            var character = new UMAData.UMARecipe { raceData = Race("Athletic"), slotDataList = new SlotData[0] };
            var wardrobe = new UMAData.UMARecipe
            {
                slotDataList = new[]
                {
                    SlotData.CreatePlaceholder("ForHumanMale", new[] { "Head" }, new[] { "HumanMale" }),
                    SlotData.CreatePlaceholder("ForEveryone", new[] { "Head" })
                }
            };

            character.Merge(wardrobe, false, true, false, "Athletic");

            Assert.That(character.slotDataList.Where(slot => slot != null).Select(slot => slot.slotName).ToArray(),
                Is.EqualTo(new[] { "ForEveryone" }));
        }

        private static SlotData Slot(params string[] races) => new SlotData { Races = races };

        private RaceData Race(string name, params string[] crossCompatible)
        {
            var race = ScriptableObject.CreateInstance<RaceData>();
            race.name = name;
            race._oldRaceName = name;
            if (crossCompatible.Length > 0) race.SetCrossCompatibleRaces(crossCompatible.ToList());
            created.Add(race);
            return race;
        }
    }
}
