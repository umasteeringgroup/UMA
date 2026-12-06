#if UNITY_INCLUDE_TESTS
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    public class UMARealisticSkinSSSTests
    {
        const string ShaderPath = "Assets/UMA/SRP/Shaders/Skin/UMA3SkinRealisticSSS.shader";
        const string ExamplePath = "Assets/UMA/SRP/Shaders/Skin/Examples/UMA3_SkinRealisticSSS_Natural";

        // Material colors pass through a color-space conversion, so they are compared with a tolerance.
        static void AssertColor(Color actual, Color expected)
        {
            float error = Mathf.Max(Mathf.Abs(actual.r - expected.r), Mathf.Abs(actual.g - expected.g),
                Mathf.Abs(actual.b - expected.b), Mathf.Abs(actual.a - expected.a));
            Assert.That(error, Is.LessThan(1e-6f), $"expected {expected.ToString("F9")}, was {actual.ToString("F9")}");
        }

        [Test]
        public void SSSCopyPreservesInputsWithoutChangingSource()
        {
            var source = new Material(Shader.Find(UMARealisticSkinUtility.ShaderName));
            Material copy = null;
            try
            {
                source.SetColor("_SubsurfaceColor", new Color(.9f, .3f, .2f));
                source.SetFloat("_TransmissionStrength", .2f);
                source.SetTextureScale("_BaseMap", new Vector2(2, 3));
                string before = EditorJsonUtility.ToJson(source);
                copy = UMARealisticSkinUtility.CreateSSSMaterialCopy(source);
                Assert.That(EditorJsonUtility.ToJson(source), Is.EqualTo(before));
                Assert.That(copy.shader.name, Is.EqualTo(UMARealisticSkinUtility.SSSShaderName));
                Assert.That(copy.name, Is.EqualTo(source.name + "_RealisticSSS"));
                AssertColor(copy.GetColor("_SubsurfaceColor"), source.GetColor("_SubsurfaceColor"));
                Assert.That(copy.GetFloat("_TransmissionStrength"), Is.EqualTo(.2f));
                Assert.That(copy.GetTextureScale("_BaseMap"), Is.EqualTo(new Vector2(2, 3)));
                Assert.That(copy.shaderKeywords, Is.Empty);
            }
            finally { Object.DestroyImmediate(source); Object.DestroyImmediate(copy); }
            var unrelated = new Material(Shader.Find("Hidden/InternalErrorShader"));
            try { Assert.Throws<ArgumentException>(() => UMARealisticSkinUtility.CreateSSSMaterialCopy(unrelated)); }
            finally { Object.DestroyImmediate(unrelated); }
            Assert.Throws<ArgumentNullException>(() => UMARealisticSkinUtility.CreateSSSMaterialCopy(null));
        }

        [Test]
        public void ShaderPassesAndLightingVariantsCompile()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device: do not pass -nographics.");
            var previousDefault = GraphicsSettings.defaultRenderPipeline;
            var previousQuality = QualitySettings.renderPipeline;
            var pipeline = AssetDatabase.FindAssets("t:RenderPipelineAsset")
                .Select(g => AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(g)))
                .FirstOrDefault(p => p != null && p.GetType().Name == "UniversalRenderPipelineAsset");
            if (pipeline == null) Assert.Ignore("Requires a URP pipeline asset.");
            var cameraObject = new GameObject("Skin SSS shader test camera") { hideFlags = HideFlags.HideAndDontSave };
            var camera = cameraObject.AddComponent<Camera>(); camera.cullingMask = 0;
            var target = new RenderTexture(16, 16, 24);
            Material material = null;
            var variants = new ShaderVariantCollection();
            bool oldAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                QualitySettings.renderPipeline = pipeline;
                // Selecting the asset alone does not instantiate URP in a batch-mode test.
                // Without a render, FindPass resolves the built-in fallback instead.
                target.Create();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                var shader = Shader.Find(UMARealisticSkinUtility.SSSShaderName);
                Assert.That(shader, Is.Not.Null);
                material = new Material(shader);
                foreach (var keywords in new[]{Array.Empty<string>(),
                    new[]{"_MAIN_LIGHT_SHADOWS","_ADDITIONAL_LIGHTS","_ADDITIONAL_LIGHT_SHADOWS","_SHADOWS_SOFT"},
                    new[]{"_MAIN_LIGHT_SHADOWS_CASCADE","_ADDITIONAL_LIGHTS","_ADDITIONAL_LIGHT_SHADOWS","_CLUSTER_LIGHT_LOOP","_SCREEN_SPACE_OCCLUSION","_LIGHT_LAYERS","_LIGHT_COOKIES"},
                    new[]{"_MAIN_LIGHT_SHADOWS_SCREEN","_ADDITIONAL_LIGHTS","_ADDITIONAL_LIGHT_SHADOWS","_DBUFFER_MRT3"},
                    new[]{"LIGHTMAP_ON","DIRLIGHTMAP_COMBINED","LIGHTMAP_SHADOW_MIXING","SHADOWS_SHADOWMASK"},
                    new[]{"DYNAMICLIGHTMAP_ON"},new[]{"PROBE_VOLUMES_L1"},new[]{"PROBE_VOLUMES_L2"},
                    new[]{"_REFLECTION_PROBE_BLENDING","_REFLECTION_PROBE_BOX_PROJECTION"},
                    new[]{"_ADDITIONAL_LIGHTS_VERTEX","FOG_EXP2","LOD_FADE_CROSSFADE"},
                    new[]{"INSTANCING_ON"}})
                    variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ScriptableRenderPipeline, keywords));
                variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ShadowCaster));
                variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Meta));
                variants.WarmUp();
                foreach (string pass in new[] { "ForwardSkin", "ShadowCaster", "DepthOnly", "DepthNormals", "Meta", "MotionVectors", "XRMotionVectors" })
                {
                    int index = material.FindPass(pass);
                    Assert.That(index, Is.GreaterThanOrEqualTo(0), pass);
                    Assert.That(material.SetPass(index), Is.True, pass);
                }
                Assert.That(ShaderUtil.GetShaderMessages(shader).Where(m => m.severity.ToString() == "Error").Select(m => m.message), Is.Empty);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = oldAsync; Object.DestroyImmediate(material); Object.DestroyImmediate(variants);
                target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(cameraObject);
                GraphicsSettings.defaultRenderPipeline = previousDefault; QualitySettings.renderPipeline = previousQuality;
            }
        }
    }
}
#endif
