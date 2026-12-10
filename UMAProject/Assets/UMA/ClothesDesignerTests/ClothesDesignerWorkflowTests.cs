#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UMA.Editors;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>The Clothes Designer is offered by the Vertex Editor as a plugin workflow.</summary>
    public sealed class ClothesDesignerWorkflowTests
    {
        [Test]
        public void Publish_SaysWhatIsMissing_AndGoesAheadWithEverything()
        {
            var race = ScriptableObject.CreateInstance<RaceData>();
            var material = ScriptableObject.CreateInstance<UMAMaterial>();
            try
            {
                race.name = "Test Race";
                race.wardrobeSlots = new List<string> { "None", "Chest" };
                var choice = new PublishChoice { name = "Shirt", wardrobeSlot = "Chest", material = material, folder = "Assets/Clothes", race = race };
                Assert.That(choice.Problems(), Is.Empty);
                choice.name = " ";
                Assert.That(choice.Problems(), Has.Some.Contains("name"));
                choice.name = "a/b";
                Assert.That(choice.Problems(), Has.Some.Contains("file name"));
                choice.name = "Shirt";
                choice.wardrobeSlot = "Legs";
                Assert.That(choice.Problems(), Has.Some.Contains("no wardrobe region 'Legs'"));
                choice.wardrobeSlot = "Chest";
                choice.material = null;
                Assert.That(choice.Problems(), Has.Some.Contains("material"));
                choice.material = material;
                choice.folder = "C:/Temp";
                Assert.That(choice.Problems(), Has.Some.Contains("inside Assets"));
                choice.folder = "Assets/Clothes/";
                choice.race = null;
                Assert.That(choice.Problems(), Has.Some.Contains("race"));
                Assert.That(PublishChoice.NameFrom("  "), Is.EqualTo(new PublishSettings().slotName));
            }
            finally
            {
                Object.DestroyImmediate(race);
                Object.DestroyImmediate(material);
            }
        }

        /// <summary>Stands in for the Overlay Painter: remembers what it was handed.</summary>
        private sealed class FakePainter : IUMATrimPainter
        {
            public SlotDataAsset slot;
            public OverlayDataAsset overlay;
            public int trims = -1;
            public string Name => "Fake Painter";
            public IReadOnlyList<UMATrimConstruction> Constructions => new UMATrimConstruction[0];

            public bool PaintTrims(SlotDataAsset s, OverlayDataAsset o, IReadOnlyList<UMATrimPath> t, out string message)
            {
                slot = s; overlay = o; trims = t != null ? t.Count : -1; message = null;
                return true;
            }
        }

        [Test]
        public void TemporaryObjects_LeftBehind_AreRemoved_OwnedOnesAreKept()
        {
            // A designer's cloth left in the open scene (a closed designer, a script reload) is a stray; the
            // objects a live designer owns stay.
            GameObject stray = new GameObject(DesignerTemporaryObjects.ClothName) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
            GameObject hidden = new GameObject(DesignerTemporaryObjects.TryOnName) { hideFlags = HideFlags.HideAndDontSave };
            GameObject owned = DesignerTemporaryObjects.Create(DesignerTemporaryObjects.TryOnViewName, HideFlags.NotEditable);
            GameObject other = new GameObject("Clothes Designer Something Else") { hideFlags = HideFlags.DontSave };
            try
            {
                Assert.That(DesignerTemporaryObjects.RemoveStrays(false), Is.EqualTo(1));
                Assert.That(stray == null, Is.True, "the stray in the open scene");
                Assert.That(hidden != null, Is.True, "hidden objects are only looked for in a full check");
                Assert.That(DesignerTemporaryObjects.RemoveStrays(true), Is.EqualTo(1));
                Assert.That(hidden == null, Is.True, "the hidden stray");
                Assert.That(owned != null && other != null, Is.True, "owned, and not one of the designer's names");
            }
            finally
            {
                if (stray != null) Object.DestroyImmediate(stray);
                if (hidden != null) Object.DestroyImmediate(hidden);
                DesignerTemporaryObjects.Destroy(owned);
                if (other != null) Object.DestroyImmediate(other);
            }
            LogAssert.Expect(LogType.Warning, new Regex("removed 'Clothes Designer Cloth'"));
            LogAssert.Expect(LogType.Warning, new Regex(@"removed 'Clothes Designer Try-On \(temporary\)'"));
        }

        [Test]
        public void Panel_TakesTheSlotsPanelAndTheViewOptionsFromTheStage()
        {
            var workflow = ClothesDesignerWorkflow.Instance;
            Assert.That(workflow.HidesSlotsPanel, Is.True, "the designer edits no slot: it has its own Show ticks");
            Assert.That(workflow.DrawsViewOptions, Is.True, "the view options are in the designer's View section");
        }

        [Test]
        public void ShowTicks_OneRowForTheTilesOfABody_NamedWithoutTheSharedPrefix()
        {
            var made = new List<Object>();
            try
            {
                var slots = new List<SlotData>();
                foreach (string name in new[]
                {
                    "UMA30_Body_UDIM1001_baked_Human Male 3.0", "UMA30_Body_UDIM1003_baked_Human Male 3.0", "UMA30_Body_UDIM1002_baked_Human Male 3.0",
                    "UMA30_Eyelashes", "UMA30_Eyes", "UMA30_InnerMouth", "UMA30_Empty", "UMA30_Utility"
                })
                {
                    var asset = ScriptableObject.CreateInstance<SlotDataAsset>();
                    made.Add(asset);
                    asset.name = name;
                    asset.meshData = new UMAMeshData { vertexCount = name.EndsWith("Empty") ? 0 : 3, vertices = new Vector3[3] };
                    asset.isClippingPlane = name.EndsWith("Utility");
                    slots.Add(new SlotData(asset));
                }
                slots.Add(null);
                List<ClothesDesignerWorkflow.ShowGroup> groups = ClothesDesignerWorkflow.BuildShowGroups(slots);
                var labels = new List<string>();
                foreach (ClothesDesignerWorkflow.ShowGroup g in groups) labels.Add(g.label);
                Assert.That(labels, Is.EqualTo(new[] { "Body", "Eyelashes", "Eyes", "Inner Mouth" }), "slots without a mesh and utility slots have nothing to show");
                Assert.That(groups[0].slotNames, Has.Count.EqualTo(3), "the tiles of the body are shown and hidden together");
                Assert.That(groups[0].slotNames, Has.Member("UMA30_Body_UDIM1002_baked_Human Male 3.0"));

                // Names that share no prefix are kept whole.
                slots.RemoveAt(slots.Count - 1);
                var shirt = ScriptableObject.CreateInstance<SlotDataAsset>();
                made.Add(shirt);
                shirt.name = "Shirt_Long";
                shirt.meshData = new UMAMeshData { vertexCount = 3, vertices = new Vector3[3] };
                slots.Add(new SlotData(shirt));
                labels.Clear();
                foreach (ClothesDesignerWorkflow.ShowGroup g in ClothesDesignerWorkflow.BuildShowGroups(slots)) labels.Add(g.label);
                Assert.That(labels, Has.Member("Shirt Long"));
                Assert.That(labels, Has.Member("UMA30 Body"));
                Assert.That(ClothesDesignerWorkflow.BuildShowGroups(null), Is.Empty);
            }
            finally
            {
                foreach (Object o in made) Object.DestroyImmediate(o);
            }
        }

        [Test]
        public void FrameButtons_BoxEachPartOfTheBody_FromItsJoints()
        {
            var body = new Bounds(new Vector3(0f, 0.87f, 0f), new Vector3(1.3f, 1.74f, 0.3f));
            var m = new BodyLandmarks
            {
                valid = true, limbs = true, neckY = 1.47f, headTopY = 1.73f, crotchY = 0.82f,
                headCenter = new Vector2(0f, -0.02f), headHalf = new Vector2(0.08f, 0.11f),
                leftShoulder = new Vector3(-0.15f, 1.41f, -0.05f), rightShoulder = new Vector3(0.15f, 1.41f, -0.05f),
                leftWrist = new Vector3(-0.51f, 1.07f, -0.06f), rightWrist = new Vector3(0.51f, 1.07f, -0.06f),
                leftHip = new Vector3(-0.10f, 0.93f, -0.03f), rightHip = new Vector3(0.10f, 0.93f, -0.03f),
                leftAnkle = new Vector3(-0.19f, 0.09f, -0.05f), rightAnkle = new Vector3(0.19f, 0.09f, -0.05f),
                armRadius = 0.066f, legRadius = 0.09f
            };
            Assert.That(ClothesDesignerWorkflow.TryBodyPartBounds(body, m, 1, out Bounds head), Is.True);
            Assert.That(head.min.y, Is.EqualTo(1.47f).Within(1e-4f));
            Assert.That(head.max.y, Is.EqualTo(1.73f).Within(1e-4f));
            Assert.That(head.size.x, Is.EqualTo(0.16f).Within(1e-4f));
            Assert.That(ClothesDesignerWorkflow.TryBodyPartBounds(body, m, 2, out Bounds torso), Is.True);
            Assert.That(torso.min.y, Is.LessThan(0.82f));
            Assert.That(torso.max.y, Is.GreaterThan(1.47f).And.LessThan(1.55f), "the torso stops at the neck");
            Assert.That(ClothesDesignerWorkflow.TryBodyPartBounds(body, m, 3, out Bounds arms), Is.True);
            Assert.That(arms.min.x, Is.LessThan(-0.6f), "the hands reach on past the wrists");
            Assert.That(arms.max.x, Is.GreaterThan(0.6f));
            Assert.That(arms.min.y, Is.GreaterThan(0.6f), "the arms leave the legs out");
            Assert.That(ClothesDesignerWorkflow.TryBodyPartBounds(body, m, 4, out Bounds legs), Is.True);
            Assert.That(legs.min.y, Is.EqualTo(0f).Within(1e-4f), "down to the soles");
            Assert.That(legs.max.y, Is.EqualTo(0.93f).Within(1e-4f));
            Assert.That(ClothesDesignerWorkflow.TryBodyPartBounds(body, m, 5, out _), Is.False);
            m.limbs = false;
            Assert.That(ClothesDesignerWorkflow.TryBodyPartBounds(body, m, 1, out Bounds whole), Is.False, "without joints only the whole body can be framed");
            Assert.That(whole, Is.EqualTo(body));
            Assert.That(ClothesDesignerWorkflow.TryBodyPartBounds(body, null, 1, out _), Is.False);
        }
    }
}
#endif
