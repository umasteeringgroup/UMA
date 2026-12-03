using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>The overlay positioner turns a rect in pixels into UV coordinates when it has a base overlay to measure against.</summary>
    public sealed class OverlayPositionerUvConversionTests
    {
        private Texture2D baseTexture, overlayTexture;

        [SetUp]
        public void SetUp()
        {
            baseTexture = new Texture2D(1024, 2048);
            overlayTexture = new Texture2D(256, 256);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(baseTexture);
            Object.DestroyImmediate(overlayTexture);
        }

        [Test]
        public void PixelRectBecomesUvOnTheBase()
        {
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(256, 512, 512, 1024), baseTexture, overlayTexture, out Rect uv), Is.True);
            Assert.That(uv, Is.EqualTo(new Rect(.25f, .25f, .5f, .5f)));
            Assert.That(OverlayEditor.RectLooksLikeUv(uv), Is.True);
        }

        [Test]
        public void ConvertedRectCoversTheSamePixelsOfTheBase()
        {
            var pixels = new Rect(100, 300, 333, 777);
            Assert.That(OverlayEditor.TryConvertRectToUv(pixels, baseTexture, overlayTexture, out Rect uv), Is.True);
            // The generator scales a UV rect by the base texture's size.
            var back = new Rect(uv.x * baseTexture.width, uv.y * baseTexture.height, uv.width * baseTexture.width, uv.height * baseTexture.height);
            Assert.That(back.x, Is.EqualTo(pixels.x).Within(.01f));
            Assert.That(back.y, Is.EqualTo(pixels.y).Within(.01f));
            Assert.That(back.width, Is.EqualTo(pixels.width).Within(.01f));
            Assert.That(back.height, Is.EqualTo(pixels.height).Within(.01f));
        }

        [Test]
        public void RectFillingTheWholeBaseConverts()
        {
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(0, 0, 1024, 2048), baseTexture, overlayTexture, out Rect uv), Is.True);
            Assert.That(uv, Is.EqualTo(new Rect(0, 0, 1, 1)));
        }

        [Test]
        public void UvRectIsLeftAsItIs()
        {
            var rect = new Rect(.1f, .2f, .3f, .4f);
            Assert.That(OverlayEditor.TryConvertRectToUv(rect, baseTexture, overlayTexture, out Rect uv), Is.False);
            Assert.That(uv, Is.EqualTo(rect));
        }

        [Test]
        public void EmptyRectIsLeftAsItIs()
        {
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(0, 0, 0, 0), baseTexture, overlayTexture, out _), Is.False);
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(40, 40, 0, 200), baseTexture, overlayTexture, out _), Is.False);
        }

        [Test]
        public void NothingConvertsWithoutABaseOverlay()
        {
            var rect = new Rect(256, 512, 512, 1024);
            Assert.That(OverlayEditor.TryConvertRectToUv(rect, null, overlayTexture, out Rect uv), Is.False);
            Assert.That(uv, Is.EqualTo(rect));
            Assert.That(OverlayEditor.TryConvertRectToUv(rect, 0f, 0f, out _), Is.False);
        }

        [Test]
        public void TheOverlaysOwnTextureIsNotABase()
        {
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(10, 10, 100, 100), overlayTexture, overlayTexture, out _), Is.False);
        }

        [Test]
        public void RectThatDoesNotFitTheBaseStaysInPixels()
        {
            // Wider than the base, or hanging off its edge: as UV it would be read as pixels again, or clipped.
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(0, 0, 2048, 1024), baseTexture, overlayTexture, out _), Is.False);
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(900, 100, 256, 256), baseTexture, overlayTexture, out _), Is.False);
            Assert.That(OverlayEditor.TryConvertRectToUv(new Rect(-50, 100, 256, 256), baseTexture, overlayTexture, out _), Is.False);
        }
    }
}
