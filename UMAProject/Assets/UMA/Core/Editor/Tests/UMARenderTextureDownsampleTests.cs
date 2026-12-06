#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace UMA.Tests
{
    /// <summary>
    /// Downsample Render Textures: generated textures are rendered smaller, in whole 4x4 blocks,
    /// never below the minimum size, and the whole atlas is scaled rather than cut.
    /// </summary>
    public class UMARenderTextureDownsampleTests
    {
        private const int SourceSize = 1024;

        [TestCase(2048, 50, 1024)]
        [TestCase(2048, 75, 1536)]
        [TestCase(1000, 99, 988)]   // 990 rounded down to whole blocks
        [TestCase(2050, 50, 1024)]  // 1025 rounded down to whole blocks
        [TestCase(300, 50, 256)]    // never below the minimum
        [TestCase(256, 50, 256)]
        [TestCase(200, 50, 200)]    // already below the minimum: left alone
        [TestCase(2048, 100, 2048)]
        [TestCase(1023, 100, 1023)] // 100% changes nothing, not even the block rounding
        [TestCase(2048, 10, 1024)]  // percentages are clamped to 50..100
        [TestCase(2048, 150, 2048)]
        public void DimensionIsScaledRoundedAndClamped(int size, int percent, int expected)
        {
            Assert.AreEqual(expected, UMAGeneratorBase.DownsampleDimension(size, percent));
        }

        [Test]
        public void MinimumIsWholeBlocks()
        {
            Assert.AreEqual(0, UMAGeneratorBase.MinimumDownsampleDimension % 4);
        }

        [Test]
        public void OffByDefaultAndSizesUnchangedWhenOff()
        {
            var generator = new GameObject("Downsample default test").AddComponent<UMAGenerator>();
            try
            {
                generator.enabled = false;
                Assert.IsFalse(generator.downsampleRenderTextures);
                int width = 2048, height = 1024;
                generator.downsampleRenderTexturePercent = 50;
                generator.DownsampleRenderTextureSize(ref width, ref height);
                Assert.AreEqual(2048, width); Assert.AreEqual(1024, height);

                generator.downsampleRenderTextures = true;
                generator.DownsampleRenderTextureSize(ref width, ref height);
                Assert.AreEqual(1024, width); Assert.AreEqual(512, height);
            }
            finally
            {
                Object.DestroyImmediate(generator.gameObject);
            }
        }

        [Test]
        public void ProfilesAndConfigurationsCarryTheSetting()
        {
            var profile = ScriptableObject.CreateInstance<GeneratorQualityProfile>();
            try
            {
                var baseline = new GeneratorQualityConfiguration();
                Assert.IsFalse(baseline.downsampleRenderTextures);

                var unchanged = baseline.Clone();
                profile.Overlay(unchanged);
                Assert.IsTrue(baseline.SameOutput(unchanged), "Unchecked profile values inherit.");

                profile.downsampleRenderTextures = new GeneratorQualityValue<bool>(true) { overrideValue = true };
                profile.downsampleRenderTexturePercent = new GeneratorQualityValue<int>(10) { overrideValue = true };
                var result = baseline.Clone();
                profile.Overlay(result);
                Assert.IsTrue(result.downsampleRenderTextures);
                Assert.IsFalse(baseline.SameOutput(result), "Turning downsampling on changes the output.");
                result.ValidateAndResolveHardware(0, 0);
                Assert.AreEqual(UMAGeneratorBase.MinimumDownsamplePercent, result.downsampleRenderTexturePercent);

                var other = result.Clone();
                other.downsampleRenderTexturePercent = 80;
                Assert.IsFalse(result.SameOutput(other), "A different percentage changes the output.");
                result.downsampleRenderTextures = other.downsampleRenderTextures = false;
                Assert.IsTrue(result.SameOutput(other), "The percentage does not matter while downsampling is off.");
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void ConfigurationRoundTripsThroughTheGenerator()
        {
            var generator = new GameObject("Downsample capture test").AddComponent<UMAGenerator>();
            try
            {
                generator.enabled = false;
                var settings = GeneratorQualityConfiguration.Capture(generator);
                settings.downsampleRenderTextures = true;
                settings.downsampleRenderTexturePercent = 60;
                settings.ApplyTo(generator);
                Assert.IsTrue(generator.downsampleRenderTextures);
                Assert.AreEqual(60, generator.downsampleRenderTexturePercent);
                var captured = GeneratorQualityConfiguration.Capture(generator);
                Assert.IsTrue(captured.SameOutput(settings));
            }
            finally
            {
                Object.DestroyImmediate(generator.gameObject);
            }
        }

        private static UMAResourceReuseAtlasTests.Fixture LargeFixture(bool convert)
        {
            var f = new UMAResourceReuseAtlasTests.Fixture(convert, false);
            f.Generator.atlasResolution = SourceSize;
            // A horizontal red ramp: each column says where it came from.
            var source = f.Meshes.Keep(new Texture2D(SourceSize, SourceSize, TextureFormat.RGBA32, false, true));
            var pixels = new Color32[SourceSize * SourceSize];
            for (int y = 0; y < SourceSize; y++)
                for (int x = 0; x < SourceSize; x++)
                    pixels[y * SourceSize + x] = new Color32((byte)(x * 255 / (SourceSize - 1)), 100, 50, 255);
            source.SetPixels32(pixels);
            source.Apply();
            UMAResourceReuse.SetDependencyRevision(source, 2);
            f.Overlay.textureList = new Texture[] { source };
            return f;
        }

        private static Texture Build(UMAResourceReuseAtlasTests.Fixture f)
        {
            UMAData data = f.Avatar(false);
            f.Build(data);
            AsyncGPUReadback.WaitAllRequests();
            RenderTexToCPU.ApplyQueuedCopies(0);
            return data.generatedMaterials.materials[0].resultingAtlasList[0];
        }

        private static Color32[] ReadGpu(Texture texture)
        {
            // Compressed textures cannot be read back directly, so decode them through a blit.
            RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(texture, target);
                var request = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32);
                request.WaitForCompletion();
                Assert.IsFalse(request.hasError, "Readback of " + texture.name);
                return request.GetData<Color32>().ToArray();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // The ramp must run across the whole width: the atlas is scaled, not cut.
        private static void AssertWholeRamp(Texture atlas, int tolerance)
        {
            Color32[] pixels = ReadGpu(atlas);
            int row = atlas.height / 2;
            for (int i = 0; i <= 8; i++)
            {
                int x = Mathf.Min(atlas.width - 1, i * atlas.width / 8);
                float expected = (x + .5f) / atlas.width * 255f;
                Assert.That(pixels[row * atlas.width + x].r, Is.EqualTo(expected).Within(tolerance),
                    "Column " + x + " of " + atlas.width);
            }
        }

        [TestCase(false, 50)]
        [TestCase(true, 75)]
        public void AtlasIsRenderedSmaller(bool convert, int percent)
        {
            using (var f = LargeFixture(convert))
            {
                Texture full = Build(f);
                Assert.Greater(full.width, UMAGeneratorBase.MinimumDownsampleDimension, "Precondition: the atlas is large enough to downsample.");
                int fullWidth = full.width, fullHeight = full.height;

                f.Generator.downsampleRenderTextures = true;
                f.Generator.downsampleRenderTexturePercent = percent;
                Texture small = Build(f);
                Assert.AreEqual(UMAGeneratorBase.DownsampleDimension(fullWidth, percent), small.width);
                Assert.AreEqual(UMAGeneratorBase.DownsampleDimension(fullHeight, percent), small.height);
                Assert.Less(small.width, fullWidth);
                Assert.AreEqual(convert, small is Texture2D);
                AssertWholeRamp(small, 6);
            }
        }

        [Test]
        public void DownsampledAtlasIsGpuCompressed()
        {
            if (!UMAGpuTextureCompressor.IsAvailable) Assert.Ignore("GPU texture compression unavailable on this test device.");
            using (var f = LargeFixture(false))
            {
                f.Generator.forceGPUTextureCompression = true;
                Texture full = Build(f);
                int fullWidth = full.width, fullHeight = full.height;
                f.Generator.downsampleRenderTextures = true;
                f.Generator.downsampleRenderTexturePercent = 63; // 1024 * 63% = 645, rounded down to 644
                var atlas = Build(f) as Texture2D;
                Assert.NotNull(atlas, "GPU compression produces a Texture2D.");
                Assert.IsTrue(GraphicsFormatUtility.IsCompressedFormat(atlas.graphicsFormat));
                Assert.AreEqual(0, atlas.width % 4); Assert.AreEqual(0, atlas.height % 4);
                Assert.AreEqual(UMAGeneratorBase.DownsampleDimension(fullWidth, 63), atlas.width);
                Assert.AreEqual(UMAGeneratorBase.DownsampleDimension(fullHeight, 63), atlas.height);
                Assert.Less(atlas.width, fullWidth);
                AssertWholeRamp(atlas, 10);
            }
        }
    }
}
#endif
