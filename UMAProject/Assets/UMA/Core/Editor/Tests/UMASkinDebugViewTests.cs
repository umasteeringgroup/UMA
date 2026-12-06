#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    public class UMASkinDebugViewTests
    {
        const string SkinFolder = "Assets/UMA/SRP/Shaders/Skin/";

        static Shader Production => Shader.Find(UMARealisticSkinUtility.SSSShaderName);
        static Shader Debug => Shader.Find(UMASkinDebugView.DebugShaderName);

        [Test]
        public void ApplyMovesSceneInstancesToTheDebugShaderAndBack()
        {
            if (Production == null || Debug == null) Assert.Ignore("The Realistic Skin SSS shaders are not installed.");
            // A plain scene object: objects flagged DontSave are not found by scene searches, as intended.
            var holder = GameObject.CreatePrimitive(PrimitiveType.Quad);
            holder.name = "Skin debug view test quad";
            var instance = new Material(Production) { name = "Skin debug view test instance" };
            var other = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Hidden/InternalErrorShader"));
            var asset = AssetDatabase.LoadAssetAtPath<Material>(SkinFolder + "Examples/UMA3_SkinRealisticSSS_Natural.mat");
            var before = UMASkinDebugView.Current;
            try
            {
                instance.SetFloat("_ScatterRadiusMM", 3.25f);
                Shader otherShader = other.shader;
                holder.GetComponent<MeshRenderer>().sharedMaterials = asset != null ? new[] { instance, other, asset } : new[] { instance, other };

                Assert.That(UMASkinDebugView.Apply(UMASkinDebugMap.MaskOcclusion), Is.GreaterThanOrEqualTo(1));
                Assert.That(instance.shader, Is.EqualTo(Debug));
                Assert.That(instance.GetFloat(UMASkinDebugView.ViewProperty), Is.EqualTo((float)UMASkinDebugMap.MaskOcclusion));
                Assert.That(instance.GetFloat("_ScatterRadiusMM"), Is.EqualTo(3.25f), "inputs survive the switch");
                Assert.That(other.shader, Is.EqualTo(otherShader), "other shaders are left alone");
                if (asset != null)
                {
                    Assert.That(asset.shader, Is.EqualTo(Production), "material assets are never switched");
                    Assert.That(EditorUtility.IsDirty(asset), Is.False);
                    Assert.That(UMASkinDebugView.SkippedAssetCount, Is.GreaterThanOrEqualTo(1));
                }

                UMASkinDebugView.Apply(UMASkinDebugMap.NormalMap);
                Assert.That(instance.GetFloat(UMASkinDebugView.ViewProperty), Is.EqualTo((float)UMASkinDebugMap.NormalMap));

                UMASkinDebugView.Apply(UMASkinDebugMap.Lit);
                Assert.That(instance.shader, Is.EqualTo(Production));
                Assert.That(instance.GetFloat("_ScatterRadiusMM"), Is.EqualTo(3.25f));
                Assert.That(UMASkinDebugView.ActiveMaterialCount, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(instance);
                Object.DestroyImmediate(other);
                UMASkinDebugView.Apply(before);
            }
        }

        [Test]
        public void DebugShaderPassesCompile()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device: do not pass -nographics.");
            if (Debug == null) Assert.Ignore("The debug shader is not installed.");
            bool oldAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var material = new Material(Debug);
            try
            {
                foreach (string pass in new[] { "ForwardSkin", "ShadowCaster", "DepthOnly", "DepthNormals", "Meta", "MotionVectors", "XRMotionVectors" })
                {
                    int index = material.FindPass(pass);
                    Assert.That(index, Is.GreaterThanOrEqualTo(0), pass);
                    Assert.That(material.SetPass(index), Is.True, pass);
                }
                Assert.That(ShaderUtil.GetShaderMessages(Debug).Where(m => m.severity.ToString() == "Error").Select(m => m.message), Is.Empty);
                Assert.That(ShaderUtil.GetShaderMessages(Production).Where(m => m.severity.ToString() == "Error").Select(m => m.message), Is.Empty);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = oldAsync;
                Object.DestroyImmediate(material);
            }
        }
    }
}
#endif
