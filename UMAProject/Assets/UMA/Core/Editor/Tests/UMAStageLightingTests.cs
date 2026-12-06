#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The editing stages' three point lighting: it lights only its own preview scene, turns as one
    /// setup, and removes everything it made.
    /// </summary>
    public sealed class UMAStageLightingTests
    {
        private Scene previewScene;
        private UMAStageLighting rig;

        [SetUp]
        public void SetUp()
        {
            previewScene = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            if (rig != null)
            {
                rig.Dispose();
                rig = null;
            }
            if (previewScene.IsValid())
            {
                EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }

        [Test]
        public void OnlyThePreviewSceneIsLit()
        {
            AmbientMode mainMode = RenderSettings.ambientMode;
            Color mainSky = RenderSettings.ambientSkyColor;
            DefaultReflectionMode mainReflection = RenderSettings.defaultReflectionMode;
            Light mainSun = RenderSettings.sun;

            rig = new UMAStageLighting(previewScene, 1, 90f, 1f, true);
            rig.ScenarioIndex = 3;

            Assert.That(RenderSettings.ambientMode, Is.EqualTo(mainMode));
            Assert.That(RenderSettings.ambientSkyColor, Is.EqualTo(mainSky));
            Assert.That(RenderSettings.defaultReflectionMode, Is.EqualTo(mainReflection));
            Assert.That(RenderSettings.sun, Is.EqualTo(mainSun));

            if (rig.Pipeline == UMAUtils.PipelineType.HDPipeline)
            {
                // HDRP takes ambient light from the rig's own sky volume instead.
                return;
            }
            Assert.That(Unsupported.SetOverrideLightingSettings(previewScene), Is.True);
            try
            {
                UMAStageLighting.Scenario scenario = UMAStageLighting.Scenarios[3];
                Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Trilight));
                Assert.That(RenderSettings.ambientSkyColor.r, Is.EqualTo(scenario.skyColor.r).Within(1e-4f));
                Assert.That(RenderSettings.ambientGroundColor.b, Is.EqualTo(scenario.groundColor.b).Within(1e-4f));
                Assert.That(RenderSettings.defaultReflectionMode, Is.EqualTo(DefaultReflectionMode.Custom));
                Assert.That(RenderSettings.customReflectionTexture, Is.Not.Null);
                Assert.That(RenderSettings.sun, Is.EqualTo(rig.KeyLight));
            }
            finally
            {
                Unsupported.RestoreOverrideLightingSettings();
            }
        }

        [Test]
        public void DisposeRemovesEverything()
        {
            rig = new UMAStageLighting(previewScene);
            Assert.That(previewScene.rootCount, Is.EqualTo(1));

            rig.Dispose();
            Assert.That(previewScene.rootCount, Is.EqualTo(0));
            Assert.That(rig.Root == null, Is.True);
            foreach (Cubemap cubemap in Resources.FindObjectsOfTypeAll<Cubemap>())
            {
                Assert.That(cubemap.name, Is.Not.EqualTo("UMA Stage Reflection"));
            }
            // Using or disposing it again is harmless.
            rig.ScenarioIndex = 2;
            rig.Rotation = 45f;
            rig.Dispose();
        }
    }
}
#endif
