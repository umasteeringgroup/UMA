using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UMA.PoseTools;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    public sealed class UMADnaOverrideSlotTests
    {
        private readonly List<Object> objects = new List<Object>();
        private T Keep<T>(T obj) where T : Object { objects.Add(obj); return obj; }
        private SlotDataAsset MakeSlot(string name)
        {
            var slot = Keep(ScriptableObject.CreateInstance<SlotDataAsset>());
            slot.name = name;
            return slot;
        }

        [TearDown]
        public void Cleanup()
        {
            for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        [TestCase(true)]
        public void DcaRecipePreparedRunsAfterPredefinedAndRestoredDnaBeforeModifierConfiguration(bool restoreDNA)
        {
            var root = Keep(new GameObject("RecipePrepared test"));
            root.SetActive(false);
            var avatar = root.AddComponent<RecipeTestAvatar>();
            avatar.umaRecipe = new UMAData.UMARecipe();
            var race = Keep(ScriptableObject.CreateInstance<RaceData>());
            race.name = "OverrideTestRace";
            race.useNewDNA = false;
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            var utility = MakeSlot("Overrides");
            var body = MakeSlot("Body");
            body.meshData = new UMAMeshData { vertexCount = 1, vertices = new[] { Vector3.zero } };
            var settings = root.AddComponent<UMADnaOverrideSlot>();
            settings.dna.Add(new UMADnaOverrideSlot.NamedValue { name = "height", value = 0.8f });
            settings.blendshapes.Add(new UMADnaOverrideSlot.NamedValue { name = "Shape", value = 0.25f });
            int calls = 0;
            utility.RecipePrepared.AddListener(data =>
            {
                calls++;
                Assert.That(data.umaRecipe.GetAllDna()[0].GetValue(0), Is.EqualTo(restoreDNA ? 0.45f : 0.35f));
            });
            utility.RecipePrepared.AddListener(settings.OnRecipePrepared);
            var recipe = Keep(ScriptableObject.CreateInstance<RecipeTestRecipe>());
            recipe.race = race;
            recipe.slots = new[] { new SlotData(utility), new SlotData(body) };
            var modifier = Keep(ScriptableObject.CreateInstance<MeshModifier>());
            modifier.runtimeModifiers.Add(new MeshModifier.Modifier { SlotName = "Body", DNAName = "height", Scale = 0.1f });
            recipe.MeshModifiers.Add(modifier);
            avatar.RecipeUpdated = new UMADataEvent();
            avatar.RecipeUpdated.AddListener(data => data.umaRecipe.GetAllDna()[0].SetValue(0, 0.2f));
            avatar.predefinedDNA = new UMAPredefinedDNA();
            avatar.predefinedDNA.AddDNA("height", 0.35f);
            var restored = new OverrideTestDNA();
            restored.SetValue(0, 0.45f);
            typeof(DynamicCharacterAvatar).GetMethod("LoadCharacter", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(avatar,
                new object[] { recipe, new List<UMAWardrobeRecipe>(), new List<UMATextRecipe>(), Array.Empty<UMARecipeBase>(),
                    new Dictionary<string, List<MeshHideAsset>>(), new List<string>(), new List<string>(), new UMADnaBase[] { restored }, restoreDNA, true });
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(avatar.GetDNA()["height"].Value, Is.EqualTo(0.8f));
            Assert.That(avatar.Modifiers["Body"][0].Scale, Is.EqualTo(0.8f));
            Assert.That(avatar.blendShapeSettings.blendShapes["Shape"].isBaked, Is.True);
            Assert.That(avatar.blendShapeSettings.blendShapes["Shape"].value, Is.EqualTo(0.25f));
        }

        [Test]
        public void OverridesPreserveUnrelatedBakesAndLoadingPolicyAndSupportNewDna()
        {
            var root = Keep(new GameObject("Overrides"));
            var data = root.AddComponent<UMAData>();
            var settings = root.AddComponent<UMADnaOverrideSlot>();
            data.umaRecipe = new UMAData.UMARecipe();
            data.umaRecipe.dnaInstanceCollection = new DNAInstanceCollection();
            var dna = new DNAInstance("height", 0.3f, null);
            data.umaRecipe.dnaInstanceCollection.dnaInstances.Add(dna);
            data.blendShapeSettings.ignoreBlendShapes = true;
            var old = new BlendShapeData { isBaked = true, value = 0.15f };
            data.blendShapeSettings.blendShapes["Unrelated"] = old;
            settings.dna.Add(new UMADnaOverrideSlot.NamedValue { name = "height", value = 0.7f });
            settings.blendshapes.Add(new UMADnaOverrideSlot.NamedValue { name = "First", value = 0.4f });
            settings.blendshapes.Add(new UMADnaOverrideSlot.NamedValue { name = "Second", value = 0.9f });
            settings.OnRecipePrepared(data);
            settings.OnRecipePrepared(data);
            Assert.That(dna.Value, Is.EqualTo(0.7f));
            Assert.That(data.blendShapeSettings.blendShapes.Count, Is.EqualTo(3));
            Assert.That(data.blendShapeSettings.blendShapes["Unrelated"], Is.SameAs(old));
            Assert.That(data.blendShapeSettings.blendShapes["First"].value, Is.EqualTo(0.4f));
            Assert.That(data.blendShapeSettings.blendShapes["Second"].value, Is.EqualTo(0.9f));
            Assert.That(data.blendShapeSettings.ignoreBlendShapes, Is.True);
        }

        [Test]
        public void WeightedBonePoseAppliesToTheProvidedCharactersSkeleton()
        {
            var root = Keep(new GameObject("root"));
            var child = new GameObject("Child");
            child.transform.SetParent(root.transform, false);
            var data = root.AddComponent<UMAData>();
            data.skeleton = new UMASkeleton(root.transform);
            var settings = root.AddComponent<UMADnaOverrideSlot>();
            var pose = Keep(ScriptableObject.CreateInstance<UMABonePose>());
            pose.poses = new[] { new UMABonePose.PoseBone { bone = "Child", hash = UMAUtils.StringToHash("Child"), position = Vector3.up, scale = Vector3.one, rotation = Quaternion.identity } };
            settings.bonePoses.Add(new UMADnaOverrideSlot.BonePoseValue { pose = pose, weight = 0.25f });
            settings.OnDnaApplied(data);
            Assert.That(child.transform.localPosition.y, Is.EqualTo(0.25f).Within(0.00001f));
        }

        public sealed class RecipeTestAvatar : DynamicCharacterAvatar { public override void Dirty() { } }
        public sealed class OverrideTestWindow : EditorWindow { }
        public sealed class RecipeTestRecipe : UMATextRecipe
        {
            public RaceData race;
            public SlotData[] slots;
            public override void Load(UMAData.UMARecipe recipe, RaceData raceData)
            {
                recipe.raceData = race;
                recipe.slotDataList = slots;
                recipe.ClearDna();
                recipe.AddDna(new OverrideTestDNA());
            }
        }
        [Serializable]
        public sealed class OverrideTestDNA : UMADnaBase
        {
            private float value = 0.5f;
            public override float[] Values { get => new[] { value }; set => this.value = value[0]; }
            public override string[] Names => new[] { "height" };
            public override int Count => 1;
            public override int DNATypeHash { get; set; } = 535001;
            public override float GetValue(int index) => value;
            public override void SetValue(int index, float input) => value = input;
        }
    }
}
