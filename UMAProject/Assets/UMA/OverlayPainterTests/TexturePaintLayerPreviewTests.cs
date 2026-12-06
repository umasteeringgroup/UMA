#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UMA.TexturePaint.Editor.Tests
{
    public sealed class TexturePaintLayerPreviewTests
    {
        [Test]
        public void DraftSelectionFollowsLayerAndMaskContext()
        {
            var layer = new TexturePaintLayer { kind = TexturePaintLayerKind.Plugin, pluginId = "generator" };
            Assert.That(TexturePaintStageWindow.LayerPreviewKind(layer, false, false), Is.EqualTo(TexturePaintLayerPreviewKind.Plugin));
            Assert.That(TexturePaintStageWindow.LayerPreviewKind(layer, true, false), Is.EqualTo(TexturePaintLayerPreviewKind.CachedLayer));
            layer.layerMask = new TexturePaintLayerMask { pluginId = "mask-generator" };
            Assert.That(TexturePaintStageWindow.LayerPreviewKind(layer, true, false), Is.EqualTo(TexturePaintLayerPreviewKind.MaskPlugin));
            Assert.That(TexturePaintStageWindow.LayerPreviewKind(layer, false, true), Is.EqualTo(TexturePaintLayerPreviewKind.Brush));
            Assert.That(TexturePaintStageWindow.LayerPreviewKind(layer, true, true), Is.EqualTo(TexturePaintLayerPreviewKind.MaskPlugin));
        }

        [TestCase(false)]
        public void GarmentPathsUseDraftSettingsWithoutChangingTheLayer(bool hem)
        {
            var layer = new TexturePaintLayer { kind = TexturePaintLayerKind.Spline, splineSettings = new TexturePaintSplineSettings() };
            if (hem) layer.splineSettings.hemSeam = new TexturePaintHemSeamSettings { enabled = true };
            else layer.splineSettings.garment = new TexturePaintGarmentSettings { enabled = true };
            string before = JsonUtility.ToJson(layer.splineSettings);
            Assert.That(TexturePaintStageWindow.LayerPreviewKind(layer, false, false), Is.EqualTo(TexturePaintLayerPreviewKind.GarmentPath));
            Assert.That(TexturePaintStageWindow.LayerPreviewKind(layer, true, false), Is.EqualTo(TexturePaintLayerPreviewKind.CachedLayer));
            Assert.That(JsonUtility.ToJson(layer.splineSettings), Is.EqualTo(before));
        }

        [TestCase(TexturePaintChannel.Albedo)]
        public void CachedLayerReadbackPreservesWorkingPixelsAndActiveTarget(TexturePaintChannel channel)
        {
            var color = new Color(.21404114f, .07323896f, .01002283f, .65f);
            using var source = new EditableTextureTarget("Preview readback test", 16, 32, RenderTextureFormat.ARGBFloat, null, color);
            var active = RenderTexture.active;
            var method = typeof(TexturePaintStageWindow).GetMethod("ReadLayerPreview", BindingFlags.Static | BindingFlags.NonPublic);
            var output = (Dictionary<TexturePaintChannel, Color[]>)method.Invoke(null,
                new object[] { new Dictionary<TexturePaintChannel, RenderTexture> { [channel] = source.Front } });
            Assert.That(output[channel], Has.Length.EqualTo(128 * 128));
            Assert.That(output[channel][128 * 64 + 64].r, Is.EqualTo(color.r).Within(.00001f));
            Assert.That(output[channel][128 * 64 + 64].a, Is.EqualTo(color.a).Within(.00001f));
            Assert.That(RenderTexture.active, Is.SameAs(active));
        }
    }
}
#endif
