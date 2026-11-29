#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace UMA.HairCards.Editor.Tests
{
    /// <summary>CPU strand atlas baker: deterministic, laid out without overlap, and every channel
    /// means what HairStrandAtlasBake says it means.</summary>
    [TestFixture]
    public sealed class HairStrandTextureBakerTests
    {
        private const int Width = 128, Height = 256, Padding = 4;

        private static HairStrandStrip Strip(string name, string tag, float width, float length, int strands,
            float rootCoverage, float tipCoverage, float thickness, int seed, float waves = 0f)
        {
            return new HairStrandStrip
            {
                name = name, tags = new[] { tag }, widthWeight = width, lengthFraction = length,
                strandCount = strands, clumpCount = Math.Max(1, strands / 20), clumping = .4f,
                rootCoverage = rootCoverage, tipCoverage = tipCoverage, lengthVariation = .3f,
                thickness = thickness, tipThinning = .6f, frizz = 0f, flyaways = 0f, seed = seed,
                waveAmplitude = waves, waveCount = waves > 0f ? 4f : 0f,
            };
        }

        private static HairStrandAtlasSettings Settings()
        {
            return new HairStrandAtlasSettings
            {
                width = Width, height = Height, padding = Padding, supersample = 2,
                strips = new List<HairStrandStrip>
                {
                    Strip("Dense", HairCardLayer.DenseTag, 1.5f, 1f, 260, .98f, .85f, 8f, 3),
                    Strip("Wispy", HairCardLayer.WispyTag, 1f, 1f, 18, .8f, .4f, 4f, 5),
                    Strip("Short A", "short", 1f, .4f, 80, .95f, .7f, 6f, 7),
                    Strip("Short B", "short", 1f, .35f, 40, .9f, .5f, 6f, 9),
                },
            };
        }

        private struct PixelRect { public int x, y, w, h; }

        private static PixelRect Pixels(Rect r, int width, int height) => new PixelRect
        {
            x = Mathf.RoundToInt(r.x * width), y = Mathf.RoundToInt(r.y * height),
            w = Mathf.RoundToInt(r.width * width), h = Mathf.RoundToInt(r.height * height),
        };

        private static float RowAlpha(HairStrandAtlasBake bake, PixelRect r, int row)
        {
            float sum = 0f;
            for (int x = r.x; x < r.x + r.w; x++) sum += bake.albedo[row * bake.width + x].a / 255f;
            return sum / r.w;
        }

        [Test]
        public void SameSettingsGiveIdenticalPixels()
        {
            HairStrandAtlasBake a = HairStrandTextureBaker.Bake(Settings());
            HairStrandAtlasBake b = HairStrandTextureBaker.Bake(Settings());
            Assert.That(a.width, Is.EqualTo(Width));
            Assert.That(a.height, Is.EqualTo(Height));
            Assert.That(a.albedo, Is.EqualTo(b.albedo));
            Assert.That(a.normal, Is.EqualTo(b.normal));
            Assert.That(a.occlusion, Is.EqualTo(b.occlusion));
            Assert.That(a.strandId, Is.EqualTo(b.strandId));
            Assert.That(a.flow, Is.EqualTo(b.flow));
            Assert.That(a.stripRects, Is.EqualTo(b.stripRects));

            HairStrandAtlasSettings other = Settings();
            other.strips[0].seed++;
            HairStrandAtlasBake c = HairStrandTextureBaker.Bake(other);
            Assert.That(c.albedo, Is.Not.EqualTo(a.albedo), "A different seed must draw different strands.");
        }

        [Test]
        public void LayoutRectsAreInsideNonOverlappingAndPadded()
        {
            HairStrandAtlasSettings settings = Settings();
            Rect[] rects = HairStrandTextureBaker.Layout(settings);
            Assert.That(rects.Length, Is.EqualTo(settings.strips.Count));
            Assert.That(HairStrandTextureBaker.Bake(settings).stripRects, Is.EqualTo(rects));
            var pixels = rects.Select(r => Pixels(r, Width, Height)).ToArray();
            for (int i = 0; i < rects.Length; i++)
            {
                PixelRect p = pixels[i];
                Assert.That(p.w, Is.GreaterThan(0)); Assert.That(p.h, Is.GreaterThan(0));
                Assert.That(p.x, Is.GreaterThanOrEqualTo(Padding), rects[i].ToString());
                Assert.That(p.y, Is.GreaterThanOrEqualTo(Padding), rects[i].ToString());
                Assert.That(p.x + p.w, Is.LessThanOrEqualTo(Width - Padding), rects[i].ToString());
                Assert.That(p.y + p.h, Is.LessThanOrEqualTo(Height - Padding), rects[i].ToString());
                for (int j = 0; j < i; j++)
                {
                    PixelRect q = pixels[j];
                    int gapX = Math.Max(q.x - (p.x + p.w), p.x - (q.x + q.w));
                    int gapY = Math.Max(q.y - (p.y + p.h), p.y - (q.y + q.h));
                    Assert.That(Math.Max(gapX, gapY), Is.GreaterThanOrEqualTo(Padding), "strips " + j + " and " + i);
                }
            }
            // Full-length strips run the whole height with their roots at the top.
            Assert.That(pixels[0].y + pixels[0].h, Is.EqualTo(Height - Padding));
            Assert.That(pixels[0].h, Is.EqualTo(Height - 2 * Padding));
            // The two short strips share one column, the first one on top.
            Assert.That(pixels[2].x, Is.EqualTo(pixels[3].x));
            Assert.That(pixels[2].y, Is.GreaterThan(pixels[3].y));
            Assert.That(pixels[2].y + pixels[2].h, Is.EqualTo(Height - Padding));
            // Wider weight gives a wider column.
            Assert.That(pixels[0].w, Is.GreaterThan(pixels[1].w));
        }

        [Test]
        public void DenseStripCoversRootsFarMoreThanWispy()
        {
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(Settings());
            PixelRect dense = Pixels(bake.stripRects[0], Width, Height);
            PixelRect wispy = Pixels(bake.stripRects[1], Width, Height);
            float denseRoot = 0f, wispyRoot = 0f;
            int rows = 10;
            for (int k = 1; k <= rows; k++)
            {
                denseRoot += RowAlpha(bake, dense, dense.y + dense.h - k) / rows;
                wispyRoot += RowAlpha(bake, wispy, wispy.y + wispy.h - k) / rows;
            }
            Assert.That(denseRoot, Is.GreaterThan(.8f), "dense strip should be nearly opaque at the root");
            Assert.That(denseRoot, Is.GreaterThan(wispyRoot * 1.5f), "dense " + denseRoot + " wispy " + wispyRoot);
            // Coverage thins toward the tip.
            float denseTip = RowAlpha(bake, dense, dense.y + dense.h / 10);
            Assert.That(denseTip, Is.LessThan(denseRoot));
        }

        [Test]
        public void AlphaIsZeroInPaddingAndAtStripSidesAndBottom()
        {
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(Settings());
            var pixels = bake.stripRects.Select(r => Pixels(r, Width, Height)).ToArray();
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                bool inside = pixels.Any(p => x >= p.x && x < p.x + p.w && y >= p.y && y < p.y + p.h);
                if (!inside) Assert.That(bake.albedo[y * Width + x].a, Is.EqualTo(0), "padding texel " + x + "," + y);
            }
            foreach (PixelRect p in pixels)
            {
                for (int y = p.y; y < p.y + p.h; y++)
                {
                    Assert.That(bake.albedo[y * Width + p.x].a, Is.EqualTo(0), "left edge row " + y);
                    Assert.That(bake.albedo[y * Width + p.x + p.w - 1].a, Is.EqualTo(0), "right edge row " + y);
                }
                for (int x = p.x; x < p.x + p.w; x++)
                    Assert.That(bake.albedo[p.y * Width + x].a, Is.EqualTo(0), "bottom edge column " + x);
            }
        }

        [Test]
        public void RootMapIsHighAtTopAndLowAtBottom()
        {
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(Settings());
            PixelRect p = Pixels(bake.stripRects[0], Width, Height);
            float top = MeanCovered(bake, p, p.y + p.h - p.h / 10, p.y + p.h, c => c.r, bake.strandId);
            float bottom = MeanCovered(bake, p, p.y, p.y + p.h / 4, c => c.r, bake.strandId);
            Assert.That(top, Is.GreaterThan(220f));
            Assert.That(bottom, Is.LessThan(110f));
            Assert.That(top, Is.GreaterThan(bottom + 100f));
        }

        private static float MeanCovered(HairStrandAtlasBake bake, PixelRect p, int rowMin, int rowMax,
            Func<Color32, float> channel, Color32[] map, byte minAlpha = 32)
        {
            float sum = 0f; int n = 0;
            for (int y = rowMin; y < rowMax; y++)
            for (int x = p.x; x < p.x + p.w; x++)
            {
                int i = y * bake.width + x;
                if (bake.albedo[i].a < minAlpha) continue;
                sum += channel(map[i]); n++;
            }
            Assert.That(n, Is.GreaterThan(0), "no covered texels in rows " + rowMin + ".." + rowMax);
            return sum / n;
        }

        [Test]
        public void StraightStripFlowPointsDownTheCard()
        {
            HairStrandAtlasSettings settings = Settings();
            HairStrandStrip strip = settings.strips[0];
            strip.clumping = 0f; strip.tipCoverage = strip.rootCoverage;
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(settings);
            PixelRect p = Pixels(bake.stripRects[0], Width, Height);
            float fx = MeanCovered(bake, p, p.y, p.y + p.h, c => c.r, bake.flow, 128) / 255f;
            float fy = MeanCovered(bake, p, p.y, p.y + p.h, c => c.g, bake.flow, 128) / 255f;
            Assert.That(fx, Is.EqualTo(.5f).Within(.03f));
            Assert.That(fy, Is.GreaterThan(.97f));

            // A wavy strip still points root to tip on average, but turns sideways along the way.
            settings = Settings();
            settings.strips[0] = Strip("Wavy", HairCardLayer.DenseTag, 1.5f, 1f, 120, .9f, .8f, 6f, 3, .15f);
            bake = HairStrandTextureBaker.Bake(settings);
            p = Pixels(bake.stripRects[0], Width, Height);
            float wavyFy = MeanCovered(bake, p, p.y, p.y + p.h, c => c.g, bake.flow, 128) / 255f;
            Assert.That(wavyFy, Is.GreaterThan(.6f));
            Assert.That(wavyFy, Is.LessThan(fy));
        }

        [Test]
        public void NormalsAreFlatWhereEmptyAndUnitWhereCovered()
        {
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(Settings());
            int covered = 0, tilted = 0;
            for (int i = 0; i < bake.normal.Length; i++)
            {
                Color32 n = bake.normal[i];
                if (bake.albedo[i].a == 0)
                {
                    if (FarFromCoverage(bake, i)) Assert.That(n, Is.EqualTo(new Color32(128, 128, 255, 255)), "empty texel " + i);
                    continue;
                }
                Vector3 v = new Vector3(n.r / 127.5f - 1f, n.g / 127.5f - 1f, n.b / 127.5f - 1f);
                Assert.That(v.magnitude, Is.EqualTo(1f).Within(.03f), "covered texel " + i);
                Assert.That(v.z, Is.GreaterThan(0f));
                covered++;
                if (Mathf.Abs(v.x) > .2f) tilted++;
            }
            Assert.That(covered, Is.GreaterThan(1000));
            Assert.That(tilted, Is.GreaterThan(covered / 20), "round strands should tilt normals across their width");
            // Corners of the atlas are padding, far from any strand.
            Assert.That(bake.normal[0], Is.EqualTo(new Color32(128, 128, 255, 255)));
            Assert.That(bake.flow[0], Is.EqualTo(new Color32(128, 255, 0, 255)));
        }

        private static bool FarFromCoverage(HairStrandAtlasBake bake, int index)
        {
            int x = index % bake.width, y = index / bake.width, r = HairStrandTextureBaker.DilationPixels + 1;
            for (int yy = Math.Max(0, y - r); yy <= Math.Min(bake.height - 1, y + r); yy++)
            for (int xx = Math.Max(0, x - r); xx <= Math.Min(bake.width - 1, x + r); xx++)
                if (bake.albedo[yy * bake.width + xx].a > 0) return false;
            return true;
        }

        [Test]
        public void EmptyTexelsNextToStrandsAreDilated()
        {
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(Settings());
            PixelRect p = Pixels(bake.stripRects[0], Width, Height);
            int row = p.y + p.h - 3;
            // The first empty texel left of the dense strip's root row borrows the strand shade.
            int x = p.x + p.w / 2;
            while (x > 0 && bake.albedo[row * Width + x].a > 0) x--;
            Color32 grown = bake.albedo[row * Width + x];
            Color32 inner = bake.albedo[row * Width + x + 1];
            Assert.That(grown.a, Is.EqualTo(0));
            Assert.That(Math.Abs(grown.r - inner.r), Is.LessThan(60));
        }

        [TestCase(HairStrandStyle.Straight)]
        [TestCase(HairStrandStyle.Wavy)]
        [TestCase(HairStrandStyle.Curly)]
        public void LibraryStylesBakeWithLayerTags(HairStrandStyle style)
        {
            HairStrandAtlasSettings settings = HairStrandLibrary.Create(style);
            Assert.That(settings.width, Is.EqualTo(1024));
            Assert.That(settings.height, Is.EqualTo(2048));
            string[] names = settings.strips.Select(s => s.name).ToArray();
            Assert.That(names, Is.EqualTo(new[] { "Dense base", "Medium", "Wispy", "Flyaway", "Short dense", "Short wispy" }));
            Assert.That(settings.strips[0].tags, Is.EqualTo(new[] { HairCardLayer.DenseTag }));
            Assert.That(settings.strips[1].tags, Is.EqualTo(new[] { HairCardLayer.MediumTag }));
            Assert.That(settings.strips[2].tags, Is.EquivalentTo(new[] { HairCardLayer.WispyTag, HairCardLayer.MediumTag }));
            Assert.That(settings.strips[3].tags, Is.EqualTo(new[] { HairCardLayer.WispyTag }));
            Assert.That(settings.strips[4].tags, Is.EquivalentTo(new[] { HairStrandLibrary.ShortTag, HairCardLayer.DenseTag }));
            Assert.That(settings.strips[5].tags, Is.EquivalentTo(new[] { HairStrandLibrary.ShortTag, HairCardLayer.WispyTag }));
            Assert.That(settings.strips[4].lengthFraction, Is.LessThanOrEqualTo(HairStrandTextureBaker.ShortStripLimit));
            Assert.That(settings.strips[5].lengthFraction, Is.LessThanOrEqualTo(HairStrandTextureBaker.ShortStripLimit));
            Assert.That(settings.strips.Select(s => s.waveAmplitude > 0f).Distinct().Single(), Is.EqualTo(style != HairStrandStyle.Straight));

            // Bake small so the test stays fast; every strip must draw something.
            settings.width = 256; settings.height = 512; settings.supersample = 1;
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(settings);
            for (int i = 0; i < bake.stripRects.Length; i++)
            {
                PixelRect p = Pixels(bake.stripRects[i], settings.width, settings.height);
                float coverage = 0f;
                for (int k = 1; k <= 4; k++) coverage += RowAlpha(bake, p, p.y + p.h - k);
                Assert.That(coverage, Is.GreaterThan(0f), names[i] + " drew nothing at its root");
            }
        }
    }
}
#endif
