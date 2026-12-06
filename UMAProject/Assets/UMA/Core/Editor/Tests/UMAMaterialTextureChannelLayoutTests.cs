#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class UMAMaterialTextureChannelLayoutTests
    {
        [Test]
        public void AutomaticMaskMapUsesHdrpPackingConvention()
        {
            UMAMaterial.MaterialChannel channel = Channel("_MaskMap");

            UMAMaterial.TextureChannelLayout layout = UMAMaterial.InferTextureChannelLayout(channel, null);

            Assert.That(layout.mode, Is.EqualTo(UMAMaterial.TextureChannelLayoutMode.Automatic));
            Assert.That(layout.red, Is.EqualTo(UMAMaterial.TextureChannelUsage.Metallic));
            Assert.That(layout.green, Is.EqualTo(UMAMaterial.TextureChannelUsage.AmbientOcclusion));
            Assert.That(layout.blue, Is.EqualTo(UMAMaterial.TextureChannelUsage.DetailMask));
            Assert.That(layout.alpha, Is.EqualTo(UMAMaterial.TextureChannelUsage.Smoothness));
        }

        [Test]
        public void AutomaticMetallicGlossMapStoresSmoothnessInAlpha()
        {
            UMAMaterial.TextureChannelLayout layout = UMAMaterial.InferTextureChannelLayout(
                Channel("_MetallicGlossMap"), null);

            Assert.That(layout.red, Is.EqualTo(UMAMaterial.TextureChannelUsage.Metallic));
            Assert.That(layout.green, Is.EqualTo(UMAMaterial.TextureChannelUsage.Unused));
            Assert.That(layout.blue, Is.EqualTo(UMAMaterial.TextureChannelUsage.Unused));
            Assert.That(layout.alpha, Is.EqualTo(UMAMaterial.TextureChannelUsage.Smoothness));
        }

        [Test]
        public void CustomLayoutOverridesAutomaticDetection()
        {
            UMAMaterial.MaterialChannel channel = Channel("_MaskMap");
            channel.textureChannelLayout = new UMAMaterial.TextureChannelLayout
            {
                mode = UMAMaterial.TextureChannelLayoutMode.Custom,
                red = UMAMaterial.TextureChannelUsage.Roughness,
                green = UMAMaterial.TextureChannelUsage.Metallic,
                blue = UMAMaterial.TextureChannelUsage.Custom,
                alpha = UMAMaterial.TextureChannelUsage.AmbientOcclusion
            };

            UMAMaterial.TextureChannelLayout layout = UMAMaterial.GetTextureChannelLayout(channel, null);

            Assert.That(layout.mode, Is.EqualTo(UMAMaterial.TextureChannelLayoutMode.Custom));
            Assert.That(layout.red, Is.EqualTo(UMAMaterial.TextureChannelUsage.Roughness));
            Assert.That(layout.green, Is.EqualTo(UMAMaterial.TextureChannelUsage.Metallic));
            Assert.That(layout.blue, Is.EqualTo(UMAMaterial.TextureChannelUsage.Custom));
            Assert.That(layout.alpha, Is.EqualTo(UMAMaterial.TextureChannelUsage.AmbientOcclusion));
        }

        private static UMAMaterial.MaterialChannel Channel(string property)
        {
            return new UMAMaterial.MaterialChannel
            {
                channelType = UMAMaterial.ChannelType.Texture,
                materialPropertyName = property,
                sourceTextureName = property
            };
        }
    }
}
#endif
