using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// A shared color applies its multiplier and its shader parameters. A material that takes the color from a
    /// parameter skips the multiplier, but only for a color that sets a color parameter its shader has.
    /// </summary>
    public sealed class ColorMultiplierAndParameterTests
    {
        private readonly List<Object> created = new();
        private static readonly Color Brown = new Color(.4f, .25f, .1f, 1f);

        [TearDown]
        public void TearDown()
        {
            foreach (Object item in created) Object.DestroyImmediate(item);
            created.Clear();
        }

        // --- the material rule ------------------------------------------------------------------------

        [Test]
        public void OrdinaryMaterialAppliesBoth()
        {
            UMAMaterial lit = Material("Universal Render Pipeline/Lit", false);
            OverlayData overlay = Overlay(HairColor(Brown));
            Assert.That(lit.TakesColorFromParameters(overlay.colorData), Is.False);
            Assert.That(overlay.GetMergeChannelMask(lit)[0], Is.EqualTo(Brown), "By default the multiplier tints the texture as well as the parameters being set.");
        }

        [Test]
        public void ParameterMaterialSkipsTheMultiplierWhenTheColorSetsItsParameter()
        {
            UMAMaterial hair = Material("Universal Render Pipeline/Lit", true);
            OverlayData overlay = Overlay(HairColor(new Color(.4f, .25f, .1f, .5f)));
            Assert.That(hair.TakesColorFromParameters(overlay.colorData), Is.True);
            Color[] mask = overlay.GetMergeChannelMask(hair);
            Assert.That(mask[0], Is.EqualTo(new Color(1f, 1f, 1f, .5f)), "The color is left to the parameter; the multiplier's alpha still applies.");
            Assert.That(mask[1], Is.EqualTo(Color.gray), "Other channels keep their multiplier.");
            Assert.That(overlay.colorData.channelMask[0], Is.EqualTo(new Color(.4f, .25f, .1f, .5f)), "The shared color itself is not changed.");
        }

        [Test]
        public void ParameterMaterialStillUsesAMultiplierOnlyColor()
        {
            // An older color without parameters: the hair must not come out uncolored.
            UMAMaterial hair = Material("Universal Render Pipeline/Lit", true);
            var color = new OverlayColorData(2);
            color.channelMask[0] = Brown;
            OverlayData overlay = Overlay(color);
            Assert.That(hair.TakesColorFromParameters(color), Is.False);
            Assert.That(overlay.GetMergeChannelMask(hair)[0], Is.EqualTo(Brown));
        }

        [Test]
        public void ParameterTheShaderDoesNotHaveDoesNotCount()
        {
            UMAMaterial hair = Material("Universal Render Pipeline/Lit", true);
            var color = new OverlayColorData(2);
            color.channelMask[0] = Brown;
            color.SetColorProperty("_NoSuchColor", Color.red);
            Assert.That(hair.TakesColorFromParameters(color), Is.False);
            Assert.That(Overlay(color).GetMergeChannelMask(hair)[0], Is.EqualTo(Brown));
        }

        [Test]
        public void FloatParameterDoesNotCount()
        {
            UMAMaterial hair = Material("Universal Render Pipeline/Lit", true);
            var color = new OverlayColorData(2);
            color.channelMask[0] = Brown;
            color.SetFloatProperty("_Smoothness", .3f);
            Assert.That(hair.TakesColorFromParameters(color), Is.False);
        }

        [Test]
        public void WhiteMultiplierIsReturnedAsItIs()
        {
            UMAMaterial hair = Material("Universal Render Pipeline/Lit", true);
            OverlayData overlay = Overlay(HairColor(Color.white));
            Assert.That(overlay.GetMergeChannelMask(hair), Is.SameAs(overlay.colorData.channelMask));
        }

        [Test]
        public void NoMaterialMeansTheColorsOwnMultiplier()
        {
            OverlayData overlay = Overlay(HairColor(Brown));
            Assert.That(overlay.GetMergeChannelMask(null), Is.SameAs(overlay.colorData.channelMask));
        }

        // --- giving a parameter color its multiplier -----------------------------------------------------

        [Test]
        public void FillTakesTheDisplayColorAndKeepsAlpha()
        {
            OverlayColorData color = HairColor(new Color(1f, 1f, 1f, .7f));
            color.displayColor = new Color(.3f, .2f, .1f, 1f);
            Assert.That(color.FillMultiplierFromDisplayColor(), Is.True);
            Assert.That(color.channelMask[0], Is.EqualTo(new Color(.3f, .2f, .1f, .7f)));
            Assert.That(color.channelMask[1], Is.EqualTo(Color.gray));
        }

        [Test]
        public void FillFallsBackToTheBaseColorParameter()
        {
            OverlayColorData color = HairColor(Color.white);
            color.displayColor = Color.white; // not set
            Assert.That(color.FillMultiplierFromDisplayColor(), Is.True);
            Assert.That(color.channelMask[0], Is.EqualTo(new Color(.5f, .3f, .2f, 1f)), "_BaseColor of the test color.");
            color = HairColor(Color.white);
            color.displayColor = new Color(0, 0, 0, 0); // never set
            Assert.That(color.FillMultiplierFromDisplayColor(), Is.True);
        }

        [Test]
        public void FillLeavesOtherColorsAlone()
        {
            OverlayColorData tinted = HairColor(Brown);
            tinted.displayColor = Color.red;
            Assert.That(tinted.FillMultiplierFromDisplayColor(), Is.False, "It already has a multiplier.");
            Assert.That(tinted.channelMask[0], Is.EqualTo(Brown));

            var plain = new OverlayColorData(2) { displayColor = Color.red };
            Assert.That(plain.FillMultiplierFromDisplayColor(), Is.False, "No color parameter: white is what its author chose.");
            Assert.That(plain.channelMask[0], Is.EqualTo(Color.white));
            Assert.That(plain.HasProperties, Is.False, "Looking for _BaseColor must not add it.");
        }

        [Test]
        public void FillTableChangesOnlyParameterColorsWithWhiteMultipliers()
        {
            var table = ScriptableObject.CreateInstance<SharedColorTable>();
            created.Add(table);
            OverlayColorData a = HairColor(Color.white); a.displayColor = Color.red;
            OverlayColorData b = HairColor(Brown); b.displayColor = Color.red;
            var c = new OverlayColorData(2) { displayColor = Color.red };
            table.colors = new[] { a, b, c };
            Assert.That(UMAColorTintTools.FillTable(table), Is.EqualTo(1));
            Assert.That(a.channelMask[0], Is.EqualTo(Color.red));
            Assert.That(b.channelMask[0], Is.EqualTo(Brown));
            Assert.That(c.channelMask[0], Is.EqualTo(Color.white));
            Assert.That(UMAColorTintTools.FillTable(table), Is.Zero, "A second run finds nothing left to do.");
        }

        // --- the report ---------------------------------------------------------------------------------

        [Test]
        public void ReportTellsUntintedFromTintedTwice()
        {
            UMAMaterial skin = Material("Sprites/Default", false);   // no _BaseColor
            UMAMaterial lit = Material("Universal Render Pipeline/Lit", false);
            UMAMaterial hair = Material("Universal Render Pipeline/Lit", true);

            Assert.That(UMAColorTintTools.TryClassify(HairColor(Color.white), skin, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo(UMAColorTintTools.TintProblemKind.Untinted));
            Assert.That(UMAColorTintTools.TryClassify(HairColor(Color.white), lit, out _), Is.False, "The parameter colors it.");

            Assert.That(UMAColorTintTools.TryClassify(HairColor(Brown), skin, out _), Is.False, "The multiplier colors it.");
            Assert.That(UMAColorTintTools.TryClassify(HairColor(Brown), lit, out kind), Is.True);
            Assert.That(kind, Is.EqualTo(UMAColorTintTools.TintProblemKind.TintedTwice));
            Assert.That(UMAColorTintTools.TryClassify(HairColor(Brown), hair, out _), Is.False, "The material skips the multiplier.");

            var plain = new OverlayColorData(2);
            Assert.That(UMAColorTintTools.TryClassify(plain, skin, out _), Is.False, "An ordinary multiplier color is never a problem.");
        }

        private static OverlayColorData HairColor(Color multiplier)
        {
            var color = new OverlayColorData(2);
            color.channelMask[0] = multiplier;
            color.channelMask[1] = Color.gray;
            color.SetColorProperty("_BaseColor", new Color(.5f, .3f, .2f, 1f));
            color.SetFloatProperty("_Smoothness", .4f);
            return color;
        }

        private UMAMaterial Material(string shaderName, bool parametersReplaceMultiplier)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) Assert.Ignore("Shader " + shaderName + " is not in this project.");
            var unityMaterial = new Material(shader);
            var material = ScriptableObject.CreateInstance<UMAMaterial>();
            material.material = unityMaterial;
            material.parametersReplaceColorMultiplier = parametersReplaceMultiplier;
            created.Add(unityMaterial);
            created.Add(material);
            return material;
        }

        private OverlayData Overlay(OverlayColorData color)
        {
            var asset = ScriptableObject.CreateInstance<OverlayDataAsset>();
            asset._oldOverlayName = "Overlay";
            created.Add(asset);
            return new OverlayData(asset) { colorData = color };
        }
    }
}
