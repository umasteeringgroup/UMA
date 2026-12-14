using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// <see cref="RaceData.GetLegacyRig(out UMASlotRigConversionProfile, out RaceData, Func{string, RaceData})"/>: a race's
    /// own Legacy Rig and profile first, empty ones filled in from the races it is cross-compatible with. In-memory races
    /// with a name lookup of the test's own, plus two checks against the Global Library and the converter.
    /// </summary>
    public sealed class RaceDataLegacyRigLookupTests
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

        private UMARigRestPoseAsset Rig(string sourceRace)
        {
            UMARigRestPoseAsset rig = Track(ScriptableObject.CreateInstance<UMARigRestPoseAsset>());
            rig.name = sourceRace + " Rig Rest Pose";
            rig.sourceRaceName = sourceRace;
            return rig;
        }

        private UMASlotRigConversionProfile Profile(string name)
        {
            UMASlotRigConversionProfile profile = Track(ScriptableObject.CreateInstance<UMASlotRigConversionProfile>());
            profile.name = name;
            return profile;
        }

        private RaceData Race(string name, UMARigRestPoseAsset rig, UMASlotRigConversionProfile profile, params string[] crossCompatibleWith)
        {
            RaceData race = Track(ScriptableObject.CreateInstance<RaceData>());
            race.name = name;   // raceName follows the asset name
            Assert.AreEqual(name, race.raceName);
            race.legacyRig = rig;
            race.legacyRigProfile = profile;
            race.SetCrossCompatibleRaces(new List<string>(crossCompatibleWith));
            library[name] = race;
            return race;
        }

        [Test]
        public void OwnLinksAreUsedWithoutLookingAnythingUp()
        {
            UMARigRestPoseAsset rig = Rig("HumanFemale");
            UMASlotRigConversionProfile profile = Profile("Own");
            Race("Human Female 3.0", Rig("HumanFemale"), Profile("Human"));
            RaceData elf = Race("ElfFemale30", rig, profile, "Human Female 3.0");

            UMARigRestPoseAsset found = elf.GetLegacyRig(out UMASlotRigConversionProfile foundProfile, out RaceData source,
                name => throw new AssertionException("A race with both links set must not look up " + name));

            Assert.That(found, Is.SameAs(rig));
            Assert.That(foundProfile, Is.SameAs(profile));
            Assert.That(source, Is.SameAs(elf));
        }

        [Test]
        public void OwnLegacyRigTakesAProfileOnlyFromARaceWithTheSameRig()
        {
            UMARigRestPoseAsset femaleRig = Rig("HumanFemale");
            Race("Other Rig Race", Rig("HumanMale"), Profile("Made for the male rig"));
            UMASlotRigConversionProfile sameRigProfile = Profile("Made for the female rig");
            Race("Human Female 3.0", femaleRig, sameRigProfile);
            RaceData mixed = Race("Mixed", femaleRig, null, "Other Rig Race", "Human Female 3.0");
            RaceData onlyOther = Race("Only Other", femaleRig, null, "Other Rig Race");

            Assert.That(mixed.GetLegacyRig(out UMASlotRigConversionProfile mixedProfile, out RaceData mixedSource, Find), Is.SameAs(femaleRig));
            Assert.That(mixedProfile, Is.SameAs(sameRigProfile));
            Assert.That(mixedSource, Is.SameAs(mixed), "the Legacy Rig is the race's own");

            Assert.That(onlyOther.GetLegacyRig(out UMASlotRigConversionProfile otherProfile, out _, Find), Is.SameAs(femaleRig));
            Assert.That(otherProfile, Is.Null, "a profile made for another rig must not be used");
        }

        [Test]
        public void LookupFollowsCrossCompatibleRacesInTurn()
        {
            UMARigRestPoseAsset rig = Rig("HumanMale");
            UMASlotRigConversionProfile profile = Profile("Human Male");
            RaceData human = Race("Human Male 3.0", rig, profile);
            Race("ElfMale30", null, null, "Human Male 3.0");
            RaceData highElf = Race("High Elf Male", null, null, "ElfMale30");

            Assert.That(highElf.GetLegacyRig(out UMASlotRigConversionProfile foundProfile, out RaceData source, Find), Is.SameAs(rig));
            Assert.That(foundProfile, Is.SameAs(profile));
            Assert.That(source, Is.SameAs(human));
        }

        [Test]
        public void RacesThatListEachOtherDoNotLoop()
        {
            RaceData a = Race("A", null, null, "B");
            Race("B", null, null, "A", "B");

            Assert.That(a.GetLegacyRig(out UMASlotRigConversionProfile profile, out RaceData source, Find), Is.Null);
            Assert.That(profile, Is.Null);
            Assert.That(source, Is.Null);
        }

        [Test]
        public void ProfileActsOnLegacyClothingOfARaceWhoseRigIsItsLegacyRig()
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            RaceData human = indexer != null ? indexer.GetRace("HumanFemale2") : null;
            SlotDataAsset top = indexer != null ? indexer.GetAsset<SlotDataAsset>("FemaleTankTop") : null;
            UMARigRestPoseAsset rigAsset = human != null ? human.GetLegacyRig(out _) : null;
            UMARigRestPose own = null;
            if (rigAsset == null || top == null || !top.isLegacySlot || !UMARigRestPose.TryFromRace(human, out own, out _))
            {
                Assert.Ignore("Needs HumanFemale2 with a Legacy Rig and the UMA 2 'FemaleTankTop' slot in the Global Library.");
            }
            UMARigRestPose legacy = rigAsset.GetRestPose();
            Assert.IsFalse(UMALegacySlotConverter.IsBuiltForLegacyRig(top.meshData, legacy, own), "the race's rig is the legacy rig, so there is nothing to convert");
            Assert.IsTrue(UMALegacySlotConverter.IsSameRigLegacySlot(top.meshData, legacy, own));

            // The race with a profile of its own for the test: empty first, then with one bone moved.
            RaceData race = Track(Object.Instantiate(human));
            race.name = human.name;
            UMASlotRigConversionProfile profile = Profile("SameRigTest Profile");
            race.legacyRig = rigAsset;
            race.legacyRigProfile = profile;

            var worn = new[] { new SlotData(top) };
            UMALegacySlotConverter.ClearCache();
            try
            {
                Assert.IsFalse(profile.HasWorkFor(top.slotName));
                Assert.AreEqual(0, UMALegacySlotConverter.ConvertLegacySlots(worn, race), "a profile that changes nothing leaves the slot as it is");
                Assert.AreSame(top, worn[0].asset);

                // A mode alone changes nothing between two rigs that are the same.
                profile.boneCorrections.Add(new UMARigBoneCorrection { boneName = "Spine1", mode = UMARigBoneCorrectionMode.TranslateOnly });
                Assert.IsFalse(profile.HasWorkFor(top.slotName));
                profile.boneCorrections[0].positionOffset = new Vector3(0f, 0f, 0.02f);
                profile.InvalidateLookup();
                Assert.IsTrue(profile.HasWorkFor(top.slotName));
                UMALegacySlotConverter.ClearCache();
                Assert.AreEqual(1, UMALegacySlotConverter.ConvertLegacySlots(worn, race), "the profile reshapes the slot");
                Assert.AreNotSame(top, worn[0].asset);
                Assert.IsFalse(worn[0].asset.isLegacySlot);
                Assert.IsTrue(top.isLegacySlot, "the slot asset is not changed");

                // The race's own body is never reshaped by its profile.
                UMAData.UMARecipe baseRecipe = race.baseRaceRecipe != null ? race.baseRaceRecipe.GetCachedRecipe(true) : null;
                SlotData[] body = baseRecipe != null ? baseRecipe.GetAllSlots() : null;
                for (int i = 0; body != null && i < body.Length; i++)
                {
                    SlotDataAsset part = body[i] != null ? body[i].asset : null;
                    if (part == null || !part.isLegacySlot) continue;
                    var onBody = new[] { new SlotData(part) };
                    Assert.AreEqual(0, UMALegacySlotConverter.ConvertLegacySlots(onBody, race), part.slotName + " is part of the body");
                }
            }
            finally
            {
                UMALegacySlotConverter.ClearCache();
                if (worn[0].asset != null && worn[0].asset != top && !EditorUtility.IsPersistent(worn[0].asset)) Object.DestroyImmediate(worn[0].asset);
            }
        }

        [Test]
        public void ConverterUsesTheLegacyRigOfTheCrossCompatibleRace()
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            RaceData human = indexer != null ? indexer.GetRace("Human Male 3.0") : null;
            SlotDataAsset jacket = indexer != null ? indexer.GetAsset<SlotDataAsset>("M_Bard Jacket") : null;
            if (human == null || human.legacyRig == null || jacket == null || !jacket.isLegacySlot)
            {
                Assert.Ignore("Needs Human Male 3.0 with a Legacy Rig and the UMA 2 'M_Bard Jacket' slot in the Global Library.");
            }

            // A race built like Human Male 3.0 (same base recipe, so the same rig) that leaves both links empty.
            RaceData derived = Track(Object.Instantiate(human));
            derived.name = "LegacyRigLookupTest Male";
            derived._oldRaceName = derived.name;
            derived.legacyRig = null;
            derived.legacyRigProfile = null;
            derived.SetCrossCompatibleRaces(new List<string> { human.raceName });

            var onDerived = new[] { new SlotData(jacket) };
            var onHuman = new[] { new SlotData(jacket) };
            UMALegacySlotConverter.ClearCache();
            try
            {
                Assert.AreEqual(1, UMALegacySlotConverter.ConvertLegacySlots(onDerived, derived), "the jacket is converted through the inherited Legacy Rig");
                Assert.AreEqual(1, UMALegacySlotConverter.ConvertLegacySlots(onHuman, human));
                Assert.AreNotSame(jacket, onDerived[0].asset);
                Assert.IsFalse(onDerived[0].asset.isLegacySlot);

                Vector3[] a = onDerived[0].asset.meshData.vertices;
                Vector3[] b = onHuman[0].asset.meshData.vertices;
                Assert.AreEqual(b.Length, a.Length);
                float worst = 0f;
                for (int i = 0; i < a.Length; i++) worst = Mathf.Max(worst, (a[i] - b[i]).magnitude);
                Assert.That(worst, Is.LessThanOrEqualTo(1e-5f), "the same rig and profile must give the same converted jacket (metres)");
            }
            finally
            {
                UMALegacySlotConverter.ClearCache();
                foreach (SlotData slot in new[] { onDerived[0], onHuman[0] })
                {
                    if (slot.asset != null && slot.asset != jacket && !EditorUtility.IsPersistent(slot.asset)) Object.DestroyImmediate(slot.asset);
                }
            }
        }
    }
}
