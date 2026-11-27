using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    public sealed class UMACharacterPreparationTests
    {
        private readonly List<Object> objects = new List<Object>();

        private T Keep<T>(T value) where T : Object { objects.Add(value); return value; }

        private T Asset<T>(string name) where T : ScriptableObject
        {
            var asset = Keep(ScriptableObject.CreateInstance<T>());
            asset.name = name;
            return asset;
        }

        private RaceData MakeRace(out DNAGroup group)
        {
            var race = Asset<RaceData>("Preparation test race");
            race.useNewDNA = true;
            group = Asset<DNAGroup>("Body DNA");
            group.dnaList.Add(Asset<DNA>("height"));
            race.DNACollection = new DNACollection { DNAGroups = new List<DNAGroup> { group } };
            return race;
        }

        private DynamicCharacterAvatar MakeAvatar(RaceData race)
        {
            var root = Keep(new GameObject("Preparation test avatar"));
            root.SetActive(false);
            var avatar = root.AddComponent<DynamicCharacterAvatar>();
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            var slot = Asset<SlotDataAsset>("Body");
            slot.meshData = new UMAMeshData { vertexCount = 1, vertices = new[] { Vector3.zero } };
            avatar.umaRecipe = new UMAData.UMARecipe
            {
                raceData = race,
                slotDataList = new[] { new SlotData(slot) },
                dnaInstanceCollection = new DNAInstanceCollection()
            };
            avatar.dnaInstanceCollection.Initialize(race.DNACollection);
            return avatar;
        }

        private static MeshModifier.Modifier Modifier(DynamicCharacterAvatar avatar, string name)
        {
            var modifier = new MeshModifier.Modifier { SlotName = "Body", DNAName = name, Scale = -1f };
            avatar.AddMeshModifier(modifier);
            return modifier;
        }

        private static void ApplyModifiers(DynamicCharacterAvatar avatar)
        {
            typeof(DynamicCharacterAvatar).GetMethod("ApplyDNAToModifiers", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(avatar, null);
        }

        [TearDown]
        public void Cleanup()
        {
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        [Test]
        public void MissingDnaPreservesValuesUsesOverridesAndTracksChangedDefinitions()
        {
            var race = MakeRace(out var group);
            var width = Asset<DNA>("width");
            width.defaultValue = 2f;
            group.dnaList.Add(width);
            race.GetDefaultDNA()["width"] = 0.35f;
            var recipe = new UMAData.UMARecipe { raceData = race, dnaInstanceCollection = new DNAInstanceCollection() };
            var height = new DNAInstance("height", 0.9f, group);
            recipe.dnaInstanceCollection.dnaInstances.Add(height);
            recipe.dnaInstanceCollection.dnaInstances.Add(new DNAInstance("obsolete", 0.2f, group));
            recipe.AddMissingDNAForRace();
            Assert.That(recipe.dnaInstanceCollection.dnaInstances, Has.Count.EqualTo(2));
            Assert.That(height.Value, Is.EqualTo(0.9f));
            Assert.That(recipe.dnaInstanceCollection.dnaInstances[1].Value, Is.EqualTo(0.35f));
            Assert.That(recipe.dnaInstanceCollection.dnaInstances[1].parentGroup, Is.SameAs(group));

            group.dnaList.RemoveAt(0);
            var depth = Asset<DNA>("depth");
            depth.defaultValue = -2f;
            group.dnaList.Add(depth);
            recipe.AddMissingDNAForRace();
            Assert.That(recipe.dnaInstanceCollection.dnaInstances.Exists(x => x.Name == "height"), Is.False);
            Assert.That(recipe.dnaInstanceCollection.dnaInstances.Find(x => x.Name == "depth").Value, Is.Zero);
            Assert.That(recipe.dnaInstanceCollection.dnaInstances.Find(x => x.Name == "width").Value, Is.EqualTo(0.35f));
        }

        [Test]
        public void InitializeDnaStillResetsExistingValuesAndPrunesChangedDefinitions()
        {
            var race = MakeRace(out var group);
            race.GetDefaultDNA()["height"] = 0.25f;
            var recipe = new UMAData.UMARecipe { raceData = race, dnaInstanceCollection = new DNAInstanceCollection() };
            var height = new DNAInstance("height", 0.9f, null);
            recipe.dnaInstanceCollection.dnaInstances.Add(height);
            recipe.InitializeDNA();
            Assert.That(height.Value, Is.EqualTo(0.25f));
            Assert.That(height.parentGroup, Is.SameAs(group));
            group.dnaList.Clear();
            var width = Asset<DNA>("width");
            width.defaultValue = 2f;
            group.dnaList.Add(width);
            recipe.InitializeDNA();
            Assert.That(recipe.dnaInstanceCollection.dnaInstances, Has.Count.EqualTo(1));
            Assert.That(recipe.dnaInstanceCollection.dnaInstances[0].Name, Is.EqualTo("width"));
            Assert.That(recipe.dnaInstanceCollection.dnaInstances[0].Value, Is.EqualTo(1f));
        }

        [Test]
        public void CompleteDnaDoesNotLoadDefaultsButMissingDnaResolvesThemOncePerPass()
        {
            var race = MakeRace(out var group);
            var source = Asset<CountingDefaultRecipe>("Counting defaults");
            race.baseRaceRecipe = source;
            var recipe = new UMAData.UMARecipe { raceData = race, dnaInstanceCollection = new DNAInstanceCollection() };
            recipe.dnaInstanceCollection.dnaInstances.Add(new DNAInstance("height", 0.75f, group));
            recipe.AddMissingDNAForRace();
            Assert.That(source.Loads, Is.Zero);
            group.dnaList.Add(Asset<DNA>("width"));
            group.dnaList.Add(Asset<DNA>("depth"));
            recipe.AddMissingDNAForRace();
            Assert.That(source.Loads, Is.EqualTo(1));
            Assert.That(recipe.dnaInstanceCollection.dnaInstances, Has.Count.EqualTo(3));
            recipe.AddMissingDNAForRace();
            Assert.That(source.Loads, Is.EqualTo(1));
        }

        [Test]
        public void NewDnaModifiersMatchGetDnaForCaseDuplicatesUnknownAndDisabledValues()
        {
            var avatar = MakeAvatar(MakeRace(out var group));
            avatar.dnaInstanceCollection.dnaInstances.AddRange(new[]
            {
                null, new DNAInstance("height", 0.2f, group) { enabled = false },
                new DNAInstance("height", 0.9f, group), new DNAInstance("Height", 0.4f, null),
                new DNAInstance("unknown", 0.8f, group)
            });
            var modifiers = new List<MeshModifier.Modifier>();
            foreach (string name in new[] { "height", "Height", "HEIGHT", "unknown" })
                modifiers.Add(Modifier(avatar, name));
            var expected = avatar.GetDNA();
            avatar.Modifiers["Body"].Add(null);
            ApplyModifiers(avatar);
            foreach (var modifier in modifiers)
                Assert.That(modifier.Scale, Is.EqualTo(expected.TryGetValue(modifier.DNAName, out var setter) ? setter.Value : -1f), modifier.DNAName);
        }

        [Test]
        public void ModifiersObserveLiveValuesAndDefinitionChangesWithoutARebuild()
        {
            var avatar = MakeAvatar(MakeRace(out var group));
            var instance = new DNAInstance("height", 0.2f, group);
            avatar.dnaInstanceCollection.dnaInstances.Add(instance);
            var modifier = Modifier(avatar, "height");
            ApplyModifiers(avatar);
            Assert.That(modifier.Scale, Is.EqualTo(0.2f));
            instance.Value = 0.7f;
            ApplyModifiers(avatar);
            Assert.That(modifier.Scale, Is.EqualTo(0.7f));
            group.dnaList.Clear();
            modifier.Scale = -1f;
            ApplyModifiers(avatar);
            Assert.That(modifier.Scale, Is.EqualTo(-1f));
            group.dnaList.Add(Asset<DNA>("HEIGHT"));
            ApplyModifiers(avatar);
            Assert.That(modifier.Scale, Is.EqualTo(0.7f));
            Assert.That(avatar.dnaInstanceCollection.dnaCollection.dnaDictionary.ContainsKey("HEIGHT"), Is.True,
                "Later DNA effects must see definitions changed by recipe callbacks.");
            Assert.That(avatar.dnaInstanceCollection.dnaCollection.dnaDictionary.ContainsKey("height"), Is.False);
        }

        [Test]
        public void LegacyModifiersKeepTheLastExactNameAcrossBlocksAndReadCurrentValues()
        {
            var race = MakeRace(out _);
            race.useNewDNA = false;
            var avatar = MakeAvatar(race);
            avatar.umaRecipe.AddDna(new TestLegacyDna { DNATypeHash = 74001, names = new[] { "height" }, Values = new[] { 0.2f } });
            var last = new TestLegacyDna { DNATypeHash = 74002, names = new[] { "height", "Height", "height" }, Values = new[] { 0.3f, 0.6f, 0.8f } };
            avatar.umaRecipe.AddDna(last);
            var height = Modifier(avatar, "height");
            var capital = Modifier(avatar, "Height");
            var unknown = Modifier(avatar, "HEIGHT");
            var expected = avatar.GetDNA();
            ApplyModifiers(avatar);
            Assert.That(height.Scale, Is.EqualTo(expected["height"].Value));
            Assert.That(capital.Scale, Is.EqualTo(expected["Height"].Value));
            Assert.That(unknown.Scale, Is.EqualTo(-1f));
            last.Values[2] = 0.45f;
            ApplyModifiers(avatar);
            Assert.That(height.Scale, Is.EqualTo(0.45f));
        }

        [Test]
        public void OverlayMatchingPreservesOrderColorIdentityAndLiveChanges()
        {
            var asset = Asset<OverlayDataAsset>("Overlay");
            var first = new OverlayData(asset);
            var second = new OverlayData(asset) { colorData = first.colorData, rect = first.rect };
            var other = new OverlayData(Asset<OverlayDataAsset>("Other overlay"));
            var left = new List<OverlayData> { first, other };
            var right = new List<OverlayData> { second, other };
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(left, right), Is.True);
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(left, new List<OverlayData> { other, second }), Is.False);
            second.TransparentMultiplier = Color.red;
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(left, right), Is.False);
            second.TransparentMultiplier = first.TransparentMultiplier;
            second.colorData = new OverlayColorData();
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(left, right), Is.False);
        }

        [Test]
        public void OverlayMatchingPreservesEmptyAndAsymmetricInvalidEntryBehavior()
        {
            var valid = new OverlayData(Asset<OverlayDataAsset>("Overlay"));
            var empty = new List<OverlayData>();
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(null, empty), Is.False);
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(empty, empty), Is.False);
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(new List<OverlayData> { null }, new List<OverlayData> { valid }), Is.True);
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(new List<OverlayData> { valid }, new List<OverlayData> { null }), Is.False);
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(new List<OverlayData> { valid }, empty), Is.False);
        }

        [Test]
        public void OverlayListAndColorAlwaysMatchThemselves()
        {
            var overlay = new OverlayData(Asset<OverlayDataAsset>("Overlay"));
            // NaN never compares equal by value, so only the reference check can match these.
            overlay.colorData = new OverlayColorData(1);
            overlay.colorData.channelMask[0] = new Color(float.NaN, 0f, 0f, 1f);
            var list = new List<OverlayData> { overlay };
            var empty = new List<OverlayData>();
            OverlayColorData color = overlay.colorData;
            OverlayColorData sameColor = color;
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(list, list), Is.True);
            Assert.That(UMAData.UMARecipe.OverlayListsMatch(empty, empty), Is.False);
            Assert.That(color == sameColor, Is.True);
            Assert.That(color != sameColor, Is.False);
            Assert.That(color == color.Clone(), Is.False);
            Assert.That((OverlayColorData)null == null, Is.True);
            Assert.That(color != null, Is.True);
        }

        [Test]
        public void MergeMatchingOverlaysGivesThePairwiseResult([Values(1, 2, 3, 4, 5, 6, 7, 8)] int seed)
        {
            // Random recipes with lists shared before the pass, empty lists, null overlays (which match one way
            // only) and near-equal colors; the pass runs after every added slot, as MergeSlot runs it.
            var assets = new[] { Asset<OverlayDataAsset>("Overlay A"), Asset<OverlayDataAsset>("Overlay B") };
            var expectedIds = new Dictionary<List<OverlayData>, int>();
            var actualIds = new Dictionary<List<OverlayData>, int>();
            SlotData[] expected = RandomMergeSlots(seed, assets, expectedIds);
            SlotData[] actual = RandomMergeSlots(seed, assets, actualIds);
            var recipe = new UMAData.UMARecipe();
            for (int count = 1; count <= actual.Length; count++)
            {
                var expectedSlots = new SlotData[count];
                Array.Copy(expected, expectedSlots, count);
                PairwiseMerge(expectedSlots);
                var actualSlots = new SlotData[count];
                Array.Copy(actual, actualSlots, count);
                recipe.SetSlots(actualSlots);
                recipe.MergeMatchingOverlays();
                Assert.That(ListIds(actualSlots, actualIds), Is.EqualTo(ListIds(expectedSlots, expectedIds)), $"after {count} slots");
            }
        }

        [Test]
        public void MergeMatchingOverlaysSharesOneListPerMaterialOnManySlots()
        {
            // One piece per slot, as outfits split into many wardrobe recipes are; MergeSlot runs the pass each time.
            var asset = Asset<OverlayDataAsset>("Overlay");
            var recipe = new UMAData.UMARecipe();
            recipe.SetSlots(new SlotData[0]);
            for (int i = 0; i < 150; i++)
            {
                var slot = new SlotData(Asset<SlotDataAsset>("Piece " + i));
                var overlay = new OverlayData(asset) { colorData = new OverlayColorData(3) };
                overlay.colorData.channelMask[0] = new Color(i % 2 == 0 ? 0.5f : 1f, 1f, 1f, 1f);
                slot.SetOverlayList(new List<OverlayData> { overlay });
                recipe.MergeSlot(slot, false);
            }
            var lists = new HashSet<List<OverlayData>>();
            foreach (SlotData slot in recipe.GetAllSlots())
            {
                lists.Add(slot.GetOverlayList());
            }
            Assert.That(recipe.GetAllSlots().Length, Is.EqualTo(150));
            Assert.That(lists.Count, Is.EqualTo(2));
        }

        [Test]
        public void MergeSlotSharesListsAsAFullPassAfterEveryMergeWould()
        {
            // MergeSlot merges only what changed when the rest of the recipe is already merged. Random sequences of
            // new slots, slots merged into an existing slot (adding overlays or copying colors into a shared list),
            // calls with merging off, and removed slots must end exactly as with a full pass after every call.
            var overlayAssets = new[] { Asset<OverlayDataAsset>("Overlay A"), Asset<OverlayDataAsset>("Overlay B"), Asset<OverlayDataAsset>("Overlay C") };
            var slotAssets = new SlotDataAsset[12];
            for (int i = 0; i < slotAssets.Length; i++)
            {
                slotAssets[i] = Asset<SlotDataAsset>("Slot " + i);
            }
            for (int seed = 1; seed <= 1000; seed++)
            {
                string full = MergeSlotSequence(seed, overlayAssets, slotAssets, true);
                string merged = MergeSlotSequence(seed, overlayAssets, slotAssets, false);
                Assert.That(merged, Is.EqualTo(full), $"seed {seed}");
            }
        }

        [Test]
        public void MergeSlotMergesAChangedListAfterItsSlotIsRemoved()
        {
            // Slots 1 and 2 share a list; colors merged into slot 1 make it equal to slot 3's list; slot 1 is then
            // removed. The next MergeSlot must still join slots 2 and 3, as a full pass does.
            var overlayAsset = Asset<OverlayDataAsset>("Overlay");
            var slotAssets = new[] { Asset<SlotDataAsset>("One"), Asset<SlotDataAsset>("Two"), Asset<SlotDataAsset>("Three"), Asset<SlotDataAsset>("Four") };
            foreach (bool full in new[] { true, false })
            {
                SetAlwaysRunFullMergePass(full);
                try
                {
                    var recipe = new UMAData.UMARecipe();
                    recipe.SetSlots(new SlotData[0]);
                    recipe.MergeSlot(OneOverlaySlot(slotAssets[0], overlayAsset, 0.5f), false);
                    recipe.MergeSlot(OneOverlaySlot(slotAssets[1], overlayAsset, 0.5f), false);
                    recipe.MergeSlot(OneOverlaySlot(slotAssets[2], overlayAsset, 0.25f), false);
                    SlotData[] slots = recipe.GetAllSlots();
                    Assert.That(slots[1].GetOverlayList(), Is.SameAs(slots[0].GetOverlayList()));
                    Assert.That(slots[2].GetOverlayList(), Is.Not.SameAs(slots[0].GetOverlayList()));
                    recipe.MergeSlot(OneOverlaySlot(slotAssets[0], overlayAsset, 0.25f), false); // copies the color in
                    recipe.RemoveSlot(slots[0]);
                    recipe.MergeSlot(OneOverlaySlot(slotAssets[3], overlayAsset, 1f), false);
                    slots = recipe.GetAllSlots();
                    Assert.That(slots[2].GetOverlayList(), Is.SameAs(slots[1].GetOverlayList()), full ? "full pass" : "new path");
                }
                finally
                {
                    SetAlwaysRunFullMergePass(false);
                }
            }
        }

        private static SlotData OneOverlaySlot(SlotDataAsset slotAsset, OverlayDataAsset overlayAsset, float red)
        {
            var slot = new SlotData(slotAsset);
            var overlay = new OverlayData(overlayAsset) { colorData = new OverlayColorData(1) };
            overlay.colorData.channelMask[0] = new Color(red, 1f, 1f, 1f);
            slot.SetOverlayList(new List<OverlayData> { overlay });
            return slot;
        }

        private static void SetAlwaysRunFullMergePass(bool value)
        {
            FieldInfo field = typeof(UMAData.UMARecipe).GetField("alwaysRunFullMergePass", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(field, Is.Not.Null);
            field.SetValue(null, value);
        }

        private static string MergeSlotSequence(int seed, OverlayDataAsset[] overlayAssets, SlotDataAsset[] slotAssets, bool full)
        {
            SetAlwaysRunFullMergePass(full);
            try
            {
                var random = new System.Random(seed);
                var recipe = new UMAData.UMARecipe();
                recipe.SetSlots(new SlotData[0]);
                int calls = 5 + random.Next(40);
                for (int c = 0; c < calls; c++)
                {
                    var slot = new SlotData(slotAssets[random.Next(slotAssets.Length)]);
                    var list = new List<OverlayData>();
                    int length = random.Next(5) == 0 ? 0 : 1 + random.Next(2);
                    for (int k = 0; k < length; k++)
                    {
                        var overlay = new OverlayData(overlayAssets[random.Next(overlayAssets.Length)]) { colorData = new OverlayColorData(1) };
                        // Neighbouring values are Approximately equal; the two ends are not.
                        float value = 0.5f + 0.6e-6f * random.Next(3);
                        overlay.colorData.channelMask[0] = new Color(value, value, value, 1f);
                        list.Add(overlay);
                    }
                    slot.SetOverlayList(list);
                    recipe.MergeSlot(slot, false, random.Next(8) != 0, "piece" + c);
                    if (random.Next(15) == 0)
                    {
                        SlotData[] current = recipe.GetAllSlots();
                        if (current.Length > 0)
                        {
                            recipe.RemoveSlot(current[random.Next(current.Length)]);
                        }
                    }
                }

                // Which slots share a list, and what each list holds.
                var seen = new List<List<OverlayData>>();
                var text = new System.Text.StringBuilder();
                foreach (SlotData slot in recipe.GetAllSlots())
                {
                    if (slot == null)
                    {
                        text.Append("-;");
                        continue;
                    }
                    List<OverlayData> list = slot.GetOverlayList();
                    int id = seen.FindIndex(l => ReferenceEquals(l, list));
                    if (id < 0)
                    {
                        seen.Add(list);
                        id = seen.Count - 1;
                    }
                    text.Append(slot.asset.name).Append('=').Append(id).Append(':');
                    foreach (OverlayData overlay in list)
                    {
                        text.Append(overlay.asset.name).Append(overlay.colorData.channelMask[0].r.ToString("R")).Append('/');
                    }
                    text.Append(';');
                }
                return text.ToString();
            }
            finally
            {
                SetAlwaysRunFullMergePass(false);
            }
        }

        private SlotData[] RandomMergeSlots(int seed, OverlayDataAsset[] assets, Dictionary<List<OverlayData>, int> ids)
        {
            var random = new System.Random(seed);
            var lists = new List<List<OverlayData>>();
            var slots = new SlotData[10 + random.Next(30)];
            for (int s = 0; s < slots.Length; s++)
            {
                if (random.Next(6) == 0)
                {
                    continue;
                }
                List<OverlayData> list;
                if (lists.Count > 0 && random.Next(4) == 0)
                {
                    list = lists[random.Next(lists.Count)];
                }
                else
                {
                    list = new List<OverlayData>();
                    int length = random.Next(4) == 0 ? 0 : 1 + random.Next(2);
                    for (int k = 0; k < length; k++)
                    {
                        if (random.Next(5) == 0)
                        {
                            list.Add(null);
                            continue;
                        }
                        var overlay = new OverlayData(assets[random.Next(assets.Length)]) { colorData = new OverlayColorData(1) };
                        // Neighbouring values are Approximately equal; the two ends are not.
                        float value = 0.5f + 0.6e-6f * random.Next(3);
                        overlay.colorData.channelMask[0] = new Color(value, value, value, 1f);
                        list.Add(overlay);
                    }
                    ids[list] = lists.Count;
                    lists.Add(list);
                }
                slots[s] = new SlotData(Asset<SlotDataAsset>("Slot " + s));
                slots[s].SetOverlayList(list);
            }
            return slots;
        }

        // The pass as it was before lists were compared only once: every slot pair, in order.
        private static void PairwiseMerge(SlotData[] slots)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null)
                {
                    continue;
                }
                List<OverlayData> list = slots[i].GetOverlayList();
                for (int j = i + 1; j < slots.Length; j++)
                {
                    if (slots[j] != null && UMAData.UMARecipe.OverlayListsMatch(list, slots[j].GetOverlayList()))
                    {
                        slots[j].SetOverlayList(list);
                    }
                }
            }
        }

        private static string ListIds(SlotData[] slots, Dictionary<List<OverlayData>, int> ids)
        {
            var text = new System.Text.StringBuilder();
            foreach (SlotData slot in slots)
            {
                text.Append(slot == null ? "-" : ids[slot.GetOverlayList()].ToString()).Append(',');
            }
            return text.ToString();
        }

        public sealed class CountingDefaultRecipe : UMATextRecipe
        {
            public int Loads;
            public override UMAPackRecipe PackedLoad() { Loads++; return null; }
        }

        [Serializable]
        public sealed class TestLegacyDna : UMADnaBase
        {
            public string[] names;
            public override string[] Names => names;
            public override int Count => names.Length;
            public override float[] Values { get; set; }
            public override int DNATypeHash { get; set; }
        }
    }
}
