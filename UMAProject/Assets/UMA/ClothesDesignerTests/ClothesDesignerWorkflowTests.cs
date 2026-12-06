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
    }
}
#endif
