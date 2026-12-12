#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UMA.TexturePaint.Editor.Tests
{
    public sealed class OverlayPainterSpriteSetTests
    {
        [TestCase("LeatherStampsAlbedoMap_0", 0)]
        [TestCase("LeatherStampsAlbedoMap", -1)]
        public void ImportedSpriteSuffixDeterminesCrossSheetIndex(string spriteName, int expected)
        {
            Assert.That(OverlayPainterSpriteSetEditorUtility.ParseTrailingIndex(spriteName),
                Is.EqualTo(expected));
        }

        [Test]
        public void PathSourcePopulationIgnoresStaleUnauthoredAlbedoSettings()
        {
            var texture = new Texture2D(2, 2);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 2f, 2f),
                new Vector2(0.5f, 0.5f));
            var layer = new TexturePaintLayer { kind = TexturePaintLayerKind.Spline };
            try
            {
                // The null target is sufficient here: source population should use the authored
                // channel keys and must not touch raster data.
                layer.channels[TexturePaintChannel.NormalControl] = null;
                var source = new TexturePaintChannelSourceSettings
                {
                    source = TexturePaintBrushSource.Texture,
                    sourceSprite = sprite,
                    color = Color.white
                };
                layer.GetChannelSettings(TexturePaintChannel.NormalControl).sourceSettings =
                    source.Clone();
                layer.GetChannelSettings(TexturePaintChannel.Albedo).sourceSettings = source.Clone();
                var context = new StrokeContext
                {
                    channel = TexturePaintChannel.Albedo,
                    paintSource = TexturePaintBrushSource.Texture,
                    sourceSprite = sprite,
                    color = Color.white
                };

                TexturePaintStageWindow.PopulateLayerChannelSources(context, layer);

                Assert.That(context.channelSources.Keys,
                    Is.EquivalentTo(new[] { TexturePaintChannel.NormalControl }));
                Assert.That(layer.channels.ContainsKey(TexturePaintChannel.Albedo), Is.False);
            }
            finally
            {
                layer.channels.Clear();
                layer.Dispose();
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void LinkedSourceSynchronizationRepairsEveryPhysicalMember()
        {
            using TextureSet torso = new TextureSet { persistentId = "torso" };
            using TextureSet arms = new TextureSet { persistentId = "arms" };
            torso.channels[TexturePaintChannel.Albedo] = new TextureChannelTarget
            {
                channel = TexturePaintChannel.Albedo,
                editable = new EditableTextureTarget("Torso Albedo", 4, 4,
                    RenderTextureFormat.ARGB32, null, Color.clear)
            };
            arms.channels[TexturePaintChannel.Albedo] = new TextureChannelTarget
            {
                channel = TexturePaintChannel.Albedo,
                editable = new EditableTextureTarget("Arms Albedo", 4, 4,
                    RenderTextureFormat.ARGB32, null, Color.clear)
            };
            TexturePaintLayer torsoLayer = torso.AddLayer("Paint Layer");
            TexturePaintLayer armsLayer = arms.AddLayer("Paint Layer");
            armsLayer.GetChannelSettings(TexturePaintChannel.Albedo).sourceSettings =
                new TexturePaintChannelSourceSettings
                {
                    source = TexturePaintBrushSource.Texture,
                    sourceTexture = null
                };
            var context = new StrokeContext
            {
                channel = TexturePaintChannel.Albedo,
                paintSource = TexturePaintBrushSource.Color,
                color = Color.red
            };
            TexturePaintStageWindow.PopulateLayerChannelSources(context, torsoLayer);
            var target = new TexturePaintLogicalTarget { id = "udim:body" };
            var binding = new TexturePaintLogicalLayerBinding { target = target, complete = true };
            binding.members.Add(new TexturePaintLogicalLayerMember
            {
                textureSet = torso,
                layer = torsoLayer
            });
            binding.members.Add(new TexturePaintLogicalLayerMember
            {
                textureSet = arms,
                layer = armsLayer
            });

            bool synchronized = TexturePaintStageWindow.SynchronizeLogicalLayerChannelSources(
                target, binding, torso, context.channelSources, out string error);

            Assert.That(synchronized, Is.True, error);
            TexturePaintChannelSourceSettings repaired = armsLayer
                .GetChannelSettings(TexturePaintChannel.Albedo).sourceSettings;
            Assert.That(repaired.source, Is.EqualTo(TexturePaintBrushSource.Color));
            Assert.That(repaired.color, Is.EqualTo(Color.red));
        }
    }
}
#endif
