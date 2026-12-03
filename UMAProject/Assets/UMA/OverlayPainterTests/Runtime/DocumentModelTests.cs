#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

namespace UMA.TexturePaint.Tests
{
    public sealed class DocumentModelTests
    {
        [Test]
        public void MigrationRepairsLegacyDocumentIdentityAndCollections()
        {
            TexturePaintDocument document = ScriptableObject.CreateInstance<TexturePaintDocument>();
            document.schemaVersion = 0;
            document.documentId = null;
            document.surfaces = null;

            document.Migrate();

            Assert.That(document.schemaVersion, Is.EqualTo(TexturePaintDocument.CurrentSchemaVersion));
            Assert.That(document.documentId, Is.Not.Empty);
            Assert.That(document.surfaces, Is.Not.Null);
            Object.DestroyImmediate(document);
        }

        [Test]
        public void ChannelAdjustmentsCloneNormalizeAndResetToNeutral()
        {
            var adjustments = new TexturePaintChannelAdjustments
            {
                brightness = 3f,
                contrast = -2f,
                hue = 400f,
                vibrance = 2f,
                saturation = -1f,
                colorBalance = new Vector3(2f, -2f, 0.25f),
                grayscaleAdjustmentCurve = new AnimationCurve(
                    new Keyframe(0f, 0f), new Keyframe(0.5f, 0.2f), new Keyframe(1f, 1f))
            };

            adjustments.Normalize();
            TexturePaintChannelAdjustments clone = adjustments.Clone();

            Assert.That(clone.brightness, Is.EqualTo(1f));
            Assert.That(clone.contrast, Is.EqualTo(-1f));
            Assert.That(clone.hue, Is.EqualTo(180f));
            Assert.That(clone.vibrance, Is.EqualTo(1f));
            Assert.That(clone.saturation, Is.EqualTo(0f));
            Assert.That(clone.colorBalance, Is.EqualTo(new Vector3(1f, -1f, 0.25f)));
            clone.grayscaleAdjustmentCurve.MoveKey(1, new Keyframe(0.5f, 0.8f));
            Assert.That(adjustments.grayscaleAdjustmentCurve.Evaluate(0.5f), Is.EqualTo(0.2f).Within(0.001f),
                "Cloning adjustments must deep-copy the editable response curve.");
            clone.Reset();
            Assert.That(clone.IsNeutral, Is.True);
            Assert.That(clone.grayscaleAdjustmentCurve.Evaluate(0f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(clone.grayscaleAdjustmentCurve.Evaluate(1f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(adjustments.IsNeutral, Is.False,
                "The clone must be independent from the original settings.");
        }

        [Test]
        public void MigrationRepairsLayerMaskPaintSource()
        {
            TexturePaintDocument document = ScriptableObject.CreateInstance<TexturePaintDocument>();
            document.schemaVersion = 15;
            var layer = new TexturePaintDocumentLayer
            {
                hasMask = true,
                maskSourceSettings = null
            };
            document.surfaces.Add(new TexturePaintDocumentSurface
            {
                layers = new System.Collections.Generic.List<TexturePaintDocumentLayer> { layer }
            });

            document.Migrate();

            Assert.That(layer.maskSourceSettings, Is.Not.Null);
            Assert.That(layer.maskSourceSettings.source, Is.EqualTo(TexturePaintBrushSource.Color));
            Assert.That(layer.maskSourceSettings.color, Is.EqualTo(Color.black));
            Object.DestroyImmediate(document);
        }

        [Test]
        public void MigrationPromotesAuthoredLegacyChannelSourceSettings()
        {
            TexturePaintDocument document = ScriptableObject.CreateInstance<TexturePaintDocument>();
            document.schemaVersion = 13;
            var channel = new TexturePaintDocumentLayerChannel
            {
                channel = TexturePaintChannel.Roughness,
                settings = new TexturePaintLayerChannelSettings
                {
                    channel = TexturePaintChannel.Roughness,
                    sourceSettings = new TexturePaintChannelSourceSettings
                    {
                        source = TexturePaintBrushSource.Color,
                        color = new Color(0.25f, 0.25f, 0.25f, 1f),
                        invert = true,
                        tiling = new Vector2(4f, 5f),
                        offset = new Vector2(0.2f, -0.3f),
                        rotation = 52f
                    }
                }
            };
            document.surfaces.Add(new TexturePaintDocumentSurface
            {
                layers = new System.Collections.Generic.List<TexturePaintDocumentLayer>
                {
                    new TexturePaintDocumentLayer
                    {
                        channels = new System.Collections.Generic.List<TexturePaintDocumentLayerChannel>
                            { channel }
                    }
                }
            });

            document.Migrate();

            Assert.That(channel.hasSourceSettings, Is.True);
            Assert.That(channel.GetSourceSettings().color,
                Is.EqualTo(new Color(0.25f, 0.25f, 0.25f, 1f)));
            Assert.That(channel.GetSourceSettings().invert, Is.True);
            Assert.That(channel.GetSourceSettings().tiling, Is.EqualTo(new Vector2(4f, 5f)));
            Assert.That(channel.GetSourceSettings().offset, Is.EqualTo(new Vector2(0.2f, -0.3f)));
            Assert.That(channel.GetSourceSettings().rotation, Is.EqualTo(52f));
            Object.DestroyImmediate(document);
        }

        [Test]
        public void MigrationCreatesDefaultLayerEffectsForLegacyLayers()
        {
            TexturePaintDocument document = ScriptableObject.CreateInstance<TexturePaintDocument>();
            document.schemaVersion = 9;
            document.surfaces.Add(new TexturePaintDocumentSurface
            {
                layers = new System.Collections.Generic.List<TexturePaintDocumentLayer>
                {
                    new TexturePaintDocumentLayer { effects = null }
                }
            });

            document.Migrate();

            TexturePaintLayerEffects effects = document.surfaces[0].layers[0].effects;
            Assert.That(effects, Is.Not.Null);
            Assert.That(effects.HasEnabled, Is.False);
            Assert.That(effects.outerShadow.curve, Is.Not.Null);
            Assert.That(effects.textureOverlay, Is.Not.Null);
            Assert.That(effects.textureOverlay.textureTiling1, Is.EqualTo(Vector2.one));
            Assert.That(effects.textureOverlay.textureTiling2, Is.EqualTo(Vector2.one));
            Object.DestroyImmediate(document);
        }

        [Test]
        public void StrokeOffsetMovesItsReachAcrossTheAuthoredEdge()
        {
            TexturePaintLayerEffects effects = new TexturePaintLayerEffects();
            TexturePaintLayerEffectSettings stroke = effects.stroke;
            stroke.enabled = true;
            stroke.channel = TexturePaintChannel.Albedo;
            stroke.width = 10f;

            stroke.offset.x = -4f;
            Assert.That(effects.MaximumReach(TexturePaintChannel.Albedo), Is.EqualTo(8),
                "An inward stroke should reserve its farthest edge plus compositor padding.");

            stroke.offset.x = -20f;
            Assert.That(effects.MaximumReach(TexturePaintChannel.Albedo), Is.EqualTo(22),
                "A fully inset stroke still needs enough dirty-region reach to update its inner band.");

            stroke.offset.x = 4f;
            Assert.That(effects.MaximumReach(TexturePaintChannel.Albedo), Is.EqualTo(16),
                "An outward stroke should reserve its offset, width, and compositor padding.");

            TexturePaintLayerEffects clone = effects.Clone();
            Assert.That(clone.stroke.offset.x, Is.EqualTo(4f));
        }

        [Test]
        public void LayerEffectStackPreservesOrderInstancesAndTextureTransforms()
        {
            TexturePaintLayerEffects source = new TexturePaintLayerEffects();
            TexturePaintLayerEffectSettings first = source.Add(TexturePaintLayerEffectKind.TextureOverlay);
            first.enabled = true;
            first.textureOffset1 = new Vector2(0.2f, -0.3f);
            first.textureOffset2 = new Vector2(-0.4f, 0.5f);
            first.textureRotation1 = 37f;
            first.textureRotation2 = -18f;
            TexturePaintLayerEffectSettings second = source.Add(TexturePaintLayerEffectKind.TextureOverlay);
            second.enabled = true;

            Assert.That(source.Move(source.Stack.IndexOf(second), source.Stack.IndexOf(first)), Is.True);
            TexturePaintLayerEffects copy = source.Clone();

            Assert.That(copy.Stack.Count, Is.EqualTo(source.Stack.Count));
            Assert.That(copy.Stack[source.Stack.IndexOf(second)].id, Is.EqualTo(second.id));
            TexturePaintLayerEffectSettings firstCopy = copy.Stack.Find(effect => effect.id == first.id);
            Assert.That(firstCopy, Is.Not.Null);
            Assert.That(firstCopy, Is.Not.SameAs(first));
            Assert.That(firstCopy.textureOffset1, Is.EqualTo(new Vector2(0.2f, -0.3f)));
            Assert.That(firstCopy.textureOffset2, Is.EqualTo(new Vector2(-0.4f, 0.5f)));
            Assert.That(firstCopy.textureRotation1, Is.EqualTo(37f));
            Assert.That(firstCopy.textureRotation2, Is.EqualTo(-18f));
            Assert.That(copy.Remove(firstCopy.id), Is.True);
            Assert.That(copy.Stack.Exists(effect => effect.id == first.id), Is.False);
            Assert.That(source.Stack.Exists(effect => effect.id == first.id), Is.True);
        }

        [Test]
        public void LegacySplineSettingsKeepAutoUpdateEnabled()
        {
            TexturePaintSplineSettings legacy = new TexturePaintSplineSettings
            {
                editorSettingsVersion = 0,
                autoUpdate = false
            };
            TexturePaintSplineSettings current = new TexturePaintSplineSettings
            {
                editorSettingsVersion = TexturePaintSplineSettings.CurrentEditorSettingsVersion,
                autoUpdate = false
            };

            Assert.That(legacy.AutoUpdateEnabled, Is.True,
                "Paths saved before editor settings were versioned must retain the old live-update behavior.");
            Assert.That(current.AutoUpdateEnabled, Is.False);

            legacy.MigrateEditorSettings();
            Assert.That(legacy.editorSettingsVersion,
                Is.EqualTo(TexturePaintSplineSettings.CurrentEditorSettingsVersion));
            Assert.That(legacy.editMode, Is.EqualTo(TexturePaintPathEditMode.Standard));
            Assert.That(legacy.autoUpdate, Is.True);
        }
    }
}
#endif
