using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UMA.CharacterSystem;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// <see cref="UMATextRecipe.GetWardrobeRecipeThumbFor(string, System.Func{string, RaceData})"/>: the race's own
    /// thumbnail, then one of a race it is cross compatible with, then the first thumbnail in the list. In-memory races
    /// with a name lookup of the test's own, plus one check against the Global Library.
    /// </summary>
    public sealed class WardrobeRecipeThumbFallbackTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly Dictionary<string, RaceData> library = new Dictionary<string, RaceData>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
            library.Clear();
        }

        private T Track<T>(T o) where T : Object
        {
            created.Add(o);
            return o;
        }

        private RaceData Find(string name) => library.TryGetValue(name, out RaceData race) ? race : null;

        private void Race(string name, params string[] crossCompatibleWith)
        {
            RaceData race = Track(ScriptableObject.CreateInstance<RaceData>());
            race.name = name;
            race.SetCrossCompatibleRaces(new List<string>(crossCompatibleWith));
            library[name] = race;
        }

        private Sprite Sprite(string name)
        {
            Texture2D texture = Track(new Texture2D(2, 2));
            Sprite sprite = Track(UnityEngine.Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.zero));
            sprite.name = name;
            return sprite;
        }

        private UMAWardrobeRecipe Recipe(params WardrobeRecipeThumb[] thumbs)
        {
            UMAWardrobeRecipe recipe = Track(ScriptableObject.CreateInstance<UMAWardrobeRecipe>());
            recipe.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb>(thumbs);
            return recipe;
        }

        [Test]
        public void OwnThumbnailWinsOverCompatibleAndFirst()
        {
            Race("Sprite", "Human");
            Sprite female = Sprite("female"), male = Sprite("male"), own = Sprite("own");
            UMAWardrobeRecipe recipe = Recipe(new WardrobeRecipeThumb("Female", female),
                new WardrobeRecipeThumb("Human", male), new WardrobeRecipeThumb("Sprite", own));
            Assert.AreSame(own, recipe.GetWardrobeRecipeThumbFor("Sprite", Find));
        }

        [Test]
        public void LastOwnEntryWithASpriteWins()
        {
            Sprite first = Sprite("first"), second = Sprite("second");
            UMAWardrobeRecipe recipe = Recipe(new WardrobeRecipeThumb("A", first),
                new WardrobeRecipeThumb("A", second), new WardrobeRecipeThumb("A"));
            Assert.AreSame(second, recipe.GetWardrobeRecipeThumbFor("A", Find));
        }

        [Test]
        public void MissingThumbnailUsesCompatibleRaceBeforeFirstInList()
        {
            Race("Sprite", "Human");
            Sprite female = Sprite("female"), male = Sprite("male");
            // An entry for the race itself with no sprite does not count as its own thumbnail.
            UMAWardrobeRecipe recipe = Recipe(new WardrobeRecipeThumb("Female", female),
                new WardrobeRecipeThumb("Sprite"), new WardrobeRecipeThumb("Human", male));
            Assert.AreSame(male, recipe.GetWardrobeRecipeThumbFor("Sprite", Find));
        }

        [Test]
        public void CompatibleRacesAreTriedInTheRacesOwnOrder()
        {
            Race("Elf", "B", "C");
            Sprite b = Sprite("b"), c = Sprite("c");
            UMAWardrobeRecipe recipe = Recipe(new WardrobeRecipeThumb("C", c), new WardrobeRecipeThumb("B", b));
            Assert.AreSame(b, recipe.GetWardrobeRecipeThumbFor("Elf", Find));
        }

        [Test]
        public void ChainsAreFollowedNearestFirst()
        {
            Race("A", "B", "X");
            Race("B", "C");
            Race("X");
            Sprite first = Sprite("first"), c = Sprite("c"), x = Sprite("x");
            UMAWardrobeRecipe recipe = Recipe(new WardrobeRecipeThumb("Other", first), new WardrobeRecipeThumb("C", c));
            Assert.AreSame(c, recipe.GetWardrobeRecipeThumbFor("A", Find), "two steps away is still before the first in the list");

            recipe.wardrobeRecipeThumbs.Add(new WardrobeRecipeThumb("X", x));
            Assert.AreSame(x, recipe.GetWardrobeRecipeThumbFor("A", Find), "a race the race lists itself beats one two steps away");
        }

        [Test]
        public void RacesThatListEachOtherFallBackToFirst()
        {
            Race("A", "B");
            Race("B", "A");
            Sprite first = Sprite("first");
            UMAWardrobeRecipe recipe = Recipe(null, new WardrobeRecipeThumb("Other", first));
            Assert.AreSame(first, recipe.GetWardrobeRecipeThumbFor("A", Find));
        }

        [Test]
        public void UnknownRaceAndEmptyListsFallBack()
        {
            Sprite first = Sprite("first");
            Assert.AreSame(first, Recipe(new WardrobeRecipeThumb("Other", first)).GetWardrobeRecipeThumbFor("Unknown", Find));
            Assert.IsNull(Recipe(new WardrobeRecipeThumb("A")).GetWardrobeRecipeThumbFor("A", Find));
            UMAWardrobeRecipe noList = Recipe();
            noList.wardrobeRecipeThumbs = null;
            Assert.IsNull(noList.GetWardrobeRecipeThumbFor("A", Find));
        }

        [Test]
        public void SpriteMale30UsesHumanMaleThumbnailFromTheLibrary()
        {
            RaceData spriteMale = UMAAssetIndexer.Instance != null ? UMAAssetIndexer.Instance.GetRace("SpriteMale30") : null;
            Assume.That(spriteMale != null && spriteMale.IsCrossCompatibleWith("Human Male 3.0"),
                "SpriteMale30 cross compatible with Human Male 3.0 is not in this library");
            Sprite female = Sprite("female"), male = Sprite("male");
            UMAWardrobeRecipe recipe = Recipe(new WardrobeRecipeThumb("Human Female 3.0", female),
                new WardrobeRecipeThumb("Human Male 3.0", male));
            Assert.AreSame(male, recipe.GetWardrobeRecipeThumbFor("SpriteMale30"));
        }

        [Test]
        public void RaceMissingFromTheLibraryDoesNotRepairOrSaveIt()
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            Assume.That(indexer != null, "no Global Library");
            string path = System.IO.Path.GetFullPath(UnityEditor.AssetDatabase.GetAssetPath(indexer));
            Assume.That(System.IO.File.Exists(path), "Global Library file not found");
            System.DateTime written = System.IO.File.GetLastWriteTimeUtc(path);
            Sprite first = Sprite("first");
            UMAWardrobeRecipe recipe = Recipe(new WardrobeRecipeThumb("Other", first));
            string missing = "NoSuchRace_" + System.Guid.NewGuid().ToString("N");
            Assert.AreSame(first, recipe.GetWardrobeRecipeThumbFor(missing));
            Assert.IsFalse(indexer.AlreadyAttempted<RaceData>(UMAUtils.StringToHash(missing)), "the lookup asked the library to repair itself");
            Assert.AreEqual(written, System.IO.File.GetLastWriteTimeUtc(path), "the Global Library was saved");
        }
    }
}
