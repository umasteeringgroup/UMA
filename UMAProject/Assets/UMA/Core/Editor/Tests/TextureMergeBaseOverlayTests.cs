using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The texture combiner copies the base overlay of a Diffuse Texture channel into the atlas (color times its
    /// multiplier everywhere, the mask's alpha into the atlas alpha) and blends the overlays above it by their
    /// alpha. Drawn with the project's TextureMerge asset and its own shaders, on a private copy.
    /// </summary>
    public sealed class TextureMergeBaseOverlayTests
    {
        private const string MergePath = "Assets/UMA/Core/StandardAssets/UMA/Atlas/TextureMerge.asset";
        private const int Size = 4;

        private readonly List<Object> created = new List<Object>();
        private TextureMerge merge;

        [SetUp]
        public void SetUp()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextureMerge>(MergePath);
            if (asset == null || asset.diffuseShader == null) Assert.Ignore("Requires the TextureMerge asset at " + MergePath);
            merge = Object.Instantiate(asset);
            merge.hideFlags = HideFlags.HideAndDontSave;
            created.Add(merge);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
        }

        // Left half one color, right half another. Linear, so the values go through the combiner unchanged.
        private Texture2D Halves(Color32 left, Color32 right)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
            var pixels = new Color32[Size * Size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = i % Size < Size / 2 ? left : right;
            texture.SetPixels32(pixels);
            texture.Apply();
            created.Add(texture);
            return texture;
        }

        private static void Prepare(ref TextureMerge.TextureMergeRect rect, Shader shader, Texture texture, Color color)
        {
            rect.mat.shader = shader;
            rect.mat.SetTexture("_MainTex", texture);
            rect.mat.SetTexture("_ExtraTex", texture);
            rect.mat.SetColor("_Color", color);
            rect.mat.SetColor("_AdditiveColor", new Color(0, 0, 0, 0));
            rect.tex = texture;
            rect.rect = new Rect(0, 0, Size, Size);
            rect.transform = false;
            rect.sourceCropped = false;
            rect.advancedBlending = false;
            rect.transparentPrefill = false;
            rect.textureEventParms = null;
            rect.channelType = UMAMaterial.ChannelType.DiffuseTexture;
            rect.baseCopy = false;
        }

        // Draws a base overlay and, optionally, one overlay above it; returns the left and the right color of the atlas.
        private void Draw(bool copyBase, Texture2D baseTexture, Color baseColor, Texture2D overlay, out Color32 left, out Color32 right)
        {
            merge.EnsurePreviewRectCapacity(2);
            merge.RefreshMaterials();
            TextureMerge.TextureMergeRect[] rects = merge.GetPreviewRects();
            Prepare(ref rects[0], merge.diffuseShader, baseTexture, baseColor);
            rects[0].baseCopy = copyBase;
            int count = 1;
            if (overlay != null)
            {
                Prepare(ref rects[1], merge.DiffuseBlendModeShaders[0].Combiner, overlay, Color.white);
                count = 2;
            }
            merge.SetPreviewRectCount(count);

            RenderTexture atlas = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            var read = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            try
            {
                merge.DrawAllRects(atlas, Size, Size, new Color(0, 0, 0, 0), false);
                RenderTexture.active = atlas;
                read.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                read.Apply();
                Color32[] pixels = read.GetPixels32();
                left = pixels[Size + 0];
                right = pixels[Size + Size - 1];
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(atlas);
                Object.DestroyImmediate(read);
            }
        }

        private static void AssertColor(Color32 expected, Color32 actual, string message)
        {
            Assert.AreEqual(expected.r, actual.r, 2, message + " (red) got " + actual);
            Assert.AreEqual(expected.g, actual.g, 2, message + " (green) got " + actual);
            Assert.AreEqual(expected.b, actual.b, 2, message + " (blue) got " + actual);
            Assert.AreEqual(expected.a, actual.a, 2, message + " (alpha) got " + actual);
        }

        [Test]
        public void TheDiffuseShaderHasABlendPassAndABaseCopyPass()
        {
            var material = new Material(merge.diffuseShader);
            created.Add(material);
            Assert.AreEqual(2, material.passCount);
            Assert.AreEqual(0, material.FindPass("BLEND"));
            Assert.AreEqual(1, material.FindPass(TextureMerge.BaseCopyPassName));
        }

        [Test]
        public void ABaseOverlayIsCopiedOnlyOnADiffuseChannelWithNoFillColorAskedFor()
        {
            var material = ScriptableObject.CreateInstance<UMAMaterial>();
            created.Add(material);
            Assert.IsTrue(TextureMerge.BaseOverlayIsCopied(material, UMAMaterial.ChannelType.DiffuseTexture, false));
            Assert.IsFalse(TextureMerge.BaseOverlayIsCopied(material, UMAMaterial.ChannelType.Texture, false));
            Assert.IsFalse(TextureMerge.BaseOverlayIsCopied(material, UMAMaterial.ChannelType.NormalMap, false));
            Assert.IsFalse(TextureMerge.BaseOverlayIsCopied(material, UMAMaterial.ChannelType.DiffuseTexture, true), "a Transparent Multiplier prefill shows through a blended base");
            material.MaskWithCurrentColor = true;
            Assert.IsFalse(TextureMerge.BaseOverlayIsCopied(material, UMAMaterial.ChannelType.DiffuseTexture, false), "Mask With Current Color fills under a blended base");
            Assert.IsFalse(TextureMerge.BaseOverlayIsCopied(null, UMAMaterial.ChannelType.DiffuseTexture, false));
        }

        [Test]
        public void ACopiedBaseKeepsItsColorWhereItIsTransparentAndWritesItsAlpha()
        {
            // Opaque on the left, fully transparent on the right, the same color on both.
            Texture2D texture = Halves(new Color32(200, 100, 50, 255), new Color32(200, 100, 50, 0));

            Draw(true, texture, Color.white, null, out Color32 left, out Color32 right);
            AssertColor(new Color32(200, 100, 50, 255), left, "opaque texels are copied");
            AssertColor(new Color32(200, 100, 50, 0), right, "transparent texels keep their color, and the alpha goes into the atlas");

            // The old way, still used for an overlay above the base: the color is multiplied by the alpha.
            Draw(false, texture, Color.white, null, out left, out right);
            AssertColor(new Color32(200, 100, 50, 255), left, "blended: opaque texels");
            AssertColor(new Color32(0, 0, 0, 0), right, "blended onto the cleared atlas: black");
        }

        [Test]
        public void ACopiedBaseIsMultipliedByItsColor()
        {
            Texture2D texture = Halves(new Color32(200, 100, 50, 255), new Color32(200, 100, 50, 0));
            // Channels of 0 and 1 only: a material color in between is converted from sRGB in a Linear project.
            Draw(true, texture, new Color(0f, 1f, 1f, 1f), null, out Color32 left, out Color32 right);
            AssertColor(new Color32(0, 100, 50, 255), left, "color multiplier on opaque texels");
            AssertColor(new Color32(0, 100, 50, 0), right, "color multiplier on transparent texels");
        }

        [Test]
        public void AnOverlayAboveACopiedBaseIsStillBlendedByItsAlpha()
        {
            Texture2D baseTexture = Halves(new Color32(200, 100, 50, 255), new Color32(200, 100, 50, 0));
            // The overlay covers the left half only.
            Texture2D overlay = Halves(new Color32(0, 0, 255, 255), new Color32(0, 0, 255, 0));

            Draw(true, baseTexture, Color.white, overlay, out Color32 left, out Color32 right);
            AssertColor(new Color32(0, 0, 255, 255), left, "where the overlay is opaque it replaces the base");
            AssertColor(new Color32(200, 100, 50, 0), right, "where the overlay is transparent the copied base shows, unchanged");
        }

        [Test]
        public void ARectReusedForAnOverlayDoesNotKeepTheBaseCopy()
        {
            Texture2D texture = Halves(new Color32(200, 100, 50, 255), new Color32(200, 100, 50, 0));
            Draw(true, texture, Color.white, null, out _, out _);
            // RefreshMaterials clears the flag, as the generator's own setup does for every rect.
            merge.RefreshMaterials();
            Assert.IsFalse(merge.GetPreviewRects()[0].baseCopy);
        }

        // --- Texture and Normal Map channels: the base is drawn with an opaque mask ----------------------------

        private OverlayDataAsset Overlay(Texture alphaMask = null)
        {
            var overlay = ScriptableObject.CreateInstance<OverlayDataAsset>();
            overlay.alphaMask = alphaMask;
            created.Add(overlay);
            return overlay;
        }

        [Test]
        public void TheBaseMaskIsIgnoredOnNormalAndDataChannelsUnlessTheOverlayHasAnAlphaMask()
        {
            var material = ScriptableObject.CreateInstance<UMAMaterial>();
            created.Add(material);
            OverlayDataAsset plain = Overlay();
            Assert.IsTrue(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.NormalMap, 1, false));
            Assert.IsTrue(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.Texture, 2, false), "a data map is not masked by the albedo's alpha");
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.Texture, 0, false), "the first channel is the mask itself: thinned by its own alpha, as always");
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.DiffuseTexture, 0, false), "the diffuse channel keeps the mask for the atlas alpha");
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.DetailNormalMap, 3, false));
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.Texture, 2, true), "a Transparent Multiplier prefill shows through a blended base");

            OverlayDataAsset masked = Overlay(Halves(new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 0)));
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(masked, material, UMAMaterial.ChannelType.NormalMap, 1, false), "an assigned Alpha Mask still cuts the base");
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(masked, material, UMAMaterial.ChannelType.Texture, 2, false));
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(null, material, UMAMaterial.ChannelType.Texture, 2, false));

            material.MaskWithCurrentColor = true;
            Assert.IsFalse(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.Texture, 2, false), "Mask With Current Color fills under a blended base");
            Assert.IsTrue(TextureMerge.BaseOverlayMaskIsIgnored(plain, material, UMAMaterial.ChannelType.NormalMap, 1, false), "a normal map has no fill color");
        }

        // Draws one texture as a base overlay with the given shader and mask; returns the left and right colors.
        private void DrawBase(Shader shader, Texture2D texture, Texture mask, UMAMaterial.ChannelType channelType, Color background, out Color32 left, out Color32 right)
        {
            merge.EnsurePreviewRectCapacity(1);
            merge.RefreshMaterials();
            TextureMerge.TextureMergeRect[] rects = merge.GetPreviewRects();
            Prepare(ref rects[0], shader, texture, Color.white);
            rects[0].mat.SetTexture("_ExtraTex", mask);
            rects[0].channelType = channelType;
            merge.SetPreviewRectCount(1);

            RenderTexture atlas = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            var read = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            try
            {
                merge.DrawAllRects(atlas, Size, Size, background, false);
                RenderTexture.active = atlas;
                read.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                read.Apply();
                Color32[] pixels = read.GetPixels32();
                left = pixels[Size + 0];
                right = pixels[Size + Size - 1];
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(atlas);
                Object.DestroyImmediate(read);
            }
        }

        [Test]
        public void ATextureChannelBaseDrawnWithAnOpaqueMaskIsCopiedWithItsOwnAlpha()
        {
            // A data map: values on both halves, alpha (say smoothness) 80 on the left and 200 on the right.
            Texture2D data = Halves(new Color32(200, 100, 50, 80), new Color32(60, 120, 240, 200));
            // The albedo it used to be masked by: opaque on the left, transparent on the right.
            Texture2D albedo = Halves(new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 0));
            var clear = new Color(0, 0, 0, 0);

            DrawBase(merge.dataShader, data, Texture2D.whiteTexture, UMAMaterial.ChannelType.Texture, clear, out Color32 left, out Color32 right);
            AssertColor(new Color32(200, 100, 50, 80), left, "copied, alpha included");
            AssertColor(new Color32(60, 120, 240, 200), right, "copied where the albedo is transparent too");

            // Masked by the albedo's alpha, as before: nothing is left where the albedo is transparent.
            DrawBase(merge.dataShader, data, albedo, UMAMaterial.ChannelType.Texture, clear, out left, out right);
            AssertColor(new Color32(200, 100, 50, 80), left, "masked: opaque albedo");
            AssertColor(new Color32(0, 0, 0, 0), right, "masked: transparent albedo");
        }

        [Test]
        public void ANormalChannelBaseDrawnWithAnOpaqueMaskReplacesTheGreyBackground()
        {
            Texture2D normal = Halves(new Color32(128, 200, 255, 60), new Color32(128, 200, 255, 60));
            Texture2D albedo = Halves(new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 0));
            Color grey = UMAMaterial.GetBackgroundColor(UMAMaterial.ChannelType.NormalMap);

            DrawBase(merge.normalShader, normal, Texture2D.whiteTexture, UMAMaterial.ChannelType.NormalMap, grey, out Color32 leftCopied, out Color32 rightCopied);
            DrawBase(merge.normalShader, normal, albedo, UMAMaterial.ChannelType.NormalMap, grey, out Color32 leftMasked, out Color32 rightMasked);

            // The same on both halves when copied; with the albedo as the mask the right half stays the flat background.
            Assert.AreEqual(leftCopied.g, rightCopied.g, 2, "copied: both halves carry the normal map");
            Assert.AreEqual(leftCopied.b, rightCopied.b, 2);
            Assert.AreEqual(leftCopied.g, leftMasked.g, 2, "where the albedo is opaque nothing changes");
            Assert.AreEqual(Mathf.RoundToInt(grey.g * 255f), rightMasked.g, 2, "masked: the flat background is left");
            Assert.AreNotEqual(rightMasked.g, rightCopied.g, "copied differs from the flat background");
        }
    }
}
