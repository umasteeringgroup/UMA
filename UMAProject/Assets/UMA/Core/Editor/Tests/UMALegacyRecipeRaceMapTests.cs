using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Which UMA 3 race the UMA 2 recipe library hook brings a UMA 2 race's recipes to
    /// (<see cref="UMALegacyRecipeLibraryHook.GetRaceMap(IEnumerable{RaceData}, List{string})"/>), on in-memory races.
    /// </summary>
    public sealed class UMALegacyRecipeRaceMapTests
    {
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

        private T Track<T>(T o) where T : Object
        {
            created.Add(o);
            return o;
        }

        private UMARigRestPoseAsset Rig(string sourceRace)
        {
            UMARigRestPoseAsset rig = Track(ScriptableObject.CreateInstance<UMARigRestPoseAsset>());
            rig.name = sourceRace + " Rig Rest Pose";
            rig.sourceRaceName = sourceRace;
            return rig;
        }

        private RaceData Race(string name, UMARigRestPoseAsset legacyRig, params string[] crossCompatibleWith)
        {
            RaceData race = Track(ScriptableObject.CreateInstance<RaceData>());
            race.name = name;   // raceName follows the asset name
            Assert.AreEqual(name, race.raceName);
            race.legacyRig = legacyRig;
            race.SetCrossCompatibleRaces(new List<string>(crossCompatibleWith));
            return race;
        }

        [Test]
        public void OneRacePerLegacyRigMapsEachUma2Race()
        {
            RaceData female = Race("Human Female 3.0", Rig("HumanFemale"));
            RaceData male = Race("Human Male 3.0", Rig("HumanMale"));
            var problems = new List<string>();

            Dictionary<string, RaceData> map = UMALegacyRecipeLibraryHook.GetRaceMap(new[] { female, male }, problems);

            Assert.That(map.Count, Is.EqualTo(2));
            Assert.That(map["HumanFemale"], Is.SameAs(female));
            Assert.That(map["HumanMale"], Is.SameAs(male));
            Assert.That(problems, Is.Empty);
        }

        [Test]
        public void ARaceThatWearsTheUma2RacesRecipesAlreadyDoesNotClaimIt()
        {
            UMARigRestPoseAsset femaleRig = Rig("HumanFemale");
            // HumanFemale2 is built on the UMA 2 female rig and names it, for its Legacy Rig Profile.
            RaceData female2 = Race("HumanFemale2", femaleRig, "HumanFemale");
            RaceData female3 = Race("Human Female 3.0", femaleRig);
            var problems = new List<string>();

            Dictionary<string, RaceData> map = UMALegacyRecipeLibraryHook.GetRaceMap(new[] { female2, female3 }, problems);

            Assert.That(map.Count, Is.EqualTo(1));
            Assert.That(map["HumanFemale"], Is.SameAs(female3), "the UMA 3 race still replaces HumanFemale");
            Assert.That(problems, Is.Empty);

            // Alone, it replaces nothing.
            Assert.That(UMALegacyRecipeLibraryHook.GetRaceMap(new[] { female2 }, problems), Is.Empty);
            Assert.That(problems, Is.Empty);
        }

        [Test]
        public void SharedLegacyRigGoesToTheRaceTheOthersAreCrossCompatibleWith()
        {
            UMARigRestPoseAsset femaleRig = Rig("HumanFemale");
            UMARigRestPoseAsset maleRig = Rig("HumanMale");
            // Derived races listed both before and after their base race, as the Global Library may order them.
            RaceData elfFemale = Race("ElfFemale30", femaleRig, "Human Female 3.0");
            RaceData female = Race("Human Female 3.0", femaleRig);
            RaceData spriteFemale = Race("SpriteFemale30", femaleRig, "Human Female 3.0");
            RaceData elfMale = Race("ElfMale30", maleRig, "Human Male 3.0");
            RaceData male = Race("Human Male 3.0", maleRig);
            var problems = new List<string>();

            Dictionary<string, RaceData> map = UMALegacyRecipeLibraryHook.GetRaceMap(
                new[] { elfFemale, female, spriteFemale, elfMale, male }, problems);

            Assert.That(map.Count, Is.EqualTo(2));
            Assert.That(map["HumanFemale"], Is.SameAs(female));
            Assert.That(map["HumanMale"], Is.SameAs(male));
            Assert.That(problems, Is.Empty);
        }

        [Test]
        public void TwoRacesCrossCompatibleWithEachOtherAreAmbiguous()
        {
            UMARigRestPoseAsset rig = Rig("HumanMale");
            RaceData a = Race("Human Male 3.0", rig, "Other Male");
            RaceData b = Race("Other Male", rig, "Human Male 3.0");
            var problems = new List<string>();

            Dictionary<string, RaceData> map = UMALegacyRecipeLibraryHook.GetRaceMap(new[] { a, b }, problems);

            Assert.That(map.ContainsKey("HumanMale"), Is.False);
            Assert.That(problems.Count, Is.EqualTo(1));
        }
    }
}
