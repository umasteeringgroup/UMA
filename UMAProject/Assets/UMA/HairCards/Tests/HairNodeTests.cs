#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace UMA.HairCards.Editor.Tests
{
    public sealed partial class HairCoreTests
    {
        [Test, Category("SourceImport")]
        public void HairCardScriptsAreImportedFromSourceIntoTheirExpectedAssemblies()
        {
            const string sourceRoot = "Assets/UMA/HairCards";
            Assert.That(System.IO.Directory.Exists(sourceRoot + "/Core"), Is.True,
                "Source-import validation requires actual Hair Cards sources. A prebuilt-DLL test project cannot validate Unity imports.");
            var assemblies = UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Editor);
            foreach (string folder in new[] { "Core", "Runtime", "Editor" })
            {
                foreach (string file in System.IO.Directory.GetFiles(sourceRoot + "/" + folder, "*.cs", System.IO.SearchOption.AllDirectories))
                {
                    string path = file.Replace('\\', '/');
                    string expected = path.Contains("/Editor/Tests/") ? "UMA.HairCards.Editor.Tests" : "UMA.HairCards." + folder;
                    var assembly = assemblies.SingleOrDefault(item => item.name == expected);
                    Assert.That(assembly, Is.Not.Null, "Missing source assembly: " + expected);
                    Assert.That(assembly.sourceFiles.Any(item => string.Equals(System.IO.Path.GetFullPath(item),
                        System.IO.Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)), Is.True,
                        path + " was omitted from Unity's compilation inputs (check its .meta GUID and assembly definition).");
                    Assert.That(AssetDatabase.LoadAssetAtPath<MonoScript>(path), Is.Not.Null, "Unity did not import " + path);
                }
            }
            var windowScript = AssetDatabase.LoadAssetAtPath<MonoScript>(sourceRoot + "/Editor/HairGroomNodeWindow.cs");
            Assert.That(windowScript.GetClass(), Is.EqualTo(typeof(HairGroomNodeWindow)));
        }

        [Test]
        public void NodeModelIsReadOnlyAndRepresentsEveryAuthoredOperationWithStableKeys()
        {
            HairGroup group = groom.Groups[0];
            HairSculptLayer layer = HairGroomCommands.AddSculptLayer(groom, group);
            foreach (HairModifierType type in Enum.GetValues(typeof(HairModifierType))) HairGroomCommands.AddModifier(groom, group, type, layer);
            HairHelper helper = HairGroomCommands.AddHelper(groom, HairHelperType.CurveRail, Vector3.zero);
            HairGroomCommands.AddConstraint(groom, group, HairConstraintType.FollowCurve, helper);
            string before = EditorJsonUtility.ToJson(groom);
            var nodes = HairGroomNodes.Build(groom);
            Assert.That(EditorJsonUtility.ToJson(groom), Is.EqualTo(before));
            Assert.That(nodes.Select(item => item.Key).Distinct().Count(), Is.EqualTo(nodes.Count));
            Assert.That(nodes.Count(item => item.Kind == HairGroomNodeKind.Modifier), Is.EqualTo(layer.modifiers.Count));
            Assert.That(nodes.Count(item => item.Kind == HairGroomNodeKind.GrowthMap), Is.EqualTo(group.maps.Count));
            Assert.That(nodes.Single(item => item.Kind == HairGroomNodeKind.Constraint).Constraint, Is.SameAs(group.constraints[0]));
            Assert.That(nodes.Single(item => item.Kind == HairGroomNodeKind.Helper).Helper, Is.SameAs(helper));
            var keys = nodes.Select(item => item.Key).ToArray();
            layer.name = "Renamed pass"; group.name = "Renamed group"; layer.modifiers.Reverse();
            CollectionAssert.AreEquivalent(keys, HairGroomNodes.Build(groom).Select(item => item.Key));
            foreach (var node in nodes.Where(item => item.ParentKey != null))
                Assert.That(nodes.Single(item => item.Key == node.ParentKey).Depth, Is.EqualTo(node.Depth - 1));
            Undo.ClearUndo(groom);
        }

        [Test]
        public void TreeOwnsSculptCreationDuplicationOrderingAndConfirmedRemoval()
        {
            HairCardStage stage = CreateEditingStage();
            try
            {
                var group = groom.Groups[0];
                stage.SelectNode(HairGroomNodes.Key(HairGroomNodeKind.Groom, group.Id));
                Assert.That(stage.SceneTool, Is.EqualTo(HairSceneTool.Select), "A collection must not sculpt an invisible previous pass.");
                var layer = HairGroomNodeCommands.AddSculptPass(stage, group);
                Assert.That(stage.SelectedNode.Layer, Is.SameAs(layer));
                Assert.That(stage.SceneTool, Is.EqualTo(HairSceneTool.Comb));
                int initialCount = group.sculptLayers.Count;
                Assert.That(HairGroomNodeCommands.DuplicateNode(stage, stage.SelectedNode), Is.True);
                string duplicateId = stage.SelectedNode.Layer.Id;
                Assert.That(duplicateId, Is.Not.EqualTo(layer.Id));
                Assert.That(group.sculptLayers.Count, Is.EqualTo(initialCount + 1));
                Assert.That(HairGroomNodeCommands.MoveSelected(stage, stage.SelectedNode, -1), Is.True);
                Assert.That(stage.SelectedNode.Layer.Id, Is.EqualTo(duplicateId));
                bool prompted = false;
                Assert.That(HairGroomNodeCommands.RemoveNode(stage, stage.SelectedNode, (title, message, ok, cancel) =>
                { prompted = true; Assert.That(message, Does.Contain("modifiers")); return false; }), Is.False);
                Assert.That(prompted, Is.True);
                Assert.That(group.sculptLayers.Count, Is.EqualTo(initialCount + 1));
                // Separate GUI gestures get separate Undo groups in the editor; model that here.
                Undo.FlushUndoRecordObjects(); Undo.IncrementCurrentGroup();
                Assert.That(HairGroomNodeCommands.RemoveNode(stage, stage.SelectedNode, (title, message, ok, cancel) => true), Is.True);
                Assert.That(stage.SelectedNode.Kind, Is.EqualTo(HairGroomNodeKind.Groom));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(groom.Groups[0].sculptLayers.Exists(item => item.Id == duplicateId), Is.True);
                stage.SelectNode(HairGroomNodes.Key(HairGroomNodeKind.Layer, duplicateId));
                stage.SelectedNode.Layer.locked = true;
                Assert.That(HairGroomNodeCommands.DuplicateNode(stage, stage.SelectedNode), Is.False);
                Assert.That(HairGroomNodeCommands.RemoveNode(stage, stage.SelectedNode, (title, message, ok, cancel) =>
                { Assert.Fail("Locked removal must not prompt."); return true; }), Is.False);
            }
            finally { Undo.ClearUndo(groom); DestroyEditingStage(stage); }
        }

        [Test]
        public void NodeDragOrderMatchesEvaluationAndRejectsCrossParentDropsWithUndo()
        {
            HairGroup group = groom.Groups[0];
            var first = HairGroomCommands.AddSculptLayer(groom, group, "First");
            var second = HairGroomCommands.AddSculptLayer(groom, group, "Second");
            var a = HairGroomCommands.AddModifier(groom, group, HairModifierType.Width, first);
            var b = HairGroomCommands.AddModifier(groom, group, HairModifierType.Length, first);
            var c = HairGroomCommands.AddModifier(groom, group, HairModifierType.Curl, second);
            string firstId = first.Id, secondId = second.Id, aId = a.Id, bId = b.Id, cId = c.Id;
            HairCardStage stage = CreateEditingStage();
            try
            {
                HairGroomNode N(HairGroomNodeKind kind, string id) => stage.FindNode(HairGroomNodes.Key(kind, id));
                Assert.That(stage.Nodes.Where(item => item.Kind == HairGroomNodeKind.Layer).Select(item => item.Layer.Id), Is.EqualTo(group.sculptLayers.Select(item => item.Id)));
                Undo.ClearUndo(groom); Undo.IncrementCurrentGroup();
                Assert.That(HairGroomNodes.Move(stage, N(HairGroomNodeKind.Layer, firstId), N(HairGroomNodeKind.Layer, secondId), true), Is.True);
                Assert.That(group.sculptLayers[1], Is.SameAs(first));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(groom.Groups[0].sculptLayers[0].Id, Is.EqualTo(firstId));
                InvokeStageMethod(stage, "OnUndoRedo");
                Assert.That(HairGroomNodes.Move(stage, N(HairGroomNodeKind.Modifier, aId), N(HairGroomNodeKind.Modifier, cId), true), Is.False);
                Assert.That(HairGroomNodes.Move(stage, N(HairGroomNodeKind.Modifier, aId), N(HairGroomNodeKind.Modifier, bId), true), Is.True);
                Assert.That(groom.Groups[0].sculptLayers[0].modifiers[0].Id, Is.EqualTo(bId));
                Assert.That(groom.Groups[0].sculptLayers[0].modifiers[1].Id, Is.EqualTo(aId));
                groom.Groups[0].sculptLayers[0].locked = true; EditorUtility.SetDirty(groom);
                Assert.That(HairGroomNodes.Move(stage, N(HairGroomNodeKind.Modifier, aId), N(HairGroomNodeKind.Modifier, bId), false), Is.False);
            }
            finally { DestroyEditingStage(stage); }
        }

        [Test]
        public void LockedPassRejectsImplicitSculptAndExplicitFinishingActionSelectsItsDestination()
        {
            var group = groom.Groups[0];
            var layer = HairGroomCommands.AddSculptLayer(groom, group);
            HairCardStage stage = CreateEditingStage();
            try
            {
                stage.SelectNode(HairGroomNodes.Key(HairGroomNodeKind.Layer, layer.Id));
                layer.locked = true;
                Assert.That(stage.BeginLayerEditing(), Is.False);
                InvokeStageMethod(stage, "SculptAt", Vector3.zero, Vector3.forward, Vector3.right);
                Assert.That(stage.ActiveLayer, Is.SameAs(layer));
                Assert.That(group.sculptLayers.Count, Is.EqualTo(1));
                HairGroomNodeCommands.AddFinishingSculptLayer(stage, group);
                Assert.That(stage.ActiveLayer, Is.Not.SameAs(layer));
                Assert.That(stage.SelectedNode.Layer, Is.SameAs(stage.ActiveLayer));
            }
            finally { DestroyEditingStage(stage); }
        }

        [UnityTest]
        public IEnumerator NodeWindowsRenderEveryNodeAtDockedAndWideWidthsWithoutChangingData()
        {
            HairGroup group = groom.Groups[0];
            HairAtlasProfileAsset atlas = ScriptableObject.CreateInstance<HairAtlasProfileAsset>();
            atlas.EnsureIntegrity();
            Material material = new Material(Shader.Find("Standard"));
            atlas.albedo = Texture2D.whiteTexture;
            atlas.material = material;
            group.atlas = atlas;
            HairSculptLayer layer = HairGroomCommands.AddSculptLayer(groom, group);
            foreach (HairModifierType type in Enum.GetValues(typeof(HairModifierType)))
            {
                var modifier = HairGroomCommands.AddModifier(groom, group, type, layer);
                if (type == HairModifierType.SplineFlow) modifier.flowSplines.Add(TestFlowPath(Vector3.zero, Vector3.right * 0.2f));
            }
            var helper = HairGroomCommands.AddHelper(groom, HairHelperType.CurveRail, Vector3.zero);
            HairGroomCommands.AddConstraint(groom, group, HairConstraintType.FollowCurve, helper);
            HairCardStage stage = CreateEditingStage();
            HairGroomWorkspace properties = ScriptableObject.CreateInstance<HairGroomWorkspace>();
            HairGroomNodeWindow tree = ScriptableObject.CreateInstance<HairGroomNodeWindow>();
            HairGroomPreviewWindow preview = ScriptableObject.CreateInstance<HairGroomPreviewWindow>();
            FieldInfo active = typeof(HairCardStage).GetField("<ActiveStage>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
            object previous = active.GetValue(null);
            try
            {
                active.SetValue(null, stage);
                properties.Show(); tree.Show(); preview.Show();
                string before = EditorJsonUtility.ToJson(groom);
                string atlasBefore = EditorJsonUtility.ToJson(atlas), profileBefore = EditorJsonUtility.ToJson(profile);
                foreach (float width in new[] { 480f, 1000f })
                {
                    properties.position = new Rect(400f, 40f, width, 900f);
                    tree.position = new Rect(20f, 40f, width == 480f ? 320f : 500f, 900f);
                    preview.position = new Rect(1040f, 40f, width == 480f ? 360f : 600f, 900f);
                    foreach (var node in stage.Nodes.ToArray())
                    {
                        stage.SelectNode(node.Key);
                        properties.Repaint(); tree.Repaint(); yield return null; yield return null;
                        LogAssert.NoUnexpectedReceived();
                    }
                    foreach (int page in new[] { 0, 1 })
                    {
                        preview.Page = page;
                        preview.Repaint(); yield return null; yield return null;
                        LogAssert.NoUnexpectedReceived();
                    }
                }
                Assert.That(EditorJsonUtility.ToJson(groom), Is.EqualTo(before), "Browsing nodes must not mutate authored data.");
                Assert.That(EditorJsonUtility.ToJson(atlas), Is.EqualTo(atlasBefore));
                Assert.That(EditorJsonUtility.ToJson(profile), Is.EqualTo(profileBefore));
                tree.Close();
                stage.SelectNode(HairGroomNodes.Key(HairGroomNodeKind.Geometry, group.Id));
                properties.Repaint(); yield return null; yield return null;
                LogAssert.NoUnexpectedReceived();
                properties.Close();
                preview.Page = 0;
                preview.Repaint(); yield return null; yield return null;
                LogAssert.NoUnexpectedReceived();
                Assert.That(stage.SelectedNode.Kind, Is.EqualTo(HairGroomNodeKind.Geometry));
                active.SetValue(null, null);
                preview.Page = 1;
                preview.Repaint(); yield return null; yield return null;
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (properties != null) properties.Close(); if (tree != null) tree.Close(); if (preview != null) preview.Close();
                active.SetValue(null, previous); DestroyEditingStage(stage);
                Object.DestroyImmediate(atlas); Object.DestroyImmediate(material);
            }
        }
    }
}
#endif
