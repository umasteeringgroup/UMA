using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class UMAMaterialInspectorTests
    {
        private UMAMaterial material;
        private UMAMaterialInspector inspector;
        private List<Object> pending;
        private Object[] previousSelection;
        private HashSet<EditorWindow> previousWindows;
        private readonly List<EditorWindow> openedWindows = new();
        private static readonly System.Type InspectorWindowType = typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow");

        private static EditorWindow[] InspectorWindows() => Resources.FindObjectsOfTypeAll<EditorWindow>()
            .Where(w => w.GetType() == InspectorWindowType).ToArray();

        [SetUp]
        public void SetUp()
        {
            previousSelection = Selection.objects;
            previousWindows = new HashSet<EditorWindow>(InspectorWindows());
            material = ScriptableObject.CreateInstance<UMAMaterial>();
            inspector = (UMAMaterialInspector)Editor.CreateEditor(material);
            pending = (List<Object>)typeof(UMAMaterialInspector).GetField("_inspectedObjects", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(inspector);
        }

        [TearDown]
        public void TearDown()
        {
            CaptureOpenedWindows();
            foreach (var window in openedWindows) if (window != null) window.Close();
            openedWindows.Clear();
            Object.DestroyImmediate(inspector);
            Object.DestroyImmediate(material);
            Selection.objects = previousSelection;
        }

        private EditorWindow[] CaptureOpenedWindows()
        {
            var windows = InspectorWindows().Where(w => !previousWindows.Contains(w)).ToArray();
            foreach (var window in windows) if (!openedWindows.Contains(window)) openedWindows.Add(window);
            return windows;
        }

        [Test]
        public void ChannelsAddedToAnEmptyUseExistingTexturesMaterialBecomeTintedTexture()
        {
            material.materialType = UMAMaterial.MaterialType.UseExistingTextures;
            using var serialized = new SerializedObject(material);
            serialized.FindProperty("channels").arraySize = 2;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            // The first channels of an empty list are created zeroed, which is ChannelType.Texture.
            Assert.That(material.channels.Select(c => c.channelType), Is.All.EqualTo(UMAMaterial.ChannelType.Texture));

            Assert.That(UMAMaterialInspector.ApplyUseExistingTexturesChannelRule(serialized), Is.True);
            Assert.That(material.channels.Select(c => c.channelType), Is.All.EqualTo(UMAMaterial.ChannelType.TintedTexture));
            Assert.That(UMAMaterialInspector.ApplyUseExistingTexturesChannelRule(serialized), Is.False);
        }

        [TestCase(UMAMaterial.MaterialType.Atlas, true)]
        public void SecondPassFieldsSupportGeneratedAndExistingTextures(UMAMaterial.MaterialType type, bool supported)
        {
            Assert.That(UMAMaterialInspector.SupportsSecondPass(type), Is.EqualTo(supported));
        }

        [TestCase(UMAMaterial.MaterialType.UseExistingTextures, UMAMaterial.MaterialType.Atlas, true)]
        public void MaterialTypeChangesPreserveThePassPairForSupportedModes(
            UMAMaterial.MaterialType source, UMAMaterial.MaterialType destination, bool keepSecondPass)
        {
            var shader = Shader.Find("Hidden/InternalErrorShader");
            Assert.That(shader, Is.Not.Null);
            var first = new Material(shader);
            var second = new Material(shader);
            var hdrpFirst = new Material(shader);
            var hdrpSecond = new Material(shader);
            try
            {
                material.materialType = source;
                bool usesExistingTextures = source == UMAMaterial.MaterialType.UseExistingTextures;
                var initialChannelType = usesExistingTextures ? UMAMaterial.ChannelType.TintedTexture : UMAMaterial.ChannelType.NormalMap;
                material.channels = new[]
                {
                    new UMAMaterial.MaterialChannel
                    {
                        channelType = initialChannelType,
                        materialPropertyName = "_MainTex"
                    }
                };
                using var serialized = new SerializedObject(material);
                serialized.FindProperty("_material").objectReferenceValue = first;
                serialized.FindProperty("_secondPass").objectReferenceValue = second;
                serialized.FindProperty("_HDRPMaterial").objectReferenceValue = hdrpFirst;
                serialized.FindProperty("_HDRPSecondPass").objectReferenceValue = hdrpSecond;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                UMAMaterialInspector.ApplyMaterialTypeChange(serialized, destination);

                Assert.That(material.materialType, Is.EqualTo(destination));
                Assert.That(serialized.FindProperty("_material").objectReferenceValue, Is.SameAs(first));
                Assert.That(serialized.FindProperty("_HDRPMaterial").objectReferenceValue, Is.SameAs(hdrpFirst));
                Assert.That(serialized.FindProperty("_secondPass").objectReferenceValue, Is.SameAs(keepSecondPass ? second : null));
                Assert.That(serialized.FindProperty("_HDRPSecondPass").objectReferenceValue, Is.SameAs(keepSecondPass ? hdrpSecond : null));
                if (destination == UMAMaterial.MaterialType.UseExistingMaterial)
                {
                    Assert.That(material.channels, Is.Empty);
                }
                else
                {
                    var expectedChannelType = usesExistingTextures ? UMAMaterial.ChannelType.Texture : initialChannelType;
                    Assert.That(material.channels[0].channelType, Is.EqualTo(expectedChannelType));
                    Assert.That(material.channels[0].materialPropertyName, Is.EqualTo("_MainTex"));
                }

                if (usesExistingTextures && keepSecondPass)
                {
                    UMAMaterialInspector.ApplyMaterialTypeChange(serialized, UMAMaterial.MaterialType.UseExistingTextures);

                    Assert.That(material.channels[0].channelType, Is.EqualTo(UMAMaterial.ChannelType.TintedTexture));
                    Assert.That(serialized.FindProperty("_secondPass").objectReferenceValue, Is.SameAs(second));
                    Assert.That(serialized.FindProperty("_HDRPSecondPass").objectReferenceValue, Is.SameAs(hdrpSecond));
                }
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
                Object.DestroyImmediate(hdrpFirst);
                Object.DestroyImmediate(hdrpSecond);
            }
        }

        [Test]
        public void MixedSelectionConvertsChannelsPerAsset()
        {
            var secondMaterial = ScriptableObject.CreateInstance<UMAMaterial>();
            try
            {
                material.materialType = UMAMaterial.MaterialType.Atlas;
                material.channels = new[]
                {
                    new UMAMaterial.MaterialChannel { channelType = UMAMaterial.ChannelType.NormalMap }
                };
                secondMaterial.materialType = UMAMaterial.MaterialType.UseExistingTextures;
                secondMaterial.channels = new[]
                {
                    new UMAMaterial.MaterialChannel { channelType = UMAMaterial.ChannelType.TintedTexture, materialPropertyName = "_MainTex" },
                    new UMAMaterial.MaterialChannel { channelType = UMAMaterial.ChannelType.TintedTexture, materialPropertyName = "_OtherTex" }
                };
                using var serialized = new SerializedObject(new Object[] { material, secondMaterial });

                UMAMaterialInspector.ApplyMaterialTypeChange(serialized, UMAMaterial.MaterialType.Atlas);

                Assert.That(material.channels[0].channelType, Is.EqualTo(UMAMaterial.ChannelType.NormalMap));
                Assert.That(secondMaterial.materialType, Is.EqualTo(UMAMaterial.MaterialType.Atlas));
                Assert.That(secondMaterial.channels.Select(channel => channel.channelType), Is.All.EqualTo(UMAMaterial.ChannelType.Texture));
                Assert.That(secondMaterial.channels.Select(channel => channel.materialPropertyName), Is.EqualTo(new[] { "_MainTex", "_OtherTex" }));
            }
            finally
            {
                Object.DestroyImmediate(secondMaterial);
            }
        }

        [UnityTest]
        public IEnumerator ValidRequestOpensOneLockedInspectorWithoutRepeatingOnLaterUpdates()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Assert.That(shader, Is.Not.Null);
            var target = new Material(shader) { name = "UMA Inspector Regression Material" };
            try
            {
                pending.Add(target);
                try { inspector.DoInspectors(); }
                finally { CaptureOpenedWindows(); }
                Assert.That(pending, Is.Empty);
                for (int i = 0; i < 5; i++)
                {
                    inspector.DoInspectors();
                    yield return null;
                }
                var windows = CaptureOpenedWindows();
                Assert.That(windows, Has.Length.EqualTo(1));
                Assert.That(InspectorWindowType.GetProperty("isLocked", BindingFlags.Public | BindingFlags.Instance).GetValue(windows[0]), Is.EqualTo(true));
                Assert.That(InspectorUtlity.GetInspectorsEditors(windows[0]).Any(editor => editor != null && editor.target == target), Is.True);
            }
            finally
            {
                foreach (var window in openedWindows) if (window != null) window.Close();
                openedWindows.Clear();
                Object.DestroyImmediate(target);
            }
            LogAssert.NoUnexpectedReceived();
        }
    }
}
