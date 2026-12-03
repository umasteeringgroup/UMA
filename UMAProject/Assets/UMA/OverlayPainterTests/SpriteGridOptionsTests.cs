#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

namespace UMA.TexturePaint.Editor.Tests
{
    public sealed class SpriteGridOptionsTests
    {
        [Test]
        public void GridRectsUseInsetAndTopLeftNamingOrder()
        {
            RectInt[] rects = SpriteGridProcessor.BuildSpriteRects(8, 8, 2, 2, 1);

            Assert.That(rects, Has.Length.EqualTo(4));
            Assert.That(rects[0], Is.EqualTo(new RectInt(1, 5, 2, 2)));
            Assert.That(rects[1], Is.EqualTo(new RectInt(5, 5, 2, 2)));
            Assert.That(rects[2], Is.EqualTo(new RectInt(1, 1, 2, 2)));
            Assert.That(rects[3], Is.EqualTo(new RectInt(5, 1, 2, 2)));
        }

        [Test]
        public void IndividualSpriteInsetsAndOffsetsAdjustEveryRectangleEdge()
        {
            var settings = new[]
            {
                new SpriteGridOptions(2, 1, 1, false, false,
                    horizontalOffset: 1, verticalOffset: 0,
                    insetX1: 1, insetY1: 1, insetX2: 2, insetY2: 1),
                new SpriteGridOptions(2, 1, 1, false, false,
                    horizontalOffset: -1, verticalOffset: 0,
                    insetX1: 2, insetY1: 0, insetX2: 1, insetY2: 2)
            };

            RectInt[] rects = SpriteGridProcessor.BuildSpriteRects(20, 10, 2, 1, 1, settings);

            Assert.That(rects[0], Is.EqualTo(new RectInt(2, 1, 7, 8)));
            Assert.That(rects[1], Is.EqualTo(new RectInt(11, 0, 7, 8)));
        }

        [Test]
        public void IndividualProcessingProfileOnlyChangesItsOwnSprite()
        {
            const int width = 8;
            const int height = 4;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int tileX = x % 4;
                byte value = (byte)(20 + tileX * 60);
                pixels[y * width + x] = new Color32(value, value, value, 255);
            }
            var rects = new[]
            {
                new RectInt(0, 0, 4, height),
                new RectInt(4, 0, 4, height)
            };
            var settings = new[]
            {
                new SpriteGridOptions(2, 1, 0, true, false),
                new SpriteGridOptions(2, 1, 0, false, false)
            };

            SpriteGridProcessor.ApplyTileFixes(pixels, width, rects, settings);

            Assert.That(pixels[2 * width], Is.EqualTo(pixels[2 * width + 3]));
            Assert.That(pixels[2 * width + 4], Is.Not.EqualTo(pixels[2 * width + 7]));
        }

        [Test]
        public void LegacySpriteAreasCanBeCopiedIntoEditableProfiles()
        {
            var sourceRects = new[]
            {
                new RectInt(2, 1, 7, 8),
                new RectInt(11, 0, 7, 8)
            };

            bool copied = SpriteGridProcessor.TryBuildConfigurationFromRects(
                20, 10, sourceRects, 2, 1, out SpriteGridSavedConfiguration configuration);

            Assert.That(copied, Is.True);
            var options = new SpriteGridOptions[configuration.spriteSettings.Count];
            for (int i = 0; i < options.Length; i++)
                options[i] = configuration.spriteSettings[i].ToOptions(
                    configuration.columns, configuration.rows, configuration.inset);
            RectInt[] rebuilt = SpriteGridProcessor.BuildSpriteRects(20, 10,
                configuration.columns, configuration.rows, configuration.inset, options);

            Assert.That(configuration.editSpritesIndividually, Is.True);
            Assert.That(rebuilt, Is.EqualTo(sourceRects));
        }

        [Test]
        public void LegacySpriteCopyInfersGridWhenCurrentGridHasSameCountButWrongShape()
        {
            RectInt[] sourceRects = SpriteGridProcessor.BuildSpriteRects(80, 20, 8, 2, 1);

            bool copied = SpriteGridProcessor.TryBuildConfigurationFromRects(
                80, 20, sourceRects, 4, 4, out SpriteGridSavedConfiguration configuration);

            Assert.That(copied, Is.True);
            Assert.That(configuration.columns, Is.EqualTo(8));
            Assert.That(configuration.rows, Is.EqualTo(2));
        }

        [Test]
        public void SeamlessFixMatchesOppositeEdgesWithoutTouchingInsetPixels()
        {
            const int width = 8;
            var pixels = new Color32[width * width];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(3, 7, 11, 13);
            RectInt tile = new RectInt(1, 1, 6, 6);
            for (int y = tile.yMin; y < tile.yMax; y++)
            for (int x = tile.xMin; x < tile.xMax; x++)
                pixels[y * width + x] = new Color32((byte)(x * 25), (byte)(y * 25), 90, 255);

            SpriteGridProcessor.MakeSeamlesslyTileable(pixels, width, tile);

            for (int y = tile.yMin; y < tile.yMax; y++)
                Assert.That(pixels[y * width + tile.xMin],
                    Is.EqualTo(pixels[y * width + tile.xMax - 1]));
            for (int x = tile.xMin; x < tile.xMax; x++)
                Assert.That(pixels[tile.yMin * width + x],
                    Is.EqualTo(pixels[(tile.yMax - 1) * width + x]));
            Assert.That(pixels[0], Is.EqualTo(new Color32(3, 7, 11, 13)));
        }

        [Test]
        public void SeamBlendAreaLimitsHowFarCorrectionReachesFromEdges()
        {
            const int width = 20;
            const int height = 8;
            var original = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                byte value = (byte)(10 + x * 10);
                original[y * width + x] = new Color32(value, value, value, 255);
            }
            var narrow = (Color32[])original.Clone();
            var wide = (Color32[])original.Clone();
            var rects = new[] { new RectInt(0, 0, width, height) };

            SpriteGridProcessor.ApplyTileFixes(narrow, width, rects,
                new SpriteGridOptions(1, 1, 0, true, false, seamBlendFraction: 0.1f));
            SpriteGridProcessor.ApplyTileFixes(wide, width, rects,
                new SpriteGridOptions(1, 1, 0, true, false, seamBlendFraction: 0.25f));

            int row = height / 2 * width;
            Assert.That(narrow[row], Is.Not.EqualTo(original[row]));
            Assert.That(narrow[row + 2], Is.EqualTo(original[row + 2]));
            Assert.That(wide[row + 2], Is.Not.EqualTo(original[row + 2]));
            Assert.That(SpriteGridProcessor.CalculateSeamBlendPixels(width, 0.1f), Is.EqualTo(2));
            Assert.That(SpriteGridProcessor.CalculateSeamBlendPixels(width, 0.25f), Is.EqualTo(5));
        }

        [Test]
        public void BrightnessFixRemovesPlanarGradientAndPreservesAlpha()
        {
            const int width = 8;
            var pixels = new Color32[width * width];
            for (int y = 0; y < width; y++)
            for (int x = 0; x < width; x++)
            {
                byte value = (byte)(40 + x * 20 + y * 5);
                pixels[y * width + x] = new Color32(value, value, value, 173);
            }

            SpriteGridProcessor.RemoveBrightnessGradient(pixels, width, new RectInt(0, 0, width, width));

            int left = 0;
            int right = 0;
            for (int y = 0; y < width; y++)
            {
                left += pixels[y * width].r;
                right += pixels[y * width + width - 1].r;
                Assert.That(pixels[y * width].a, Is.EqualTo(173));
            }
            Assert.That(Mathf.Abs(right - left), Is.LessThanOrEqualTo(8));
        }

        [Test]
        public void TileNormalizationMovesEveryTileToTheGlobalMean()
        {
            const int width = 16;
            const int height = 8;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = Gray(x < width / 2 ? 0.2f : 0.8f);
            var rects = new[]
            {
                new RectInt(0, 0, width / 2, height),
                new RectInt(width / 2, 0, width / 2, height)
            };

            SpriteGridProcessor.ApplyTileFixes(pixels, width, rects,
                new SpriteGridOptions(2, 1, 0, false, false, normalizationStrength: 1f));

            float left = RegionMean(pixels, width, 0, 0, width / 2, height);
            float right = RegionMean(pixels, width, width / 2, 0, width, height);
            Assert.That(left, Is.EqualTo(right).Within(1f / 255f));
            Assert.That(left, Is.EqualTo(0.5f).Within(1f / 255f));
        }

        [Test]
        public void PoissonBlendMatchesOppositeEdgesAndRetainsInteriorDetail()
        {
            const int size = 24;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = x / (float)(size - 1);
                float detail = ((x / 3 + y / 3) & 1) == 0 ? 0.08f : -0.08f;
                pixels[y * size + x] = Gray(0.2f + nx * 0.55f + detail);
            }

            Process(pixels, size, new SpriteGridOptions(1, 1, 0, false, false,
                poissonSeamlessBlend: true));

            for (int y = 0; y < size; y++)
                Assert.That(pixels[y * size].r, Is.EqualTo(pixels[y * size + size - 1].r));
            for (int x = 0; x < size; x++)
                Assert.That(pixels[x].r, Is.EqualTo(pixels[(size - 1) * size + x].r));
            Assert.That(LuminanceRange(pixels), Is.GreaterThan(0.1f));
        }

        private static void Process(Color32[] pixels, int width, SpriteGridOptions options)
        {
            int height = pixels.Length / width;
            SpriteGridProcessor.ApplyTileFixes(pixels, width,
                new[] { new RectInt(0, 0, width, height) }, options);
        }

        private static Color32 Gray(float value, byte alpha = 255)
        {
            byte channel = (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
            return new Color32(channel, channel, channel, alpha);
        }

        private static float LuminanceRange(Color32[] pixels)
        {
            byte minimum = 255;
            byte maximum = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                minimum = System.Math.Min(minimum, pixels[i].r);
                maximum = System.Math.Max(maximum, pixels[i].r);
            }
            return (maximum - minimum) / 255f;
        }

        private static float RegionMean(Color32[] pixels, int width,
            int xMin, int yMin, int xMax, int yMax)
        {
            float sum = 0f;
            int count = 0;
            for (int y = yMin; y < yMax; y++)
            for (int x = xMin; x < xMax; x++)
            {
                sum += pixels[y * width + x].r / 255f;
                count++;
            }
            return sum / count;
        }
    }
}
#endif
