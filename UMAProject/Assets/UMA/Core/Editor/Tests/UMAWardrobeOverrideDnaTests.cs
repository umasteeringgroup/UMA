using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Wardrobe Override DNA on new DNA: every build step reads the override in place of the character's own value
    /// (the recipe effects, DNA mesh modifiers and recipe modifiers that name a DNA, the generator's passes and later
    /// DNA edits), and the character's DNA is never changed.
    /// </summary>
    public sealed class UMAWardrobeOverrideDnaTests
    {
        private const string Shoulder = "Outerwear_Shoulders";
        private const string Tuck = "Default_Option";
        private const string Slot = "Body";
        private readonly List<Object> objects = new List<Object>();
        private DynamicCharacterAvatar avatar;
        private UMAPredefinedDNA overrides;
        private DNAInstance shoulder;
        private DNAInstance tuck;
        private RecordingEffect recorder;

        /// <summary>Records the value each build step passes to a DNA effect.</summary>
        private sealed class RecordingEffect : DNAEffect
        {
            public float afterRecipe = -1f, preApply = -1f, apply = -1f, postApply = -1f;
            public override DNAInstanceCollection.DNABuildType AreaEffect => DNAInstanceCollection.DNABuildType.BlendShape;
            public override void AfterRecipeGenerated(UMAData avatar, DNA dna, float value) => afterRecipe = value;
            public override void PreApply(UMAData avatar, DNA dna, float value) => preApply = value;
            public override void Apply(UMAData avatar, DNA dna, float value) => apply = value;
            public override void PostApply(UMAData avatar, DNA dna, float value) => postApply = value;
        }

        private T Keep<T>(T value) where T : Object { objects.Add(value); return value; }

        [SetUp]
        public void SetUp()
        {
            var race = Keep(ScriptableObject.CreateInstance<RaceData>());
            race.name = "Wardrobe override test race";
            race.useNewDNA = true;
            var group = Keep(ScriptableObject.CreateInstance<DNAGroup>());
            group.name = "Wardrobe";

            var shoulderDna = Keep(ScriptableObject.CreateInstance<DNA>());
            shoulderDna.name = Shoulder;
            recorder = new RecordingEffect();
            shoulderDna.effects.Add(recorder);
            group.dnaList.Add(shoulderDna);

            // A DNA whose only effect is a mesh modifier, at its default value (0), like the reported tuck-in option.
            var modifierAsset = Keep(ScriptableObject.CreateInstance<MeshModifier>());
            modifierAsset.runtimeModifiers.Add(new MeshModifier.Modifier { SlotName = Slot, Scale = 1f });
            var tuckDna = Keep(ScriptableObject.CreateInstance<DNA>());
            tuckDna.name = Tuck;
            tuckDna.defaultValue = 0f;
            tuckDna.effects.Add(new DNAEffect_MeshModifier
            {
                meshModifier = modifierAsset,
                curve = new AnimationCurve(), // no keys: the value passes straight through
                minMapping = 0f,
                maxMapping = 1f
            });
            group.dnaList.Add(tuckDna);
            race.DNACollection = new DNACollection { DNAGroups = new List<DNAGroup> { group } };

            var root = Keep(new GameObject("Wardrobe override test avatar"));
            root.SetActive(false);
            avatar = root.AddComponent<DynamicCharacterAvatar>();
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            avatar.InitializeAvatar();
            avatar.InitializeAvatar(); // Reinitialization must not stack subscriptions.

            var slot = Keep(ScriptableObject.CreateInstance<SlotDataAsset>());
            slot.name = Slot;
            slot.meshData = new UMAMeshData { vertexCount = 1, vertices = new[] { Vector3.zero } };
            shoulder = new DNAInstance(Shoulder, 0.5f, group);
            tuck = new DNAInstance(Tuck, 0f, group);
            avatar.umaRecipe = new UMAData.UMARecipe
            {
                raceData = race,
                slotDataList = new[] { new SlotData(slot) },
                dnaInstanceCollection = new DNAInstanceCollection()
            };
            avatar.umaRecipe.dnaInstanceCollection.dnaInstances.Add(shoulder);
            avatar.umaRecipe.dnaInstanceCollection.dnaInstances.Add(tuck);
            avatar.umaRecipe.dnaInstanceCollection.Initialize(race.DNACollection);
            Assert.That(avatar.GetDNA().ContainsKey(Shoulder), Is.True);

            overrides = (UMAPredefinedDNA)typeof(DynamicCharacterAvatar)
                .GetField("overrideDNA", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(avatar);
            overrides.AddDNA(Shoulder, 1f);
            overrides.AddDNA(Tuck, 0.75f);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        // What LoadCharacter does with the equipped recipes' Override DNA on a new DNA race.
        private void PublishOverrides() => avatar.SetDNAValueOverrides(overrides);

        private List<MeshModifier.Modifier> SlotModifiers() =>
            avatar.Modifiers.TryGetValue(Slot, out var list) ? list : new List<MeshModifier.Modifier>();

        private void ReapplyMeshModifiers() =>
            avatar.ReapplyRecipeDNAEffects(DNAInstanceCollection.DNABuildType.MeshModifiers, out _, out _);

        [Test]
        public void EveryBuildStepReadsTheOverrideAndOwnDnaNeverChanges()
        {
            PublishOverrides();
            avatar.FireCharacterBegunEvents();
            Assert.That(shoulder.Value, Is.EqualTo(0.5f), "Generation start must not write the override into the DNA.");

            avatar.dnaInstanceCollection.AfterRecipeGenerated(avatar);
            avatar.NewDNAPreApply();
            avatar.NewDNAApply();
            avatar.NewDNAPostApply();
            Assert.That(recorder.afterRecipe, Is.EqualTo(1f), "Recipe step");
            Assert.That(recorder.preApply, Is.EqualTo(1f), "Pre-apply");
            Assert.That(recorder.apply, Is.EqualTo(1f), "Apply");
            Assert.That(recorder.postApply, Is.EqualTo(1f), "Post-apply");

            avatar.FireDNAAppliedEvents();
            avatar.FireUpdatedEvent(false);
            Assert.That(shoulder.Value, Is.EqualTo(0.5f));
            Assert.That(avatar.GetDNA()[Shoulder].Value, Is.EqualTo(0.5f), "Live DNA shows the character's own value.");
        }

        [Test]
        public void DnaMeshModifierEffectUsesTheOverrideAtTheRecipeStep()
        {
            // Without an override the DNA sits at its default and adds nothing.
            avatar.dnaInstanceCollection.AfterRecipeGenerated(avatar);
            Assert.That(SlotModifiers(), Is.Empty);

            avatar.ClearModifiers();
            PublishOverrides();
            avatar.dnaInstanceCollection.AfterRecipeGenerated(avatar);
            Assert.That(SlotModifiers(), Has.Count.EqualTo(1));
            Assert.That(SlotModifiers()[0].Scale, Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(tuck.Value, Is.Zero);

            // A later DNA change replaces the DNA modifiers and must keep the override.
            ReapplyMeshModifiers();
            Assert.That(SlotModifiers(), Has.Count.EqualTo(1));
            Assert.That(SlotModifiers()[0].Scale, Is.EqualTo(0.75f).Within(1e-6f));

            // Taking the item off (no overrides on the next load) leaves the character's own value.
            avatar.SetDNAValueOverrides(null);
            ReapplyMeshModifiers();
            Assert.That(SlotModifiers(), Is.Empty);
        }

        [Test]
        public void RecipeModifierThatNamesADnaUsesTheOverride()
        {
            var modifier = new MeshModifier.Modifier { SlotName = Slot, DNAName = Shoulder, Scale = -1f };
            avatar.AddMeshModifier(modifier);
            ReapplyMeshModifiers();
            Assert.That(modifier.Scale, Is.EqualTo(0.5f));

            PublishOverrides();
            ReapplyMeshModifiers();
            Assert.That(modifier.Scale, Is.EqualTo(1f));
            Assert.That(shoulder.Value, Is.EqualTo(0.5f));
        }

        [Test]
        public void LiveDnaEditsKeepTheOverride()
        {
            PublishOverrides();
            avatar.GetDNA()[Shoulder].Set(0.2f);
            Assert.That(avatar.ApplyDNABuildType(DNAInstanceCollection.DNABuildType.BlendShape), Is.False,
                "A blendshape-only change is set on the renderers without a build.");
            Assert.That(recorder.postApply, Is.EqualTo(1f));
            Assert.That(shoulder.Value, Is.EqualTo(0.2f), "The edit is kept as the character's own value.");

            avatar.SetDNAValueOverrides(null);
            avatar.ApplyDNABuildType(DNAInstanceCollection.DNABuildType.BlendShape);
            Assert.That(recorder.postApply, Is.EqualTo(0.2f));
        }

        [Test]
        public void GeneratorEventsNeverWriteOrRestoreNewDna()
        {
            PublishOverrides();
            avatar.FireCharacterBegunEvents();
            avatar.FireCharacterBegunEvents(); // A restarted generation.
            avatar.FireUpdatedEvent(true);     // A cancelled one.
            shoulder.Value = 0.65f;            // An edit between builds.
            avatar.FireCharacterBegunEvents();
            avatar.FireDNAAppliedEvents();
            avatar.RestoreOverrideDna(avatar);
            Assert.That(shoulder.Value, Is.EqualTo(0.65f));
            Assert.That(avatar.GetEffectiveDNAValue(shoulder), Is.EqualTo(1f));
        }

        [Test]
        public void OverrideTableKeepsTheFirstValueAndIgnoresUnnamedEntries()
        {
            var collected = new UMAPredefinedDNA();
            collected.PreloadValues.Add(null);
            collected.PreloadValues.Add(new DnaValue(null, 0.1f));
            collected.PreloadValues.Add(new DnaValue("", 0.1f));
            collected.PreloadValues.Add(new DnaValue(Shoulder, 0.9f));
            collected.PreloadValues.Add(new DnaValue(Shoulder, 0.3f)); // A second recipe overriding the same DNA.
            avatar.SetDNAValueOverrides(collected);

            Assert.That(avatar.HasDNAValueOverrides, Is.True);
            Assert.That(avatar.GetEffectiveDNAValue(shoulder), Is.EqualTo(0.9f));
            Assert.That(avatar.GetEffectiveDNAValue(tuck), Is.Zero, "DNA without an override keeps its own value.");
            Assert.That(avatar.TryGetDNAValueOverride(null, out _), Is.False);

            avatar.SetDNAValueOverrides(null);
            Assert.That(avatar.HasDNAValueOverrides, Is.False);
            Assert.That(avatar.GetEffectiveDNAValue(shoulder), Is.EqualTo(0.5f));
        }
    }

    /// <summary>
    /// Wardrobe Override DNA on legacy DNA keeps its behaviour: the override is written into the character's DNA
    /// when generation begins and the character's own values are put back when it ends or is abandoned.
    /// </summary>
    public sealed class UMAWardrobeOverrideLegacyDnaTests
    {
        private const string Shoulder = "Outerwear_Shoulders";
        private readonly List<Object> objects = new List<Object>();
        private DynamicCharacterAvatar avatar;
        private UMAPredefinedDNA overrides;
        private WritableLegacyDna dna;

        public sealed class WritableLegacyDna : UMADnaBase
        {
            public string[] names = { Shoulder };
            public override string[] Names => names;
            public override int Count => names.Length;
            public override float[] Values { get; set; } = { 0.5f };
            public override int DNATypeHash { get; set; } = 74101;
            public override float GetValue(int idx) => Values[idx];
            public override void SetValue(int idx, float value) => Values[idx] = value;
        }

        private T Keep<T>(T value) where T : Object { objects.Add(value); return value; }

        private float Own => dna.Values[0];

        [SetUp]
        public void SetUp()
        {
            var race = Keep(ScriptableObject.CreateInstance<RaceData>());
            race.name = "Wardrobe override legacy test race";
            race.useNewDNA = false;
            var root = Keep(new GameObject("Wardrobe override legacy test avatar"));
            root.SetActive(false);
            avatar = root.AddComponent<DynamicCharacterAvatar>();
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            avatar.InitializeAvatar();
            avatar.umaRecipe = new UMAData.UMARecipe
            {
                raceData = race,
                slotDataList = System.Array.Empty<SlotData>(),
                dnaInstanceCollection = new DNAInstanceCollection()
            };
            dna = new WritableLegacyDna();
            avatar.umaRecipe.AddDna(dna);
            Assert.That(avatar.GetDNA().ContainsKey(Shoulder), Is.True);
            overrides = (UMAPredefinedDNA)typeof(DynamicCharacterAvatar)
                .GetField("overrideDNA", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(avatar);
            overrides.AddDNA(Shoulder, 1f);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        [TestCase(0.5f)]
        [TestCase(0.7f)]
        public void OverrideIsWrittenForGenerationAndRestoredBeforeNotifications(float original)
        {
            dna.Values[0] = original;
            avatar.isShapeDirty = true;
            avatar.FireCharacterBegunEvents();
            Assert.That(Own, Is.EqualTo(1f));
            avatar.FireDNAAppliedEvents();
            Assert.That(Own, Is.EqualTo(original));
            avatar.FireUpdatedEvent(false);

            avatar.isShapeDirty = false;
            avatar.isTextureDirty = true;
            avatar.FireCharacterBegunEvents();
            Assert.That(Own, Is.EqualTo(1f), "Pre-apply color/material DNA must still see wardrobe overrides.");
            float observed = -1f;
            avatar.OnCharacterUpdated += _ => observed = Own;
            avatar.FireUpdatedEvent(false); // No DNA-updated event for a texture-only generation.
            Assert.That(observed, Is.EqualTo(original));
            overrides.Clear(); // BuildCharacter collects no override once the item is removed.
            avatar.FireCharacterBegunEvents();
            Assert.That(Own, Is.EqualTo(original));
        }

        [Test]
        public void RestorationIsConsumedAndDoesNotOverwriteLaterDnaEdits()
        {
            avatar.FireCharacterBegunEvents();
            avatar.FireDNAAppliedEvents();
            dna.Values[0] = 0.65f;
            avatar.RestoreOverrideDna(avatar);
            avatar.FireUpdatedEvent(false);
            Assert.That(Own, Is.EqualTo(0.65f));
        }

        [Test]
        public void RestartedGenerationDoesNotSaveThePreviousOverrideAsPersonalDna()
        {
            avatar.FireCharacterBegunEvents();
            avatar.FireCharacterBegunEvents(); // The previous attempt never reached completion.
            avatar.FireDNAAppliedEvents();
            Assert.That(Own, Is.EqualTo(0.5f));
        }

        [Test]
        public void CancelledUpdateRestoresPersonalDna()
        {
            avatar.FireCharacterBegunEvents();
            avatar.FireUpdatedEvent(true);
            Assert.That(Own, Is.EqualTo(0.5f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GeneratorCompletionRestoresDnaEvenWhenNotificationsAreDisabled(bool fireEvents)
        {
            var root = Keep(new GameObject("Override completion generator"));
            root.SetActive(false);
            var generator = root.AddComponent<OverrideDnaCompletionTestGenerator>();
            avatar.FireCharacterBegunEvents();
            Assert.That(Own, Is.EqualTo(1f));
            generator.Complete(avatar, fireEvents);
            Assert.That(Own, Is.EqualTo(0.5f));
        }
    }

    public sealed class OverrideDnaCompletionTestGenerator : UMAGenerator
    {
        public override void Awake() { }
        public void Complete(UMAData data, bool fireEvents) { umaData = data; UMAReady(fireEvents); }
    }
}
