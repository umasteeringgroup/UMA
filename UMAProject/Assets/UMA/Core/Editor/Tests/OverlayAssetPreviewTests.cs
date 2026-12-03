using System.Reflection;
using NUnit.Framework;
using UMA.Editors;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Tests
{
    public sealed class OverlayAssetPreviewTests
    {
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

        [Test]
        public void PreviewBindsChannelsAndRefreshesWithoutChangingSourceAssets()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Assert.That(shader, Is.Not.Null);
            var source = new Material(shader);
            var uma = ScriptableObject.CreateInstance<UMAMaterial>();
            var overlay = ScriptableObject.CreateInstance<OverlayDataAsset>();
            Material preview = null;
            var method = typeof(OverlayDataAssetInspector).GetMethod("UpdateOverlayPreviewMaterial", Static);
            try
            {
                string baseProperty = source.HasTexture("_BaseMap") ? "_BaseMap" : "_MainTex";
                source.SetTexture(baseProperty, Texture2D.grayTexture);
                source.SetTextureScale(baseProperty, new Vector2(2, 3));
                uma.material = source;
                uma.channels = new[] {
                    new UMAMaterial.MaterialChannel { materialPropertyName = baseProperty },
                    new UMAMaterial.MaterialChannel { materialPropertyName = "_BumpMap", channelType = UMAMaterial.ChannelType.NormalMap },
                    new UMAMaterial.MaterialChannel { materialPropertyName = baseProperty, NonShaderTexture = true },
                    new UMAMaterial.MaterialChannel { materialPropertyName = "_DoesNotExist" },
                    new UMAMaterial.MaterialChannel { materialPropertyName = "_Color", channelType = UMAMaterial.ChannelType.MaterialColor }
                };
                overlay.material = uma;
                overlay.textureList = new Texture[] { Texture2D.whiteTexture, Texture2D.normalTexture, Texture2D.blackTexture, Texture2D.blackTexture, Texture2D.blackTexture };
                string sourceBefore = EditorJsonUtility.ToJson(source), umaBefore = EditorJsonUtility.ToJson(uma), overlayBefore = EditorJsonUtility.ToJson(overlay);
                var diagnostics = new System.Collections.Generic.List<string>();
                object[] args = { preview, source, overlay, diagnostics };
                method.Invoke(null, args); preview = (Material)args[0];
                Assert.That(preview, Is.Not.SameAs(source));
                Assert.That(preview.shader, Is.SameAs(source.shader));
                Assert.That(preview.GetTexture(baseProperty), Is.SameAs(Texture2D.whiteTexture));
                Assert.That(preview.GetTexture("_BumpMap"), Is.SameAs(Texture2D.normalTexture));
                Assert.That(preview.IsKeywordEnabled("_NORMALMAP"), Is.True);
                Assert.That(preview.GetTextureScale(baseProperty), Is.EqualTo(new Vector2(2, 3)));
                CollectionAssert.Contains(diagnostics, "Texture parameter _DoesNotExist doesn't exist in the shader.");
                Assert.That(EditorJsonUtility.ToJson(source), Is.EqualTo(sourceBefore));
                Assert.That(EditorJsonUtility.ToJson(uma), Is.EqualTo(umaBefore));
                Assert.That(EditorJsonUtility.ToJson(overlay), Is.EqualTo(overlayBefore));
                overlay.textureList[0] = Texture2D.blackTexture;
                overlay.textureList[1] = null;
                args[0] = preview; method.Invoke(null, args);
                Assert.That(args[0], Is.SameAs(preview));
                Assert.That(preview.GetTexture(baseProperty), Is.SameAs(Texture2D.blackTexture));
                Assert.That(preview.GetTexture("_BumpMap"), Is.Null);
                args[1] = null; method.Invoke(null, args);
                Assert.That(args[0], Is.Null);
                Assert.That(preview == null, Is.True, "Removing a pass must destroy its temporary material.");
                preview = null;
            }
            finally
            {
                if (preview != null) Object.DestroyImmediate(preview);
                Object.DestroyImmediate(overlay); Object.DestroyImmediate(uma); Object.DestroyImmediate(source);
            }
        }
    }
}
