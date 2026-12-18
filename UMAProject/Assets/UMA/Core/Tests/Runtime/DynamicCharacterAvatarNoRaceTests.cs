using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace UMA.Tests
{
    // Play Mode: an avatar is only unloaded when its race is cleared while playing.
    //
    // Setting a built avatar's race to none (ChangeRace with "None Set", with the empty name the inspector stores for
    // None Set, or with a null RaceData) and then giving it a race again.
    //
    // Defects (reported 2026-12-16): clearing the race emptied the wardrobe and the recipe but left the generated
    // renderer in place, so the old character stayed on screen; BuildCharacter on the cleared avatar threw a
    // NullReferenceException in LoadCharacter; and clearing the race in the frame a build was requested left that
    // build in the generator's queue, which logged "UMA recipe slot list is empty!" and never finished. Clearing an
    // avatar that already had no race destroyed every child of the avatar object, authored ones included.
    public sealed class DynamicCharacterAvatarNoRaceTests
    {
        private const string FirstRace = "Human Male 3.0";
        private const string OtherRace = "ElfMale30";
        private const string HairRecipeName = "HairPonytail_Recipe";
        private const string AuthoredChildName = "Authored child";
        private const int MaxBuildFrames = 600;

        private readonly List<Object> created = new List<Object>();
        private UMAWardrobeRecipe hair;

        [SetUp]
        public void SetUp()
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null)
            {
                Assert.Ignore("The UMA Global Library is not available.");
            }
            hair = indexer.GetRecipe(HairRecipeName, false) as UMAWardrobeRecipe;
            if (indexer.GetRace(FirstRace) == null || indexer.GetRace(OtherRace) == null || hair == null)
            {
                Assert.Ignore("The UMA 3 sample races (" + FirstRace + ", " + OtherRace + ") or the recipe " + HairRecipeName + " are not installed.");
            }
            if (indexer.Generator == null)
            {
                Assert.Ignore("No UMA generator is available.");
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null)
                {
                    Object.Destroy(created[i]);
                }
            }
            created.Clear();
        }

        // "None Set" is DynamicCharacterAvatar.NO_RACE; the empty name is what the Active Race dropdown stores for it.
        [UnityTest]
        public IEnumerator NoRace_UnloadsTheCharacterAndKeepsTheAvatarObject([Values(DynamicCharacterAvatar.NO_RACE, "")] string noRace)
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);

            Assert.That(avatar.ChangeRace(noRace), Is.True, "ChangeRace('" + noRace + "') was refused.");
            yield return Frames(3);
            AssertUnloaded(avatar, "after ChangeRace('" + noRace + "')");
        }

        [UnityTest]
        public IEnumerator NoRace_AsNullRaceData_UnloadsTheCharacter()
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);

            avatar.ChangeRace((RaceData)null);
            yield return Frames(3);
            AssertUnloaded(avatar, "after ChangeRace(null)");
        }

        // Before the fix this threw a NullReferenceException in LoadCharacter.
        [UnityTest]
        public IEnumerator NoRace_BuildCharacterIsIgnored()
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);
            Assert.That(avatar.ChangeRace(DynamicCharacterAvatar.NO_RACE), Is.True);
            yield return Frames(3);

            Assert.DoesNotThrow(() => avatar.BuildCharacter(true));
            yield return Frames(5);
            AssertUnloaded(avatar, "after BuildCharacter with no race");
        }

        // Clearing the race in the frame a build was requested: the queued build must go with it. Before the fix the
        // generator kept it, logged "UMA recipe slot list is empty!" and the avatar stayed dirty with its old mesh.
        [UnityTest]
        public IEnumerator NoRace_WhileABuildIsQueued_CancelsTheBuild()
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);

            avatar.BuildCharacter(true);
            Assert.That(avatar.ChangeRace(DynamicCharacterAvatar.NO_RACE), Is.True, "Clearing the race must not wait for a pending build.");
            yield return Frames(10);
            AssertUnloaded(avatar, "after BuildCharacter and ChangeRace(None Set) in one frame");
        }

        // A second clear found the race already invalid and destroyed every child of the avatar object.
        [UnityTest]
        public IEnumerator NoRace_Twice_KeepsAuthoredChildren()
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);

            Assert.That(avatar.ChangeRace(DynamicCharacterAvatar.NO_RACE), Is.True);
            yield return Frames(3);
            Assert.That(avatar.ChangeRace(DynamicCharacterAvatar.NO_RACE, DynamicCharacterAvatar.ChangeRaceOptions.useDefaults, true), Is.True);
            avatar.ChangeRace((RaceData)null);
            yield return Frames(3);
            AssertUnloaded(avatar, "after clearing the race three times");
        }

        // What a script does: ChangeRace by name, then BuildCharacter. A cleared avatar is treated like one that was
        // never built, so the name becomes the race preset and BuildCharacter builds the race's base recipe.
        [UnityTest]
        public IEnumerator NoRace_ThenChangeRaceAndBuild_BuildsTheRace([Values(FirstRace, OtherRace)] string race)
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);
            Assert.That(avatar.ChangeRace(DynamicCharacterAvatar.NO_RACE), Is.True);
            yield return Frames(3);
            AssertUnloaded(avatar, "before the switch to " + race);

            Assert.That(avatar.ChangeRace(race), Is.True, "ChangeRace(" + race + ") was refused.");
            avatar.BuildCharacter();
            yield return WaitForBuild(avatar, "the switch from no race to " + race);
            AssertBuilt(avatar, race, "after the switch to " + race);
        }

        // What the inspector does while playing: a forced change. Returning to a race restores the outfit it wore
        // when the avatar was cleared, from the race-change cache.
        [UnityTest]
        public IEnumerator NoRace_ThenForcedChangeRace_RestoresTheCachedOutfit()
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);
            Assert.That(avatar.ChangeRace(string.Empty, DynamicCharacterAvatar.ChangeRaceOptions.useDefaults, true), Is.True);
            yield return Frames(3);
            AssertUnloaded(avatar, "before the forced switch");

            Assert.That(avatar.ChangeRace(FirstRace, DynamicCharacterAvatar.ChangeRaceOptions.useDefaults, true), Is.True);
            yield return WaitForBuild(avatar, "the forced switch back to " + FirstRace);
            AssertBuilt(avatar, FirstRace, "after the forced switch back");
            Assert.That(avatar.GetWardrobeItem(hair.wardrobeSlot), Is.SameAs(hair), "The outfit cached when the race was cleared is restored.");
        }

        // A RaceData change builds by itself, and must work on a cleared avatar too.
        [UnityTest]
        public IEnumerator NoRace_ThenChangeRaceByRaceData_BuildsTheOtherRace()
        {
            DynamicCharacterAvatar avatar = CreateAvatar();
            yield return BuildDressed(avatar);
            avatar.ChangeRace((RaceData)null);
            yield return Frames(3);

            avatar.ChangeRace(UMAAssetIndexer.Instance.GetRace(OtherRace));
            yield return WaitForBuild(avatar, "the switch from no race to " + OtherRace);
            AssertBuilt(avatar, OtherRace, "after ChangeRace(RaceData)");
        }

        private DynamicCharacterAvatar CreateAvatar()
        {
            var go = new GameObject("No race test avatar");
            created.Add(go);
            go.SetActive(false);
            var avatar = go.AddComponent<DynamicCharacterAvatar>();
            avatar.editorTimeGeneration = false;
            avatar.loadBlendShapes = false;
            avatar.cacheCurrentState = true;
            avatar.defaultChangeRaceOptions = DynamicCharacterAvatar.ChangeRaceOptions.keepBodyColors;
            avatar.preloadWardrobeRecipes.loadDefaultRecipes = false;
            avatar.preloadWardrobeRecipes.recipes.Clear();
            avatar.activeRace.name = FirstRace;
            // Something a user parented to the avatar. Unloading the character must leave it alone.
            var child = new GameObject(AuthoredChildName);
            child.transform.SetParent(go.transform, false);
            go.SetActive(true);
            return avatar;
        }

        private IEnumerator BuildDressed(DynamicCharacterAvatar avatar)
        {
            Assert.That(avatar.SetSlot(hair), Is.True);
            avatar.InitialStartup();
            yield return WaitForBuild(avatar, "the first build");
            AssertBuilt(avatar, FirstRace, "first build");
            Assert.That(avatar.GetWardrobeItem(hair.wardrobeSlot), Is.SameAs(hair));
        }

        private static IEnumerator WaitForBuild(DynamicCharacterAvatar avatar, string what)
        {
            int start = Time.frameCount;
            while (Time.frameCount - start < MaxBuildFrames)
            {
                yield return null;
                if (Time.frameCount - start >= 2 && avatar.umaData != null && avatar.umaData.umaGenerator != null && !avatar.UpdatePending() && !avatar.umaData.dirty)
                {
                    yield break;
                }
            }
            Assert.Fail("The avatar did not finish building after " + what + " within " + MaxBuildFrames + " frames.");
        }

        // Destroy is deferred to the end of the frame, so results are read a few frames later.
        private static IEnumerator Frames(int count)
        {
            int start = Time.frameCount;
            while (Time.frameCount - start < count)
            {
                yield return null;
            }
        }

        private static void AssertUnloaded(DynamicCharacterAvatar avatar, string step)
        {
            Assert.That(avatar != null, Is.True, step + ": the avatar object survives.");
            Assert.That(avatar.activeRace.name, Is.Empty, step + ": race name.");
            Assert.That(avatar.activeRace.racedata == null, Is.True, step + ": race data.");
            Assert.That(avatar.activeRace.isValid, Is.False, step + ": race validity.");
            Assert.That(avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true), Is.Empty, step + ": the generated renderers are gone.");
            Assert.That(avatar.umaData.RendererCount, Is.EqualTo(0), step + ": no renderer is tracked.");
            Assert.That(avatar.transform.Find(AuthoredChildName) != null, Is.True, step + ": the authored child survives.");
            Assert.That(avatar.WardrobeRecipes, Is.Empty, step + ": wardrobe.");
            UMAData.UMARecipe recipe = avatar.umaData.umaRecipe;
            Assert.That(recipe.slotDataList == null || recipe.slotDataList.Length == 0, Is.True, step + ": recipe slots.");
            Assert.That(recipe.raceData == null, Is.True, step + ": recipe race.");
            Assert.That(avatar.UpdatePending(), Is.False, step + ": no build is pending.");
            Assert.That(avatar.umaData.dirty, Is.False, step + ": the avatar is not waiting for the generator.");
        }

        private static void AssertBuilt(DynamicCharacterAvatar avatar, string race, string step)
        {
            Assert.That(avatar.activeRace.name, Is.EqualTo(race), step + ": race name.");
            Assert.That(avatar.activeRace.racedata != null && avatar.activeRace.racedata.raceName == race, Is.True, step + ": race data.");
            UMAData.UMARecipe recipe = avatar.umaData.umaRecipe;
            Assert.That(recipe.raceData != null && recipe.raceData.raceName == race, Is.True, step + ": recipe race.");
            Assert.That(recipe.slotDataList, Is.Not.Empty, step + ": recipe slots.");
            SkinnedMeshRenderer[] renderers = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(renderers, Is.Not.Empty, step + ": a renderer was generated.");
            Assert.That(avatar.umaData.RendererCount, Is.EqualTo(renderers.Length), step + ": every renderer under the avatar is one the avatar tracks.");
            foreach (SkinnedMeshRenderer renderer in renderers)
            {
                Assert.That(renderer.sharedMesh != null && renderer.sharedMesh.vertexCount > 0, Is.True, step + ": the renderer has a mesh.");
                Assert.That(renderer.enabled, Is.True, step + ": the renderer is shown.");
            }
            Assert.That(avatar.transform.Find(AuthoredChildName) != null, Is.True, step + ": the authored child survives.");
        }
    }
}
