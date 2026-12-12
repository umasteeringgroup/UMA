using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Overlays that reach a slot through a wildcard or placeholder slot take their recipe's layer in the wardrobe,
    /// so a Face recipe's skin does not cover the Hair and Beard recipes' overlays.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class SlotOverlayRecipeOrderTests
    {
        private readonly List<Object> created = new();
        // Merge order as the avatar records it: Face, then Hair, then Beard.
        private static readonly Dictionary<string, int> Order = new() { { "Face", 0 }, { "Hair", 1 }, { "Beard", 2 } };

        [TearDown]
        public void TearDown()
        {
            foreach (Object item in created) Object.DestroyImmediate(item);
            created.Clear();
        }

        [Test]
        public void EarlierRecipeGoesBelowLaterRecipes()
        {
            SlotData head = Head("Skin:", "HairOverlay:Hair", "BeardOverlay:Beard");
            head.InsertOverlaysInRecipeOrder(Overlays("FaceSkin:Face"), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "FaceSkin", "HairOverlay", "BeardOverlay" }));
        }

        [Test]
        public void RecipeBetweenTwoOthersGoesBetweenThem()
        {
            SlotData head = Head("Skin:", "FaceSkin:Face", "BeardOverlay:Beard");
            head.InsertOverlaysInRecipeOrder(Overlays("HairOverlay:Hair"), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "FaceSkin", "HairOverlay", "BeardOverlay" }));
        }

        [Test]
        public void LastRecipeStaysOnTop()
        {
            SlotData head = Head("Skin:", "FaceSkin:Face", "HairOverlay:Hair");
            head.InsertOverlaysInRecipeOrder(Overlays("BeardOverlay:Beard"), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "FaceSkin", "HairOverlay", "BeardOverlay" }));
        }

        [Test]
        public void NothingGoesBelowTheBaseOverlay()
        {
            // A base overlay that happens to carry a later recipe's name is still the base.
            SlotData head = Head("Skin:Beard", "HairOverlay:Hair");
            head.InsertOverlaysInRecipeOrder(Overlays("FaceSkin:Face"), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "FaceSkin", "HairOverlay" }));
        }

        [Test]
        public void BaseRecipeOverlaysStayBelow()
        {
            SlotData head = Head("Skin:", "CapShadow:", "HairOverlay:Hair");
            head.InsertOverlaysInRecipeOrder(Overlays("FaceSkin:Face"), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "CapShadow", "FaceSkin", "HairOverlay" }));
        }

        [Test]
        public void OverlaysOfOneRecipeKeepTheirOrder()
        {
            SlotData head = Head("Skin:", "HairOverlay:Hair");
            head.InsertOverlaysInRecipeOrder(Overlays("FaceSkin:Face", "Freckles:Face"), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "FaceSkin", "Freckles", "HairOverlay" }));
        }

        [Test]
        public void UnknownRecipeGoesOnTopAsBefore()
        {
            SlotData head = Head("Skin:", "HairOverlay:Hair");
            head.InsertOverlaysInRecipeOrder(Overlays("Decal:SomethingElse"), Order);
            head.InsertOverlaysInRecipeOrder(Overlays("Loose:"), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "HairOverlay", "Decal", "Loose" }));
        }

        [Test]
        public void WithoutAnOrderOverlaysGoOnTop()
        {
            SlotData head = Head("Skin:", "HairOverlay:Hair");
            head.InsertOverlaysInRecipeOrder(Overlays("FaceSkin:Face"), null);
            head.InsertOverlaysInRecipeOrder(Overlays("More:Face"), new Dictionary<string, int>());
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "HairOverlay", "FaceSkin", "More" }));
        }

        [Test]
        public void EmptyAdditionChangesNothing()
        {
            SlotData head = Head("Skin:", "HairOverlay:Hair");
            head.InsertOverlaysInRecipeOrder(null, Order);
            head.InsertOverlaysInRecipeOrder(new List<OverlayData>(), Order);
            Assert.That(Names(head), Is.EqualTo(new[] { "Skin", "HairOverlay" }));
        }

        private SlotData Head(params string[] overlays)
        {
            var slot = new SlotData();
            slot.SetOverlayList(Overlays(overlays));
            return slot;
        }

        // "OverlayName:RecipeName"; an empty recipe name is an overlay that was not merged from a wardrobe recipe.
        private List<OverlayData> Overlays(params string[] specs)
        {
            var list = new List<OverlayData>();
            foreach (string spec in specs)
            {
                string[] parts = spec.Split(':');
                var asset = ScriptableObject.CreateInstance<OverlayDataAsset>();
                asset.name = parts[0];
                asset._oldOverlayName = parts[0];
                created.Add(asset);
                list.Add(new OverlayData(asset) { mergedFromRecipe = parts[1].Length == 0 ? null : parts[1] });
            }
            return list;
        }

        private static string[] Names(SlotData slot) => slot.GetOverlayList().Select(overlay => overlay.overlayName).ToArray();
    }
}
