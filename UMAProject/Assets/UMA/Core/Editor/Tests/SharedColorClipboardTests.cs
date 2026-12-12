using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class SharedColorClipboardTests
    {
        private static readonly Type ClipboardType = typeof(SharedColorTableEditor).Assembly.GetType("UMA.Editors.SharedColorClipboard", true);
        private Object clipboard;
        private string previousClipboard;
        private readonly List<Object> objects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            clipboard = (Object)ClipboardType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
            previousClipboard = EditorJsonUtility.ToJson(clipboard);
        }

        [TearDown]
        public void TearDown()
        {
            EditorJsonUtility.FromJsonOverwrite(previousClipboard, clipboard);
            foreach (var obj in objects)
            {
                Undo.ClearUndo(obj);
                Object.DestroyImmediate(obj);
            }
            objects.Clear();
        }

        private void Copy(OverlayColorData source) => ClipboardType.GetMethod("Copy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(clipboard, new object[] { source });
        private void Paste(OverlayColorData destination) => ClipboardType.GetMethod("PasteValues", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(clipboard, new object[] { destination });
        private void CopyChecked(params OverlayColorData[] colors) => ClipboardType.GetMethod("CopyChecked", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(clipboard, new object[] { colors });
        private OverlayColorData[] NamedCopies() => (OverlayColorData[])ClipboardType.GetMethod("GetNamedColors", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(clipboard, null);

        private SharedColorTable MakeTable(int channels, params OverlayColorData[] colors)
        {
            var table = ScriptableObject.CreateInstance<SharedColorTable>();
            table.channelCount = channels;
            table.colors = colors;
            objects.Add(table);
            return table;
        }

        private void PasteTable(SharedColorTable table, int index)
        {
            InvokeTableEditor(table, "PasteColor", table, index);
        }

        private static void InvokeTableEditor(SharedColorTable table, string method, params object[] arguments)
        {
            var editor = Editor.CreateEditor(table);
            try
            {
                typeof(SharedColorTableEditor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(editor, arguments);
            }
            finally { Object.DestroyImmediate(editor); }
        }

        private static OverlayColorData MakeSource()
        {
            var color = new OverlayColorData(5)
            {
                name = "SOURCE_NAME_MUST_NOT_BE_COPIED",
                displayColor = new Color(2.1234567f, -0.2f, 0.9876543f, 0.31f),
                showDisplayColor = true,
                isBaseColor = true,
                deleteThis = true,
                moveUpThis = true,
                PropertyBlock = new UMAMaterialPropertyBlock { alwaysUpdate = true, alwaysUpdateParms = true }
            };
            for (int i = 0; i < color.channelCount; i++)
            {
                color.channelMask[i] = new Color(i + 0.1234567f, -i, 0.37f, 0.1234567f);
                color.channelAdditiveMask[i] = new Color(-i, 0.7654321f, i * 1.5f, 0.75f);
            }
            color.PropertyBlock.shaderProperties = new List<UMAProperty>
            {
                new UMAFloatProperty { name = "_Float", Value = 0.12345679f },
                new UMAIntProperty { name = "_Int", Value = 271 },
                new UMAColorProperty { name = "_HDRColor", Value = color.displayColor },
                new UMAVectorProperty { name = "_Vector", Value = new Vector4(-1, 2, 0.7654321f, 4) },
                new UMAFloatArrayProperty { name = "_Floats", Value = new[] { 0.1234567f, -2f } },
                new UMAVectorArrayProperty { name = "_Vectors", Value = new[] { Vector4.one, new Vector4(2, -3, 4, 5) } },
                new UMAMatrixProperty { name = "_Matrix", Value = Matrix4x4.Scale(new Vector3(2, 3, 4)) },
                new UMAMatrixArrayProperty { name = "_Matrices", Value = new[] { Matrix4x4.identity, Matrix4x4.Translate(Vector3.up) } },
                new UMATextureProperty { name = "_Texture", Value = Texture2D.whiteTexture },
                new UMAOverlayTransformProperty(new Vector2(0.1234567f, -0.3f), 29.1234567f, new Vector2(1.2f, 0.8f)) { name = "_Transform" },
                new UMAComputeBufferProperty { name = "_Buffer" },
                new UMAConstantComputeBufferProperty { name = "_ConstantBuffer", offset = 16, size = 32 }
            };
            return color;
        }

        private static void AssertSettings(OverlayColorData expected, OverlayColorData actual)
        {
            Assert.That(actual.channelMask, Is.EqualTo(expected.channelMask));
            Assert.That(actual.channelAdditiveMask, Is.EqualTo(expected.channelAdditiveMask));
            Assert.That(actual.displayColor, Is.EqualTo(expected.displayColor));
            Assert.That(actual.showDisplayColor, Is.EqualTo(expected.showDisplayColor));
            Assert.That(actual.isBaseColor, Is.EqualTo(expected.isBaseColor));
            Assert.That(actual.PropertyBlock.alwaysUpdate, Is.EqualTo(expected.PropertyBlock.alwaysUpdate));
            Assert.That(actual.PropertyBlock.alwaysUpdateParms, Is.EqualTo(expected.PropertyBlock.alwaysUpdateParms));
            Assert.That(actual.PropertyBlock.shaderProperties.Count, Is.EqualTo(expected.PropertyBlock.shaderProperties.Count));
            for (int i = 0; i < expected.PropertyBlock.shaderProperties.Count; i++)
            {
                var source = expected.PropertyBlock.shaderProperties[i];
                var pasted = actual.PropertyBlock.shaderProperties[i];
                Assert.That(pasted.GetType(), Is.EqualTo(source.GetType()));
                Assert.That(pasted.name, Is.EqualTo(source.name));
                Assert.That(pasted, Is.Not.SameAs(source));
                // Compare serialized fields, not UMAProperty.ToString (which rounds/clamps values).
                foreach (var field in source.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                    if (field.Name != "stringRepresentation")
                        Assert.That(field.GetValue(pasted), Is.EqualTo(field.GetValue(source)), source.name + "." + field.Name);
            }
        }

        [Test]
        public void CopyPreservesEveryChannelParameterNameTypeAndValueButNotColorNameOrUiState()
        {
            var source = MakeSource();
            var destination = new OverlayColorData(1) { name = "Destination", isSelected = true, colorsExpanded = true };
            Copy(source);
            Assert.That(EditorJsonUtility.ToJson(clipboard), Does.Not.Contain(source.name));
            Paste(destination);
            AssertSettings(source, destination);
            Assert.That(destination.name, Is.EqualTo("Destination"));
            Assert.That(destination.isSelected && destination.colorsExpanded, Is.True);
            Assert.That(destination.deleteThis || destination.moveUpThis, Is.False);
        }

        [Test]
        public void PasteOverKeepsNameReplacesOldParametersGrowsTableAndSupportsUndoRedo()
        {
            var original = new OverlayColorData(2) { name = "Existing", color = Color.blue };
            original.SetFloatProperty("_OldProperty", 3f);
            var table = MakeTable(2, original, new OverlayColorData(2) { name = "Other", color = Color.green });
            Copy(MakeSource());
            Undo.IncrementCurrentGroup();
            PasteTable(table, 0);
            Assert.That(table.colors[0], Is.SameAs(original));
            Assert.That(original.name, Is.EqualTo("Existing"));
            Assert.That(original.PropertyBlock.GetProperty<UMAFloatProperty>("_OldProperty"), Is.Null);
            AssertSettings(MakeSource(), original);
            Assert.That(table.channelCount, Is.EqualTo(5));
            Assert.That(table.colors[1].color, Is.EqualTo(Color.green));
            Assert.That(table.colors[1].channelMask[4], Is.EqualTo(Color.white));
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(table.channelCount, Is.EqualTo(2));
            Assert.That(table.colors[0].name, Is.EqualTo("Existing"));
            Assert.That(table.colors[0].color, Is.EqualTo(Color.blue));
            Assert.That(table.colors[0].PropertyBlock.GetProperty<UMAFloatProperty>("_OldProperty").Value, Is.EqualTo(3f));
            Undo.PerformRedo();
            AssertSettings(MakeSource(), table.colors[0]);
            Assert.That(table.colors[0].name, Is.EqualTo("Existing"));
        }
    }
}
